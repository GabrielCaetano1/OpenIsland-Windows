using Vortice.DirectWrite;
using Vortice.Mathematics;
using Island.Lab.Platform;
using Island.Lab.Render;
using static Island.Lab.Render.Canvas;

namespace Island.Lab.Island;

/// <summary>The music: the cover and a small wave in the pill, and its page.</summary>
public static partial class Scenes
{
    /// <summary>How much wider the pill is while something plays.</summary>
    public const float MusicPillW = 52;

    static void Cover(Canvas c, NowPlaying? n, float x, float y, float s, float r, float a = 1)
    {
        if (n?.Art is { } art && c.Image(art, x, y, s, s, r, a)) return;
        c.Round(x, y, s, s, r, WhiteA(0.1f * a));
        c.Icon('\uEC4F', x + s / 2, y + s / 2, MathF.Min(s * 0.5f, 56), WhiteA(0.5f * a));
    }

    static void Wave(Canvas c, Music music, uint color, float x, float cy, float maxH, float barW, float gap, float a = 1)
    {
        foreach (float v in music.Bars)
        {
            float bh = MathF.Max(barW, maxH * v);
            c.Round(x, cy - bh / 2, barW, bh, barW / 2, Rgba(color, a));
            x += barW + gap;
        }
    }

    /// <summary>Cover and wave in the pill, <paramref name="over"/> to the right of Bloub; returns the room they take.</summary>
    public static float MusicBadge(Canvas c, IslandModel m, float x0, float y0, float h, float over)
    {
        float a = Math.Clamp(m.Music.Show.Value, 0, 1);
        if (a < 0.01f) return 0;
        float x = x0 + 39 + over, cy = y0 + h / 2;
        Cover(c, m.Music.Now, x, cy - 10, 20, 5.5f, a);
        Wave(c, m.Music, m.Music.Now?.Accent ?? MediaControls.NoAccent, x + 26, cy, 14, 2.5f, 2, a);
        return MusicPillW * a;
    }

    static string Clock(float s) => s >= 3600 ? $"{(int)s / 3600}:{(int)s % 3600 / 60:00}:{(int)s % 60:00}" : $"{(int)s / 60}:{(int)s % 60:00}";

    static void MusicPage(Canvas c, IslandModel m, float x, float y, float w, float h)
    {
        if (m.Music.Now is not { } n)
        {
            Empty(c, x, y, w, h, '\uEC4F', T("Nothing playing", "Nada tocando"), T("Play something in Spotify, YouTube or any player and it shows up here", "Toque algo no Spotify, no YouTube ou em outro player e aparece aqui"));
            if (Shell.HasSpotify) PillButton(c, m, "music:open", T("Open Spotify", "Abrir o Spotify"), x + w / 2 - 62, y + h / 2 + 50, 124, 32, null);
            return;
        }
        const float art = 228;
        float ay = y + (h - art) / 2 - 6, tx = x + 14 + art + 34, tw = x + w - 16 - tx;
        Cover(c, n, x + 14, ay, art, 26);

        Wave(c, m.Music, n.Accent, tx, ay + 14, 14, 3, 2.6f);
        c.Text(n.App, tx + 30, ay + 5.5f, 12.5f, Secondary, FontWeight.SemiBold, 0, tw - 30);
        c.Text(n.Title, tx, ay + 34, 23, White, FontWeight.SemiBold, 0, tw);
        c.Text(n.Artist, tx, ay + 69, 15, Secondary, FontWeight.Regular, 0, tw);
        if (n.Album.Length > 0 && n.Album != n.Title) c.Text(n.Album, tx, ay + 92, 12.5f, Tertiary, FontWeight.Regular, 0, tw);

        float by = ay + 134;
        if (n.Length > TimeSpan.Zero)
        {
            float at = Music.Position(n), len = (float)n.Length.TotalSeconds;
            c.Round(tx, by, tw, 5, 2.5f, WhiteA(0.16f));
            c.Round(tx, by, MathF.Max(5, tw * at / len), 5, 2.5f, Rgba(n.Accent));
            c.Text(Clock(at), tx, by + 11, 11.5f, Secondary, FontWeight.SemiBold);
            c.Text("-" + Clock(len - at), tx + tw, by + 11, 11.5f, Secondary, FontWeight.SemiBold, 1f);
        }

        float cx = tx + tw / 2, cy = ay + 200;
        c.SkipGlyph(cx - 72, cy, 20, Pad("prev", cx - 72, 22, n.CanPrevious), false);
        var ink = Pad("toggle", cx, 27, true);
        if (n.Playing) c.PauseGlyph(cx, cy, 22, ink); else c.PlayGlyph(cx + 2, cy, 22, ink);
        c.SkipGlyph(cx + 72, cy, 20, Pad("next", cx + 72, 22, n.CanNext), true);

        // the round button under a glyph; gives the glyph's colour
        Color4 Pad(string id, float bx, float r, bool can)
        {
            bool hover = can && m.Hit("music:" + id, bx - r, cy - r, r * 2, r * 2);
            if (hover || id == "toggle") c.Circle(bx, cy, r, WhiteA(hover ? 0.2f : 0.1f));
            return WhiteA(can ? 1 : 0.28f);
        }
    }
}
