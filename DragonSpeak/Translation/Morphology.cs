using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DragonSpeak.Translation;

/// <summary>
/// English surface form -> lemma, plus the contraction expansion that has to happen before
/// anything else can be parsed. The dictionary only stores lemmas.
/// </summary>
public static partial class Morphology
{
    private static readonly Dictionary<string, string> Contractions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["don't"] = "do not",       ["doesn't"] = "does not",   ["didn't"] = "did not",
        ["won't"] = "will not",     ["wouldn't"] = "would not", ["can't"] = "can not",
        ["cannot"] = "can not",     ["couldn't"] = "could not", ["shouldn't"] = "should not",
        ["isn't"] = "is not",       ["aren't"] = "are not",     ["wasn't"] = "was not",
        ["weren't"] = "were not",   ["haven't"] = "have not",   ["hasn't"] = "has not",
        ["hadn't"] = "had not",     ["shan't"] = "shall not",   ["mustn't"] = "must not",
        ["i'm"] = "I am",           ["i've"] = "I have",        ["i'll"] = "I will",
        ["i'd"] = "I would",        ["you're"] = "you are",     ["you've"] = "you have",
        ["you'll"] = "you will",    ["you'd"] = "you would",    ["we're"] = "we are",
        ["we've"] = "we have",      ["we'll"] = "we will",      ["we'd"] = "we would",
        ["they're"] = "they are",   ["they've"] = "they have",  ["they'll"] = "they will",
        ["they'd"] = "they would",  ["he's"] = "he is",         ["she's"] = "she is",
        ["it's"] = "it is",         ["that's"] = "that is",     ["there's"] = "there is",
        ["he'll"] = "he will",      ["she'll"] = "she will",    ["it'll"] = "it will",
        ["let's"] = "let us",
    };

    /// <summary>Irregular inflections that suffix-stripping would mangle.</summary>
    private static readonly Dictionary<string, string> Irregulars = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ate"] = "eat",        ["eaten"] = "eat",      ["eats"] = "eat",
        ["went"] = "go",        ["gone"] = "go",        ["goes"] = "go",
        ["saw"] = "see",        ["seen"] = "see",
        ["said"] = "speak",     ["spoke"] = "speak",    ["spoken"] = "speak",
        ["told"] = "speak",     ["spake"] = "speak",
        ["brought"] = "bring",  ["came"] = "come",
        ["gave"] = "give",      ["given"] = "give",
        ["got"] = "get",        ["gotten"] = "get",
        ["took"] = "take",      ["taken"] = "take",
        ["knew"] = "know",      ["known"] = "know",
        ["made"] = "make",      ["heard"] = "listen",
        ["flew"] = "fly",       ["flown"] = "fly",
        ["fell"] = "fall",      ["fallen"] = "fall",
        ["stood"] = "stand",    ["slept"] = "sleep",
        ["died"] = "die",       ["dying"] = "die",
        ["lay"] = "lie",        ["lain"] = "lie",       ["lied"] = "lie",
        ["held"] = "hold",      ["kept"] = "stay",
        ["left"] = "leave",     ["lost"] = "lost",
        ["fought"] = "fight",   ["sought"] = "seek",
        ["woke"] = "wake",      ["woken"] = "wake",     ["awoke"] = "wake",
        ["struck"] = "fight",   ["slew"] = "kill",      ["slain"] = "kill",
        ["thought"] = "think",  ["became"] = "turn",
        ["men"] = "man",        ["women"] = "woman",    ["people"] = "person",
        ["children"] = "kin",   ["teeth"] = "bone",     ["feet"] = "bone",
        ["is"] = "be",          ["am"] = "be",          ["are"] = "be",
        ["was"] = "be",         ["were"] = "be",        ["been"] = "be",
        ["being"] = "be",       ["has"] = "have",       ["had"] = "have",
        ["does"] = "do",        ["did"] = "do",         ["done"] = "do",
    };

    /// <summary>Auxiliaries that carry no lexical meaning of their own in dragonspeak.</summary>
    private static readonly HashSet<string> Auxiliaries = new(StringComparer.OrdinalIgnoreCase)
        { "do", "does", "did", "have", "has", "had", "be", "is", "am", "are", "was", "were", "been", "let" };

    /// <summary>
    /// Dropped outright. The lesson retires a/an/the as "superfluous and bringing little to a
    /// sentence in the way of relevant meaning"; vague quantifiers earn the same treatment, and
    /// inventing a word for "some" only collides with real vocabulary (so[h]m is sleep).
    /// Quantifiers the dictionary does cover — all, many, few — are left alone.
    /// </summary>
    private static readonly HashSet<string> Articles = new(StringComparer.OrdinalIgnoreCase)
        { "a", "an", "the", "some", "any" };

    private static readonly HashSet<string> FutureMarkers = new(StringComparer.OrdinalIgnoreCase)
        { "will", "shall", "gonna" };

    private static readonly HashSet<string> Copulas = new(StringComparer.OrdinalIgnoreCase)
        { "is", "am", "are", "was", "were", "be", "been" };

    private static readonly HashSet<string> Negators = new(StringComparer.OrdinalIgnoreCase)
        { "not", "never", "no" };

    public static bool IsArticle(string w) => Articles.Contains(w);
    public static bool IsAuxiliary(string w) => Auxiliaries.Contains(w);
    public static bool IsFutureMarker(string w) => FutureMarkers.Contains(w);
    public static bool IsCopula(string w) => Copulas.Contains(w);
    public static bool IsNegator(string w) => Negators.Contains(w);

    [GeneratedRegex(@"\b(\w+'\w+|\w+n't)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ContractionPattern();

    /// <summary>Expands "don't" -> "do not" so the tagger sees the auxiliary and negator separately.</summary>
    public static string ExpandContractions(string text) =>
        ContractionPattern().Replace(text, m =>
            Contractions.TryGetValue(m.Value, out var full) ? full : m.Value);

    /// <summary>
    /// Reduces a surface form to the lemma the dictionary stores. Tries the word as-is first so
    /// dictionary entries that genuinely end in -s or -ing ("is", "during") survive intact.
    /// </summary>
    public static string Lemma(string word, Lexicon lexicon)
    {
        if (lexicon.HasEnglish(word)) return word;
        if (Irregulars.TryGetValue(word, out var irregular)) return irregular;

        foreach (var candidate in SuffixCandidates(word))
            if (lexicon.HasEnglish(candidate))
                return candidate;

        return word;
    }

    /// <summary>Candidate stems from regular suffix stripping, most-likely first.</summary>
    private static IEnumerable<string> SuffixCandidates(string w)
    {
        if (w.Length > 4 && w.EndsWith("ies", StringComparison.OrdinalIgnoreCase))
            yield return w[..^3] + "y";

        if (w.Length > 4 && w.EndsWith("ing", StringComparison.OrdinalIgnoreCase))
        {
            var stem = w[..^3];
            yield return stem;
            yield return stem + "e";
            if (IsDoubledFinal(stem)) yield return stem[..^1];
        }

        if (w.Length > 3 && w.EndsWith("ed", StringComparison.OrdinalIgnoreCase))
        {
            var stem = w[..^2];
            yield return stem;
            yield return stem + "e";
            if (IsDoubledFinal(stem)) yield return stem[..^1];
            if (stem.EndsWith('i')) yield return stem[..^1] + "y";
        }

        if (w.Length > 4 && w.EndsWith("es", StringComparison.OrdinalIgnoreCase))
            yield return w[..^2];

        if (w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.OrdinalIgnoreCase))
            yield return w[..^1];

        if (w.Length > 4 && w.EndsWith("ly", StringComparison.OrdinalIgnoreCase))
            yield return w[..^2];

        if (w.Length > 5 && w.EndsWith("tion", StringComparison.OrdinalIgnoreCase))
        {
            yield return w[..^4];
            yield return w[..^4] + "e";
            yield return w[..^3];
        }

        if (w.Length > 5 && w.EndsWith("ment", StringComparison.OrdinalIgnoreCase))
            yield return w[..^4];

        if (w.Length > 5 && w.EndsWith("ness", StringComparison.OrdinalIgnoreCase))
            yield return w[..^4];

        if (w.Length > 4 && w.EndsWith("er", StringComparison.OrdinalIgnoreCase))
            yield return w[..^2];
    }

    private static bool IsDoubledFinal(string s) =>
        s.Length >= 2 && s[^1] == s[^2] && !IsVowel(s[^1]);

    public static bool IsVowel(char c) => "aeiouyAEIOUY".IndexOf(c) >= 0;

    /// <summary>
    /// True when the word looks like a verb by shape alone. Needed because the dictionary labels
    /// te[n] an adjective while the lesson uses it as the main verb of "Thordan corrupted the land".
    /// </summary>
    public static bool LooksVerbal(string word) =>
        word.Length > 3 &&
        (word.EndsWith("ed", StringComparison.OrdinalIgnoreCase) ||
         word.EndsWith("ing", StringComparison.OrdinalIgnoreCase)) ||
        Irregulars.ContainsKey(word);

    /// <summary>Strips a possessive clitic, reporting whether one was present.</summary>
    public static bool TryStripPossessive(string word, out string stem)
    {
        if (word.EndsWith("'s", StringComparison.OrdinalIgnoreCase) ||
            word.EndsWith("’s", StringComparison.Ordinal))
        {
            stem = word[..^2];
            return true;
        }

        if (word.Length > 2 && (word.EndsWith('\'') || word.EndsWith('’')))
        {
            stem = word[..^1];
            return true;
        }

        stem = word;
        return false;
    }

    private static readonly HashSet<string> PossessivePronouns = new(StringComparer.OrdinalIgnoreCase)
        { "my", "our", "your", "his", "her", "its", "their", "mine", "ours", "yours", "theirs" };

    public static bool IsPossessivePronoun(string w) => PossessivePronouns.Contains(w);
}
