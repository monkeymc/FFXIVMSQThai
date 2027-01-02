using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace FfxivMsqThai.Services;

/// <summary>Where and how the game draws a line of dialogue, in screen pixels.</summary>
/// <param name="Scale">The window's size setting, times the player's display scaling, times how much larger this window's text is.</param>
/// <param name="Across">0 left, 0.5 center, 1 right.</param>
/// <param name="Down">0 top, 0.5 middle, 1 bottom.</param>
/// <param name="TextColor">As ImGui wants it, fading included.</param>
/// <param name="EdgeColor">The same; transparent when the game draws no edge.</param>
public readonly record struct TextBox(
    Vector2 Position, Vector2 Size, float Scale, float Across, float Down, uint TextColor, uint EdgeColor);

/// <summary>
/// Lets the game draw its own dialogue and choice windows, whichever frame the line calls for, but without the English text.
/// The game's font has no Thai, so the text itself has to be drawn by the plugin; <see cref="Take"/> says where.
/// </summary>
public sealed unsafe class GameTextBox : IDisposable
{
    // The node that holds the line, and how much larger than in a dialogue box to write it. TalkSubtitle has copies of the node
    // as a shadow. It has no frame to stay inside, and the game's own size for it is hard to read on a large screen.
    private static readonly Dictionary<string, (uint Node, float Larger)> TextNodes = new() { ["Talk"] = (3, 1f), ["TalkSubtitle"] = (2, 1.5f) };

    // The same for the windows with choices. The two outside cutscenes have smaller letters than a dialogue box.
    private static readonly Dictionary<string, float> ChoiceSizes = new() { ["SelectString"] = 0.8f, ["SelectYesno"] = 0.8f };

    // The game blurs an edge that glares. Drawn as strong as another one it fills the holes in Thai letters.
    private const float Glow = 0.2f;

    private readonly IAddonLifecycle _lifecycle;
    private readonly Func<string, string, string[]> _thaiFor;
    private readonly List<nint> _hidden = [];
    // By window, so that what was drawn again before it was taken is not there twice.
    private readonly Dictionary<string, List<(TextBox Box, string[] Words)>> _drawn = new();

    /// <param name="thaiFor">The Thai for a window's name and the English in it; empty when the English is to stay.</param>
    public GameTextBox(IAddonLifecycle lifecycle, Func<string, string, string[]> thaiFor)
    {
        (_lifecycle, _thaiFor) = (lifecycle, thaiFor);
        _lifecycle.RegisterListener(AddonEvent.PreDraw, TextNodes.Keys, OnPreDraw);
        _lifecycle.RegisterListener(AddonEvent.PostDraw, TextNodes.Keys, OnPostDraw);
        _lifecycle.RegisterListener(AddonEvent.PreDraw, TalkHook.ChoiceAddons.Keys, OnPreDrawChoices);
        _lifecycle.RegisterListener(AddonEvent.PostDraw, TalkHook.ChoiceAddons.Keys, OnPostDraw);
    }

    public void Dispose() => _lifecycle.UnregisterListener(OnPreDraw, OnPreDrawChoices, OnPostDraw);

    /// <summary>The boxes the game has drawn since the last call, and the Thai to write in each.</summary>
    public List<(TextBox Box, string[] Words)> Take()
    {
        var drawn = _drawn.Values.SelectMany(boxes => boxes).ToList();
        _drawn.Clear();
        return drawn;
    }

    private void OnPreDraw(AddonEvent type, AddonArgs args)
    {
        var addon = (AtkUnitBase*)args.Addon.Address;
        // Not IsVisible: that turns off when the window starts to fade out, and it is drawn until it has.
        var (id, larger) = TextNodes[args.AddonName];
        var node = addon->GetNodeById(id);
        if (node == null || node->Type != NodeType.Text) return;

        var text = (AtkTextNode*)node;
        var words = _thaiFor(args.AddonName, English(text));
        if (words.Length == 0 || Read(text, addon->Scale * larger) is not { } box) return;
        _drawn[args.AddonName] = [(box, words)];

        for (var i = 0; i < addon->UldManager.NodeListCount; i++)
        {
            var other = addon->UldManager.NodeList[i];
            if (other == null || other->Type != NodeType.Text || !other->NodeFlags.HasFlag(NodeFlags.Visible)) continue;
            if (!((AtkTextNode*)other)->NodeText.AsSpan().SequenceEqual(text->NodeText.AsSpan())) continue;
            Hide(other);
        }
    }

    /// <summary>
    /// The question and each answer have a node of their own, and the answer pointed at shows another node with a brighter edge.
    /// So every text in sight is replaced where it stands.
    /// </summary>
    private void OnPreDrawChoices(AddonEvent type, AddonArgs args)
    {
        var addon = (AtkUnitBase*)args.Addon.Address;
        var root = addon->RootNode;
        if (root == null) return;
        var boxes = _drawn[args.AddonName] = [];
        var larger = ChoiceSizes.GetValueOrDefault(args.AddonName, 1f);
        ReplaceTexts(&addon->UldManager);

        void ReplaceTexts(AtkUldManager* nodes)
        {
            for (var i = 0; i < nodes->NodeListCount; i++)
            {
                var node = nodes->NodeList[i];
                if (node == null || !node->NodeFlags.HasFlag(NodeFlags.Visible)) continue;
                if (node->Type == NodeType.Text)
                {
                    var text = (AtkTextNode*)node;
                    var words = _thaiFor(args.AddonName, English(text));
                    if (words.Length == 0 || Read(text, addon->Scale * larger) is not { } box) continue;
                    // The question's node is only as wide as its English. Nothing stands to the right of any of them.
                    var right = root->X + root->Width * root->ScaleX;
                    boxes.Add((box with { Size = box.Size with { X = right - box.Position.X } }, words));
                    Hide(node);
                }
                else if (node->GetAsAtkComponentNode() is var inner && inner != null && inner->Component != null)
                    ReplaceTexts(&inner->Component->UldManager);
            }
        }
    }

    private static string English(AtkTextNode* text) =>
        text->NodeText.StringPtr.Value == null ? string.Empty : MemoryHelper.ReadSeStringAsString(out _, (nint)text->NodeText.StringPtr.Value);

    private void Hide(AtkResNode* node)
    {
        node->NodeFlags &= ~NodeFlags.Visible;
        _hidden.Add((nint)node);
    }

    /// <summary>The game never sees its nodes changed: they are only off while it draws.</summary>
    private void OnPostDraw(AddonEvent type, AddonArgs args)
    {
        foreach (var node in _hidden)
            ((AtkResNode*)node)->NodeFlags |= NodeFlags.Visible;
        _hidden.Clear();
    }

    private static TextBox? Read(AtkTextNode* text, float scale)
    {
        var (position, drawn, alpha) = (Vector2.Zero, Vector2.One, 1f);
        for (var node = (AtkResNode*)text; node != null; node = node->ParentNode)
        {
            if (!node->NodeFlags.HasFlag(NodeFlags.Visible)) return null;
            var (origin, size) = (new Vector2(node->OriginX, node->OriginY), new Vector2(node->ScaleX, node->ScaleY));
            position = new Vector2(node->X, node->Y) + origin + (position - origin) * size;
            drawn *= size;
            alpha *= node->Color.A / 255f;
        }

        var align = (int)text->AlignmentType;
        return new TextBox(
            position, new Vector2(text->Width, text->Height) * drawn, scale,
            align % 3 / 2f, align / 3 / 2f,
            Fade(text->TextColor.RGBA, alpha),
            text->TextFlags.HasFlag(TextFlags.Edge) ? Fade(text->EdgeColor.RGBA, text->TextFlags.HasFlag(TextFlags.Glare) ? alpha * Glow : alpha) : 0);
    }

    private static uint Fade(uint color, float alpha) => (color & 0xFFFFFF) | ((uint)((color >> 24) * alpha) << 24);
}
