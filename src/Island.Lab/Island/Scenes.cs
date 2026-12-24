using System.Numerics;
using Vortice.DirectWrite;
using Island.Lab.Render;
using static Island.Lab.Render.Canvas;

namespace Island.Lab.Island;

/// <summary>Content for each island state, laid out at the state's target size (x0, y0 = top-left).</summary>
public static partial class Scenes
{
    static readonly Vortice.Mathematics.Color4 Secondary = WhiteA(0.6f), Tertiary = WhiteA(0.38f);
    const uint Green = 0x30D158, Orange = 0xFF9F0A, Red = 0xFF453A;
    /// <summary>The highlight colour (blue, unless you picked another in Settings).</summary>
    static uint Blue => Prefs.Accent;

    public static void Draw(Canvas c, IslandModel m, Mode mode, float x0, float y0, float w, float h)
    {
        switch (mode)
        {
            case Mode.Alert: Alert(c, m, x0, y0, w, h); break;
            case Mode.Full: Full(c, m, x0, y0, w, h); break;
            case Mode.Agents: m.Team.DrawScene(c, m, x0, y0, w, h); break;
            case Mode.Dormant:
            {
                // (laid out at its normal size and drawn at the size you chose)
                float k = Prefs.PillScale;
                var was = c.Transform;
                if (k != 1) c.Transform = Matrix3x2.CreateScale(k, new Vector2(x0, y0)) * was;
                m.Team.DrawPill(c, m, x0, y0, w / k, h / k);
                c.Transform = was;
                break;
            }
        }
    }

    static void Alert(Canvas c, IslandModel m, float x0, float y0, float w, float h)
    {
        switch (m.Alert)
        {
            case AlertKind.Welcome:
                WelcomeWords(c, m, x0, y0);
                break;
            case AlertKind.Drop:
                DropCatch(c, m, x0, y0, w, h);
                break;
            case AlertKind.File:
                DropRow(c, m, x0, y0, w, h);
                break;
            case AlertKind.Info:
                c.Text(m.InfoTitle, x0 + 80, y0 + 17, 15, White, FontWeight.SemiBold);
                c.Text(m.InfoText, x0 + 80, y0 + 41, 12.5f, Secondary);
                break;
            case AlertKind.Agent when m.AlertAgent is { } ag:
            {
                // Hick's law: one choice, and it is obvious. No status chip that looks like a button and is not one
                // ("idle" said again what "is done" already says): what happened, in a line, and the one thing to do
                // about it, in the session's own colour so you know which one it is. (The whole banner does it too.)
                bool needs = ag.Status == AgentStatus.NeedsYou;
                string act = needs ? T("Answer", "Responder") : T("Open", "Abrir");
                float bw = c.Measure(act, 13, FontWeight.SemiBold) + 36, bh = 32;
                float bx = x0 + w - bw - 18, by = y0 + h / 2 - bh / 2, tw = bx - (x0 + 80) - 14;
                c.Text(m.InfoTitle, x0 + 80, y0 + 17, 15, White, FontWeight.SemiBold, 0, tw);
                c.Text(m.InfoText, x0 + 80, y0 + 41, 12.5f, Secondary, maxWidth: tw);
                var col = Rgba(ag.Color);
                float pulse = needs ? 0.82f + 0.18f * (float)Math.Sin(m.Clock * 6) : 1;
                c.Round(bx, by, bw, bh, bh / 2, WithA(col, pulse));
                bool light = 0.2126f * col.R + 0.7152f * col.G + 0.0722f * col.B > 0.62f;   // (dark words on a light colour)
                c.Text(act, bx + bw / 2, by + 7, 13, light ? new Vortice.Mathematics.Color4(0.05f, 0.05f, 0.07f, 1) : White, FontWeight.SemiBold, 0.5f);
                break;
            }
        }
    }

    // ---- the welcome's words: the title arrives word by word while he settles, then the one thing you can do
    // pops in as a chip (hover him: your Claude sessions)

    static (string Text, FontWeight Weight, float Alpha)[] WelcomeTitle => Pt ? TitlePt : TitleEn;
    static readonly (string Text, FontWeight Weight, float Alpha)[] TitlePt =
    [
        ("Oi,", FontWeight.SemiBold, 1f), ("eu", FontWeight.SemiBold, 1f), ("sou", FontWeight.SemiBold, 1f), ("o", FontWeight.SemiBold, 1f), ("Bloub,", FontWeight.Bold, 1f),
        ("a", FontWeight.Regular, 0.62f), ("sua", FontWeight.Regular, 0.62f), ("ilha", FontWeight.Regular, 0.62f),
    ],
    TitleEn =
    [
        ("Hi,", FontWeight.SemiBold, 1f), ("I'm", FontWeight.SemiBold, 1f), ("Bloub", FontWeight.Bold, 1f),
        ("—", FontWeight.Regular, 0.4f), ("your", FontWeight.Regular, 0.62f), ("Island", FontWeight.Regular, 0.62f),
    ];

    static void WelcomeWords(Canvas c, IslandModel m, float x0, float y0)
    {
        float t = m.ModeTime;
        const float Size = 16.5f;
        float x = x0 + 80, space = c.Measure("a b", Size) - c.Measure("ab", Size);
        for (int i = 0; i < WelcomeTitle.Length; i++)
        {
            var (text, weight, alpha) = WelcomeTitle[i];
            float u = Math.Clamp((t - 0.14f - i * 0.065f) / 0.4f, 0, 1), e = 1 - MathF.Pow(1 - u, 3);
            if (e > 0.004f) c.Text(text, x, y0 + 11 + (1 - e) * 9, Size, WhiteA(alpha * e), weight);
            x += c.Measure(text, Size, weight) + space;
        }
        WelcomeChip(c, m, x0 + 80, y0 + 43, t - 0.56f, T("Hover me", "Passe o mouse"), T("your Claude sessions", "suas sessões do Claude"));
    }

    /// <summary>One hint: the team's three dots (they wave now and then), what to do, and what it opens.</summary>
    static void WelcomeChip(Canvas c, IslandModel m, float x, float y, float t, string lead, string rest)
    {
        const float H = 25, Size = 12f;
        float lw = c.Measure(lead, Size, FontWeight.SemiBold), rw = c.Measure(rest, Size), iw = 24;
        float w = 9 + iw + 7 + lw + 6 + rw + 12;
        float u = Math.Clamp(t / 0.45f, 0, 1);
        if (u <= 0) return;
        // it pops: grows a little past its size and settles
        float back = 1 + 2.70158f * MathF.Pow(u - 1, 3) + 1.70158f * MathF.Pow(u - 1, 2), a = MathF.Min(1, u * 2.4f);
        var was = c.Transform;
        c.Transform = Matrix3x2.CreateScale(0.8f + 0.2f * back, new Vector2(x + w / 2, y + H / 2)) * was;
        c.Round(x, y, w, H, H / 2, WhiteA(0.1f * a));
        float ix = x + 9, cy = y + H / 2;
        uint[] colours = [Blue, Orange, Green];
        for (int i = 0; i < 3; i++)
        {
            float v = (float)((m.Clock / 2.4f - i * 0.06f) % 1), lift = v < 0.2f ? MathF.Sin(v / 0.2f * MathF.PI) * 2.6f : 0;
            c.Circle(ix + 4.5f + i * 7.5f, cy - lift, 4.5f, Rgba(colours[i], a));
        }
        float tx = ix + iw + 7;
        c.Text(lead, tx, y + 3.5f, Size, WhiteA(0.94f * a), FontWeight.SemiBold);
        c.Text(rest, tx + lw + 6, y + 3.5f, Size, WhiteA(0.5f * a));
        c.Transform = was;
    }

    /// <summary>A card; returns true when hovered (when it is clickable).</summary>
    static bool Card(Canvas c, IslandModel m, float x, float y, float w, float h, string title, string? meta = null, string? hit = null)
    {
        bool hover = hit != null && m.Hit(hit, x, y, w, h);
        c.Round(x, y, w, h, 22, WhiteA(hover ? 0.115f : 0.075f));
        c.Text(title, x + 16, y + 13, 13, WhiteA(0.92f), FontWeight.SemiBold);
        if (meta != null) c.Text(meta, x + w - 16, y + 14, 11.5f, Tertiary, FontWeight.Regular, 1f);
        return hover;
    }

    static void Full(Canvas c, IslandModel m, float x0, float y0, float w, float h)
    {
        Header(c, m, x0, y0, w);

        // Panel cross-fade + small rise when switching tabs.
        float f = Math.Clamp(m.TabFade.Value, 0, 1);
        float py = y0 + 62 + (1 - f) * 10;
        c.PushLayer(f);
        float pw = w - 32, ph = h - 62 - 16, px = x0 + 16;
        switch (m.Tabs.Selected)
        {
            case "agents": Agents(c, m, px, py, pw, ph); break;
            case "music": MusicPage(c, m, px, py, pw, ph); break;
            case "usage": Usage(c, m, px, py, pw, ph); break;
            case "projects": ProjectsPanel(c, m, px, py, pw, ph); break;
            case "servers": ServersPanel(c, m, px, py, pw, ph); break;
            case "pocket": PocketPanel(c, m, px, py, pw, ph); break;
            case "settings": SettingsPanel(c, m, px, py, pw, ph); break;
        }
        c.PopLayer();

        CheckToast(c, m, x0 + w / 2, y0 + h - 58);

        // Toast
        float age = (float)(m.Clock - m.ToastTime);
        if (age < 1.8f)
        {
            float a = Math.Clamp(MathF.Min(age / 0.15f, (1.8f - age) / 0.3f), 0, 1);
            float tw2 = c.Measure(m.Toast, 13, FontWeight.SemiBold) + 32;
            float ty = y0 + h - (m.Tabs.Selected == "pocket" ? 41 : 52) + (1 - a) * 8;   // (in the Pocket it sits under the buttons, not on them)
            c.Round(x0 + w / 2 - tw2 / 2, ty, tw2, 32, 16, Canvas.WithA(Rgba(0x2C2C2E), a));
            c.Text(m.Toast, x0 + w / 2, ty + 7, 13, WhiteA(a), FontWeight.SemiBold, 0.5f);
        }
    }

    /// <summary>A spring from 0 to 1 (angular frequency w, damping ratio z), as a function of time.</summary>
    static float Spring01(float t, float w, float z)
    {
        if (t <= 0) return 0;
        float wd = w * MathF.Sqrt(1 - z * z);
        return 1 - MathF.Exp(-z * w * t) * (MathF.Cos(wd * t) + z * w / wd * MathF.Sin(wd * t));
    }

    /// <summary>
    /// The toast that waits and then confirms: Phantom's "Sending... / Sent", from the "new app" project's
    /// Toast.tsx (a dark #1D1D1D box, the icon, the words in near white; scaled to the island: 0.7).
    /// It drops in on a spring; the words cut to the result (no fade) while the box eases to its new width
    /// and the check lands; 1.5 s later it lifts away.
    /// </summary>
    static void CheckToast(Canvas c, IslandModel m, float cx, float top)
    {
        if (m.CheckAt < -50) return;
        float t = (float)(m.Clock - m.CheckAt), go = m.CheckGoAt < 0 ? -1 : (float)(m.Clock - m.CheckGoAt);
        float exit = go < 0 ? 0 : Math.Clamp((go - PhantomIcon.CheckSeconds - 1.5f) / 0.24f, 0, 1);
        if (exit >= 1) return;
        const float H = 44, Icon = 20, Gap = 10, Pad = 14, Fs = 14;
        float wWait = c.Measure(m.CheckWait, Fs, FontWeight.Medium) + Icon + Gap + Pad * 2;
        float wDone = c.Measure(m.CheckDone, Fs, FontWeight.Medium) + Icon + Gap + Pad * 2;
        float width = go < 0 ? wWait : wWait + (wDone - wWait) * Spring01(go, 26.46f, 0.85f);  // stiffness 700, damping 45
        float e = Spring01(t, 22.9f, 0.818f), ex = exit * exit;                              // stiffness 420, damping 30, mass 0.8
        float y = top - 28 * (1 - e) - 21 * ex;
        float sc = (0.8f + 0.2f * e) * (1 - 0.14f * ex), a = Math.Clamp(t / 0.12f, 0, 1) * (1 - ex);
        float left = cx - width / 2;
        var old = c.Transform;
        c.Transform = Matrix3x2.CreateScale(sc, new Vector2(cx, y + H / 2)) * old;
        c.Round(left, y, width, H, 14, Canvas.WithA(Rgba(0x1D1D1D), a));
        var at = new Vector2(left + Pad + Icon / 2, y + H / 2);
        // (it moves every frame while it plays, and not at all once the sparkle has settled)
        ulong key = new FrameHash(83).F(go < 0 ? t : MathF.Min(go, PhantomIcon.AfterSeconds)).I(go < 0 ? 0 : 1).A(a).V;
        c.Custom(at.X - Icon / 2 - 5, at.Y - Icon / 2 - 5, Icon + 10, Icon + 10, key,
            (ctx, brush) => PhantomIcon.Draw(ctx, c.Factory, brush, at, Icon, t, go, a));
        c.PushClip(left, y, width, H);
        c.Text(go < 0 ? m.CheckWait : m.CheckDone, left + Pad + Icon + Gap, y + H / 2 - Fs * 0.7f, Fs, Canvas.WithA(Rgba(0xF2F2F2), a), FontWeight.Medium);
        c.PopClip();
        c.Transform = old;
    }

    // ---------------------------------------------------------------- Usage: your Claude Code activity

    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        return d.TotalSeconds < 60 ? T("updated now", "agora mesmo") : d.TotalMinutes < 60 ? Pt ? $"há {(int)d.TotalMinutes} min" : $"updated {(int)d.TotalMinutes}m ago" : Pt ? $"há {(int)d.TotalHours} h" : $"updated {(int)d.TotalHours}h ago";
    }

    static uint LimitColor(float used) => used >= 0.9f ? Red : used >= 0.75f ? Orange : Blue;

    /// <summary>One limit, as a column: a ring with the % used, its name under it, and when it resets (or a warning).</summary>
    static void LimitDial(Canvas c, float x, float y, float w, string name, float? used, DateTime? resets, bool weekly, float grow, string unknown)
    {
        float r = 26, cx = x + w / 2, cy = y + r + 2;
        if (used is { } u)
        {
            c.Ring(cx, cy, r, 6.5f, u * grow, WhiteA(0.1f), Rgba(LimitColor(u)));
            c.Text($"{u * 100:0}%", cx, cy - 9.5f, 14, White, FontWeight.SemiBold, 0.5f);
        }
        else
        {
            c.Ring(cx, cy, r, 6.5f, 0, WhiteA(0.1f), WhiteA(0.3f));
            c.Text("—", cx, cy - 9.5f, 14, Tertiary, FontWeight.SemiBold, 0.5f);
        }
        float ty = cy + r + 9;
        c.Text(name, cx, ty, 13, White, FontWeight.SemiBold, 0.5f, w - 4);
        if (used is { } u2 && u2 >= 0.75f)
            c.Text(u2 >= 0.9f ? T("Almost out", "Quase no fim") : T("Getting close", "Chegando perto"), cx, ty + 18, 11, Rgba(LimitColor(u2)), FontWeight.SemiBold, 0.5f, w - 4);
        else if (resets is { } t)
        {
            var left = t - DateTime.Now;
            string when = weekly && left.TotalHours >= 24 ? $"{Day(t)} {t:HH:mm}" : $"{t:HH:mm}";
            string inS = left.TotalHours >= 24 ? $"{(int)left.TotalDays}d {left.Hours}h" : left.TotalHours >= 1 ? $"{(int)left.TotalHours}h {left.Minutes:00}m" : $"{Math.Max(0, left.Minutes)}m";
            c.Text($"{when} · {inS}", cx, ty + 18, 11, Tertiary, FontWeight.SemiBold, 0.5f, w - 2);
        }
        // (Claude does not always report every window: a check that came back without this one is over, not still running)
        else c.Text(used != null ? "" : unknown, cx, ty + 18, 11, Tertiary, FontWeight.Regular, 0.5f, w - 4);
    }

    static string Tok(long n) => n >= 1_000_000 ? Dec($"{n / 1e6:0.0}M") : n >= 1000 ? $"{n / 1e3:0}k" : n.ToString();
    static string Dur(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{Math.Max(0, t.Minutes)}m";
    static readonly uint[] ProjectColors = [0x0A84FF, 0xBF5AF2, 0x30D158, 0xFF9F0A, 0xFF375F, 0x64D2FF];

    static void Usage(Canvas c, IslandModel m, float x, float y, float w, float h)
    {
        var s = m.Usage.Stats;
        float g = Math.Clamp(m.TabFade.Value, 0, 1), grow = 1 - (1 - g) * (1 - g); // bars and ring grow in
        if (!s.Ready)
        {
            c.Text(T("Reading your Claude Code history…", "Lendo o histórico do Claude Code…"), x + w / 2, y + h / 2 - 10, 14, Secondary, FontWeight.SemiBold, 0.5f);
            return;
        }
        float pad = 16, h1 = 150, aw = 336, bw = w - aw - pad;

        // ---- your real plan limits (5-hour, weekly and Fable), as /usage shows them
        var lim = m.Limits;
        string upd = lim.Probing && !lim.Known ? T("checking…", "consultando…") : lim.Known ? Ago(lim.UpdatedAt) : lim.Error ?? T("click to check", "clique para consultar");
        Card(c, m, x, y, aw, h1, T("Plan limits", "Limites do plano"), upd, "limits");
        // (nothing is asked by itself: before the first click there is simply no number yet)
        string unknown = lim.Probing ? T("checking…", "consultando…") : lim.Known ? T("not reported", "não informado") : T("not checked", "não consultado");
        float lw = (aw - 16) / 3;
        LimitDial(c, x + 8, y + 42, lw, T("5-hour", "5 horas"), lim.FiveHour, lim.FiveResets, false, grow, unknown);
        LimitDial(c, x + 8 + lw, y + 42, lw, T("Weekly", "Semana"), lim.Week, lim.WeekResets, true, grow, unknown);
        LimitDial(c, x + 8 + 2 * lw, y + 42, lw, "Fable", lim.Fable, lim.FableResets, true, grow, lim.FableNeedsCredits ? T("needs credits", "exige créditos") : unknown);

        // ---- today
        float bx = x + aw + pad;
        Card(c, m, bx, y, bw, h1, T("Today", "Hoje"), s.Streak > 1 ? Pt ? $"{s.Streak} dias seguidos" : $"{s.Streak}-day streak" : s.TodaySessions == 1 ? T("1 session", "1 sessão") : $"{s.TodaySessions} {T("sessions", "sessões")}");
        (string v, string k)[] tiles =
        [
            (Tok(s.TodayTokens), "tokens"),
            (Dur(s.TodayActive), T("active", "ativo")),
            (s.TodayFiles.ToString(), s.TodayFiles == 1 ? T("file edited", "arquivo") : T("files edited", "arquivos")),
            (s.TodayCommands.ToString(), s.TodayCommands == 1 ? T("command", "comando") : T("commands", "comandos")),
        ];
        float tw = (bw - 32) / tiles.Length;
        for (int i = 0; i < tiles.Length; i++)
        {
            c.Text(tiles[i].v, bx + 16 + i * tw, y + 40, 18, White, FontWeight.SemiBold, 0, tw - 4);
            c.Text(tiles[i].k, bx + 16 + i * tw, y + 64, 11, Tertiary, FontWeight.SemiBold, 0, tw - 4);
        }
        // hour by hour
        float cx0 = bx + 16, cw = bw - 32, cy = y + 92, chH = 34, slot = cw / 24;
        long max = Math.Max(1, s.Hours.Max());
        int nowH = DateTime.Now.Hour;
        for (int hr = 0; hr < 24; hr++)
        {
            float v = s.Hours[hr] / (float)max, bh = MathF.Max(2, chH * v * grow);
            var col = hr == nowH ? Rgba(Blue) : hr < nowH ? WhiteA(s.Hours[hr] > 0 ? 0.42f : 0.1f) : WhiteA(0.06f);
            c.Round(cx0 + hr * slot + 1, cy + chH - bh, slot - 3, bh, MathF.Min(2.5f, (slot - 3) / 2), col);
        }
        foreach (int hr in new[] { 0, 6, 12, 18 })
            c.Text(Pt ? $"{hr}h" : hr == 0 ? "12am" : hr == 12 ? "12pm" : hr < 12 ? $"{hr}am" : $"{hr - 12}pm", cx0 + hr * slot, cy + chH + 3, 9.5f, Tertiary);

        // ---- projects today
        float y2 = y + h1 + pad, h2 = h - h1 - pad, cw2 = (w - pad) / 2;
        Card(c, m, x, y2, cw2, h2, T("Projects", "Projetos"), T("today", "hoje"));
        if (s.Projects.Count == 0) c.Text(T("No Claude activity yet today", "Nenhuma atividade do Claude hoje"), x + 16, y2 + 50, 12.5f, Tertiary);
        long pmax = s.Projects.Count > 0 ? s.Projects[0].Tokens : 1;
        var live = m.Team.Live.ToList();
        for (int i = 0; i < Math.Min(4, s.Projects.Count); i++)
        {
            var (name, tokens) = s.Projects[i];
            float py = y2 + 44 + i * 28;
            var agent = live.FirstOrDefault(a => a.Cwd.Contains(name, StringComparison.OrdinalIgnoreCase));
            uint col = agent?.Color ?? ProjectColors[i % ProjectColors.Length];
            c.Circle(x + 22, py + 8, 4.5f, Rgba(col));
            c.Text(name, x + 34, py, 12.5f, White, FontWeight.SemiBold, 0, 120);
            float barX = x + 162, barW = cw2 - 162 - 62;
            c.Round(barX, py + 6, barW, 5, 2.5f, WhiteA(0.1f));
            c.Round(barX, py + 6, MathF.Max(5, barW * (tokens / (float)pmax) * grow), 5, 2.5f, Rgba(col));
            c.Text(Tok(tokens), x + cw2 - 16, py, 12, Secondary, FontWeight.SemiBold, 1f);
        }

        // ---- this week
        float dx = x + cw2 + pad;
        Card(c, m, dx, y2, cw2, h2, T("This week", "Esta semana"), $"{Tok(s.Days.Sum())} tokens");
        long dmax = Math.Max(1, s.Days.Max());
        float dslot = (cw2 - 32) / 7, dTop = y2 + 44, dH = 62;
        for (int d = 0; d < 7; d++)
        {
            var day = DateTime.Now.Date.AddDays(d - 6);
            float v = s.Days[d] / (float)dmax, bh = MathF.Max(3, dH * v * grow);
            float bxd = dx + 16 + d * dslot + dslot * 0.2f, bwd = dslot * 0.6f;
            c.Round(bxd, dTop + dH - bh, bwd, bh, MathF.Min(5, bwd / 2), d == 6 ? Rgba(Blue) : WhiteA(s.Days[d] > 0 ? 0.32f : 0.08f));
            c.Text(Day(day)[..1].ToUpperInvariant(), bxd + bwd / 2, dTop + dH + 4, 10.5f, d == 6 ? White : Tertiary, FontWeight.SemiBold, 0.5f);
        }
        long total = s.Models.Sum(mm => mm.Tokens);
        if (total > 0)
            c.Text(string.Join("  ·  ", s.Models.Take(3).Select(mm => $"{mm.Model} {mm.Tokens * 100 / total}%")), dx + 16, y2 + h2 - 26, 11.5f, Secondary, FontWeight.SemiBold, 0, cw2 - 32);
    }

}
