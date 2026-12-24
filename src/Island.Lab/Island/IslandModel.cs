using System.Numerics;
using Island.Lab.Motion;
using Island.Lab.Platform;
using Island.Lab.Render;

namespace Island.Lab.Island;

public enum Mode { Dormant, Alert, Full, Agents }
public enum AlertKind { Welcome, Info, Agent, Drop, File }

/// <summary>
/// Content of one state, cross-faded with blur + scale. Leaving layers fade out fast while the
/// shape springs; entering layers wait ~90 ms, then un-blur into place (Apple's choreography).
/// </summary>
public sealed class ContentLayer
{
    public readonly Mode Mode;
    public readonly Spring Opacity = new(0, SpringSpec.Content, 0.002f);
    public readonly Spring Blur = new(10, SpringSpec.Content, 0.02f);
    public readonly Spring Scale = new(0.88f, SpringSpec.Content, 0.0005f);
    public bool Leaving { get; private set; }

    public ContentLayer(Mode mode, float delay)
    {
        Mode = mode;
        Opacity.To(1, delay);
        Blur.To(0, delay);
        Scale.To(1, delay);
    }

    public void Leave(bool slow = false)
    {
        if (Leaving) return;
        Leaving = true;
        var fast = slow ? new SpringSpec(0.24f, 1f) : new SpringSpec(0.2f, 1f);
        Opacity.To(0, fast);
        Blur.To(8, fast);
        Scale.To(0.92f, fast);
    }

    public bool Dead => Leaving && Opacity.Value < 0.01f;

    public void Step(float dt) { Opacity.Step(dt); Blur.Step(dt); Scale.Step(dt); }
}

public sealed class IslandModel
{
    public const float CX = 400;
    public float Top => TopY.Value;

    public Mode Mode { get; private set; } = Mode.Dormant;
    public AlertKind Alert { get; private set; }
    Mode _beforeAlert = Mode.Dormant;

    public readonly Spring W = new(232, SpringSpec.Island, 0.05f);
    public readonly Spring H = new(36, SpringSpec.Island, 0.05f);
    public readonly Spring R = new(18, SpringSpec.Island, 0.05f);
    public readonly Spring Press = new(1, SpringSpec.Press, 0.0005f);
    public readonly Spring HoverGrow = new(0, SpringSpec.Bounce, 0.002f);
    public readonly Spring GlowR = new(1, SpringSpec.Gentle, 0.002f);
    public readonly Spring GlowG = new(1, SpringSpec.Gentle, 0.002f);
    public readonly Spring GlowB = new(1, SpringSpec.Gentle, 0.002f);
    public readonly Spring GlowA = new(0, SpringSpec.Gentle, 0.002f);
    public readonly Spring Visibility = new(1, SpringSpec.Content, 0.002f);
    public readonly Spring TopY = new(8, SpringSpec.Island, 0.01f);
    public readonly Spring Retract = new(0, SpringSpec.Content, 0.002f);

    /// <summary>Over a window's top edge the island folds into a line (ISLAND_RETRACT=0: it never does).</summary>
    static readonly bool RetractMode = Environment.GetEnvironmentVariable("ISLAND_RETRACT") != "0";
    /// <summary>A window's top edge is under the island (e.g. Chrome's tab strip).</summary>
    public bool WindowAtTop;
    public bool Retracted { get; private set; }
    float _retractHold;
    /// <summary>Leaving the island closes it almost immediately (just enough grace to not flicker on the edge).</summary>
    public const float LeaveGrace = 0.12f;

    /// <summary>While folded into the line, Bloub peeks out when the cursor comes near (and now and then by himself).</summary>
    public bool Peeking { get; private set; }
    /// <summary>Peek pill: Bloub and the whole team look out of the folded line.</summary>
    public const float PeekW = 132;
    float _peekCooldown;
    double _peekUntil = -1, _nextRandomPeek = 40;
    readonly Random _rng = new();

    // ---- Interaction: scenes register clickable regions while drawing; clicks/hover use them.
    public Vector2 Cursor;
    public bool HitsEnabled;
    readonly List<(System.Drawing.RectangleF r, string id)> _hits = new();
    public string? HoverHit { get; private set; }

    public void BeginHits() => _hits.Clear();

    /// <summary>Registers a clickable region; returns true when the cursor is over it (for hover styling).</summary>
    public bool Hit(string id, float x, float y, float w, float h)
    {
        if (!HitsEnabled) return false;
        var r = new System.Drawing.RectangleF(x, y, w, h);
        _hits.Add((r, id));
        return Hovered && r.Contains(Cursor.X, Cursor.Y);
    }

    /// <summary>Dev: presses the button on screen whose id starts with <paramref name="start"/>. False when there is none.</summary>
    public bool PressHit(string start)
    {
        int i = _hits.FindLastIndex(h => h.id.StartsWith(start, StringComparison.Ordinal));
        if (i >= 0) Act(_hits[i].id);
        return i >= 0;
    }

    public void EndHits()
    {
        HoverHit = null;
        if (!Hovered) return;
        for (int i = _hits.Count - 1; i >= 0; i--)
            if (_hits[i].r.Contains(Cursor.X, Cursor.Y)) { HoverHit = _hits[i].id; break; }
    }

    // ---- Workspace (Full) state
    /// <summary>The dashboard's pages (your usage, the Pocket).</summary>
    public readonly TabBar Tabs = new();
    /// <summary>What is playing on this PC.</summary>
    public readonly Music Music = new();
    /// <summary>The dev servers on localhost.</summary>
    public readonly Servers Servers = new();
    /// <summary>The moving parts of the Settings page.</summary>
    public readonly SettingsPage SettingsUi = new();
    public readonly Spring TabFade = new(1, SpringSpec.Content, 0.002f);
    public readonly Spring TabPillX = new(0, SpringSpec.Bounce, 0.05f);
    public readonly Spring TabPillW = new(0, SpringSpec.Bounce, 0.05f);
    public bool TabPillReady;
    public string Toast = "";
    public double ToastTime = -10;

    public void ShowToast(string text) { Toast = text; ToastTime = Clock; }

    // A toast that waits, then confirms (the Phantom beat, see Render/PhantomIcon): the wait line with three
    // waving dots, then the words cut to the result as the green check lands.
    public string CheckWait = "", CheckDone = "";
    public double CheckAt = -100, CheckGoAt = -1;   // when it appeared; when the hand-over started (< 0: still waiting)
    Func<(string Text, bool Ok)?>? _checkPoll;

    /// <summary>Shows the waiting toast; <paramref name="poll"/> is asked every frame and answers once the work is over.</summary>
    public void ShowCheck(string wait, Func<(string Text, bool Ok)?> poll)
    {
        CheckWait = wait; CheckDone = ""; CheckAt = Clock; CheckGoAt = -1; _checkPoll = poll;
        ToastTime = -10;
    }

    void StepCheck()
    {
        // (the wait line always shows for at least 0.6 s, as in the original, even when the answer is instant)
        if (_checkPoll == null || Clock - CheckAt < 0.6f || _checkPoll() is not { } r) return;
        _checkPoll = null;
        if (r.Ok) { CheckDone = r.Text; CheckGoAt = Clock; }
        else { CheckAt = -100; ShowToast(r.Text); }
    }

    public readonly Face Face = new();
    public readonly BloubHost Bloub = new();
    /// <summary>The Claude Code agents, embodied as a team of coloured Bloubs.</summary>
    public readonly AgentTeam Team = new();
    /// <summary>Your Claude Code usage (tokens, limit window, activity) from local transcripts.</summary>
    public readonly ClaudeUsage Usage = new();
    /// <summary>Your real 5-hour, weekly and Fable plan limits.</summary>
    public readonly ClaudeLimits Limits = new();
    int _fiveWarned, _weekWarned, _fableWarned;

    /// <summary>Banner when a limit passes 80% / 95% (once per level until it resets).</summary>
    void WatchLimits()
    {
        // Ajuste local: sem consulta automatica de limites (gastava cota do Claude); o clique no cartao continua.
        // Limits.Refresh(TimeSpan.FromMinutes(Mode == Mode.Full ? 2 : 10), Mode == Mode.Full ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(2));
        StepCheck();
        if (Mode == Mode.Dormant && !Hidden && !Welcoming && Updater.TakeNotice() is { } version)
            ShowInfo(Pt ? $"OpenIsland {version} está pronto" : $"OpenIsland {version} is ready", T("It installs by itself the next time the island closes", "Instala sozinho na próxima vez que a ilha fechar"));
        static int Level(float? u) => u >= 0.95f ? 2 : u >= 0.8f ? 1 : 0;
        int f = Level(Limits.FiveHour), w = Level(Limits.Week), fb = Level(Limits.Fable);
        if (f < _fiveWarned) _fiveWarned = f;
        if (w < _weekWarned) _weekWarned = w;
        if (fb < _fableWarned) _fableWarned = fb;
        if (Mode != Mode.Dormant || Welcoming) return;
        if (f > _fiveWarned)
        {
            _fiveWarned = f;
            ShowInfo(Pt ? $"Limite de 5 horas: {Limits.FiveHour * 100:0}% usado" : $"5-hour limit {Limits.FiveHour * 100:0}% used", Limits.FiveResets is { } t ? $"{T("Resets at", "Renova às")} {t:HH:mm}" : T("Pace yourself", "Vá com calma"));
        }
        else if (w > _weekWarned)
        {
            _weekWarned = w;
            ShowInfo(Pt ? $"Limite da semana: {Limits.Week * 100:0}% usado" : $"Weekly limit {Limits.Week * 100:0}% used", Limits.WeekResets is { } t ? $"{T("Resets", "Renova")} {Day(t)} {t:HH:mm}" : T("Pace yourself", "Vá com calma"));
        }
        else if (fb > _fableWarned)
        {
            _fableWarned = fb;
            ShowInfo(Pt ? $"Limite do Fable: {Limits.Fable * 100:0}% usado" : $"Fable limit {Limits.Fable * 100:0}% used", Limits.FableResets is { } t ? $"{T("Resets", "Renova")} {Day(t)} {t:HH:mm}" : T("Pace yourself", "Vá com calma"));
        }
    }
    /// <summary>Text box receiving the keyboard (the island takes focus while you type).</summary>
    public TextField? Focused { get; private set; }
    public void FocusField(TextField? f) { if (f != null) f.ChangedAt = Clock; Focused = f; }
    /// <summary>The island's window (clipboard owner).</summary>
    public nint Hwnd;
    /// <summary>Seconds since the user last hovered or clicked the island.</summary>
    public float IdleTime;
    public readonly List<ContentLayer> Layers = new();

    /// <summary>
    /// Seconds since the island started. A double: a float that only grows loses its small steps (at 36 hours it can no
    /// longer add one 144 Hz tick at all, and everything timed by it froze or stuttered: the island "lagged" after a day
    /// or two of running). Take differences from it first, then narrow to float.
    /// </summary>
    public double Clock;
    public float ModeTime;
    double _modeClock;   // (ModeTime, counted exactly: the pill can stay in one mode for days)
    public bool Hidden;
    public bool Hovered { get; private set; }

    (float W, float H, float R) _teamSize;
    float _hoverTime, _outTime, _alertTime;
    double _happyUntil = -1;
    bool _enteredThisMode;


    public IslandModel()
    {
        Layers.Add(new ContentLayer(Mode.Dormant, 0));
    }

    public (float W, float H, float R) Geometry(Mode m) => m switch
    {
        Mode.Dormant when Prefs.PillScale is var k => ((232 + (Pocket.Count > 0 ? Scenes.PocketBadgeW : 0) + (Music.InPill ? Scenes.MusicPillW : 0)) * k, 36 * k, 18 * k),   // (a little wider when he holds something: the count sits beside him)
        Mode.Agents => Team.Size,
        // (catching a file and showing what he caught are the same size, so he stays put while he swallows it)
        Mode.Alert when Alert == AlertKind.Drop => (460, 238, 54),
        Mode.Alert when Alert == AlertKind.File => (460, 308, 54),   // (it grows downwards for the buttons)
        Mode.Alert => (530, 80, 32),
        Mode.Full => (724, 404, 46),
        _ => (128, 34, 17),
    };

    public (float W, float H, float R) Live =>
        (W.Value * Press.Value + HoverGrow.Value * 8, H.Value * Press.Value + HoverGrow.Value * 2, R.Value);

    public string InfoTitle = "", InfoText = "";

    /// <summary>The Claude Code session a "needs you" / "done" banner is about.</summary>
    public Agent? AlertAgent;
    bool _alertNeeds;

    /// <summary>Banner about one of your Claude Code sessions — only while you're not already looking at the island.</summary>
    public void AgentAlert(Agent a, string title, string text)
    {
        bool quiet = Mode == Mode.Dormant || Mode == Mode.Alert && Alert is AlertKind.Agent or AlertKind.Info or AlertKind.Welcome;
        if (!quiet || Welcoming) return;
        InfoTitle = title; InfoText = text; AlertAgent = a; _alertNeeds = a.Status == AgentStatus.NeedsYou;
        ShowAlert(AlertKind.Agent);
    }

    /// <summary>
    /// A session has finished: he himself goes out to your pointer and tells you (<see cref="DoneFlight"/>); nothing opens
    /// in the island. The host takes him out (he leaves as himself and plays Finished at the pointer), and when he is back
    /// the island shows what finished, as it always did.
    /// </summary>
    public void ShowDone(Agent? a, string title, string text)
    {
        if (Welcoming || PendingFlight != null) return;
        if (Hidden) { Hidden = false; Visibility.To(1); }
        PendingFlight = (a, title, text);
    }

    /// <summary>He is ready to go out to your pointer: the host starts the stage.</summary>
    public (Agent? Agent, string Title, string Text)? PendingFlight;

    /// <summary>He is back from your pointer: the island catches him with a squish, its own Bloub takes over in a blink, and it shows what finished.</summary>
    public void DoneLanded(Agent? a, string title, string text)
    {
        Welcoming = false;
        Film.Out = false;
        Film.Stop();
        Face.Opacity.Snap(1);
        Press.Snap(0.86f); Press.To(1, SpringSpec.Bounce);
        Bloub.Squish.Snap(0.72f); Bloub.Squish.To(1, SpringSpec.Bounce);
        if (a != null) AgentAlert(a, title, text);
    }

    /// <summary>Opens the team widget, optionally focused on one session.</summary>
    public void OpenTeam(Agent? focus = null)
    {
        if (focus != null && !focus.Gone) Team.Focus(focus); else Team.SetView(TeamView.Grid);
        SetMode(Mode.Agents);
    }

    /// <summary>Opens the dashboard on one of its pages (see <see cref="TabBar.All"/>).</summary>
    public void OpenPage(string id)
    {
        Tabs.Select(this, id);
        SetMode(Mode.Full);
    }

    public void ShowInfo(string title, string text)
    {
        InfoTitle = title; InfoText = text;
        ShowAlert(AlertKind.Info);
    }

    public static readonly SpringSpec Collapse = new(0.52f, 0.94f);

    /// <summary>The full-screen welcome is playing: Bloub is out there, not in the island yet.</summary>
    public bool Welcoming;

    DateTime _lastDone;

    readonly List<(Agent Agent, string Title, string Text, DateTime At)> _doneQueue = new();

    /// <summary>
    /// A session is done: Bloub flies out to tell you. It waits in a queue while you're using the island,
    /// a game is fullscreen, or he's already out — and plays as soon as you're back (within 10 minutes).
    /// </summary>
    public void Celebrate(Agent a, string title, string text)
    {
        if (!Prefs.Announce) return;
        _doneQueue.RemoveAll(q => q.Agent == a);
        _doneQueue.Add((a, title, text, DateTime.Now));
        Diag.Log($"done queued: {a.Name} (mode={Mode} hovered={Hovered} hidden={Hidden})");
    }

    /// <summary>Hands the next queued "done" to the host when the moment is right.</summary>
    void DeliverDone()
    {
        _doneQueue.RemoveAll(q => q.Agent.Gone || (DateTime.Now - q.At).TotalMinutes > 10);
        if (_doneQueue.Count == 0 || PendingFlight != null || Welcoming || Hidden) return;
        bool quiet = Mode == Mode.Dormant && !Hovered && _outTime > 0.6f;
        if (!quiet || (DateTime.Now - _lastDone).TotalSeconds < 5) return;
        var (a, title, text, _) = _doneQueue[0];
        _doneQueue.RemoveAt(0);
        _lastDone = DateTime.Now;
        // he goes out to your pointer with the film's Finished look and says it in a bubble
        ShowDone(a, title, text);
        Diag.Log($"done: he goes out to the pointer for {a.Name}");
    }

    /// <summary>The states from the reference film, played in the island: the Greeting when he arrives, the file when one is dropped on him.</summary>
    public readonly OrbFilm Film = new();
    (OrbFilm.Clip Clip, double At)? _filmDue;
    bool _filmBlinked;
    /// <summary>A film state is about to start (the island is opening for it).</summary>
    public bool FilmPending => _filmDue != null;
    /// <summary>A mouse button went down outside the island and is still held: something is being dragged over it (hovering then opens nothing).</summary>
    public bool DragOver;
    /// <summary>The left mouse button is down (wherever it went down).</summary>
    public bool ButtonHeld;

    // ---- giving Bloub a file (see Platform/DragDrop, Pocket, Scenes.Drop)

    /// <summary>Everything he holds for you.</summary>
    public readonly Pocket Pocket = new();
    /// <summary>What hangs over the island right now (he shows its name while his slot is open).</summary>
    public List<PocketItem> Hovering = new();
    /// <summary>What was just dropped: the row with its name and the things to do with it.</summary>
    public List<PocketItem> Dropped = new();
    /// <summary>The word that confirms what you just did with it ("Path copied"), and when.</summary>
    public (string Text, double At)? RowNote;
    /// <summary>When the row's words appeared (its buttons pop in after it).</summary>
    public double DroppedShownAt = -100;
    /// <summary>Something is being dragged over the island and it said yes to it.</summary>
    public bool Catching { get; private set; }
    double _rowCloseAt = -1;
    bool _mustLeave;
    (DropPayload What, double At)? _previewDrop;

    /// <summary>Something dragged just came over the island. False: he doesn't take it (nothing happens).</summary>
    public bool DragEntered(DropPayload p)
    {
        if (Welcoming || Hidden) return false;
        // an agent's console is open: the file is for that agent
        if (Mode == Mode.Agents && Team.View != TeamView.Grid && p.Files.Length > 0) { Team.DropHover = true; Catching = true; return true; }
        var items = Pocket.Take(p, keep: false);
        if (items.Count == 0) return false;
        Hovering = items;
        Catching = true;
        if (Mode != Mode.Alert || Alert != AlertKind.Drop) ShowAlert(AlertKind.Drop);
        _beforeAlert = Mode.Dormant;   // (afterwards he goes back to resting, not to whatever was open)
        if (!Film.Waiting) { _filmDue = (OrbFilm.Clip.Slot, Clock + 0.1f); _filmBlinked = false; }
        return true;
    }

    /// <summary>It was taken away again: the slot closes.</summary>
    public void DragLeft()
    {
        Catching = false; Team.DropHover = false;
        if (Mode != Mode.Alert || Alert != AlertKind.Drop) return;
        _filmDue = null;
        Film.CloseSlot();
        SetMode(Mode.Dormant);
    }

    /// <summary>It was let go over the island, at <paramref name="at"/> (null: nowhere in particular, as in a preview).</summary>
    public void DropLanded(DropPayload p, Vector2? at)
    {
        Catching = false;
        if (Team.DropHover) { Team.DropHover = false; Team.Attach(this, p.Files); return; }
        var items = Pocket.Take(p);
        if (items.Count == 0) { DragLeft(); return; }
        if (Hidden) { Hidden = false; Visibility.To(1); }
        Dropped = items; RowNote = null; _rowCloseAt = -1; DroppedShownAt = -100;
        ShowAlert(AlertKind.File);
        _beforeAlert = Mode.Dormant;
        _filmDue = null;
        // the sheet flies in from where you let go (in his radii, from his centre)
        float r = 11f * Face.Size.Value * Bloub.Squish.Value;
        Film.Drop(at is { } c && r > 1 ? (c - new Vector2(Face.X, Face.Y)) / r : null);
        Diag.Log($"dropped {items.Count} item(s): {string.Join(", ", items.Select(i => i.Kind))}");
    }

    /// <summary>One of the row's buttons.</summary>
    void RowAct(string action)
    {
        if (action == "more")
        {
            // the whole board for this file, in the Pocket
            if (Dropped.FirstOrDefault(i => !i.Demo) is { } d) Pocket.Selected = d.Key;
            OpenPage("pocket");
            return;
        }
        if (action == "forget")
        {
            Pocket.Forget(Dropped);
            RowNote = (T("Forgotten", "Esquecido"), Clock); _rowCloseAt = Clock + 1.0f;
            return;
        }
        if (Pocket.Run(this, Dropped, action) is { } note) { RowNote = (note, Clock); _rowCloseAt = Clock + 1.25f; }
    }

    /// <summary>Dev (<c>ISLAND_DEMO=file</c>): as if <paramref name="path"/> were held over him for a second, then let go.</summary>
    public void FileDropped(string path)
    {
        if (Welcoming) return;
        if (Hidden) { Hidden = false; Visibility.To(1); }
        var p = new DropPayload([path], null);
        if (DragEntered(p)) _previewDrop = (p, Clock + 1.0f);
    }

    void StepDrop()
    {
        if (_previewDrop is { } pd && Clock >= pd.At) { _previewDrop = null; DropLanded(pd.What, null); }
        if (Mode != Mode.Alert) return;
        // (a drag that ended without telling us, e.g. the window it came from closed)
        if (Alert == AlertKind.Drop && !Catching && _previewDrop == null && ModeTime > 0.3f) { Film.CloseSlot(); SetMode(Mode.Dormant); }
        if (Alert == AlertKind.File)
        {
            if (DroppedShownAt < 0 && (!Film.Active || Film.Now != OrbFilm.Clip.File || Film.TextIn > 0.05f)) DroppedShownAt = Clock;
            if (_rowCloseAt > 0 && Clock >= _rowCloseAt) { _rowCloseAt = -1; SetMode(Mode.Dormant); _mustLeave = Mode == Mode.Dormant; }
        }
    }

    /// <summary>Starts a film state once the island has opened for it, and stops it when the island moves on to something else.</summary>
    void StepFilm(float dt)
    {
        bool greet = Mode == Mode.Alert && Alert == AlertKind.Welcome, file = Mode == Mode.Alert && Alert == AlertKind.File;
        bool slot = Mode == Mode.Alert && Alert == AlertKind.Drop;
        if (_filmDue is { } due)
        {
            // the hand-over hides in a blink: the island's Bloub shuts his eyes, the film's Bloub opens his
            if (!(due.Clip switch { OrbFilm.Clip.Greet => greet, OrbFilm.Clip.Slot => slot, _ => file })) _filmDue = null;
            else if (!_filmBlinked && Clock >= due.At - 0.1f) { _filmBlinked = true; Bloub.Engine.Blink(Clock); }
            else if (Clock >= due.At && !Film.Active) { _filmDue = null; Film.Play(due.Clip); }
        }
        // the hello is over: the welcome closes (the island's own Bloub is never shown in it; he takes over as it folds away)
        if (greet && !Hovered && Film.GreetedFor > 0) { SetMode(_beforeAlert == Mode.Alert ? Mode.Dormant : _beforeAlert); greet = false; }   // (no pause on his last pose)
        // (while he is out at your pointer the film goes on, whatever the island shows, until he lands)
        if (!Film.Out && (Film.Now == OrbFilm.Clip.Greet && !greet || Film.Now is OrbFilm.Clip.File or OrbFilm.Clip.Done && !file)) Film.Stop();
        if (Film.Now == OrbFilm.Clip.Slot && !slot) Film.CloseSlot();
        bool playing = Film.Active;
        Film.Step(dt);
        if (playing && !Film.Active) Bloub.Engine.Blink(Clock - 0.1);   // (…and back: the island's Bloub appears with his eyes shut, opening)
    }

    /// <summary>The welcome's Bloub just flew into the island: catch him with a squish and say hi.</summary>
    public void WelcomeLanded()
    {
        Welcoming = false;
        Face.Opacity.Snap(1);
        Press.Snap(0.84f); Press.To(1, SpringSpec.Bounce);
        Bloub.Squish.Snap(0.72f); Bloub.Squish.To(1, SpringSpec.Bounce);
        ShowAlert(AlertKind.Welcome);
        _filmDue = null;
        Film.Play(OrbFilm.Clip.Greet, hold: 0.7f);   // he lands in the hello's first pose, settles in his seat, and then it begins: nothing to cut between
    }

    bool WillRetract(Mode m) => !Welcoming && RetractMode && Prefs.Fold && WindowAtTop && !Hovered && m == Mode.Dormant && !Holding;

    /// <summary>An agent waits for you: the island stays out, in orange, until you answer (or put it away with a right click).</summary>
    bool Holding => Prefs.Keep && Team.Waiting;

    /// <summary>"Not now": a right click closes what is open and, on an alert or the pill, lets it fold until the next request.</summary>
    public void Dismiss()
    {
        if (Mode is Mode.Dormant or Mode.Alert) Team.Snooze();
        SetMode(Mode.Dormant);
    }

    /// <summary>The sound of an agent's news, if you turned it on (never over a game or a film in full screen).</summary>
    public void Chime(bool needs)
    {
        if (!Prefs.Sound || Hidden || Showcase.On) return;
        if (needs) Sounds.NeedsYou(); else Sounds.Done();
    }

    public void ShowAlert(AlertKind kind)
    {
        if (Mode != Mode.Alert) _beforeAlert = Mode;
        Alert = kind;
        _alertTime = 0;
        ForceMode(Mode.Alert);
    }

    public void SetMode(Mode m)
    {
        if (m == Mode) return;
        ForceMode(m);
    }

    /// <summary>You went somewhere else from here: it closes, and the cursor it closes under doesn't open it again.</summary>
    public void StepAside() { SetMode(Mode.Dormant); _mustLeave = true; }

    void ForceMode(Mode m)
    {
        Diag.Log($"mode {Mode} -> {m} willRetract={WillRetract(m)} windowAtTop={WindowAtTop} hovered={Hovered}");
        var (ow, oh, _) = Geometry(Mode);
        var old = Mode;
        Mode = m;
        ModeTime = 0; _modeClock = 0;
        _enteredThisMode = false;
        // back to the pill after he took a file: the count beside him pops up
        if (old == Mode.Alert && Alert == AlertKind.File && m == Mode.Dormant && Pocket.Count > 0) { Pocket.BadgePop.Snap(0.3f); Pocket.BadgePop.To(1); }
        // Going straight to the retracted line (e.g. leaving Full over Chrome) is ONE continuous motion.
        Retracted = WillRetract(m);
        Peeking = false;
        if (Retracted) _retractHold = 0;
        var (nw, nh, nr) = Retracted ? (160f, 5f, 60f) : Geometry(m);

        bool grow = nw * nh > ow * oh;
        bool bigCollapse = !grow && ow * oh > 3 * nw * nh;
        var spec = m == Mode.Alert ? SpringSpec.Bounce : grow ? SpringSpec.Island
                 : bigCollapse ? Collapse : SpringSpec.IslandSnappy;
        // Expanding: width leads, height follows ~30 ms later. Collapsing: content leaves first.
        float delay = grow ? 0f : 0.045f;
        W.To(nw, spec, delay);
        H.To(nh, spec, delay + (grow ? 0.03f : 0f));
        R.To(nr, spec, delay);

        foreach (var l in Layers) l.Leave(bigCollapse);
        Layers.Add(new ContentLayer(m, old == m ? 0.05f : 0.09f));

        Face.SetExpression(m == Mode.Alert ? Expression.Wide : Expression.Neutral);

        var (glow, a) = m switch
        {
            Mode.Alert when Alert == AlertKind.Drop => (0x4FA8E8u, 0.5f),
            Mode.Alert when Alert == AlertKind.Agent && _alertNeeds => (0xFF9F0Au, 0.42f),
            Mode.Alert => (Prefs.Accent, 0.32f),
            Mode.Full => (Prefs.Glow, 0.22f),
            Mode.Agents => (Prefs.Glow, 0.2f),
            _ => (0xFFFFFFu, 0f),
        };
        SetGlow(glow, a);
    }

    void SetGlow(uint rgb, float a)
    {
        var c = Canvas.Rgba(rgb);
        GlowR.To(c.R); GlowG.To(c.G); GlowB.To(c.B); GlowA.To(a);
    }

    public void Update(float dt, Vector2 cursor, bool inside)
    {
        if (!inside) _down = false;   // (a press that left the island is over)
        var pAll = Prof.Start();
        try { UpdateCore(dt, cursor, inside); }
        finally { Prof.Stop("update", pAll); }
    }

    void UpdateCore(float dt, Vector2 cursor, bool inside)
    {
        Clock += dt;
        _modeClock += dt; ModeTime = (float)_modeClock;
        Cursor = cursor;

        // Hover intent
        Hovered = inside && !Hidden;
        // (the team can open under a cursor that isn't on its final shape — e.g. clicking Bloub on the wide
        //  dashboard — so it only counts as "entered" once the cursor is on it after the morph)
        if (Hovered) { if (!DragOver) _hoverTime += dt; _outTime = 0; if (Mode != Mode.Agents || ModeTime > 0.4f) _enteredThisMode = true; IdleTime = 0; }
        else { _outTime += dt; _hoverTime = 0; IdleTime += dt; }
        // the file card just closed under the cursor: that is not a hover, the island waits until you come back
        if (_mustLeave) { if (!Hovered || Mode != Mode.Dormant) _mustLeave = false; else _hoverTime = 0; }
        // While you're typing into the island it stays open, wherever the cursor wanders.
        if (Focused != null && Mode is Mode.Agents or Mode.Full) _outTime = 0;
        if (Mode is not (Mode.Agents or Mode.Full)) Focused = null;

        HoverGrow.To(Hovered && Mode == Mode.Dormant ? 1 : 0);
        // Hover opens the island (short intent delay so passing over Chrome's tabs doesn't trigger it).
        // The whole pill opens your agents; only the count of what he holds (beside him) opens the Pocket, and the cover the music.
        if (Mode == Mode.Dormant && Prefs.OpenOnHover && _hoverTime > Prefs.HoverDelay + (Retracted || Peeking ? 0.1f : 0f)) OpenFromPill(cursor);
        else if (Mode == Mode.Alert && Alert is AlertKind.Welcome or AlertKind.Info && Prefs.OpenOnHover && _hoverTime > Prefs.HoverDelay) OpenTeam();
        else if (Mode == Mode.Alert && Alert == AlertKind.Agent && Prefs.OpenOnHover && _hoverTime > Prefs.HoverDelay) OpenTeam(AlertAgent);
        else if (Mode is Mode.Full or Mode.Agents && _enteredThisMode && _outTime > LeaveGrace) SetMode(Mode.Dormant);
        else if (Mode == Mode.Alert)
        {
            if (!Hovered) _alertTime += dt;
            float ttl = Alert switch
            {
                AlertKind.Welcome => 6f, AlertKind.Info => 3.2f, AlertKind.File => 6.5f, AlertKind.Drop => 600f,
                // (what needs you stays long enough to be read from across the room; then the orange pill goes on waiting)
                AlertKind.Agent => AlertAgent?.Status == AgentStatus.NeedsYou ? Prefs.Keep ? 20f : 8f : 4.5f,
                _ => 9f,
            };
            // (answered somewhere else: the notice has nothing left to say)
            if (Alert == AlertKind.Agent && _alertNeeds && AlertAgent?.Status != AgentStatus.NeedsYou) _alertTime = MathF.Max(_alertTime, ttl - 0.6f);
            if (_alertTime > ttl) { bool card = Alert == AlertKind.File; SetMode(_beforeAlert == Mode.Alert ? Mode.Dormant : _beforeAlert); _mustLeave = card && Mode == Mode.Dormant; }
        }

        if (Mode == Mode.Dormant && !Retracted && !Peeking && Geometry(Mode.Dormant) is var pill && (W.Target != pill.W || H.Target != pill.H)) { W.To(pill.W, SpringSpec.Bounce); H.To(pill.H, SpringSpec.Bounce); R.To(pill.R, SpringSpec.Bounce); }
        // The team widget resizes between its views (grid / agent console).
        if (Mode == Mode.Agents && !Retracted)
        {
            var size = Team.Size;
            // (a view chosen in the same instant the widget opened, e.g. a banner's agent, still gets its own size)
            if (size != _teamSize && (ModeTime > 0.05f || W.Target != size.W || H.Target != size.H)) { W.To(size.W, SpringSpec.Island); H.To(size.H, SpringSpec.Island, 0.03f); R.To(size.R, SpringSpec.Island); }
            _teamSize = size;
        }

        // Auto-retract: with a window under the island, base states shrink into a thin line at the
        // screen edge. Hovering the line (or any alert/expanded state) brings Bloub back out.
        if (Hovered) { _retractHold = LeaveGrace; _peekCooldown = 2.5f; } else { _retractHold -= dt; _peekCooldown -= dt; }
        bool shouldRetract = _retractHold <= 0 && WillRetract(Mode);
        if (shouldRetract != Retracted)
        {
            Retracted = shouldRetract;
            Diag.Log($"retracted={Retracted} mode={Mode} windowAtTop={WindowAtTop}");
            if (Retracted)
            {
                W.To(160, Collapse, 0.05f);
                H.To(5, Collapse, 0.05f);
                R.To(60f, Collapse, 0.05f);
            }
            else
            {
                Peeking = false;
                var (gw, gh, gr) = Geometry(Mode);
                W.To(gw, SpringSpec.Bounce); H.To(gh, SpringSpec.Bounce, 0.03f); R.To(gr, SpringSpec.Bounce);
            }
        }
        // Peek: the line swells into a small pill and Bloub looks out at the cursor.
        // (He no longer swells when the mouse merely comes near: the pill grew under the cursor and counted as
        // touching him. He still looks out by himself now and then, but not while the mouse is right there.)
        bool nearTop = cursor.Y < 90 && MathF.Abs(cursor.X - CX) < PeekW;
        if (Retracted && Clock > _nextRandomPeek)
        {
            if (!nearTop) _peekUntil = Clock + 2.6f;
            _nextRandomPeek = Clock + 45 + (float)_rng.NextDouble() * 45;
        }
        bool wantPeek = Retracted && _peekCooldown <= 0 && Clock < _peekUntil;
        if (wantPeek != Peeking)
        {
            Peeking = wantPeek;
            Diag.Log($"peek={Peeking} cursor={cursor} retracted={Retracted}");
            if (Peeking) { W.To(PeekW, SpringSpec.Bounce); H.To(30, SpringSpec.Bounce); R.To(60, SpringSpec.Bounce); }
            else if (Retracted) { W.To(160, Collapse); H.To(5, Collapse); R.To(60, Collapse); }
        }

        // Folding fades content out gently; popping out must reveal it quickly so it never lags the shape.
        if (Retracted) Retract.To(1, SpringSpec.Content); else Retract.To(0, new SpringSpec(0.16f, 1f));
        TopY.To(Retracted ? 0 : 8);

        if (_happyUntil > 0 && Clock > _happyUntil) { _happyUntil = -1; Face.SetExpression(Expression.Neutral); }

        // Face anchor follows the live shape (springs give it a slight secondary lag).
        var (w, h, _) = Live;
        float left = CX - w / 2;
        var (ax, ay, s) = Peeking ? (left + 18, Top + h / 2, 0.82f) : Mode switch
        {
            Mode.Dormant => (left + 21 * Prefs.PillScale, Top + h / 2, (1f + 0.08f * HoverGrow.Value) * Prefs.PillScale),
            Mode.Agents => (left + AgentTeam.HeadX, Top + AgentTeam.HeadY, 0.95f),
            // holding a file over him, and just after: he is big, in the middle of the card
            Mode.Alert when Alert is AlertKind.Drop or AlertKind.File => (CX, Top + Scenes.DropFaceY, Scenes.DropFaceR / 11f),
            Mode.Alert => (left + 42, Top + h / 2, 1.5f),
            Mode.Full => (left + 40, Top + 32, 1.3f),
            _ => (CX, Top + h / 2, 1f),
        };
        Face.X.To(ax); Face.Y.To(ay); Face.Size.To(s);
        if (Hidden || Welcoming || (Retracted && !Peeking)) Face.Opacity.To(0, new SpringSpec(0.12f, 1f)); else Face.Opacity.To(1, new SpringSpec(0.2f, 1f));

        if (Hovered || Vector2.Distance(cursor, new(CX, Top)) < 420) Face.Look(cursor, dt);
        else Face.Look(null, dt);
        if (Hovered && Mode == Mode.Dormant && _happyUntil < 0) Face.Wide.To(1);
        else if (Mode == Mode.Dormant && _happyUntil < 0) Face.Wide.To(0);

        foreach (var sp in _springs ??= [W, H, R, Press, HoverGrow, GlowR, GlowG, GlowB, GlowA, Visibility, TopY, Retract, TabFade, TabPillX, TabPillW]) sp.Step(dt);
        // The team colours the glow: orange when an agent needs you, the focused agent's status colour in the widget.
        if (Mode == Mode.Dormant) SetGlow(Team.AnyNeeds ? 0xFF9F0Au : 0xFFFFFFu, !Team.AnyNeeds ? 0f : Holding ? 0.5f : 0.3f);   // (folded, the line itself turns orange)
        // waiting for a file the light under the island breathes; once he has it, it turns green
        else if (Mode == Mode.Alert && Alert == AlertKind.Drop) SetGlow(0x4FA8E8u, 0.46f + 0.14f * (float)Math.Sin(Clock * 3.4f));
        else if (Mode == Mode.Alert && Alert == AlertKind.File && DroppedShownAt > 0) SetGlow(RowNote != null || Dropped.Count > 0 ? 0x30D158u : Prefs.Accent, 0.3f);
        else if (Mode == Mode.Agents)
            SetGlow(Team.View == TeamView.Focus && Team.Selected != null ? Team.Selected.StatusColor : Prefs.Glow, Team.View == TeamView.Focus ? 0.34f : 0.2f);
        else if (Mode == Mode.Full) SetGlow(Prefs.Glow, 0.22f);
        Face.Step(dt);
        var p = Prof.Start();
        Team.Update(this, dt);
        Prof.Stop("upd team", p); p = Prof.Start();
        WatchLimits();
        DeliverDone();
        Bloub.Update(Clock, this, new Vector2(Face.X, Face.Y));
        Pocket.Update(this, dt);
        Music.Update(this, dt);
        SettingsUi.Step(dt);
        Tabs.Update(this);
        Servers.Update(this, dt);
        StepDrop();
        StepFilm(dt);
        Prof.Stop("upd bloub+limits", p);
        foreach (var l in Layers) l.Step(dt);
        Layers.RemoveAll(l => l.Dead);
    }

    Spring[]? _springs;

    /// <summary>The cursor is on the count beside Bloub in the pill.</summary>
    bool OnPocketBadge(Vector2 p) => Pocket.Count > 0 && !Retracted && !Peeking && (p.X - (CX - Live.W / 2)) / Prefs.PillScale is > 33 and var x && x < (Music.InPill ? 64 : 72);

    /// <summary>The cursor is on the cover or its wave in the pill.</summary>
    bool OnMusicBadge(Vector2 p)
    {
        float x = (p.X - (CX - Live.W / 2)) / Prefs.PillScale - 35 - (Pocket.Count > 0 ? Scenes.PocketBadgeW : 0);
        return Music.InPill && !Retracted && !Peeking && x is > 0 and < Scenes.MusicPillW;
    }

    /// <summary>What the pill opens: your agents, or the music while it plays if you chose so (an agent that needs you still comes first).</summary>
    void OpenFromPill(Vector2 p) { if (OnPocketBadge(p)) OpenPage("pocket"); else if (OnMusicBadge(p) || Prefs.MusicFirst && Music.Leads && !Team.AnyNeeds) OpenPage("music"); else OpenTeam(); }

    string? _downHit;
    bool _down;

    public void PressDown()
    {
        _down = true; _downHit = HoverHit;
        if (HoverHit is { } ph && (ph.StartsWith("pk:row:") || ph.StartsWith("pk:pre:")) && int.TryParse(ph[7..], out int pressKey)) Pocket.Press(this, pressKey);
        if (HoverHit == "bloub") Bloub.PressDown();
        else if (Geometry(Mode).H < 90) Press.To(0.96f, SpringSpec.Press);
    }

    public void PressUp() { Press.To(1, SpringSpec.Bounce); Bloub.PressUp(); Pocket.Release(); }

    /// <summary>Click at a point in DIPs (already known to be on the island).</summary>
    public void Click(Vector2 p)
    {
        IdleTime = 0;
        // a click is pressed and let go on the same thing: not a drag that ends here, nor a button that came under your finger
        bool same = _down && _downHit == HoverHit;
        _down = false; _downHit = null;
        if (!same) return;
        if (HoverHit is { } id) { Act(id); return; }
        switch (Mode)
        {
            case Mode.Dormant:
                // Clicking the idle island (or the retracted line) opens the island.
                Face.SetExpression(Expression.Happy);
                _happyUntil = Clock + 0.6f;
                OpenFromPill(p);
                break;
            case Mode.Alert when Alert == AlertKind.Agent:
                OpenTeam(AlertAgent);
                break;
            case Mode.Alert when Alert == AlertKind.Drop:
                break;   // (he is waiting for the file)
            case Mode.Alert:
                SetMode(_beforeAlert == Mode.Alert ? Mode.Dormant : _beforeAlert);
                break;
            case Mode.Full:
                FocusField(null);
                break; // stays open while you use it; collapses when the cursor leaves
        }
    }

    public void Act(string id)
    {
        var parts = id.Split(':');
        if (Mode == Mode.Full) FocusField(null);
        if (Team.Act(this, parts)) return;
        if (ActPocket(parts)) return;
        switch (parts[0])
        {
            case "tab":
                Tabs.Select(this, parts[1]);
                break;
            case "tabs":
                Bloub.React(Mascot.BloubState.Wink, Clock, 1.0, Mascot.BloubExpressionId.Heureux);
                OpenTeam();
                break;
            case "music" when parts[1] == "open":
                TabBar.Open("spotify:");
                ShowToast(T("Opening Spotify", "Abrindo o Spotify"));
                break;
            case "music":
                Music.Press(this, parts[1]);
                break;
            case "proj" when int.TryParse(parts[2], out int pi) && pi < Tabs.Projects.Count:
                if (Showcase.On) ShowToast(T("Showcase mode: nothing opens", "Modo de demonstração: nada abre"));
                else if (parts[1] == "editor") { Shell.OpenInEditor(Tabs.Projects[pi]); ShowToast(Pt ? $"Abrindo no {Shell.EditorName}" : $"Opening in {Shell.EditorName}"); }
                else { Shell.OpenFolder(Tabs.Projects[pi]); ShowToast(T("Opened the folder", "Pasta aberta")); }
                break;
            case "srv" when int.TryParse(parts[2], out int port) && Servers.List.FirstOrDefault(s => s.Port == port) is { } server:
                if (parts[1] == "stop") Servers.StopServer(this, server);
                else if (!server.Web) break;
                else if (Showcase.On) ShowToast(T("Showcase mode: nothing opens", "Modo de demonstração: nada abre"));
                else { TabBar.Open($"http://localhost:{port}"); ShowToast($"{T("Opening", "Abrindo")} localhost:{port}"); }
                break;
            case "set" when parts.Length > 2 && int.TryParse(parts[2], out int choice):
                if (parts[1] == "approve") ShowToast(Platform.Approvals.Switch(choice == 1));
                else Prefs.Set(parts[1], choice);
                break;
            case "part" when parts.Length > 1 && int.TryParse(parts[1], out int part):
                SettingsUi.Open(part);
                break;
            case "limits":
                Limits.Refresh(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
                ShowCheck(T("Checking your limits...", "Consultando seus limites..."), () => Limits.Probing ? null : Limits.Error is { } err ? (err, false) : (T("Limits updated", "Limites atualizados"), true));
                break;
            case "bloub":
                // Clicking Bloub takes you to your team of agents.
                Bloub.React(Mascot.BloubState.Wink, Clock, 1.0, Mascot.BloubExpressionId.Heureux);
                if (Mode == Mode.Agents) { Team.SetView(TeamView.Grid); FocusField(null); } else OpenTeam();
                break;
        }
    }

    /// <summary>Clicks on what he holds: the row after a drop ("dz:…"), the Pocket tab ("pk:…").</summary>
    bool ActPocket(string[] p)
    {
        switch (p[0])
        {
            case "dz" when p.Length > 1:
                RowAct(p[1] == "a" && p.Length > 2 ? p[2] : p[1]);
                return true;
            case "pk" when p.Length > 1:
            {
                if (p[1] == "clear") { Pocket.Clear(); ShowToast(T("Pocket emptied", "Bolso esvaziado")); Bloub.React(Mascot.BloubState.Idle, Clock, 0.95, Mascot.BloubExpressionId.Bof); return true; }
                if (p[1] == "do" && p.Length > 2)
                {
                    if (Pocket.Current is { } cur)
                    {
                        string? said = Pocket.Run(this, [cur], p[2]);
                        if (said != null) { ShowToast(said); Bloub.React(Mascot.BloubState.Wink, Clock, 1.2, Mascot.BloubExpressionId.Heureux); }
                    }
                    return true;
                }
                if (p.Length < 3 || !int.TryParse(p[2], out int key) || Pocket.Items.FirstOrDefault(i => i.Key == key) is not { } it) return true;
                switch (p[1])
                {
                    case "x": Pocket.Forget([it]); break;
                    case "row" or "pre" when it.Missing: ShowToast(T("That one was moved or deleted", "Esse foi movido ou apagado")); break;
                    // a click on the row opens it (a folder in Explorer, a link in the browser)
                    case "row" or "pre": if (Pocket.Run(this, [it], "open") is { } opened) { ShowToast(opened == Pocket.OpeningNote ? opened + " " + it.Name : opened); if (opened == Pocket.OpeningNote) Bloub.React(Mascot.BloubState.Comet, Clock, 1.6); } break;
                    case "a" when p.Length > 3:
                        if (Pocket.Run(this, [it], p[3]) is { } note) { ShowToast(note); Bloub.React(Mascot.BloubState.Wink, Clock, 1.2, Mascot.BloubExpressionId.Heureux); }
                        break;
                }
                return true;
            }
        }
        return false;
    }

}
