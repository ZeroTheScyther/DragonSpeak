using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DragonSpeak.Translation;

/// <summary>
/// Dragonspeak -> English. This produces a rough gloss, not prose: the language drops articles,
/// does not conjugate, and folds noun/verb/adjective into single words, so a faithful round trip
/// back to natural English is not recoverable. Words are returned as lemmas.
/// </summary>
public sealed partial class DraconicToEnglish(Lexicon lexicon)
{
    [GeneratedRegex(@"[A-Za-z\[\]\(\)']+|[.!?]")]
    private static partial Regex TokenPattern();

    private sealed class Slot
    {
        public required string Source { get; init; }
        public LexEntry? Entry { get; init; }
        public IReadOnlyList<LexEntry> Alternatives { get; init; } = [];
        public bool Future { get; init; }
        public bool Negated { get; init; }

        public string Pos => Entry?.Pos ?? "unknown";
        public bool IsAdjective => Entry is { Pos: "adj" };
        public bool IsSubjectCandidate => Entry is { Pos: "noun" or "pronoun" } || Entry is null;
    }

    public List<Token> Translate(string input, TranslationOptions options)
    {
        var output = new List<Token>();
        if (string.IsNullOrWhiteSpace(input)) return output;

        foreach (var (words, terminator) in SplitSentences(input))
        {
            var slots = MatchSlots(words);
            if (slots.Count == 0) continue;
            EmitClause(slots, output);

            if (terminator.Length == 0) continue;

            // The "na" particle already glosses to "!", so don't end up with two of them.
            var alreadyEmphatic = terminator == "!" && output.Count > 0 && output[^1].Text == "!";
            if (!alreadyEmphatic)
                output.Add(new Token(terminator, TokenKind.Punctuation, terminator, "sentence end"));
        }

        return output;
    }

    private static IEnumerable<(List<string> Words, string Terminator)> SplitSentences(string text)
    {
        var current = new List<string>();

        foreach (Match m in TokenPattern().Matches(text))
        {
            if (m.Value is "." or "!" or "?")
            {
                if (current.Count > 0) yield return (current, m.Value);
                current = [];
                continue;
            }
            current.Add(m.Value);
        }

        if (current.Count > 0) yield return (current, "");
    }

    /// <summary>
    /// Greedy longest-phrase-first matching, so "e[h]k mor[n]" resolves to <em>kill</em> rather
    /// than <em>make liquid</em> followed by <em>death</em>.
    /// </summary>
    private List<Slot> MatchSlots(List<string> words)
    {
        var slots = new List<Slot>();
        var i = 0;

        while (i < words.Count)
        {
            var matched = false;
            var maxSpan = Math.Min(lexicon.MaxDraconicPhraseWords, words.Count - i);

            for (var span = maxSpan; span >= 1 && !matched; span--)
            {
                var phrase = string.Join(' ', words.GetRange(i, span));
                var entries = lexicon.LookupDraconic(phrase);

                if (entries.Count > 0)
                {
                    slots.Add(new Slot
                    {
                        Source = phrase,
                        Entry = entries[0],
                        Alternatives = entries,
                    });
                    i += span;
                    matched = true;
                }
            }

            if (matched) continue;

            // No direct hit — try peeling the tense and negation affixes off a single word.
            slots.Add(MatchAffixed(words[i]));
            i++;
        }

        return slots;
    }

    private Slot MatchAffixed(string word)
    {
        var future = false;
        var negated = false;
        var stem = word;

        if (stem.StartsWith("[s]", StringComparison.OrdinalIgnoreCase))
        {
            future = true;
            stem = stem[3..];
        }

        var direct = lexicon.LookupDraconic(stem);
        if (direct.Count > 0)
            return new Slot { Source = word, Entry = direct[0], Alternatives = direct, Future = future };

        // "no" before an n-initial verb, otherwise a bare "n".
        foreach (var prefix in new[] { "no", "n" })
        {
            if (!stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            var candidate = lexicon.LookupDraconic(stem[prefix.Length..]);
            if (candidate.Count == 0) continue;

            negated = true;
            return new Slot
            {
                Source = word,
                Entry = candidate[0],
                Alternatives = candidate,
                Future = future,
                Negated = negated,
            };
        }

        return new Slot { Source = word, Entry = null, Future = future, Negated = negated };
    }

    private static void EmitClause(List<Slot> slots, List<Token> output)
    {
        var verbIdx = -1;
        if (slots.Count > 0 && CanHeadVerb(slots[0], slots.Count))
            verbIdx = 0;

        if (verbIdx < 0)
        {
            EmitPhrase(slots, output, "phrase");
            return;
        }

        var rest = slots.GetRange(1, slots.Count - 1);

        // The last slot is the subject when it can head a noun phrase; otherwise everything after
        // the verb is object material and the clause has no stated subject.
        List<Slot> subject = [];
        List<Slot> objectSpan = rest;

        if (rest.Count >= 2 && rest[^1].IsSubjectCandidate)
        {
            subject = [rest[^1]];
            objectSpan = rest.GetRange(0, rest.Count - 1);
        }

        EmitPhrase(subject, output, "subject");
        EmitVerb(slots[verbIdx], output);
        EmitPhrase(objectSpan, output, "object");
    }

    /// <summary>
    /// Whether the leading slot is the clause's verb. Word order is the only cue available: the
    /// language puts the verb first and folds noun, verb and adjective into one word, so the
    /// dictionary's part-of-speech label cannot be trusted here — wa[n] is filed as the noun
    /// "want/desire" but heads the clause in "wa[n] fou[n] a[n]" (I want chicken).
    /// </summary>
    private static bool CanHeadVerb(Slot slot, int slotCount)
    {
        // These never head a predicate in any position.
        if (slot.Entry is { Pos: "pronoun" or "prep" or "conj" or "interj" or "question" or "number" or "particle" })
            return false;

        if (slotCount >= 3) return true;

        // Two words alone are more likely a possessive noun phrase ("Thor[n] sja[h]s" =
        // Thordan's vengeance) than a clause, unless the dictionary really does call it a verb.
        return slot.Entry is null or { Pos: "verb" };
    }

    private static void EmitVerb(Slot slot, List<Token> output)
    {
        if (slot.Negated)
            output.Add(new Token("do not", TokenKind.Particle, slot.Source, "negation prefix on the verb"));
        if (slot.Future)
            output.Add(new Token("will", TokenKind.Particle, slot.Source, "future — the [s] is an inhaled breath"));

        output.Add(Render(slot, "verb"));
    }

    /// <summary>Adjectives follow their noun in dragonspeak, so they move back in front here.</summary>
    private static void EmitPhrase(List<Slot> span, List<Token> output, string role)
    {
        if (span.Count == 0) return;

        var i = 0;
        while (i < span.Count)
        {
            if (span[i].IsAdjective)
            {
                output.Add(Render(span[i], role + " modifier"));
                i++;
                continue;
            }

            // Gather the modifiers trailing this head, then emit them ahead of it.
            var head = span[i];
            var j = i + 1;
            while (j < span.Count && span[j].IsAdjective) j++;

            for (var k = i + 1; k < j; k++)
                output.Add(Render(span[k], role + " modifier"));

            output.Add(Render(head, role));
            i = j;
        }
    }

    private static Token Render(Slot slot, string role)
    {
        if (slot.Entry is null)
            return new Token(slot.Source, TokenKind.Passthrough, slot.Source,
                $"{role} · not in the dictionary");

        // Pick the sense that fits the job this word is doing. ee[h]s is "eat" in the verb slot
        // and "piece" in an object slot; mor[n] is "die" or "death" the same way. Position is the
        // only cue the language gives, so it has to decide.
        var preferred = PreferredPos(role);
        var entry = slot.Alternatives.FirstOrDefault(e => e.Pos == preferred) ?? slot.Entry;

        var detail = $"{entry.Pos} · {slot.Source} · {role}";

        var others = slot.Alternatives
            .SelectMany(e => e.English)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(g => !g.Equals(entry.PrimaryGloss, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (others.Count > 0)
            detail += $"\nalso: {string.Join(", ", others)}";

        return new Token(entry.PrimaryGloss, TokenKind.Canon, slot.Source, detail);
    }

    /// <summary>Which part of speech a given syntactic slot wants.</summary>
    private static string PreferredPos(string role) => role switch
    {
        "verb" => "verb",
        _ when role.EndsWith("modifier", StringComparison.Ordinal) => "adj",
        _ => "noun",
    };
}
