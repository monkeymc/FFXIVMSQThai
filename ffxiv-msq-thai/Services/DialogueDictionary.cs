using Dalamud.Plugin.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FfxivMsqThai.Services;

public class DialogueDictionary
{
    private readonly Dictionary<string, string> _globalExactMatch = new(StringComparer.Ordinal);
    // The same English in another quest can need other Thai, so each quest also keeps its own.
    private readonly Dictionary<uint, QuestLines> _byQuest = new();
    private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);
    private readonly IPluginLog _log;

    public int Count => _globalExactMatch.Count;

    /// <param name="questsNamed">The Quest row ids for a translation's file name; empty when it is not one quest's.</param>
    public DialogueDictionary(string contentRoot, Func<string, IReadOnlyList<uint>> questsNamed, IPluginLog log)
    {
        _log = log;
        var root = Path.Combine(contentRoot, "content");
        if (!Directory.Exists(root))
        {
            _log.Warning($"[ffxiv-msq-thai] content/ not found at: {root}");
            return;
        }

        foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == "alignment.json") continue;
            LoadFile(file, questsNamed(Path.GetFileNameWithoutExtension(file)));
        }

        LoadAlignmentMap(root);

        _log.Information($"[ffxiv-msq-thai] Dictionary index ready — {_globalExactMatch.Count} sentences loaded.");
    }

    private void LoadAlignmentMap(string contentRoot)
    {
        var alignmentPath = Path.Combine(contentRoot, "alignment.json");
        if (!File.Exists(alignmentPath)) return;

        try
        {
            var alignmentJson = File.ReadAllText(alignmentPath);
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(alignmentJson);
            if (map == null) return;

            int count = 0;
            foreach (var pair in map)
            {
                var gameKey = pair.Key;
                var transKey = pair.Value;
                _aliases.TryAdd(gameKey, transKey);

                if (_globalExactMatch.TryGetValue(transKey, out var translation))
                {
                    if (_globalExactMatch.TryAdd(gameKey, translation))
                    {
                        count++;
                    }
                }
            }
            _log.Information($"[ffxiv-msq-thai] Loaded alignment.json: {count} phrase aliases mapped.");
        }
        catch (Exception ex)
        {
            _log.Error($"[ffxiv-msq-thai] Failed to load alignment.json: {ex.Message}");
        }
    }

    private static readonly Regex SlashRegex = new(@"\b(\w+)\s*/\s*(\w+)\b", RegexOptions.Compiled);

    // ไฟล์ datamining ใส่ชื่อผู้พูดที่ยังไม่เปิดเผยไว้หน้าบรรทัดเป็น "(-Young Skyfarer-)"
    // แต่เกมส่งมาเฉพาะตัวบทพูด ถ้าคีย์ยังติดชื่อไว้จะหาคำแปลไม่เจอ
    private static readonly Regex SpeakerTagRegex = new(@"^\(-.+?-\)", RegexOptions.Compiled);

    public static List<string> GetKeyVariants(string input)
    {
        var cleanInput = SeControlRegex.Replace(input, string.Empty).Replace("*", string.Empty);
        var matches = SlashRegex.Matches(cleanInput);

        var results = new List<string> { cleanInput };

        var withoutSpeaker = SpeakerTagRegex.Replace(cleanInput, string.Empty);
        if (withoutSpeaker != cleanInput)
        {
            results.Add(withoutSpeaker);
        }

        foreach (Match match in matches)
        {
            var fullMatch = match.Value;
            var left = match.Groups[1].Value;
            var right = match.Groups[2].Value;

            var nextResults = new List<string>();
            foreach (var r in results)
            {
                nextResults.Add(r.Replace(fullMatch, left));
                nextResults.Add(r.Replace(fullMatch, right));
            }
            results = nextResults;
        }

        var keys = new List<string>();
        foreach (var r in results)
        {
            var key = ToPureAlphanumericKey(r);
            if (!string.IsNullOrEmpty(key) && !keys.Contains(key))
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    private void LoadFile(string filePath, IReadOnlyList<uint> quests)
    {
        var questFile = Read<QuestFile>(filePath);
        if (questFile?.Dialogues == null) return;

        var own = new List<QuestLines>();
        foreach (var quest in quests)
        {
            if (!_byQuest.TryGetValue(quest, out var lines)) _byQuest[quest] = lines = new();
            own.Add(lines);
        }

        foreach (var d in questFile.Dialogues)
        {
            var enText = d.TextEn ?? string.Empty;
            var thText = d.TextTh ?? string.Empty;

            if (string.IsNullOrWhiteSpace(enText) || string.IsNullOrWhiteSpace(thText)) continue;

            // Generate keys (handling slash pronoun variations)
            var keys = GetKeyVariants(enText);
            if (!string.IsNullOrEmpty(d.Key) && !keys.Contains(d.Key))
            {
                keys.Add(d.Key);
            }

            foreach (var key in keys)
            {
                _globalExactMatch.TryAdd(key, thText);
            }
            foreach (var lines in own) lines.Add(keys, thText);
        }
    }

    /// <summary>
    /// The Thai for a line, from the first of the quests that has it, or from any quest when none does.
    /// </summary>
    /// <param name="forms">The ways the translations could have the line, the likeliest first.</param>
    /// <param name="quests">The quests it can be from, the likeliest first.</param>
    /// <returns>Quest is null when the Thai is not from one of the quests.</returns>
    /// <remarks>Call it for the lines in the order they are shown: a line that a quest repeats gets the Thai nearest to the line before.</remarks>
    public (string Thai, uint? Quest)? Find(IEnumerable<string> forms, IReadOnlyList<uint> quests)
    {
        var keys = forms.Select(ToPureAlphanumericKey).Distinct().ToList();
        foreach (var quest in quests)
        {
            if (!_byQuest.TryGetValue(quest, out var lines)) continue;
            foreach (var key in keys)
                if ((lines.Nearest(key) ?? (_aliases.TryGetValue(key, out var alias) ? lines.Nearest(alias) : null)) is { } thai)
                    return (thai, quest);
        }

        foreach (var key in keys)
            if (_globalExactMatch.TryGetValue(key, out var thai)) return (thai, null);
        return null;
    }

    private static readonly Regex SeControlRegex = new(@"[\x02][\s\S]{1,4}[\x03]|[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]", RegexOptions.Compiled);

    public static string ToPureAlphanumericKey(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;

        var noPayload = SeControlRegex.Replace(input, string.Empty);

        var sb = new StringBuilder(noPayload.Length);
        foreach (var c in noPayload)
        {
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }
        
        var key = sb.ToString();
        key = key.Replace("forenamesurname", string.Empty)
                 .Replace("forename", string.Empty)
                 .Replace("surname", string.Empty)
                 .Replace("playerplayer", string.Empty)
                 .Replace("player", string.Empty);
        return key;
    }

    private static readonly Regex MultiSpace = new(@" {2,}", RegexOptions.Compiled);

    public static string NormalizeEnglishKey(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var s = input.Trim().Replace("'", "'").Replace("“", "\"").Replace("”", "\"").Replace("\r", "").Replace("\n", " ");
        return MultiSpace.Replace(s, " ");
    }

    private static T? Read<T>(string path)
    {
        try
        {
            using var s = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(s, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (Exception)
        {
            return default;
        }
    }

    /// <summary>
    /// One quest's translations, about in the order the quest says them. It can say the same English twice and need other Thai:
    /// in "Endwalker" both Soroban and Tataru say "Welcome home!". The file does not tell who speaks, but lines said together
    /// stand together in it.
    /// </summary>
    private sealed class QuestLines
    {
        private readonly Dictionary<string, List<(int Place, string Thai)>> _lines = new(StringComparer.Ordinal);
        private int _count;
        private int _last = -1;

        public void Add(IEnumerable<string> keys, string thai)
        {
            foreach (var key in keys)
            {
                if (!_lines.TryGetValue(key, out var found)) _lines[key] = found = [];
                found.Add((_count, thai));
            }
            _count++;
        }

        /// <summary>The Thai nearest to the line found last. The order is not exact, so the one that comes next can be the wrong one.</summary>
        public string? Nearest(string key)
        {
            if (!_lines.TryGetValue(key, out var found)) return null;
            var nearest = found.MinBy(line => (Math.Abs(line.Place - _last), line.Place < _last));
            _last = nearest.Place;
            return nearest.Thai;
        }
    }

    private class QuestFile
    {
        [JsonPropertyName("dialogues")] public List<Dialogue>? Dialogues { get; set; }
    }
    private class Dialogue
    {
        [JsonPropertyName("key")] public string? Key { get; set; }
        [JsonPropertyName("text_en")] public string? TextEn { get; set; }
        [JsonPropertyName("text")] public string? TextTh { get; set; }
    }
}