using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Interface.Windowing;
using DragonSpeak.Translation;
using DragonSpeak.Windows;

namespace DragonSpeak;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/dragonspeak";
    private const string CommandAlias = "/ds";

    public readonly WindowSystem WindowSystem = new("DragonSpeak");
    public Configuration Configuration { get; init; }

    public Lexicon Lexicon { get; }
    public Lesson Lesson { get; }
    public EnglishToDraconic Forward { get; }
    public DraconicToEnglish Reverse { get; }

    private readonly TranslatorWindow translatorWindow;
    private readonly GuideWindow guideWindow;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        Lexicon = Lexicon.Load();
        Lesson = Lesson.Load();
        Forward = new EnglishToDraconic(Lexicon);
        Reverse = new DraconicToEnglish(Lexicon);
        Log.Information($"DragonSpeak loaded {Lexicon.All.Count} dictionary entries, {Lesson.Sections.Count} lesson sections.");

        translatorWindow = new TranslatorWindow(this);
        guideWindow = new GuideWindow(this);
        WindowSystem.AddWindow(translatorWindow);
        WindowSystem.AddWindow(guideWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open the dragonspeak translator. \"/dragonspeak guide\" opens the lesson and dictionary.",
        });

        CommandManager.AddHandler(CommandAlias, new CommandInfo(OnCommand)
        {
            HelpMessage = "Alias for /dragonspeak.",
        });

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += translatorWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += translatorWindow.Toggle;
    }

    public void Dispose()
    {
        CommandManager.RemoveHandler(CommandName);
        CommandManager.RemoveHandler(CommandAlias);
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= translatorWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= translatorWindow.Toggle;
        WindowSystem.RemoveAllWindows();
        translatorWindow.Dispose();
        guideWindow.Dispose();
    }

    public void ToggleGuide() => guideWindow.Toggle();

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "guide":
            case "lesson":
                guideWindow.Toggle();
                break;

            default:
                translatorWindow.Toggle();
                break;
        }
    }
}
