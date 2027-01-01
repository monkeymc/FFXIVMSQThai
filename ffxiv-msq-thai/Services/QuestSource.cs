using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.System.Scheduler;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace FfxivMsqThai.Services;

/// <summary>
/// Which quest a line on screen belongs to. Many quests say the same English ("I see.") and need different Thai.
/// Quests are Quest row ids.
/// </summary>
public sealed class QuestSource
{
    private readonly Dictionary<string, List<uint>> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, List<uint>> _byCutscene = new();

    /// <param name="quests">In English, whatever language the game runs in: the translation files carry English names.</param>
    public QuestSource(ExcelSheet<Quest> quests, ExcelSheet<Cutscene> cutscenes)
    {
        foreach (var quest in quests)
        {
            var name = NameKey(quest.Name.ExtractText());
            if (name.Length == 0) continue;
            Add(_byName, name, quest.RowId);
            Add(_byName, NameKey(quest.Id.ExtractText()), quest.RowId);

            foreach (var param in quest.QuestParams)
            {
                if (param.ScriptArg == 0 || !param.ScriptInstruction.ExtractText().Contains("CUT", StringComparison.Ordinal)) continue;
                if (cutscenes.GetRowOrDefault(param.ScriptArg)?.Path.IsEmpty == false) Add(_byCutscene, param.ScriptArg, quest.RowId);
            }
        }
    }

    /// <summary>The quests with this name, given as in a translation's file name: "the-black-wolf-s-ultimatum" or "FesNyx301_05377".</summary>
    public IReadOnlyList<uint> Named(string fileName) => _byName.TryGetValue(NameKey(fileName), out var quests) ? quests : [];

    /// <summary>
    /// The quests the line on screen can be from, the likeliest first; empty when the game does not say.
    /// A cutscene decides before the script does, because one replayed from the inn's book runs without its quest.
    /// </summary>
    public unsafe IReadOnlyList<uint> Current()
    {
        var talking = Talking();
        var schedule = ScheduleManagement.Instance();
        if (schedule != null && schedule->IsCutScenePlaying() && schedule->CutSceneController != null
            && _byCutscene.TryGetValue(schedule->CutSceneController->CutsceneId, out var quests))
            return quests.OrderByDescending(talking.Contains).ToList();

        return talking;
    }

    // The quests whose script is playing a scene. EventFramework.EventState1 and 2 are already empty when Talk opens.
    private static unsafe List<uint> Talking()
    {
        var talking = new List<uint>();
        var events = EventFramework.Instance();
        if (events == null) return talking;
        foreach (var (_, pointer) in events->EventHandlerModule.EventHandlerMap)
        {
            var handler = pointer.Value;
            if (handler == null || handler->Info.EventId.ContentId != EventHandlerContent.Quest) continue;
            if (handler->SceneGameObject != null) talking.Add(handler->Info.EventId.Id);
        }
        return talking;
    }

    private static string NameKey(string name) => string.Concat(name.Normalize(NormalizationForm.FormD)
        .Where(c => char.IsAsciiLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
        .Select(char.ToLowerInvariant));

    private static void Add<T>(Dictionary<T, List<uint>> index, T key, uint quest) where T : notnull
    {
        if (!index.TryGetValue(key, out var quests)) index[key] = quests = [];
        if (!quests.Contains(quest)) quests.Add(quest);
    }
}
