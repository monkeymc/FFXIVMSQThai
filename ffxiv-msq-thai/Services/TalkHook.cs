using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace FfxivMsqThai.Services;

public sealed class TalkHook : IDisposable
{
    private const string AddonName = "Talk";

    private static readonly string[] CutsceneAddons = {
        "TalkSubtitle",
        "CutSceneSubtitle",
        "CutsceneDialogue"
    };

    /// <summary>The window in which a cutscene asks the player to choose an answer.</summary>
    public const string ChoiceAddon = "CutSceneSelectString";
    // Its values have the question before this one, and the answers from here on.
    private const int FirstAnswer = 5;

    private string _activeAddonName = AddonName;

    private static readonly Regex DashOnlyLine =
        new(@"^[\-–—\s]+$", RegexOptions.Compiled);
    private static readonly Regex InlineDashRun =
        new(@"[\-–—]{3,}", RegexOptions.Compiled);
    private static readonly Regex SeControl =
        new(@"[\x02][\s\S]{1,4}[\x03]|[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]",
            RegexOptions.Compiled);

    private readonly IAddonLifecycle    _addonLifecycle;
    private readonly DialogueDictionary _dictionary;
    private readonly QuestSource        _quests;
    private readonly IClientState       _clientState;
    private readonly IObjectTable       _objectTable;
    private readonly IPluginLog         _log = Plugin.Log;

    private string     _lastTextEn    = string.Empty;
    private string     _lastAddonName = string.Empty;

    private string[] _line = [];
    private readonly Dictionary<string, string[]> _choices = new(StringComparer.Ordinal);

    public TalkHook(
        IAddonLifecycle    addonLifecycle,
        DialogueDictionary dictionary,
        QuestSource        quests,
        IClientState       clientState,
        IObjectTable       objectTable)
    {
        _addonLifecycle = addonLifecycle;
        _dictionary     = dictionary;
        _quests         = quests;
        _clientState    = clientState;
        _objectTable    = objectTable;

        _addonLifecycle.RegisterListener(AddonEvent.PreRefresh,  AddonName, OnPreRefresh);
        _addonLifecycle.RegisterListener(AddonEvent.PreFinalize, AddonName, OnGone);

        foreach (var addon in CutsceneAddons)
        {
            _addonLifecycle.RegisterListener(AddonEvent.PreSetup,    addon, OnPreRefresh);
            _addonLifecycle.RegisterListener(AddonEvent.PreRefresh,  addon, OnPreRefresh);
            _addonLifecycle.RegisterListener(AddonEvent.PreFinalize, addon, OnGone);
        }

        _addonLifecycle.RegisterListener(AddonEvent.PreRefresh,  ChoiceAddon, OnChoices);
        _addonLifecycle.RegisterListener(AddonEvent.PreFinalize, ChoiceAddon, OnChoicesGone);
    }

    public void Dispose()
    {
        _addonLifecycle.UnregisterListener(AddonEvent.PreRefresh,  AddonName, OnPreRefresh);
        _addonLifecycle.UnregisterListener(AddonEvent.PreFinalize, AddonName, OnGone);

        foreach (var addon in CutsceneAddons)
        {
            _addonLifecycle.UnregisterListener(AddonEvent.PreSetup,    addon, OnPreRefresh);
            _addonLifecycle.UnregisterListener(AddonEvent.PreRefresh,  addon, OnPreRefresh);
            _addonLifecycle.UnregisterListener(AddonEvent.PreFinalize, addon, OnGone);
        }

        _addonLifecycle.UnregisterListener(OnChoices, OnChoicesGone);
    }

    /// <summary>The Thai for English that a window shows, as <see cref="ThaiShaper.Words"/> gives it; empty when there is none.</summary>
    public string[] ThaiFor(string addon, string english)
    {
        if (addon == ChoiceAddon) return _choices.GetValueOrDefault(DialogueDictionary.ToPureAlphanumericKey(english)) ?? [];
        return addon == _activeAddonName ? _line : [];
    }

    private unsafe void OnPreRefresh(AddonEvent type, AddonArgs args)
    {
        _activeAddonName = args.AddonName;

        // ── Read dialogue text ────────────────────────────────────────────
        string textEn;

        if (args.AddonName == AddonName)
        {
            if (args is not AddonRefreshArgs refreshArgs) return;
            var atkValues = (AtkValue*)refreshArgs.AtkValues;
            if (atkValues == null || refreshArgs.AtkValueCount < 1) return;

            var textPtr = (nint)atkValues[0].String.Value;
            if (textPtr == 0) { _line = []; return; }

            textEn = MemoryHelper.ReadSeStringAsString(out _, textPtr);
        }
        else if (args.AddonName is "TalkSubtitle" or "CutSceneSubtitle" or "CutsceneDialogue")
        {
            AtkValue* atkValues = args switch
            {
                AddonSetupArgs   s => (AtkValue*)s.AtkValues,
                AddonRefreshArgs r => (AtkValue*)r.AtkValues,
                _                  => null
            };

            if (atkValues != null
                && atkValues[0].Type == AtkValueType.String
                && atkValues[0].String.Value != null)
                textEn = MemoryHelper.ReadSeStringAsString(out _, (nint)atkValues[0].String.Value);
            else
                textEn = GetTextFromSubtitleAddon((AtkUnitBase*)args.Addon.Address);
        }
        else return;

        if (textEn == _lastTextEn && args.AddonName == _lastAddonName) return;
        _lastTextEn    = textEn;
        _lastAddonName = args.AddonName;

        _line = Translate(textEn);
    }

    private unsafe void OnChoices(AddonEvent type, AddonArgs args)
    {
        if (args is not AddonRefreshArgs refreshArgs) return;
        _choices.Clear();
        var values = (AtkValue*)refreshArgs.AtkValues;
        for (var i = 0; i < refreshArgs.AtkValueCount; i++)
        {
            if (values[i].Type is not (AtkValueType.String or AtkValueType.ManagedString) || values[i].String.Value == null) continue;
            var english = MemoryHelper.ReadSeStringAsString(out _, (nint)values[i].String.Value);
            _choices[DialogueDictionary.ToPureAlphanumericKey(english)] = Translate(english, ownQuestOnly: i >= FirstAnswer);
        }
    }

    private void OnChoicesGone(AddonEvent type, AddonArgs args) => _choices.Clear();

    /// <param name="ownQuestOnly">
    /// For what the player answers. Another quest's Thai can have another meaning or the voice of whoever says it there
    /// ("I'm sorry..." became "what?"), and the player decides by it, so English is better.
    /// </param>
    private string[] Translate(string textEn, bool ownQuestOnly = false)
    {
        var displayEn = DialogueDictionary.NormalizeEnglishKey(textEn);
        var player    = new PlayerName(_objectTable.LocalPlayer?.Name.ToString() ?? string.Empty);

        if (displayEn.Length == 0) return [];

        var quests = _quests.Current();
        _log.Information($"[MSQ-Thai] Lookup '{Clip(displayEn)}' in quest [{string.Join(", ", quests)}]");

        // ── Unified Search ───────────────────
        if (_dictionary.Find(player.WithPlaceholders(displayEn), quests) is { } found && (found.Quest != null || !ownQuestOnly))
        {
            _log.Information($"[MSQ-Thai] HIT from {(found.Quest is { } quest ? $"quest {quest}" : "any quest")}");
            return ThaiShaper.Words(ThaiWordSegmenter.Segment(SanitizeThai(player.FromPlaceholders(found.Thai))));
        }

        _log.Information($"[MSQ-Thai] MISS");
        return [];
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    // Not when the window is told to hide: it is still on screen while it fades, and would fade out in English.
    private void OnGone(AddonEvent type, AddonArgs args)
    {
        _line          = [];
        _lastTextEn    = string.Empty;
        _lastAddonName = string.Empty;
    }

    private static string Clip(string s) => s.Length > 40 ? s[..40] + "…" : s;

    internal static string SanitizeThai(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        if (DashOnlyLine.IsMatch(text)) return string.Empty;
        text = SeControl.Replace(text, string.Empty);
        text = InlineDashRun.Replace(text, string.Empty);
        return text.Trim();
    }

    private unsafe string GetTextFromSubtitleAddon(AtkUnitBase* addon)
    {
        if (addon == null) return string.Empty;
        var textNode = FindTextNode(addon->RootNode);
        if (textNode == null) return string.Empty;

        var strPtr = ((AtkTextNode*)textNode)->NodeText.StringPtr.Value;
        if (strPtr == null) return string.Empty;

        return MemoryHelper.ReadSeStringAsString(out _, (nint)strPtr);
    }

    private unsafe AtkResNode* FindTextNode(AtkResNode* node)
    {
        if (node == null) return null;
        if ((int)node->Type == 3) return node;
        var child = FindTextNode(node->ChildNode);
        if (child != null) return child;
        return FindTextNode(node->NextSiblingNode);
    }
}
