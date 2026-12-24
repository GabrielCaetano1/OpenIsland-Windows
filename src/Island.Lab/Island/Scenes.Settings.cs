using Vortice.DirectWrite;
using Island.Lab.Motion;
using Island.Lab.Render;
using static Island.Lab.Render.Canvas;

namespace Island.Lab.Island;

/// <summary>The moving parts of the Settings page: each switch and each row of choices glides on its own spring.</summary>
public sealed class SettingsPage
{
    readonly Dictionary<string, Spring> _springs = new();

    /// <summary>Where <paramref name="key"/> is on its way to <paramref name="target"/> (there at once the first time).</summary>
    public float At(string key, float target)
    {
        if (!_springs.TryGetValue(key, out var s)) _springs[key] = s = new Spring(target, SpringSpec.Quick, 0.004f);
        s.To(target);
        return s.Value;
    }

    public void Step(float dt) { foreach (var s in _springs.Values) s.Step(dt); }
}

public static partial class Scenes
{
    static readonly string[] StartModes = ["Manually", "With Windows", "With Claude"], OpenOn = ["Hover", "Click"],
        Delays = ["Short", "Normal", "Long"], Sizes = ["Small", "Normal", "Large"], ToneNames = ["Black", "Graphite", "Midnight"];

    static void SettingsPanel(Canvas c, IslandModel m, float x, float y, float w, float h)
    {
        const float gap = 10, row = 46, small = 40, top = 40;
        float cw = (w - gap) / 2, rx = x + cw + gap;

        Card(c, m, x, y, cw, h, "Behavior");
        float ly = y + top;
        Row(c, x, ly - 3, "Open with", null); Choices(c, m, "open", OpenOn, x + cw - 14 - 132, ly + 6, 132); ly += small;
        c.PushLayer(m.SettingsUi.At("delay:on", Prefs.OpenOnHover ? 1 : 0.35f));
        Row(c, x, ly - 3, "Hover delay", null); Choices(c, m, "delay", Delays, x + cw - 14 - 186, ly + 6, 186, Prefs.OpenOnHover); ly += small;
        c.PopLayer();
        Row(c, x, ly - 3, "Approve from the island", "Allow or deny here what Claude asks to do"); Switch(c, m, "approve", x, ly, cw, small); ly += small;
        Row(c, x, ly - 3, "Fold over windows", "Becomes a thin line over an open window"); Switch(c, m, "fold", x, ly, cw, small); ly += small;
        Row(c, x, ly - 3, "Tell me when an agent finishes", "Bloub flies out to your pointer"); Switch(c, m, "done", x, ly, cw, small); ly += small;
        Row(c, x, ly - 3, "Music in the pill", "Cover and wave while something plays"); Switch(c, m, "music", x, ly, cw, small); ly += small;
        Row(c, x, ly - 3, "Music first", "Opens on Music while Spotify or YouTube plays"); Switch(c, m, "first", x, ly, cw, small);

        const float openH = 114;
        Card(c, m, rx, y, cw, openH, "Open the island");
        Choices(c, m, "start", StartModes, rx + 14, y + 40, cw - 28);
        c.Text(Prefs.Start switch
        {
            StartMode.Windows => "Opens every time you sign in to Windows",
            StartMode.Claude => "Shows up while Claude is open, hides when you quit it",
            _ => "Only when you start it yourself",
        }, rx + 16, y + 82, 11.5f, Tertiary, FontWeight.Regular, 0, cw - 32);

        float ay = y + openH + gap;
        Card(c, m, rx, ay, cw, h - openH - gap, "Appearance");
        ay += 42;
        Row(c, rx, ay, "Highlight", null);
        for (int i = 0; i < Prefs.Accents.Length; i++)
        {
            float sx = rx + cw - 14 - 12 - (Prefs.Accents.Length - 1 - i) * 32, sy = ay + row / 2;
            bool hov = m.Hit("set:accent:" + i, sx - 16, sy - 16, 32, 32), on = Prefs.Index("accent") == i;
            c.Circle(sx, sy, hov ? 11 : 10, Rgba(Prefs.Accents[i]));
            if (on) c.StrokeCircle(sx, sy, 14, 2, White);
        }
        ay += row;
        Row(c, rx, ay, "Background", null); Choices(c, m, "tone", ToneNames, rx + cw - 14 - 216, ay + 9, 216); ay += row;
        Row(c, rx, ay, "Pill size", null); Choices(c, m, "size", Sizes, rx + cw - 14 - 186, ay + 9, 186);
    }

    /// <summary>A row's words: what it is, and what it does when that is not obvious.</summary>
    static void Row(Canvas c, float x, float y, string label, string? sub)
    {
        c.Text(label, x + 16, y + (sub == null ? 14 : 5), 13, WhiteA(0.94f), FontWeight.SemiBold);
        if (sub != null) c.Text(sub, x + 16, y + 24, 11, Tertiary);
    }

    /// <summary>One of a few: the words side by side, a pill gliding to the chosen one.</summary>
    static void Choices(Canvas c, IslandModel m, string key, string[] names, float x, float y, float w, bool enabled = true)
    {
        const float H = 28;
        int on = Prefs.Index(key);
        float seg = w / names.Length, at = m.SettingsUi.At(key, on);
        c.Round(x, y, w, H, H / 2, WhiteA(0.07f));
        c.Round(x + at * seg + 2, y + 2, seg - 4, H - 4, H / 2 - 2, Rgba(Prefs.Accent));
        for (int i = 0; i < names.Length; i++)
        {
            bool hov = enabled && m.Hit($"set:{key}:{i}", x + i * seg, y, seg, H);
            c.Text(names[i], x + (i + 0.5f) * seg, y + 5, 12, WhiteA(i == on ? 1 : hov ? 0.85f : 0.55f), FontWeight.SemiBold, 0.5f);
        }
    }

    /// <summary>On or off; the whole row flips it.</summary>
    static void Switch(Canvas c, IslandModel m, string key, float x, float y, float w, float h)
    {
        bool on = Prefs.Index(key) == 1, hov = m.Hit($"set:{key}:{(on ? 0 : 1)}", x + 6, y, w - 12, h);
        if (hov) c.Round(x + 6, y + 1, w - 12, h - 2, 14, WhiteA(0.05f));
        float t = Math.Clamp(m.SettingsUi.At(key, on ? 1 : 0), 0, 1), sx = x + w - 14 - 40, sy = y + h / 2 - 12;
        c.Round(sx, sy, 40, 24, 12, Lerp(WhiteA(0.18f), Rgba(Prefs.Accent), t));
        c.Circle(sx + 12 + 16 * t, sy + 12, 9.5f, White);
    }
}
