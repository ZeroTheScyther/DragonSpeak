using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Windowing;
using Dalamud.Interface.Utility;
using DragonSpeak.Translation;

namespace DragonSpeak.Windows;

/// <summary>
/// The scratchpad: type on top, read the translation underneath, copy it out. Everything else
/// lives in the guide window.
/// </summary>
public class TranslatorWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private readonly Configuration config;

    private string input = "";
    private List<Token> output = [];
    private string lastTranslated = "";
    private bool optionsDirty = true;

    public TranslatorWindow(Plugin plugin) : base("Dragonspeak##DragonSpeak.Main")
    {
        this.plugin = plugin;
        config = plugin.Configuration;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(380, 260),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(500, 360);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        DrawHeader();
        ImGui.Separator();

        var footerHeight = (ImGui.GetFrameHeightWithSpacing() * 2) + ImGui.GetStyle().ItemSpacing.Y;
        var paneHeight = Math.Max(60f * ImGuiHelpers.GlobalScale,
            (ImGui.GetContentRegionAvail().Y - footerHeight - ImGui.GetFrameHeightWithSpacing()) / 2f);

        if (ImGui.InputTextMultiline("##dragonspeak.input", ref input, 4096, new Vector2(-1, paneHeight)))
            optionsDirty = true;

        if (input.Length == 0)
        {
            ImGui.TextColored(ImGuiColors.DalamudGrey,
                config.EnglishToDraconic
                    ? "Type Eorzean above. Try: Nidhogg will bring death to Ishgard"
                    : "Paste dragonspeak above. Try: ten lehs Thorn");
        }

        Retranslate();

        ImGui.Separator();
        DrawOutput(new Vector2(-1, paneHeight));
        DrawFooter();
    }

    private void DrawHeader()
    {
        ImGui.TextUnformatted(config.EnglishToDraconic ? "Eorzean" : "Dragonspeak");
        ImGui.SameLine();

        if (ImGui.Button("-><-##swap"))
        {
            config.EnglishToDraconic = !config.EnglishToDraconic;
            config.Save();

            // Swapping is most useful when it carries the result across to be edited.
            var translated = output.ToPlainText();
            if (translated.Length > 0) input = translated;
            optionsDirty = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Swap direction, moving the translation into the input box.");

        ImGui.SameLine();
        ImGui.TextUnformatted(config.EnglishToDraconic ? "Dragonspeak" : "Eorzean");

        var guideLabel = "Guide";
        var guideWidth = ImGui.CalcTextSize(guideLabel).X + (ImGui.GetStyle().FramePadding.X * 2);
        ImGui.SameLine(ImGui.GetContentRegionMax().X - guideWidth);
        if (ImGui.Button(guideLabel)) plugin.ToggleGuide();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Open A Lesson in Dragonspeak, and the full dictionary.");
    }

    private void Retranslate()
    {
        if (!optionsDirty && input == lastTranslated) return;

        var options = config.ToOptions();
        output = config.EnglishToDraconic
            ? plugin.Forward.Translate(input, options)
            : plugin.Reverse.Translate(input, options);

        lastTranslated = input;
        optionsDirty = false;
    }

    private void DrawOutput(Vector2 size)
    {
        if (!ImGui.BeginChild("##dragonspeak.output", size, true))
        {
            ImGui.EndChild();
            return;
        }

        if (output.Count == 0)
        {
            ImGui.TextColored(ImGuiColors.DalamudGrey3, "...");
        }
        else
        {
            DrawWrappedTokens();
        }

        ImGui.EndChild();
    }

    /// <summary>
    /// Each token is drawn separately so it can carry its own colour and tooltip, which means
    /// wrapping has to be done by hand.
    /// </summary>
    private void DrawWrappedTokens()
    {
        var avail = ImGui.GetContentRegionAvail().X;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var lineWidth = 0f;

        for (var i = 0; i < output.Count; i++)
        {
            var token = output[i];
            var text = TokenRendering.StripBrackets(token.Text);
            var width = ImGui.CalcTextSize(text).X;
            var glued = token.IsPunctuation;

            if (i > 0)
            {
                if (!glued && lineWidth + spacing + width > avail)
                {
                    lineWidth = 0f;
                }
                else
                {
                    ImGui.SameLine(0, glued ? 0 : spacing);
                    lineWidth += glued ? 0 : spacing;
                }
            }

            ImGui.TextColored(ColorFor(token.Kind), text);

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{token.Source}\n{token.Detail}");

            lineWidth += width;
        }
    }

    private static Vector4 ColorFor(TokenKind kind) => kind switch
    {
        TokenKind.Canon => ImGuiColors.DalamudWhite,
        TokenKind.Passthrough => ImGuiColors.DalamudGrey,
        TokenKind.Particle => ImGuiColors.TankBlue,
        _ => ImGuiColors.DalamudGrey3,
    };

    private void DrawFooter()
    {
        var plain = output.ToPlainText();

        if (ImGui.Button("Copy")) ImGui.SetClipboardText(plain);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(plain.Length > 0 ? plain : "Nothing to copy yet.");

        if (config.EnglishToDraconic)
        {
            ImGui.SameLine();
            var tense = config.EmphasizeTense;
            if (ImGui.Checkbox("tense marks", ref tense))
            {
                config.EmphasizeTense = tense;
                config.Save();
                optionsDirty = true;
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Add the progressive \"a\" and perfect \"for[h]\" particles.\n" +
                                 "The lesson calls these rare and emphatic, so they are off by default.");
        }

        var canon = output.CountOf(TokenKind.Canon);
        var passthrough = output.CountOf(TokenKind.Passthrough);

        var summary = $"{canon} translated";
        if (passthrough > 0) summary += $"  ·  {passthrough} with no dragonspeak word";

        ImGui.SameLine(ImGui.GetContentRegionMax().X - ImGui.CalcTextSize(summary).X);
        ImGui.TextColored(ImGuiColors.DalamudGrey3, summary);
    }

    public void Dispose() { }
}
