using Vortice.DirectWrite;
using Island.Lab.Render;
using static Island.Lab.Render.Canvas;

namespace Island.Lab.Island;

/// <summary>The dashboard's header: Bloub, its pages, and your team (the way back to the agents).</summary>
public static partial class Scenes
{
    const float TabsLeft = 78, TabY = 18, TabH = 28, TabGap = 4;

    /// <summary>Where the team of mini Bloubs docks in the dashboard header (relative to the island's left edge).</summary>
    public static (float Left, float Right, int Shown) TeamDock(IslandModel m, float w)
    {
        int n = Math.Min(m.Team.Count, 5);
        float right = w - 22;
        return (right - (n > 0 ? 18 + n * 16 : 82), right, n);
    }

    static void Header(Canvas c, IslandModel m, float x0, float y0, float w)
    {
        if (m.Hit("bloub", x0 + 18, y0 + 12, 44, 40)) c.Circle(x0 + 40, y0 + 32, 21, WhiteA(0.08f));

        // ---- right: your team (the mini Bloubs are drawn on top by the team itself)
        var (dl, dr, shown) = TeamDock(m, w);
        bool th = m.Hit("tabs:team", x0 + dl, y0 + 16, dr - dl, 32);
        c.Round(x0 + dl, y0 + 16, dr - dl, 32, 16, WhiteA(th ? 0.16f : 0.08f));
        if (m.Team.AnyNeeds)
        {
            float p = 0.5f + 0.5f * (float)Math.Sin(m.Clock * 5);
            c.StrokeRound(x0 + dl + 0.5f, y0 + 16.5f, dr - dl - 1, 31, 15.5f, 1.4f, WithA(Rgba(Orange), 0.45f + 0.45f * p));
        }
        if (shown == 0)
        {
            c.Icon('\uE716', x0 + dl + 20, y0 + 32, 12, WhiteA(0.55f));
            c.Text(T("Agents", "Agentes"), x0 + dl + 33, y0 + 23, 12.5f, WhiteA(0.55f), FontWeight.SemiBold);
        }
        if (th) Tooltip(c, m.Team.Count == 0 ? T("Your Claude agents", "Seus agentes do Claude") : m.Team.Summary, x0 + (dl + dr) / 2, y0 + 54);

        // ---- the pages, with a pill that glides to the open one
        float Width(TabDef d) => d.Id == "settings" ? 34 : c.Measure(d.Name, 13, FontWeight.SemiBold) + 24;
        float tx = TabsLeft;
        foreach (var def in TabBar.All)
        {
            float tw = Width(def);
            if (def.Id == m.Tabs.Selected)
            {
                if (!m.TabPillReady) { m.TabPillX.Snap(tx); m.TabPillW.Snap(tw); m.TabPillReady = true; }
                m.TabPillX.To(tx); m.TabPillW.To(tw);
            }
            tx += tw + TabGap;
        }
        c.Round(x0 + m.TabPillX.Value, y0 + TabY, m.TabPillW.Value, TabH, TabH / 2, WhiteA(0.14f));
        tx = TabsLeft;
        foreach (var def in TabBar.All)
        {
            float tw = Width(def);
            bool hover = m.Hit("tab:" + def.Id, x0 + tx, y0 + TabY, tw, TabH);
            if (def.Id == "settings") c.Icon('\uE713', x0 + tx + tw / 2, y0 + TabY + TabH / 2, 13.5f, def.Id == m.Tabs.Selected ? White : WhiteA(hover ? 0.75f : 0.42f));
            else c.Text(def.Name, x0 + tx + 12, y0 + TabY + 4, 13, def.Id == m.Tabs.Selected ? White : WhiteA(hover ? 0.75f : 0.42f), FontWeight.SemiBold);
            tx += tw + TabGap;
        }
    }

    static void Tooltip(Canvas c, string text, float cx, float y)
    {
        float tw = c.Measure(text, 11.5f, FontWeight.SemiBold) + 18;
        c.Round(cx - tw / 2, y, tw, 22, 11, Rgba(0x3A3A3C, 0.96f));
        c.Text(text, cx, y + 3.5f, 11.5f, White, FontWeight.SemiBold, 0.5f);
    }

    static string Since(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalSeconds < 45) return T("now", "agora");
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes}{T("m", " min")}";
        if (d.TotalHours < 24) return $"{(int)d.TotalHours}{T("h", " h")}";
        return d.TotalDays < 7 ? $"{(int)d.TotalDays}{T("d", " d")}" : MonthDay(t);
    }

    static string Bytes(double b) => b >= 1e9 ? Dec($"{b / 1e9:0.0} GB") : b >= 1e6 ? Dec($"{b / 1e6:0.0} MB") : b >= 1e3 ? $"{b / 1e3:0} KB" : $"{b:0} B";
}
