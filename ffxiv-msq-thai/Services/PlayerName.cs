using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace FfxivMsqThai.Services;

/// <summary>
/// The player's name, which the game writes into its lines and the translations hold a place for:
/// Forename, Surname or Forename Surname, sometimes in brackets.
/// </summary>
public sealed class PlayerName
{
    private static readonly Regex Placeholder = new(
        @"\[(Forename Surname|Forename|Surname)\]|\{(Forename Surname|Forename|Surname)\}|<(Forename Surname|Forename|Surname)>|(Forename Surname|Forename|Surname)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly string _full, _forename, _surname;

    /// <param name="full">Empty when there is no character; nothing is replaced then.</param>
    public PlayerName(string full)
    {
        _full = full.Trim();
        var parts = _full.Split(' ', 2);
        _forename = parts[0];
        _surname  = parts.Length > 1 ? parts[1] : string.Empty;
    }

    /// <summary>
    /// The ways the translations could have an English line, the line itself first. There are several because a name can also be
    /// someone else's or an ordinary word: Test Ja talks about Zoraal Ja.
    /// </summary>
    public IEnumerable<string> WithPlaceholders(string english)
    {
        yield return english;
        if (_full.Length == 0) yield break;
        yield return ReplaceWord(english, _full, "Forename Surname");
        var forename = ReplaceWord(english, _forename, "Forename");
        yield return forename;
        yield return ReplaceWord(english, _surname, "Surname");
        yield return ReplaceWord(forename, _surname, "Surname");
    }

    public string FromPlaceholders(string thai)
    {
        if (_full.Length == 0) return thai;
        return Placeholder.Replace(thai, match => match.Value.Trim('[', ']', '{', '}', '<', '>').ToLowerInvariant() switch
        {
            "forename" => _forename,
            "surname"  => _surname,
            _          => _full,
        });
    }

    // Whole words only: "Test" is not in "Testament".
    private static string ReplaceWord(string text, string word, string with) =>
        word.Length == 0 ? text : Regex.Replace(text, $@"(?<!\w){Regex.Escape(word)}(?!\w)", with);
}
