using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DragonSpeak.Translation;

/// <summary>
/// "A Lesson in Dragonspeak", split into navigable sections for the reader window. The source is
/// plain prose with bare heading lines, so headings are matched against a known list rather than
/// guessed at.
/// </summary>
public sealed class Lesson
{
    public sealed record Section(string Heading, IReadOnlyList<string> Paragraphs);

    public IReadOnlyList<Section> Sections { get; }

    private static readonly string[] Headings =
    [
        "The Birth of a Language",
        "An Overview",
        "Dragons Naturally Sounding",
        "Dragons Naturally Speaking",
        "Funfact 1:",
        "Funfact 2:",
        "Funfact 3:",
        "Funfact 4:",
        "In Conclusion",
    ];

    private Lesson(List<Section> sections) => Sections = sections;

    public static Lesson Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("lesson.md", StringComparison.Ordinal));

        if (name is null) return new Lesson([]);

        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private static Lesson Parse(string text)
    {
        var sections = new List<Section>();
        var heading = "Greetings";
        var paragraphs = new List<string>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();

            // The very first line repeats the title.
            if (line.Length == 0 || line == "A Lesson in Dragonspeak") continue;

            if (Headings.Contains(line, StringComparer.OrdinalIgnoreCase))
            {
                if (paragraphs.Count > 0) sections.Add(new Section(heading, paragraphs));
                heading = line.TrimEnd(':');
                paragraphs = [];
                continue;
            }

            paragraphs.Add(line);
        }

        if (paragraphs.Count > 0) sections.Add(new Section(heading, paragraphs));
        return new Lesson(sections);
    }

    /// <summary>
    /// True when a paragraph is one of the lesson's inline vocabulary examples ("Dragon - dra[n]",
    /// "nee[h]s fou[n] a[n] - We don't eat chicken"). Those get the accent colour when rendered.
    /// </summary>
    public static bool IsExample(string paragraph) =>
        paragraph.Contains("[n]", StringComparison.Ordinal) ||
        paragraph.Contains("[h]", StringComparison.Ordinal) ||
        paragraph.Contains("[s]", StringComparison.Ordinal);
}
