using Island.Lab.Motion;
using Island.Lab.Platform;

namespace Island.Lab.Island;

/// <summary>The music as the island shows it: what Windows says is playing, and a small wave that moves with it.</summary>
public sealed class Music : IDisposable
{
    readonly MediaControls _media = new();

    /// <summary>What is playing or paused; null when no player is open.</summary>
    public NowPlaying? Now { get; private set; }
    /// <summary>The cover is in the pill: while something plays, and a few seconds after a pause.</summary>
    public bool InPill { get; private set; }
    public readonly Spring Show = new(0, SpringSpec.Content, 0.004f);
    /// <summary>Decoration: Windows says what plays, not how loud each note is.</summary>
    public readonly float[] Bars = [0.15f, 0.15f, 0.15f, 0.15f];

    /// <summary>
    /// Spotify or YouTube is playing (or was, a few seconds ago). Windows names the program, not the site, so YouTube in
    /// a browser is any browser that plays something.
    /// </summary>
    public bool Leads { get; private set; }

    double _playedAt = -100, _barsAt, _pressedAt = -100;

    public void Update(IslandModel m, float dt)
    {
        // (a button just pressed shows at once; the player confirms it a moment later)
        if (m.Clock - _pressedAt > 0.6) Now = _media.Now;
        if (Now is { Playing: true }) _playedAt = m.Clock;
        InPill = Prefs.MusicInPill && Now != null && m.Clock - _playedAt < 4;
        Leads = Now is { App: "Spotify" or "YouTube" or "Chrome" or "Edge" or "Brave" or "Firefox" or "Opera" } && m.Clock - _playedAt < 4;
        Show.To(InPill ? 1 : 0);
        Show.Step(dt);

        // 20 steps a second: alive to the eye, and far fewer redraws than one per screen refresh
        if (Show.Value < 0.01f && m.Mode != Mode.Full || m.Clock - _barsAt < 0.05) return;
        _barsAt = m.Clock;
        for (int i = 0; i < Bars.Length; i++)
        {
            float to = Now is { Playing: true }
                ? 0.25f + 0.75f * MathF.Abs((float)(Math.Sin(m.Clock * (5.1 + i * 1.7) + i * 1.3) * Math.Sin(m.Clock * (2.3 + i * 0.6))))
                : 0.15f;
            Bars[i] = MathF.Abs(to - Bars[i]) < 0.01f ? to : Bars[i] + (to - Bars[i]) * 0.6f;
        }
    }

    /// <summary>Where the track is now, in seconds.</summary>
    public static float Position(NowPlaying n)
    {
        var p = n.Playing ? n.Position + (DateTime.UtcNow - n.At) : n.Position;
        return (float)Math.Clamp(p.TotalSeconds, 0, Math.Max(0, n.Length.TotalSeconds));
    }

    public void Press(IslandModel m, string button)
    {
        if (Now is not { } n) return;
        switch (button)
        {
            case "toggle":
                _media.Send(MediaCommand.Toggle);
                Now = n with { Playing = !n.Playing, Position = TimeSpan.FromSeconds(Position(n)), At = DateTime.UtcNow };
                _pressedAt = m.Clock;
                break;
            case "prev": _media.Send(MediaCommand.Previous); break;
            case "next": _media.Send(MediaCommand.Next); break;
        }
    }

    public void Dispose() => _media.Dispose();
}
