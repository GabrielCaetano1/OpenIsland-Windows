using System.Numerics;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Island.Lab.Platform;
using Island.Lab.Render;
using static Island.Lab.Render.Canvas;

namespace Island.Lab.Island;

/// <summary>The dashboard's list pages: your agents, your recent projects and your dev servers.</summary>
public static partial class Scenes
{
    static void Empty(Canvas c, float x, float y, float w, float h, char icon, string title, string sub)
    {
        c.Icon(icon, x + w / 2, y + h / 2 - 34, 26, WhiteA(0.3f));
        c.Text(title, x + w / 2, y + h / 2 - 6, 15, White, FontWeight.SemiBold, 0.5f);
        c.Text(sub, x + w / 2, y + h / 2 + 18, 12.5f, Tertiary, FontWeight.Regular, 0.5f);
    }

    static void PillButton(Canvas c, IslandModel m, string id, string label, float x, float y, float w, float h, uint? fill)
    {
        bool hover = m.Hit(id, x, y, w, h);
        var col = fill is { } f ? Rgba(f, hover ? 1f : 0.88f) : WhiteA(hover ? 0.22f : 0.14f);
        c.Round(x, y, w, h, h / 2, col);
        c.Text(label, x + w / 2, y + h / 2 - 9, 12.5f, White, FontWeight.SemiBold, 0.5f);
    }

    // ---------------------------------------------------------------- Agents

    static void Agents(Canvas c, IslandModel m, float x, float y, float w, float h)
    {
        var team = m.Team.Live.ToList();
        c.Text(team.Any(a => a.Source != null) ? T("Agents on this PC", "Agentes neste PC") : T("Claude Code sessions on this PC", "Sessões do Claude Code neste PC"), x + 4, y + 2, 13, Secondary, FontWeight.SemiBold);
        if (team.Count == 0)
        {
            c.Text(T("No sessions running — start claude in a terminal", "Nenhuma sessão rodando. Abra o claude em um terminal"), x + w / 2, y + h / 2 - 10, 14, Secondary, FontWeight.SemiBold, 0.5f);
            return;
        }
        float rowH = MathF.Min(62, (h - 30) / team.Count);
        for (int i = 0; i < team.Count; i++)
        {
            var ag = team[i];
            float ry = y + 28 + i * rowH, bh = rowH - 8;
            bool needs = ag.Status == AgentStatus.NeedsYou;
            bool hov = m.Hit($"ag:k{ag.Key}", x, ry, w - 110, bh);
            c.Round(x, ry, w, bh, MathF.Min(18, bh / 2), WhiteA(needs ? 0.11f : hov ? 0.09f : 0.06f));
            float pulse = ag.Status == AgentStatus.Working ? 0.55f + 0.45f * (float)Math.Sin(m.Clock * 5 + i) : 1f;
            c.Circle(x + 22, ry + bh / 2, 6, Canvas.WithA(Rgba(ag.Color), pulse));
            c.Text(ag.Name, x + 38, ry + bh / 2 - 18, 14, White, FontWeight.SemiBold, 0, 220);
            if (ag.Source != null) c.Text(ag.Source, x + 38 + MathF.Min(220, c.Measure(ag.Name, 14, FontWeight.SemiBold)) + 8, ry + bh / 2 - 16, 11.5f, Tertiary, FontWeight.SemiBold);
            c.Text(ag.Activity, x + 38, ry + bh / 2 + 2, 12, needs ? Rgba(Orange) : Secondary, maxWidth: w - 330);
            c.Text(ag.StatusText, x + w - 120, ry + bh / 2 - 9, 12, Rgba(ag.StatusColor), FontWeight.SemiBold, 1f);
            PillButton(c, m, $"ag:goto:k{ag.Key}", T("Open", "Abrir"), x + w - 96, ry + bh / 2 - 15, 80, 30, needs ? Blue : null);
        }
    }

    // ---------------------------------------------------------------- Projects

    static void ProjectsPanel(Canvas c, IslandModel m, float x, float y, float w, float h)
    {
        var list = m.Tabs.Projects;
        if (list.Count == 0) { Empty(c, x, y, w, h, '', T("No recent projects", "Nenhum projeto recente"), T("Projects you open with Claude Code show up here", "Os projetos que você abre com o Claude Code aparecem aqui")); return; }
        var live = m.Team.Live.ToList();
        float rowH = MathF.Min(54, h / list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            string path = list[i], name = Path.GetFileName(path.TrimEnd('\\', '/'));
            float ry = y + i * rowH, bh = rowH - 8;
            var agent = live.FirstOrDefault(a => string.Equals(a.Cwd.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            bool hov = m.Hit("proj:open:" + i, x, ry, w - 196, bh);
            c.Round(x, ry, w, bh, MathF.Min(16, bh / 2), WhiteA(hov ? 0.1f : 0.06f));
            uint col = agent?.Color ?? ProjectColors[(int)((uint)name.GetHashCode() % ProjectColors.Length)];
            c.Round(x + 12, ry + bh / 2 - 14, 28, 28, 9, Rgba(col, 0.22f));
            c.Icon('', x + 26, ry + bh / 2, 13, Rgba(col));
            c.Text(name, x + 52, ry + bh / 2 - 17, 14, White, FontWeight.SemiBold, 0, 240);
            string sub = path.Length > 46 ? "…" + path[^45..] : path;
            c.Text(sub, x + 52, ry + bh / 2 + 1, 11.5f, Tertiary, FontWeight.Regular, 0, w - 260);
            if (agent != null)
            {
                float nx = x + 60 + MathF.Min(240, c.Measure(name, 14, FontWeight.SemiBold));
                c.Circle(nx, ry + bh / 2 - 8, 3.5f, Rgba(agent.StatusColor));
                c.Text(agent.StatusText, nx + 8, ry + bh / 2 - 16, 11.5f, Rgba(agent.StatusColor), FontWeight.SemiBold);
            }
            float bx = x + w - 12;
            bx -= 84; PillButton(c, m, "proj:editor:" + i, Shell.EditorName == "Explorer" ? T("Open", "Abrir") : Shell.EditorName, bx, ry + bh / 2 - 14, 80, 28, null);
            bx -= 72; PillButton(c, m, "proj:folder:" + i, T("Folder", "Pasta"), bx, ry + bh / 2 - 14, 68, 28, null);
        }
    }

    // ---------------------------------------------------------------- Dev servers

    /// <summary>The renderer the agents' Bloubs are drawn with (set by the frame renderer).</summary>
    public static Mascot.BloubRenderer? Bloubs;

    static readonly Dictionary<string, uint> KindColors = new()
    {
        ["Vite"] = 0xA47BFF, ["Vite preview"] = 0xA47BFF, ["Storybook"] = 0xFF4785, ["Astro"] = 0xFF7A3D, ["Next.js"] = 0xE8E8EE,
        ["uvicorn"] = 0x2FBF98, ["Django / uvicorn"] = 0x2FBF98, ["Flask / dev server"] = 0x2FBF98, ["Angular"] = 0xFF4A6E,
        ["PostgreSQL"] = 0x5B9BFF, ["MySQL"] = 0x5B9BFF, ["MongoDB"] = 0x3FBF6F, ["Redis"] = 0xFF5A4E, ["Ollama"] = 0xF2F2F7,
    };

    static uint ServerColor(Servers.ServerItem s) => KindColors.TryGetValue(s.Kind, out var k) ? k : s.Process.ToLowerInvariant() switch
    {
        "node" or "bun" or "deno" => Green,
        "python" or "python3" or "pythonw" or "uvicorn" => 0xFFD60A,
        "dotnet" => 0x5E5CE6,
        "java" or "javaw" => Orange,
        _ => 0xFF6482,
    };

    /// <summary>The live agent behind a server's Claude session, if it's still around.</summary>
    static Agent? ServerOwner(IslandModel m, Servers.ServerItem s)
    {
        if (s.Session == null) return null;
        foreach (var a in m.Team.Agents) if (a.SessionId == s.Session && a.Name.Length > 0) return a;
        return null;
    }

    readonly record struct ServerGroup(Agent? Owner, List<Servers.ServerAnim> Items);
    static readonly List<ServerGroup> _groups = new();
    static readonly List<Servers.ServerAnim> _background = new();

    /// <summary>
    /// What's listening on localhost, grouped by the Claude session that started it: each session's Bloub with
    /// its servers beside it as tiles (Open and Stop show on hover), web servers no session started under
    /// "Other", and databases and other services as small chips on one "Background" line.
    /// </summary>
    static void ServersPanel(Canvas c, IslandModel m, float x, float y, float w, float h)
    {
        var tb = m.Servers;
        c.Text(T("Running on this PC", "Rodando neste PC"), x + 6, y + 2, 13, Secondary, FontWeight.SemiBold);
        if (!tb.Loaded) { Empty(c, x, y, w, h, '', T("Looking for servers…", "Procurando servidores…"), T("Checking what's listening on localhost", "Vendo o que está aberto no localhost")); return; }
        if (tb.Shown.Count == 0) { Empty(c, x, y, w, h, '', T("No dev servers running", "Nenhum servidor rodando"), T("Start one (npm run dev, uvicorn, dotnet run…) and it shows up here", "Inicie um (npm run dev, uvicorn, dotnet run…) e ele aparece aqui")); return; }

        // sessions in the order their first server appears, then "Other", then the background services
        _groups.Clear(); _background.Clear();
        int own = 0;
        foreach (var a in tb.Shown)
        {
            var owner = ServerOwner(m, a.Item);
            if (owner == null && !a.Item.Web) { _background.Add(a); continue; }
            if (owner != null && a.Show.Target > 0) own++;
            int g = _groups.FindIndex(x => x.Owner == owner);
            if (g < 0) { _groups.Add(new(owner, new())); g = _groups.Count - 1; }
            _groups[g].Items.Add(a);
        }
        int other = _groups.FindIndex(g => g.Owner == null);
        if (other >= 0 && other != _groups.Count - 1) { var o = _groups[other]; _groups.RemoveAt(other); _groups.Add(o); }
        c.Text(Pt ? $"{tb.List.Count} abertos  ·  {own} iniciados pelo Claude" : $"{tb.List.Count} listening  ·  {own} started by Claude", x + w - 6, y + 4, 11.5f, Tertiary, FontWeight.Regular, 1f);

        const float gap = 8, pad = 10, who = 128, tileH = 52, minTile = 150, maxTile = 250;
        float top = y + 26, bottom = y + h;
        float cy = top - tb.Scroll.Value;
        c.PushClip(x - 4, top - 4, w + 8, bottom - top + 8);

        foreach (var g in _groups)
        {
            float gs = 0;
            foreach (var a in g.Items) gs = MathF.Max(gs, a.Show.Value);
            gs = Math.Clamp(gs, 0, 1);
            int n = g.Items.Count;
            float area = w - pad * 2 - who - 12;
            int cols = Math.Clamp((int)((area + gap) / (minTile + gap)), 1, n);
            float tw = MathF.Min(maxTile, (area - gap * (cols - 1)) / cols);
            int rows = (n + cols - 1) / cols;
            float gh = pad * 2 + rows * tileH + (rows - 1) * gap;

            c.PushLayer(gs);
            c.Round(x, cy, w, gh, 22, WhiteA(0.055f));
            // who started them: the agent's own Bloub (it blinks and reacts like everywhere else), name and status
            float fy = cy + pad + tileH / 2;
            if (g.Owner is { } ag)
            {
                ServerBloub(c, m, ag, x + 12 + 15, fy, 15);
                var (status, sc) = ag.Status switch
                {
                    AgentStatus.Working => (T("working", "trabalhando"), Tertiary),
                    AgentStatus.NeedsYou => (T("needs you", "esperando você"), Rgba(Orange)),
                    AgentStatus.Done => (T("done", "terminou"), Rgba(Green, 0.85f)),
                    _ => (T("idle", "parado"), Tertiary),
                };
                c.Text(ag.Name, x + 51, fy - 17, 13, White, FontWeight.SemiBold, 0, who - 41);
                c.Text(status, x + 51, fy + 1, 11, sc);
            }
            else
            {
                c.Circle(x + 27, fy, 15, WhiteA(0.1f));
                c.Icon('', x + 27, fy, 13, Secondary);
                c.Text(T("Other", "Outros"), x + 51, fy - 17, 13, White, FontWeight.SemiBold);
                c.Text(T("not from Claude", "não são do Claude"), x + 51, fy + 1, 11, Tertiary, FontWeight.Regular, 0, who - 41);
            }

            for (int i = 0; i < n; i++)
            {
                var a = g.Items[i];
                a.Place(i % cols * (tw + gap), i / cols * (tileH + gap), tw);
                ServerTile(c, m, a, x + pad + who + 12 + a.X.Value, cy + pad + a.Y.Value, a.W.Value, tileH, top, bottom);
            }
            c.PopLayer();
            cy += (gh + gap) * gs;
        }

        if (_background.Count > 0)
        {
            float bx = x + 8, by = cy + 2;
            c.Icon('', bx + 7, by + 13, 13, WhiteA(0.35f));
            c.Text(T("Background", "Segundo plano"), bx + 20, by + 5, 12, Tertiary);
            bx += 20 + c.Measure(T("Background", "Segundo plano"), 12) + 10;
            foreach (var a in _background)
            {
                var s = a.Item;
                string port = $":{s.Port}";
                float kw = c.Measure(s.Kind, 12, FontWeight.Medium), pw = c.Measure(port, 12);
                float cw = 26 + kw + 4 + pw + 4 + 22 + 4 + StopChip * a.Confirm.Value;
                if (bx + cw > x + w - 4) { bx = x + 8 + 20 + c.Measure(T("Background", "Segundo plano"), 12) + 10; by += 32; }
                float op = Math.Clamp(a.Show.Value, 0, 1);
                c.PushLayer(op);
                c.Round(bx, by, cw, 26, 13, WhiteA(0.05f + 0.04f * a.Hover.Value));
                c.Circle(bx + 13, by + 13, 3, Rgba(ServerColor(s)));
                c.Text(s.Kind, bx + 22, by + 5, 12, WhiteA(0.7f), FontWeight.Medium);
                c.Text(port, bx + 22 + kw + 4, by + 5, 12, WhiteA(0.4f));
                StopButton(c, m, a, bx + cw - 25 - StopChip * a.Confirm.Value, by + 2, 22, top, bottom);
                c.PopLayer();
                bx += (cw + 6) * op;
            }
            cy = by + 26 + 8;
        }
        c.PopClip();
        tb.ScrollMax = MathF.Max(0, cy + tb.Scroll.Value - bottom);
    }

    /// <summary>One server: a live dot, its port, what it is and how long it has run; Open and Stop slide in on hover.</summary>
    static void ServerTile(Canvas c, IslandModel m, Servers.ServerAnim a, float x, float y, float w, float h, float top, float bottom)
    {
        var s = a.Item;
        float show = Math.Clamp(a.Show.Value, 0, 1), hv = Math.Clamp(a.Hover.Value, 0, 1);
        // springs in from a little smaller and eases out the same way
        var xf = c.Transform;
        float sc = 0.92f + 0.08f * a.Show.Value;
        c.Transform = Matrix3x2.CreateScale(sc, new Vector2(x + w / 2, y + h / 2)) * xf;
        c.PushLayer(show);
        if (Visible(y, h, top, bottom)) m.Hit("srv:row:" + s.Port, x, MathF.Max(y, top), w, MathF.Min(y + h, bottom) - MathF.Max(y, top));
        c.Round(x, y, w, h, 16, WhiteA(0.06f + 0.05f * hv));

        uint col = ServerColor(s);
        float pulse = 0.6f + 0.4f * (float)Math.Sin(m.Clock * 2.6f + s.Port);
        c.Circle(x + 15, y + h / 2, 3.5f + 2.5f * (1 - pulse), Rgba(col, 0.25f * pulse));
        c.Circle(x + 15, y + h / 2, 3.5f, Rgba(col, pulse));

        float acts = (s.Web ? 34 : 0) + 30 + StopTile * a.Confirm.Value;
        float room = w - 27 - 10 - acts * hv;
        float cw = c.Measure(":", 16, FontWeight.SemiBold);
        c.Text(":", x + 27, y + 7, 16, WhiteA(0.35f), FontWeight.SemiBold);
        c.Text(s.Port.ToString(), x + 27 + cw, y + 7, 16, White, FontWeight.SemiBold);
        string up = s.Started is { } at ? T("  ·  up ", "  ·  há ") + Since(at).Replace(T("now", "agora"), T("just now", "instantes")) : "";
        c.Text(s.Kind + up, x + 27, y + 29, 11.5f, Tertiary, FontWeight.Regular, 0, room);

        if (hv > 0.01f)
        {
            c.PushLayer(hv);
            float bx = x + w - 8 - acts + (1 - hv) * 6, by = y + h / 2 - 15;
            if (s.Web)
            {
                bool hot = hv > 0.5f && Visible(by, 30, top, bottom) && m.Hit("srv:open:" + s.Port, bx, by, 30, 30);
                c.Circle(bx + 15, by + 15, 15, hot ? Rgba(Blue) : WhiteA(0.1f));
                // ↗, drawn: the font's "open in new window" glyph reads as a box
                float ax = bx + 15.5f, ay = by + 14.5f;
                c.Line(ax - 3.5f, ay + 3.5f, ax + 3.5f, ay - 3.5f, 1.8f, White);
                c.Line(ax - 1.5f, ay - 3.5f, ax + 3.5f, ay - 3.5f, 1.8f, White);
                c.Line(ax + 3.5f, ay - 3.5f, ax + 3.5f, ay + 1.5f, 1.8f, White);
                bx += 34;
            }
            StopButton(c, m, a, bx, by, 30, top, bottom);
            c.PopLayer();
        }
        c.PopLayer();
        c.Transform = xf;
    }

    /// <summary>Stop: a round button (a stop square, or × on a chip) that widens into a red "Stop?" for the second click.</summary>
    static float StopTile => Pt ? 44 : 40;
    static float StopChip => Pt ? 38 : 34;

    static void StopButton(Canvas c, IslandModel m, Servers.ServerAnim a, float x, float y, float d, float top, float bottom)
    {
        float k = Math.Clamp(a.Confirm.Value, 0, 1.2f), extra = (d > 24 ? StopTile : StopChip) * a.Confirm.Value;
        float bw = d + extra;
        bool hot = Visible(y, d, top, bottom) && m.Hit("srv:stop:" + a.Item.Port, x, y, bw, d);
        var idle = d > 24 ? WhiteA(0.1f) : WhiteA(0);
        var fill = hot ? Rgba(Red, 0.28f) : idle;
        c.Round(x, y, bw, d, d / 2, Lerp(fill, Rgba(Red), MathF.Min(k, 1)));
        var ink = Lerp(hot ? Rgba(0xFF8A80) : WhiteA(0.85f), White, MathF.Min(k, 1));
        float cx = x + d / 2, cy = y + d / 2;
        if (d > 24) c.Round(cx - 4.5f, cy - 4.5f, 9, 9, 2.5f, ink);
        else
        {
            c.Line(cx - 3, cy - 3, cx + 3, cy + 3, 1.6f, ink);
            c.Line(cx + 3, cy - 3, cx - 3, cy + 3, 1.6f, ink);
        }
        if (k > 0.05f) c.Text(T("Stop?", "Parar?"), x + d - 3, y + d / 2 - 8.5f, 12, WhiteA(MathF.Min(k, 1)), FontWeight.SemiBold);
    }

    static Color4 Lerp(Color4 a, Color4 b, float t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);

    static bool Visible(float y, float h, float top, float bottom) => y + h > top + 2 && y < bottom - 2;

    static void ServerBloub(Canvas c, IslandModel m, Agent a, float cx, float cy, float r)
    {
        if (Bloubs is not { } br) return;
        var col = Rgba(a.Color);
        br.ShadeBottom = Lerp(col, new Color4(0, 0, 0, 1), 0.45f);
        br.ShadeHighlight = 0.42f;
        c.Bloub(br, a.Engine.Sample(m.Clock), new Vector2(cx, cy), r, col, 1);
        br.ShadeBottom = null;
        br.ShadeHighlight = 0.85f;
    }
}
