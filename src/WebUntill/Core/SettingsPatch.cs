using System.Text.Json;

namespace WebUntill;

public enum PatchResult { Applied, Unknown, Invalid }

/// <summary>
/// Changes one setting asked for by the Settings page. The page is only HTML, so every key and value is
/// checked here: an unknown key or a value of the wrong kind or range changes nothing.
/// No UI types here so it can be tested anywhere.
/// </summary>
public static class SettingsPatch
{
    public const int MaxMinutes = 24 * 60;

    public static PatchResult Apply(Settings settings, string key, JsonElement value)
    {
        switch (key)
        {
            case "checkUpdates": return Flag(value, v => settings.CheckUpdates = v);
            case "fullScreen": return Flag(value, v => settings.FullScreen = v);
            case "stageManager": return Flag(value, v => settings.StageManager = v);
            case "dockAutoHide": return Flag(value, v => settings.DockAutoHide = v);
            case "dockHideInFullScreen": return Flag(value, v => settings.DockHideInFullScreen = v);
            case "effects": return Flag(value, v => settings.Effects = v);
            case "magicLamp": return Flag(value, v => settings.MagicLamp = v);
            case "wobbly": return Flag(value, v => settings.Wobbly = v);
            case "suspendMinutes": return Minutes(value, v => settings.SuspendMinutes = v);
            case "wallpaperMinutes": return Minutes(value, v => settings.WallpaperMinutes = v);
            default: return PatchResult.Unknown;
        }
    }

    private static PatchResult Flag(JsonElement value, Action<bool> set)
    {
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return PatchResult.Invalid;
        set(value.GetBoolean());
        return PatchResult.Applied;
    }

    private static PatchResult Minutes(JsonElement value, Action<int> set)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var minutes)
            || minutes < 0 || minutes > MaxMinutes) return PatchResult.Invalid;
        set(minutes);
        return PatchResult.Applied;
    }
}
