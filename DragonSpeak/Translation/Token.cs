namespace DragonSpeak.Translation;

/// <summary>How a translated token was produced — drives its colour in the output pane.</summary>
public enum TokenKind
{
    /// <summary>Straight out of the canon dictionary.</summary>
    Canon,

    /// <summary>Left in the source language because the dictionary has no word for it.</summary>
    Passthrough,

    /// <summary>A grammar particle the engine emitted (pronoun, preposition, tense marker, emphasis).</summary>
    Particle,

    /// <summary>Sentence punctuation carried through.</summary>
    Punctuation,
}

/// <summary>One word of output, carrying enough provenance to explain itself in a tooltip.</summary>
public sealed class Token(string text, TokenKind kind, string source, string detail)
{
    public string Text { get; set; } = text;
    public TokenKind Kind { get; } = kind;

    /// <summary>The English word (or dragonspeak word, in reverse) this came from.</summary>
    public string Source { get; } = source;

    /// <summary>Part of speech and which rule fired, shown on hover.</summary>
    public string Detail { get; } = detail;

    public bool IsPunctuation => Kind == TokenKind.Punctuation;
}
