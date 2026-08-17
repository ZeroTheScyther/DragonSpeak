using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DragonSpeak.Translation;

public sealed class LexEntry
{
    [JsonPropertyName("draconic")] public string Draconic { get; set; } = "";
    [JsonPropertyName("pos")] public string Pos { get; set; } = "";
    [JsonPropertyName("english")] public List<string> English { get; set; } = [];
    [JsonPropertyName("note")] public string? Note { get; set; }

    /// <summary>The first English gloss, used when rendering a reverse translation.</summary>
    public string PrimaryGloss => English.Count > 0 ? English[0] : Draconic;

    /// <summary>
    /// The other English words this one dragonspeak word covers. The language consolidates
    /// meanings hard — lee[h]s is presume, believe, think and plan at once — so this is what a
    /// tooltip needs to show to explain why a word rendered the way it did.
    /// </summary>
    public IEnumerable<string> OtherGlosses(string except) =>
        English.Where(e => !e.Equals(except, StringComparison.OrdinalIgnoreCase));

    public bool IsVerb => Pos == "verb";
    public bool IsAdjective => Pos == "adj";
    public bool IsNoun => Pos == "noun";
}

file sealed class LexiconFile
{
    [JsonPropertyName("entries")] public List<LexEntry> Entries { get; set; } = [];
}

/// <summary>
/// The canon dictionary, indexed both ways. Loaded once from the embedded Data/lexicon.json.
/// </summary>
public sealed class Lexicon
{
    public IReadOnlyList<LexEntry> All { get; }

    private readonly Dictionary<string, List<LexEntry>> byEnglish = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<LexEntry>> byDraconic = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Longest multi-word English key, so the parser knows how far to look ahead.</summary>
    public int MaxEnglishPhraseWords { get; }

    /// <summary>Longest multi-word draconic form, for greedy reverse phrase matching.</summary>
    public int MaxDraconicPhraseWords { get; }

    private Lexicon(List<LexEntry> entries)
    {
        All = entries;

        foreach (var entry in entries)
        {
            foreach (var en in entry.English)
                Add(byEnglish, en.Trim(), entry);

            Add(byDraconic, NormalizeDraconic(entry.Draconic), entry);
        }

        MaxEnglishPhraseWords = byEnglish.Keys.Max(CountWords);
        MaxDraconicPhraseWords = byDraconic.Keys.Max(CountWords);
    }

    private static int CountWords(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static void Add(Dictionary<string, List<LexEntry>> index, string key, LexEntry entry)
    {
        if (key.Length == 0) return;
        if (!index.TryGetValue(key, out var list))
            index[key] = list = [];
        list.Add(entry);
    }

    public static Lexicon Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("lexicon.json", StringComparison.Ordinal))
                   ?? throw new InvalidOperationException("Embedded lexicon.json not found.");

        using var stream = asm.GetManifestResourceStream(name)!;
        var file = JsonSerializer.Deserialize<LexiconFile>(stream)
                   ?? throw new InvalidOperationException("lexicon.json failed to deserialize.");

        return new Lexicon(file.Entries);
    }

    /// <summary>
    /// Strips the transliteration brackets so "dra[n]", "dra(n)" and "dran" all key the same.
    /// Used for tolerant reverse lookup, not for display.
    /// </summary>
    public static string NormalizeDraconic(string s)
    {
        Span<char> buf = stackalloc char[s.Length];
        var n = 0;
        foreach (var c in s)
        {
            if (c is '[' or ']' or '(' or ')') continue;
            buf[n++] = char.ToLowerInvariant(c);
        }
        return new string(buf[..n]);
    }

    public IReadOnlyList<LexEntry> LookupEnglish(string word) =>
        byEnglish.TryGetValue(word, out var list) ? list : [];

    public IReadOnlyList<LexEntry> LookupDraconic(string word) =>
        byDraconic.TryGetValue(NormalizeDraconic(word), out var list) ? list : [];

    public bool HasEnglish(string word) => byEnglish.ContainsKey(word);

    /// <summary>
    /// Picks the sense that best fits a syntactic role. The dictionary is full of words that
    /// serve as verb, noun and adjective at once (te[n] = corrupt/corruption/corrupted), so the
    /// caller's role wins over the entry's own part-of-speech label.
    /// </summary>
    public LexEntry? Best(string word, string preferredPos)
    {
        var candidates = LookupEnglish(word);
        if (candidates.Count == 0) return null;

        foreach (var c in candidates)
            if (c.Pos == preferredPos) return c;

        return candidates[0];
    }
}
