using Vortice.DirectWrite;
using Island.Lab.Motion;
using Island.Lab.Platform;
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

    /// <summary>The part of the page you are on: 0 general, 1 agents, 2 appearance.</summary>
    public int Part { get; private set; }
    readonly Spring _shown = new(1, SpringSpec.Quick, 0.004f);
    public float Shown => Math.Clamp(_shown.Value, 0, 1);

    public void Open(int part)
    {
        part = Math.Clamp(part, 0, 2);
        if (part == Part) return;
        Part = part; _shown.Snap(0); _shown.To(1);
    }

    public void Step(float dt) { _shown.Step(dt); foreach (var s in _springs.Values) s.Step(dt); }
}

public static partial class Scenes
{
    static string[] StartModes => Pt ? ["Manual", "Com o Windows", "Com o Claude"] : ["Manually", "With Windows", "With Claude"];
    static string[] OpenOn => Pt ? ["Mouse", "Clique"] : ["Hover", "Click"];
    static string[] Delays => Pt ? ["Curta", "Normal", "Longa"] : ["Short", "Normal", "Long"];
    static string[] Sizes => Pt ? ["Pequena", "Normal", "Grande"] : ["Small", "Normal", "Large"];
    static string[] ToneNames => Pt ? ["Preto", "Grafite", "Meia-noite"] : ["Black", "Graphite", "Midnight"];
    static string[] Parts => Pt ? ["Geral", "Agentes", "Aparência"] : ["General", "Agents", "Appearance"];
    static readonly string[] Languages = ["Windows", "Português", "English"];

    static void SettingsPanel(Canvas c, IslandModel m, float x, float y, float w, float h)
    {
        const float gap = 10, line = 40, head = 38;
        float cw = (w - gap) / 2, rx = x + cw + gap;

        Segments(c, m, "part", "part", m.SettingsUi.Part, Parts, x, y, 330);
        y += head; h -= head;
        c.PushLayer(m.SettingsUi.Shown);
        switch (m.SettingsUi.Part)
        {
            case 1: AgentSettings(); break;
            case 2: Appearance(); break;
            default: General(); break;
        }
        c.PopLayer();

        void General()
        {
            Card(c, m, x, y, cw, h, T("Open the island", "Abrir a ilha"));
            Choices(c, m, "start", StartModes, x + 14, y + 40, cw - 28);
            c.Text(Prefs.Start switch
            {
                StartMode.Windows => T("Opens every time you sign in to Windows", "Abre sempre que você entra no Windows"),
                StartMode.Claude => T("Shows up while Claude is open, hides when you quit it", "Aparece com o Claude aberto e some quando você fecha"),
                _ => T("Only when you start it yourself", "Só quando você mesmo abrir"),
            }, x + 16, y + 76, 11.5f, Tertiary, FontWeight.Regular, 0, cw - 32);
            float ly = y + 106;
            Row(c, x, ly - 3, T("Open with", "Abrir com"), null); Choices(c, m, "open", OpenOn, x + cw - 14 - 144, ly + 6, 144); ly += line;
            c.PushLayer(m.SettingsUi.At("delay:on", Prefs.OpenOnHover ? 1 : 0.35f));
            Row(c, x, ly - 3, T("Hover delay", "Espera do mouse"), null); Choices(c, m, "delay", Delays, x + cw - 14 - 186, ly + 6, 186, Prefs.OpenOnHover); ly += line;
            c.PopLayer();
            Row(c, x, ly - 3, T("Language", "Idioma"), null); Choices(c, m, "lang", Languages, x + cw - 14 - 222, ly + 6, 222);

            Card(c, m, rx, y, cw, h, T("Behavior", "Comportamento"));
            ly = y + line;
            Row(c, rx, ly - 3, T("Fold over windows", "Recolher sobre janelas"), T("Becomes a thin line over an open window", "Vira uma linha fina sobre uma janela aberta")); Switch(c, m, "fold", rx, ly, cw, line); ly += line;
            Row(c, rx, ly - 3, T("Music in the pill", "Música na pílula"), T("Cover and wave while something plays", "Capa e onda enquanto algo toca")); Switch(c, m, "music", rx, ly, cw, line); ly += line;
            Row(c, rx, ly - 3, T("Music first", "Música primeiro"), T("Opens on Music while Spotify or YouTube plays", "Abre na música com Spotify ou YouTube tocando")); Switch(c, m, "first", rx, ly, cw, line); ly += line + 6;
            // which screen: nothing to choose while there is only one
            var all = Screens.All;
            bool gone = Prefs.Screen != "" && all.All(s => s.Id != Prefs.Screen);
            Row(c, rx, ly - 3, T("Screen", "Monitor"), all.Count < 2 || gone
                ? gone ? T("Yours isn't connected: on the main one for now", "O seu não está conectado: usando o principal") : T("Only one connected: with two, you choose here", "Só há um conectado. Com dois, você escolhe aqui")
                : ScreenNote(all[Math.Min(Prefs.Index("screen"), all.Count - 1)]));
            if (all.Count > 1)
            {
                var names = all.Take(4).Select((s, i) => i == 0 ? T("Main", "Principal") : $"{i + 1}").ToArray();
                float cx = 84 + (names.Length - 1) * 40;
                Choices(c, m, "screen", names, rx + cw - 14 - cx, ly + 6, cx);
            }
        }

        void AgentSettings()
        {
            Card(c, m, x, y, cw, h, T("Alerts", "Avisos"));
            float ly = y + line; const float tall = 52;
            Tall(x, ref ly, "done", T("Tell me when an agent finishes", "Avisar quando um agente terminar"), T("Bloub flies out to your pointer", "O Bloub voa até o seu mouse"));
            Tall(x, ref ly, "keep", T("Keep the alert until I answer", "Manter o aviso até eu responder"), T("The pill stays orange; right-click: not now", "A pílula fica laranja. Botão direito: agora não"));
            Tall(x, ref ly, "sound", T("Sound", "Som"), T("When an agent finishes or needs you", "Quando um agente termina ou precisa de você"));

            Card(c, m, rx, y, cw, h, T("Agents", "Agentes"));
            ly = y + line;
            Tall(rx, ref ly, "approve", T("Approve from the island", "Aprovar pela ilha"), T("Allow or deny here what Claude asks to do", "Permita ou negue aqui o que o Claude pedir"));
            Tall(rx, ref ly, "others", T("Other agents", "Outros agentes"), T("Watch Antigravity, Copilot and OpenCode here too", "Acompanhe também o Antigravity, o Copilot e o OpenCode"));

            void Tall(float at, ref float ty, string key, string label, string sub)
            {
                Row(c, at, ty + 3, label, sub); Switch(c, m, key, at, ty, cw, tall); ty += tall;
            }
        }

        void Appearance()
        {
            const float row = 52;
            Card(c, m, x, y, w, h, T("Appearance", "Aparência"));
            float ay = y + line, right = x + w - 14;
            Row(c, x, ay + 5, T("Highlight", "Destaque"), null);
            for (int i = 0; i < Prefs.Accents.Length; i++)
            {
                float sx = right - 14 - (Prefs.Accents.Length - 1 - i) * 34, sy = ay + row / 2;
                bool hov = m.Hit("set:accent:" + i, sx - 17, sy - 17, 34, 34), on = Prefs.Index("accent") == i;
                c.Circle(sx, sy, hov ? 11 : 10, Rgba(Prefs.Accents[i]));
                if (on) c.StrokeCircle(sx, sy, 14, 2, White);
            }
            ay += row;
            Row(c, x, ay + 3, T("Background", "Fundo"), null); Choices(c, m, "tone", ToneNames, right - 258, ay + 12, 258); ay += row;
            Row(c, x, ay + 3, T("Pill size", "Tamanho da pílula"), null); Choices(c, m, "size", Sizes, right - 258, ay + 12, 258);
        }
    }

    static string ScreenNote(Screen s) => $"{s.Bounds.Right - s.Bounds.Left} × {s.Bounds.Bottom - s.Bounds.Top}, {s.Scale * 100:0}%";

    /// <summary>A row's words: what it is, and what it does when that is not obvious.</summary>
    static void Row(Canvas c, float x, float y, string label, string? sub)
    {
        c.Text(label, x + 16, y + (sub == null ? 14 : 5), 13, WhiteA(0.94f), FontWeight.SemiBold);
        if (sub != null) c.Text(sub, x + 16, y + 24, 11, Tertiary);
    }

    /// <summary>One of a few: the words side by side, a pill gliding to the chosen one.</summary>
    static void Choices(Canvas c, IslandModel m, string key, string[] names, float x, float y, float w, bool enabled = true) =>
        Segments(c, m, "set:" + key, key, Prefs.Index(key), names, x, y, w, enabled);

    static void Segments(Canvas c, IslandModel m, string hit, string key, int on, string[] names, float x, float y, float w, bool enabled = true)
    {
        const float H = 28;
        float seg = w / names.Length, at = m.SettingsUi.At(key, on);
        c.Round(x, y, w, H, H / 2, WhiteA(0.07f));
        c.Round(x + at * seg + 2, y + 2, seg - 4, H - 4, H / 2 - 2, Rgba(Prefs.Accent));
        for (int i = 0; i < names.Length; i++)
        {
            bool hov = enabled && m.Hit($"{hit}:{i}", x + i * seg, y, seg, H);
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
