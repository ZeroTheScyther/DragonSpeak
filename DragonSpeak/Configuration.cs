using System;
using Dalamud.Configuration;
using DragonSpeak.Translation;

namespace DragonSpeak;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Emit the optional progressive "a" and perfect "for[h]" markers.</summary>
    public bool EmphasizeTense { get; set; }

    /// <summary>False means dragonspeak -> English.</summary>
    public bool EnglishToDraconic { get; set; } = true;

    public TranslationOptions ToOptions() => new()
    {
        EmphasizeTense = EmphasizeTense,
    };

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
