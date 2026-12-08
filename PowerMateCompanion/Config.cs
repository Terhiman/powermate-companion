using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerMateCompanion;

public enum TurnAction
{
    None,
    Volume,          // smooth system volume, step set by Amount (percent)
    VolumeKeys,      // Windows volume keys (shows the Windows volume pop-up, 2% steps)
    Scroll,          // vertical mouse wheel, Amount = wheel units (120 = one notch)
    ScrollHorizontal,
    Zoom,            // Ctrl + mouse wheel
    ArrowUpDown,
    ArrowLeftRight,
    PageUpDown,
    MediaTrack,      // next / previous track
    Keys,            // custom: KeysLeft / KeysRight
}

public enum ButtonAction
{
    None,
    Mute,
    PlayPause,
    NextTrack,
    PreviousTrack,
    Keys,            // custom: Keys
    Run,             // custom: Command
}

public enum LedMode { Volume, On, Off, Pulse }

public sealed class TurnBinding
{
    [JsonConverter(typeof(JsonStringEnumConverter))] public TurnAction Action { get; set; }
    /// <summary>Volume percent per step, or wheel units for scroll/zoom.</summary>
    public int Amount { get; set; }
    /// <summary>Knob clicks needed for one action (higher = less sensitive).</summary>
    public int ClicksPerStep { get; set; } = 1;
    public string KeysLeft { get; set; } = "";
    public string KeysRight { get; set; } = "";
}

public sealed class ButtonBinding
{
    [JsonConverter(typeof(JsonStringEnumConverter))] public ButtonAction Action { get; set; }
    public string Keys { get; set; } = "";
    public string Command { get; set; } = "";
}

public sealed class Profile
{
    public string Name { get; set; } = "Default";
    /// <summary>Process names this profile applies to, e.g. "chrome", "spotify" (no .exe). Empty for the default profile.</summary>
    public List<string> Apps { get; set; } = new();
    public TurnBinding Turn { get; set; } = new() { Action = TurnAction.Volume, Amount = 2 };
    public TurnBinding PressAndTurn { get; set; } = new() { Action = TurnAction.Scroll, Amount = 120 };
    public ButtonBinding Click { get; set; } = new() { Action = ButtonAction.Mute };
    public ButtonBinding LongPress { get; set; } = new() { Action = ButtonAction.PlayPause };
}

public sealed class LedSettings
{
    [JsonConverter(typeof(JsonStringEnumConverter))] public LedMode Mode { get; set; } = LedMode.Volume;
    /// <summary>Brightness 0-255 for "On" mode.</summary>
    public int Brightness { get; set; } = 120;
    /// <summary>0 (slowest) to 510 (fastest); 255 is normal. Used for "Pulse" and the muted pulse.</summary>
    public int PulseSpeed { get; set; } = 200;
    /// <summary>In Volume mode, pulse while the sound is muted.</summary>
    public bool PulseWhenMuted { get; set; } = true;
}

public sealed class Config
{
    public bool ReverseDirection { get; set; }
    public int LongPressMs { get; set; } = 600;
    public LedSettings Led { get; set; } = new();
    /// <summary>Write every knob event to the log file (for troubleshooting).</summary>
    public bool LogInput { get; set; }
    /// <summary>Write every raw USB packet to the log (deep troubleshooting).</summary>
    public bool LogRawUsb { get; set; }
    /// <summary>The first profile is the default; later ones apply when one of their Apps is in front.</summary>
    public List<Profile> Profiles { get; set; } = new() { new Profile() };

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PowerMateCompanion");
    public static string FilePath => Path.Combine(Folder, "settings.json");

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    [JsonIgnore] public Profile Default => Profiles[0];

    public static Config Load(out string? error)
    {
        error = null;
        try
        {
            if (File.Exists(FilePath))
            {
                var cfg = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Options) ?? new Config();
                if (cfg.Profiles.Count == 0) cfg.Profiles.Add(new Profile());
                return cfg;
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Write("Settings file could not be read: " + ex.Message);
            return new Config();
        }
        var fresh = new Config();
        fresh.Save();
        return fresh;
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
    }
}
