using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace ClueTempoMod;

[BepInPlugin("local.cluedo.tempo", "Cluedo Tempo", "0.3.1")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static float[] Speeds = { 1f };
    internal static int SpeedKey;
    internal static int AiKey;

    public override void Load()
    {
        Logger = Log;

        var speedText = Config.Bind("Speed", "Levels", "1,3,8",
            "Speed levels, comma separated. Allowed range: 1 to 20.").Value;
        SpeedKey = Config.Bind("Speed", "Key", 0x77,
            "Windows virtual key code that cycles the speed. 119 (0x77) = F8.").Value;
        AiKey = Config.Bind("AI", "Key", 0x78,
            "Windows virtual key code that lets the game's AI play for you. 120 (0x78) = F9.").Value;

        Speeds = ParseSpeeds(speedText);
        AddComponent<ModController>();
        // After AddComponent: registering a component is what installs the engine hooks.
        try
        {
            HookRepair.Run();
        }
        catch (Exception error)
        {
            Log.LogError($"Crash fix failed, the game may crash during matches: {error}");
        }
        Log.LogInfo($"Loaded. Speed levels: {string.Join(", ", Speeds)}. Always starts at 1x.");
    }

    // The first level is always 1x, so the game never starts accelerated by accident.
    private static float[] ParseSpeeds(string text)
    {
        var result = new List<float> { 1f };
        foreach (var part in text.Split(','))
        {
            if (float.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                && value > 1f && value <= 20f && !result.Contains(value))
            {
                result.Add(value);
            }
        }
        return result.ToArray();
    }
}
