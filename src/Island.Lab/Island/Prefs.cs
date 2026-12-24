using System.Text.Json;
using System.Text.Json.Nodes;
using Island.Lab.Platform;
using Island.Lab.Render;

namespace Island.Lab.Island;

/// <summary>When the island opens by itself.</summary>
public enum StartMode { Manual, Windows, Claude }

/// <summary>
/// What you chose in Settings, kept in %APPDATA%\Island\preferences.json. (The settings.json beside it belongs to the
/// full island this one comes from: it is neither read nor written.) Whether the island starts with Windows is not in
/// the file: the registry says so, and the tray and Task Manager can change it too.
/// </summary>
public static class Prefs
{
    /// <summary>Dev (ISLAND_PREFS=file): other preferences, and nothing is written to the registry.</summary>
    static readonly string? DevFile = Environment.GetEnvironmentVariable("ISLAND_PREFS");
    static readonly string File_ = DevFile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Island", "preferences.json");

    public static readonly float[] HoverDelays = [0.1f, 0.25f, 0.6f];
    public static readonly float[] PillScales = [0.86f, 1f, 1.2f];
    /// <summary>Highlight colours white words can be read on.</summary>
    public static readonly uint[] Accents = [0x0A84FF, 0x6E6CF0, 0xB04CE8, 0xF0396B, 0x0C9AAE, 0x1FA34A];
    public static readonly uint[] Tones = [0x000000, 0x1A1A1D, 0x0B1226];

    public static StartMode Start { get; private set; }
    /// <summary>The mouse over the pill opens it (false: only a click does).</summary>
    public static bool OpenOnHover { get; private set; } = true;
    public static bool Fold { get; private set; } = true;
    public static bool Announce { get; private set; } = true;
    public static bool MusicInPill { get; private set; } = true;
    /// <summary>While Spotify or YouTube plays, the pill opens the music instead of your agents.</summary>
    public static bool MusicFirst { get; private set; }
    /// <summary>Claude Code's permission requests are answered from the island (see <see cref="Approvals"/>).</summary>
    public static bool Approve { get; private set; }
    /// <summary>What an agent needs stays on screen until you answer it.</summary>
    public static bool Keep { get; private set; } = true;
    /// <summary>A chime when an agent finishes or needs you.</summary>
    public static bool Sound { get; private set; }
    /// <summary>Antigravity, Copilot and OpenCode are shown beside Claude Code (see <see cref="OtherAgents"/>).</summary>
    public static bool Others { get; private set; } = true;
    /// <summary>The screen the island is on ("": the main one).</summary>
    public static string Screen { get; private set; } = "";
    static int _lang;
    static int _delay = 1, _size = 1, _accent, _tone;

    public static float HoverDelay => HoverDelays[_delay];
    public static float PillScale => PillScales[_size];
    public static uint Accent => Accents[_accent];
    /// <summary>The light under the open island: its own indigo, or your colour when you picked one.</summary>
    public static uint Glow => _accent == 0 ? 0x5E5CE6 : Accent;
    public static uint Tone => Tones[_tone];
    public static Vortice.Mathematics.Color4 Body => Canvas.Rgba(Tone);

    /// <summary>The option a row of the page shows as chosen.</summary>
    public static int Index(string key) => key switch
    {
        "start" => (int)Start, "open" => OpenOnHover ? 0 : 1, "delay" => _delay,
        "fold" => Fold ? 1 : 0, "done" => Announce ? 1 : 0, "music" => MusicInPill ? 1 : 0, "first" => MusicFirst ? 1 : 0, "approve" => Approvals.On ? 1 : 0,
        "keep" => Keep ? 1 : 0, "sound" => Sound ? 1 : 0, "others" => Others ? 1 : 0, "lang" => _lang,
        "screen" => Math.Max(0, Screens.All.ToList().FindIndex(s => s.Id == Screen)),
        "accent" => _accent, "tone" => _tone, "size" => _size, _ => 0,
    };

    public static void Load()
    {
        bool withClaude = false;
        try
        {
            if (File.Exists(File_) && JsonNode.Parse(File.ReadAllText(File_)) is JsonObject o)
            {
                bool B(string k, bool d) => o[k] is JsonValue v && v.TryGetValue(out bool b) ? b : d;
                int I(string k, int d, int n) => o[k] is JsonValue v && v.TryGetValue(out int i) && i >= 0 && i < n ? i : d;
                OpenOnHover = B("openOnHover", true); Fold = B("fold", true); Announce = B("announceDone", true); MusicInPill = B("musicInPill", true); MusicFirst = B("musicFirst", false); Approve = B("approve", false);
                Keep = B("keepAlert", true); Sound = B("sound", false); Others = B("otherAgents", true); _lang = I("language", 0, 3);
                Screen = o["screen"] is JsonValue sv && sv.TryGetValue(out string? sid) ? sid ?? "" : "";
                _delay = I("hoverDelay", 1, HoverDelays.Length); _size = I("pillSize", 1, PillScales.Length);
                _accent = I("accent", 0, Accents.Length); _tone = I("tone", 0, Tones.Length);
                _welcomed = o["welcomed"] is JsonValue wv && wv.TryGetValue(out string? w) ? w ?? "" : "";
                withClaude = B("withClaude", false);
            }
        }
        catch (Exception ex) { Diag.Log("preferences: " + ex.Message); }
        Lang.Use(_lang);
        bool atLogin = DevFile != null ? withClaude : Tray.StartsWithWindows;
        Start = !atLogin ? StartMode.Manual : withClaude ? StartMode.Claude : StartMode.Windows;
        ClaudeWatch.On = Start == StartMode.Claude;
    }

    public static void Set(string key, int i)
    {
        switch (key)
        {
            case "start": SetStart((StartMode)Math.Clamp(i, 0, 2)); return;
            case "open": OpenOnHover = i == 0; break;
            case "delay": _delay = Math.Clamp(i, 0, HoverDelays.Length - 1); break;
            case "fold": Fold = i == 1; break;
            case "done": Announce = i == 1; break;
            case "music": MusicInPill = i == 1; break;
            case "first": MusicFirst = i == 1; break;
            case "keep": Keep = i == 1; break;
            case "sound": Sound = i == 1; if (Sound) Sounds.NeedsYou(); break;   // (so you know what you turned on)
            case "others": Others = i == 1; break;
            case "lang": _lang = Math.Clamp(i, 0, 2); Lang.Use(_lang); break;
            case "screen": if (i < 0 || i >= Screens.All.Count) return; Screen = Screens.All[i].Primary ? "" : Screens.All[i].Id; break;
            case "accent": _accent = Math.Clamp(i, 0, Accents.Length - 1); break;
            case "tone": _tone = Math.Clamp(i, 0, Tones.Length - 1); break;
            case "size": _size = Math.Clamp(i, 0, PillScales.Length - 1); break;
            default: return;
        }
        Save();
    }

    /// <summary>The version whose opening animation you have seen.</summary>
    static string _welcomed = "";

    /// <summary>This version runs for the first time (just installed, or updated): the opening animation plays, and not again until the next one.</summary>
    public static bool FirstRun()
    {
        string version = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Prefs).Assembly)?.InformationalVersion ?? "?";
        if (version == _welcomed) return false;
        _welcomed = version;
        Save();
        return true;
    }

    public static void SetApprove(bool on) { Approve = on; Save(); }

    public static void SetStart(StartMode mode)
    {
        // (to be there when Claude opens, the island has to be running already: it starts with Windows, out of sight)
        if (DevFile == null)
            try { Tray.StartsWithWindows = mode != StartMode.Manual; }
            catch (Exception ex) { Diag.Log("start with Windows: " + ex.Message); return; }
        Start = mode;
        ClaudeWatch.On = mode == StartMode.Claude;
        Save();
    }

    static void Save()
    {
        var o = new JsonObject
        {
            ["withClaude"] = Start == StartMode.Claude, ["openOnHover"] = OpenOnHover, ["hoverDelay"] = _delay, ["fold"] = Fold,
            ["announceDone"] = Announce, ["musicInPill"] = MusicInPill, ["musicFirst"] = MusicFirst, ["approve"] = Approve,
            ["keepAlert"] = Keep, ["sound"] = Sound, ["otherAgents"] = Others, ["language"] = _lang, ["screen"] = Screen, ["accent"] = _accent, ["tone"] = _tone, ["pillSize"] = _size,
            ["welcomed"] = _welcomed,
        };
        try { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File_))!); } catch { }
        Disk.Write(File_, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
