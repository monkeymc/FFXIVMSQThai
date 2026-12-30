using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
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
/// Lets the game draw its own dialogue window, whichever of its frames the line calls for, but without the English text.
/// The game's font has no Thai, so the text itself has to be drawn by the plugin; <see cref="Take"/> says where.
/// </summary>
public sealed unsafe class GameTextBox : IDisposable
{
    // The node that holds the line, and how much larger than in a dialogue box to write it. TalkSubtitle has copies of the node
    // as a shadow. It has no frame to stay inside, and the game's own size for it is hard to read on a large screen.
    private static readonly Dictionary<string, (uint Node, float Larger)> TextNodes = new() { ["Talk"] = (3, 1f), ["TalkSubtitle"] = (2, 1.5f) };

    private readonly IAddonLifecycle _lifecycle;
    private readonly Func<string, bool> _hasThai;
    private readonly List<nint> _hidden = [];
    private TextBox? _box;

    /// <param name="hasThai">Whether the plugin has Thai for what the named window shows.</param>
    public GameTextBox(IAddonLifecycle lifecycle, Func<string, bool> hasThai)
    {
        (_lifecycle, _hasThai) = (lifecycle, hasThai);
        _lifecycle.RegisterListener(AddonEvent.PreDraw, TextNodes.Keys, OnPreDraw);
        _lifecycle.RegisterListener(AddonEvent.PostDraw, TextNodes.Keys, OnPostDraw);
    }

    public void Dispose() => _lifecycle.UnregisterListener(OnPreDraw, OnPostDraw);

    /// <summary>The box the game has drawn since the last call, or null when it drew none.</summary>
    public TextBox? Take()
    {
        var box = _box;
        _box = null;
        return box;
    }

    private void OnPreDraw(AddonEvent type, AddonArgs args)
    {
        var addon = (AtkUnitBase*)args.Addon.Address;
        // Not IsVisible: that turns off when the window starts to fade out, and it is drawn until it has.
        if (!_hasThai(args.AddonName)) return;
        var (id, larger) = TextNodes[args.AddonName];
        var node = addon->GetNodeById(id);
        if (node == null || node->Type != NodeType.Text) return;

        var text = (AtkTextNode*)node;
        var shown = Read(text, addon->Scale * larger);
        if (shown == null) return;
        _box = shown;

        for (var i = 0; i < addon->UldManager.NodeListCount; i++)
        {
            var other = addon->UldManager.NodeList[i];
            if (other == null || other->Type != NodeType.Text || !other->NodeFlags.HasFlag(NodeFlags.Visible)) continue;
            if (!((AtkTextNode*)other)->NodeText.AsSpan().SequenceEqual(text->NodeText.AsSpan())) continue;
            other->NodeFlags &= ~NodeFlags.Visible;
            _hidden.Add((nint)other);
        }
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
            Fade(text->TextColor.RGBA, alpha), text->TextFlags.HasFlag(TextFlags.Edge) ? Fade(text->EdgeColor.RGBA, alpha) : 0);
    }

    private static uint Fade(uint color, float alpha) => (color & 0xFFFFFF) | ((uint)((color >> 24) * alpha) << 24);
}
