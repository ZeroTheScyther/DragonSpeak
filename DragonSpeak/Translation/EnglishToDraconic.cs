using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DragonSpeak.Translation;

/// <summary>
/// English -> dragonspeak, following the grammar in "A Lesson in Dragonspeak":
/// Verb-Object-Subject order, modifiers after the word they modify, possessives before it,
/// no articles, three pronouns, negation by "n" on the verb, future by an inhaled "[s]".
/// </summary>
public sealed partial class EnglishToDraconic(Lexicon lexicon)
{
    [GeneratedRegex(@"[A-Za-z]+(?:['’][A-Za-z]+)?|\d+|[.!?;,]")]
    private static partial Regex TokenPattern();

    private sealed class Word
    {
        public string Raw { get; }
        public string Lower { get; }
        public string Lookup { get; }

        public Word(string raw, Lexicon lexicon)
        {
            Raw = raw;
            Lower = raw.ToLowerInvariant();
            Lookup = Morphology.Lemma(
                Morphology.TryStripPossessive(Lower, out var stem) ? stem : Lower,
                lexicon);
        }

    }

    public List<Token> Translate(string input, TranslationOptions options)
    {
        var output = new List<Token>();
        if (string.IsNullOrWhiteSpace(input)) return output;

        var expanded = Morphology.ExpandContractions(input);

        foreach (var (words, terminator) in SplitSentences(expanded))
        {
            if (words.Count == 0) continue;
            TranslateClause(words, terminator, options, output);
            if (terminator is "." or "?")
                output.Add(new Token(terminator, TokenKind.Punctuation, terminator, "sentence end"));
        }

        return output;
    }

    private IEnumerable<(List<Word> Words, string Terminator)> SplitSentences(string text)
    {
        var current = new List<Word>();

        foreach (Match m in TokenPattern().Matches(text))
        {
            var tok = m.Value;

            if (tok is "." or "!" or "?" or ";")
            {
                if (current.Count > 0) yield return (current, tok);
                current = [];
                continue;
            }

            if (tok == ",") continue; // commas carry no weight once the clause is reordered

            current.Add(new Word(tok, lexicon));
        }

        if (current.Count > 0) yield return (current, "");
    }

    private void TranslateClause(List<Word> words, string terminator, TranslationOptions options, List<Token> output)
    {
        var negate = false;
        var future = false;
        var progressive = false;
        var perfect = false;

        // Pass 1 — strip the function words English needs and dragonspeak does not, keeping their
        // grammatical contribution as flags on the verb.
        var kept = new List<Word>();
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            var next = i + 1 < words.Count ? words[i + 1] : null;

            if (Morphology.IsArticle(w.Lower)) continue;

            if (Morphology.IsNegator(w.Lower))
            {
                // A bare "no" heading the sentence is the interjection, not clause negation.
                if (w.Lower == "no" && i == 0 && words.Count > 1 && next is not null && Morphology.IsAuxiliary(next.Lower))
                {
                    negate = true;
                    continue;
                }
                if (w.Lower != "no")
                {
                    negate = true;
                    continue;
                }
            }

            if (Morphology.IsFutureMarker(w.Lower)) { future = true; continue; }

            if (w.Lower is "going" && next is not null && next.Lower == "to")
            {
                future = true;
                i++;
                continue;
            }

            if (w.Lower is "do" or "does" or "did") continue;

            if (w.Lower is "have" or "has" or "had" && next is not null && IsParticiple(next))
            {
                perfect = true;
                continue;
            }

            if (Morphology.IsCopula(w.Lower) && next is not null && IsGerund(next))
            {
                progressive = true;
                continue;
            }

            kept.Add(w);
        }

        if (kept.Count == 0) return;

        // A leading question word stays out in front rather than being swept into the subject.
        if (IsQuestionWord(kept[0]))
        {
            var q = lexicon.Best(kept[0].Lookup, "question")!;
            output.Add(new Token(q.Draconic, TokenKind.Particle, kept[0].Raw, $"question · {q.PrimaryGloss}"));
            kept.RemoveAt(0);
            if (kept.Count == 0) return;
        }

        // Pass 2 — locate the main verb.
        var hasGrammarFlag = negate || future || progressive || perfect;
        var verbIdx = FindVerb(kept);
        if (verbIdx < 0)
            verbIdx = GuessVerb(kept, hasGrammarFlag);

        if (verbIdx < 0)
        {
            // A bare noun phrase ("Thordan's vengeance", "my vengeance").
            EmitSpan(kept, options, output);
            return;
        }

        // Adverbs sitting in front of the verb belong to the verb, not to the subject.
        var subject = new List<Word>();
        var verbModifiers = new List<Word>();
        for (var i = 0; i < verbIdx; i++)
        {
            if (IsAdverb(kept[i])) verbModifiers.Add(kept[i]);
            else subject.Add(kept[i]);
        }

        var objectSpan = kept.GetRange(verbIdx + 1, kept.Count - verbIdx - 1);

        // Verb, then its modifiers, then the object, then the subject.
        EmitVerb(kept[verbIdx], negate, future, options, output);

        if (options.EmphasizeTense && progressive)
            output.Add(new Token("a", TokenKind.Particle, "(progressive)", "particle · now/still — marks the action as ongoing"));
        if (options.EmphasizeTense && perfect)
            output.Add(new Token("for[h]", TokenKind.Particle, "(perfect)", "particle · not now — marks the action as already done"));

        EmitSpan(verbModifiers, options, output);
        EmitSpan(objectSpan, options, output);
        EmitSpan(subject, options, output);

        // An order with no stated subject takes the emphasis particle.
        if (terminator == "!" && subject.Count == 0)
            output.Add(new Token("na", TokenKind.Particle, "!", "particle · emphasis on an order"));
    }

    private int FindVerb(List<Word> kept)
    {
        for (var i = 0; i < kept.Count; i++)
        {
            var w = kept[i];

            if (Morphology.IsCopula(w.Lower) || w.Lower == "be") return i;
            if (IsAdverb(w)) continue;

            var entry = lexicon.Best(w.Lookup, "verb");
            if (entry is { Pos: "verb" }) return i;

            // Shape-based fallback: the dictionary files te[n] as an adjective, but the lesson
            // uses it as the verb of "Thordan corrupted the land".
            if (Morphology.LooksVerbal(w.Raw)) return i;
        }

        return -1;
    }

    /// <summary>
    /// Last resort when nothing looks verbal: plenty of perfectly ordinary verbs are simply absent
    /// from a 200-word dictionary ("I do not fear the dragon"), and dropping the verb also drops
    /// the negation and tense riding on it. English is subject-first, so the head of the predicate
    /// is the first substantial word after the subject.
    /// </summary>
    private int GuessVerb(List<Word> kept, bool hasGrammarFlag)
    {
        // Two bare words with no grammar around them is a noun phrase, not a sentence —
        // "Thordan's vengeance" must not turn "vengeance" into a verb.
        if (kept.Count < 3 && !hasGrammarFlag) return -1;

        var first = kept[0];
        if (Morphology.TryStripPossessive(first.Raw, out _) ||
            Morphology.IsPossessivePronoun(first.Lower) ||
            IsModifier(first))
            return -1;

        for (var i = 1; i < kept.Count; i++)
        {
            var w = kept[i];
            if (IsModifier(w) || IsPreposition(w)) continue;

            // Pronouns, numbers and interjections never head a predicate.
            if (lexicon.Best(w.Lookup, "verb") is { Pos: "pronoun" or "question" or "number" or "interj" })
                continue;

            return i;
        }

        return -1;
    }

    private bool IsQuestionWord(Word w) => lexicon.Best(w.Lookup, "question") is { Pos: "question" };

    private void EmitVerb(Word verb, bool negate, bool future, TranslationOptions options, List<Token> output)
    {
        var entry = lexicon.Best(verb.Lookup, "verb");
        string text;
        TokenKind kind;
        string detail;

        if (entry is not null)
        {
            text = entry.Draconic;
            kind = TokenKind.Canon;
            detail = Explain(entry, verb.Lookup, "verb");
        }
        else
        {
            (text, kind, detail) = Unknown(verb, "verb");
        }

        if (future)
        {
            text = "[s]" + text;
            detail += " · future ([s] = inhaled)";
        }

        if (negate)
        {
            var prefix = TakesLongNegative(text) ? "no" : "n";
            text = prefix + text;
            detail += $" · negated ({prefix}-)";
        }

        output.Add(new Token(text, kind, verb.Raw, detail));
    }

    /// <summary>
    /// "Negative sentences are created by adding an n to the front of a verb... If the verb already
    /// starts with an n sound, the negative becomes no."
    /// </summary>
    private static bool TakesLongNegative(string draconic)
    {
        var stem = draconic.StartsWith("[s]", StringComparison.Ordinal) ? draconic[3..] : draconic;
        return stem.StartsWith("[n]", StringComparison.Ordinal) ||
               stem.StartsWith('n') || stem.StartsWith('N');
    }

    /// <summary>
    /// Renders a span as dragonspeak noun-phrase order: possessives first, then the head, then the
    /// modifiers. Prepositional phrases are emitted after the phrase they attach to, each reordered
    /// on its own.
    /// </summary>
    private void EmitSpan(List<Word> span, TranslationOptions options, List<Token> output)
    {
        if (span.Count == 0) return;

        var chunkStart = 0;
        for (var i = 0; i <= span.Count; i++)
        {
            var atEnd = i == span.Count;
            var isPrep = !atEnd && IsPreposition(span[i]);

            if (!atEnd && !isPrep) continue;

            if (i > chunkStart)
                EmitNounPhrase(span.GetRange(chunkStart, i - chunkStart), options, output);

            if (atEnd) break;

            var prepEntry = lexicon.Best(span[i].Lookup, "prep")!;
            output.Add(new Token(prepEntry.Draconic, TokenKind.Particle, span[i].Raw,
                $"preposition · {prepEntry.PrimaryGloss}"));
            chunkStart = i + 1;
        }
    }

    private void EmitNounPhrase(List<Word> chunk, TranslationOptions options, List<Token> output)
    {
        var possessives = new List<Word>();
        var heads = new List<Word>();
        var modifiers = new List<Word>();

        foreach (var w in chunk)
        {
            if (Morphology.TryStripPossessive(w.Raw, out _) || Morphology.IsPossessivePronoun(w.Lower))
            {
                possessives.Add(w);
            }
            else if (IsModifier(w) && chunk.Count > 1)
            {
                modifiers.Add(w);
            }
            else
            {
                heads.Add(w);
            }
        }

        // If the chunk was nothing but modifiers, the modifier is doing the noun's job.
        if (heads.Count == 0 && modifiers.Count > 0)
        {
            heads.Add(modifiers[0]);
            modifiers.RemoveAt(0);
        }

        foreach (var w in possessives) EmitWord(w, options, output, "possessive", preferredPos: "noun");
        foreach (var w in heads) EmitWord(w, options, output, "noun", preferredPos: "noun");
        foreach (var w in modifiers) EmitWord(w, options, output, "modifier", preferredPos: "adj");
    }

    private void EmitWord(Word w, TranslationOptions options, List<Token> output, string role, string preferredPos)
    {
        var entry = lexicon.Best(w.Lookup, preferredPos);

        if (entry is not null)
        {
            var kind = entry.Pos is "pronoun" or "prep" or "particle" or "conj" or "adverb"
                ? TokenKind.Particle
                : TokenKind.Canon;

            var note = entry.Pos == "pronoun" && role == "possessive" ? "possessive pronoun" : role;
            output.Add(new Token(entry.Draconic, kind, w.Raw, Explain(entry, w.Lookup, note)));
            return;
        }

        var (text, unknownKind, detail) = Unknown(w, role);
        output.Add(new Token(text, unknownKind, w.Raw, detail));
    }

    /// <summary>
    /// The dictionary is about 200 words, so plenty of ordinary English has no translation. Those
    /// words are carried through unchanged rather than approximated — an invented form is lossy in
    /// both directions and collides with real vocabulary.
    /// </summary>
    private static (string Text, TokenKind Kind, string Detail) Unknown(Word w, string role)
    {
        var kept = Morphology.TryStripPossessive(w.Raw, out var bare) ? bare : w.Raw;
        return (kept, TokenKind.Passthrough, $"no dragonspeak word for \"{w.Raw}\"");
    }

    /// <summary>
    /// Tooltip text. Leads with the grammatical job the word is doing, then lists the other
    /// meanings this single dragonspeak word carries — "plan" renders as lee[h]s, and it is worth
    /// knowing that the same word is also presume, believe and think.
    /// </summary>
    private static string Explain(LexEntry entry, string source, string role)
    {
        var detail = entry.Pos == role ? entry.Pos : $"{entry.Pos} · {role}";
        var others = entry.OtherGlosses(source).ToList();

        if (others.Count > 0)
            detail += $"\nalso means: {string.Join(", ", others)}";

        if (entry.Note is not null)
            detail += $"\n{entry.Note}";

        return detail;
    }

    private bool IsPreposition(Word w) => lexicon.Best(w.Lookup, "prep") is { Pos: "prep" };

    private bool IsModifier(Word w)
    {
        if (IsAdverb(w)) return true;
        var entry = lexicon.Best(w.Lookup, "adj");
        return entry is { Pos: "adj" };
    }

    private bool IsAdverb(Word w)
    {
        if (w.Raw.Length > 3 && w.Lower.EndsWith("ly", StringComparison.Ordinal)) return true;
        return lexicon.Best(w.Lookup, "adverb") is { Pos: "adverb" };
    }

    private static bool IsGerund(Word w) =>
        w.Lower.Length > 4 && w.Lower.EndsWith("ing", StringComparison.Ordinal);

    private static bool IsParticiple(Word w) =>
        w.Lower.Length > 3 &&
        (w.Lower.EndsWith("ed", StringComparison.Ordinal) ||
         w.Lower.EndsWith("en", StringComparison.Ordinal) ||
         Morphology.LooksVerbal(w.Raw));
}
