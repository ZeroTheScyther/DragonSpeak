using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using DragonSpeak.Translation;

namespace DragonSpeak.Windows;

/// <summary>
/// The reading room: Koji Fox's original lesson, plus the dictionary it came with.
/// </summary>
public class GuideWindow : Window, IDisposable
{
    private readonly Lesson lesson;
    private readonly Lexicon lexicon;

    private int scrollTarget = -1;
    private string search = "";
    private string posFilter = "all";

    private static readonly string[] PosFilters = ["all", "verb", "noun", "adj", "other"];

    public GuideWindow(Plugin plugin) : base("A Lesson in Dragonspeak##DragonSpeak.Guide")
    {
        lesson = plugin.Lesson;
        lexicon = plugin.Lexicon;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(520, 360),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(780, 580);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        if (!ImGui.BeginTabBar("##dragonspeak.guide.tabs")) return;

        if (ImGui.BeginTabItem("Lesson"))
        {
            DrawLesson();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Dictionary"))
        {
            DrawDictionary();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private void DrawLesson()
    {
        if (lesson.Sections.Count == 0)
        {
            ImGui.TextColored(ImGuiColors.DalamudRed, "The lesson text failed to load.");
            return;
        }

        var sidebarWidth = 190f * ImGuiHelpers.GlobalScale;

        if (ImGui.BeginChild("##guide.nav", new Vector2(sidebarWidth, 0), true))
        {
            for (var i = 0; i < lesson.Sections.Count; i++)
            {
                if (ImGui.Selectable($"{lesson.Sections[i].Heading}##nav{i}"))
                    scrollTarget = i;
            }
        }
        ImGui.EndChild();

        ImGui.SameLine();

        if (ImGui.BeginChild("##guide.body", new Vector2(0, 0), true))
        {
            ImGui.PushTextWrapPos(0);

            for (var i = 0; i < lesson.Sections.Count; i++)
            {
                var section = lesson.Sections[i];

                if (scrollTarget == i)
                {
                    ImGui.SetScrollHereY(0.0f);
                    scrollTarget = -1;
                }

                ImGui.TextColored(ImGuiColors.DalamudViolet, section.Heading);
                ImGui.Separator();

                foreach (var paragraph in section.Paragraphs)
                {
                    if (Lesson.IsExample(paragraph))
                        ImGui.TextColored(ImGuiColors.ParsedGold, paragraph);
                    else
                        ImGui.TextUnformatted(paragraph);

                    ImGuiHelpers.ScaledDummy(4);
                }

                ImGuiHelpers.ScaledDummy(10);
            }

            ImGui.PopTextWrapPos();
        }
        ImGui.EndChild();
    }

    private void DrawDictionary()
    {
        ImGui.SetNextItemWidth(220f * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##guide.search", "search Eorzean or dragonspeak", ref search, 64);

        ImGui.SameLine();
        foreach (var filter in PosFilters)
        {
            if (ImGui.RadioButton(filter, posFilter == filter)) posFilter = filter;
            ImGui.SameLine();
        }
        ImGui.NewLine();

        var rows = Filtered().ToList();

        ImGui.TextColored(ImGuiColors.DalamudGrey3,
            $"{rows.Count} of {lexicon.All.Count} entries — click a row to copy it");
        ImGui.Separator();

        if (!ImGui.BeginChild("##guide.dict", new Vector2(0, 0), false))
        {
            ImGui.EndChild();
            return;
        }

        if (ImGui.BeginTable("##guide.dict.table", 3,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY))
        {
            ImGui.TableSetupColumn("Eorzean", ImGuiTableColumnFlags.WidthStretch, 0.45f);
            ImGui.TableSetupColumn("Dragonspeak", ImGuiTableColumnFlags.WidthStretch, 0.35f);
            ImGui.TableSetupColumn("Type", ImGuiTableColumnFlags.WidthStretch, 0.2f);
            ImGui.TableHeadersRow();

            foreach (var entry in rows)
            {
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                if (ImGui.Selectable($"{string.Join(", ", entry.English)}##{entry.Draconic}{entry.Pos}"))
                    ImGui.SetClipboardText(entry.Draconic);

                if (entry.Note is not null && ImGui.IsItemHovered())
                    ImGui.SetTooltip(entry.Note);

                ImGui.TableNextColumn();
                ImGui.TextColored(ImGuiColors.ParsedGold, entry.Draconic);

                ImGui.TableNextColumn();
                ImGui.TextColored(ImGuiColors.DalamudGrey3, entry.Pos);
            }

            ImGui.EndTable();
        }

        ImGui.EndChild();
    }

    private IEnumerable<LexEntry> Filtered()
    {
        foreach (var entry in lexicon.All)
        {
            var posMatch = posFilter switch
            {
                "all" => true,
                "other" => entry.Pos is not ("verb" or "noun" or "adj"),
                _ => entry.Pos == posFilter,
            };
            if (!posMatch) continue;

            if (search.Length > 0)
            {
                var hit = entry.Draconic.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || Lexicon.NormalizeDraconic(entry.Draconic)
                              .Contains(Lexicon.NormalizeDraconic(search), StringComparison.OrdinalIgnoreCase)
                          || entry.English.Any(e => e.Contains(search, StringComparison.OrdinalIgnoreCase));
                if (!hit) continue;
            }

            yield return entry;
        }
    }

    public void Dispose() { }
}
