using System.Numerics;
using Island.Lab.Mascot;

namespace Island.Lab.Island;

/// <summary>
/// Bloub living in the island: picks the animation state + mood for what the island is doing,
/// drives cursor gaze, and supports short "reaction" overrides (wink on success, burst on done…).
/// </summary>
public sealed class BloubHost
{
    public readonly BloubEngine Engine = new(100, BloubState.Idle, BloubShapeId.Cercle, BloubExpressionId.Neutre);
    readonly BloubCursorTracker _tracker = new();

    BloubState? _reaction;
    BloubExpressionId? _reactionMood;
    double _reactionUntil;
    BloubState _current = BloubState.Idle;
    BloubExpressionId? _mood = BloubExpressionId.Neutre;
    double _lastStep;

    /// <summary>Press squish: multiplies Bloub's radius (springs back with a bounce).</summary>
    public readonly Motion.Spring Squish = new(1, Motion.SpringSpec.Bounce, 0.0005f);

    readonly Random _rng = new();
    double _nextFidget = 6;

    static readonly (BloubState s, BloubExpressionId? mood, double secs)[] Fidgets =
    [
        (BloubState.Wink, BloubExpressionId.Heureux, 1.6),
        (BloubState.Wide, BloubExpressionId.Curieux, 1.8),
        (BloubState.Idle, BloubExpressionId.Timide, 2.2),
        (BloubState.Idle, BloubExpressionId.Hilare, 1.6),
        (BloubState.Swirl, null, 1.3),
        (BloubState.Idle, BloubExpressionId.Mefiant, 1.8),
        (BloubState.Idle, BloubExpressionId.Fier, 2.0),
    ];

    public void PressDown() => Squish.To(0.86f, Motion.SpringSpec.Press);
    public void PressUp() => Squish.To(1, Motion.SpringSpec.Bounce);

    public BloubHost() => BloubEyeFit.Warm();

    /// <summary>A short reaction (e.g. a wink when an agent is done) that overrides the mode's state for a moment.</summary>
    public void React(BloubState state, double now, double seconds = 1.6, BloubExpressionId? mood = null)
    {
        _reaction = state;
        _reactionMood = mood;
        _reactionUntil = now + seconds;
    }

    public void Update(double now, IslandModel m, Vector2 center)
    {
        bool reacting = _reaction != null && now < _reactionUntil;
        if (!reacting) { _reaction = null; _reactionMood = null; }

        var (state, mood) = reacting ? (_reaction!.Value, _reactionMood) : Desired(m, now);

        // Hovering Bloub himself: wide-eyed curiosity (unless he is mid-reaction).
        if (!reacting && m.HoverHit == "bloub") (state, mood) = (BloubState.Wide, BloubExpressionId.Curieux);

        // Idle fidgets: every few seconds a small spontaneous gesture, so he never looks frozen.
        if (!reacting && state == BloubState.Idle && now >= _nextFidget)
        {
            var f = Fidgets[_rng.Next(Fidgets.Length)];
            React(f.s, now, f.secs, f.mood);
            _nextFidget = now + f.secs + 4 + _rng.NextDouble() * 6;
        }
        else if (state != BloubState.Idle && _nextFidget < now + 3) _nextFidget = now + 3;
        if (state != _current) { _current = state; Engine.SetState(state, now); }

        var wantMood = mood ?? BloubExpressionId.Neutre;
        if (wantMood != _mood) { _mood = wantMood; Engine.SetExpression(wantMood, now); }

        // Eyes follow the cursor when it is anywhere near the top of the screen.
        Vector2? delta = Vector2.Distance(m.Cursor, center) < 700 ? m.Cursor - center : null;
        _tracker.Update(Engine, now, delta, new Vector2(240, 150));
        Squish.Step((float)Math.Min(0.05, Math.Max(0, now - _lastStep)));
        _lastStep = now;
    }

    (BloubState, BloubExpressionId?) Desired(IslandModel m, double now) => m.Mode switch
    {
        Mode.Alert => m.Alert switch
        {
            AlertKind.Info => (BloubState.Notify, BloubExpressionId.Curieux),
            AlertKind.File or AlertKind.Drop => (BloubState.Idle, BloubExpressionId.Neutre),
            AlertKind.Agent => m.AlertAgent?.Status == AgentStatus.NeedsYou ? (BloubState.Exclaim, BloubExpressionId.Surpris) : (BloubState.Wink, BloubExpressionId.Heureux),
            _ => (BloubState.Wide, BloubExpressionId.Heureux),
        },
        Mode.Full or Mode.Agents => (BloubState.Idle, BloubExpressionId.Neutre),
        // Peeking out of the folded line: curious about the cursor.
        _ when m.Peeking => (BloubState.Idle, BloubExpressionId.Curieux),
        // Dormant: falls asleep after a while without attention; wakes curious on hover.
        _ => m.Hovered ? (BloubState.Idle, BloubExpressionId.Curieux)
           : m.IdleTime > 45 ? (BloubState.Sleep, BloubExpressionId.Somnolent)
           : (BloubState.Idle, BloubExpressionId.Neutre),
    };
}
