using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DragonSpeak.Translation;

public sealed class TranslationOptions
{
    /// <summary>
    /// Emit the progressive "a" and perfect "for[h]" markers. The lesson calls these rare and
    /// emphatic rather than required, so they are opt-in.
    /// </summary>
    public bool EmphasizeTense { get; set; }
}

public static class TokenRendering
{
    /// <summary>
    /// Flattens tokens to displayable text.
    ///
    /// Brackets come off by default. They are the forum post's pronunciation notation — [n] for the
    /// nasal drone of a living thing, [h] for the breath of a lifeless one — and the game never
    /// prints them: ak[h] mor[n] ships as "Akh Morn". The lexicon still stores the marked forms,
    /// so <paramref name="stripBrackets"/> is available for comparing against canon spellings.
    /// </summary>
    public static string ToPlainText(this IEnumerable<Token> tokens, bool stripBrackets = true)
    {
        var sb = new StringBuilder();
        foreach (var token in tokens)
        {
            if (!token.IsPunctuation && sb.Length > 0) sb.Append(' ');
            sb.Append(stripBrackets ? StripBrackets(token.Text) : token.Text);
        }
        return sb.ToString();
    }

    public static string StripBrackets(string s) =>
        s.Replace("[", "").Replace("]", "");

    public static int CountOf(this IEnumerable<Token> tokens, TokenKind kind) =>
        tokens.Count(t => t.Kind == kind);
}
