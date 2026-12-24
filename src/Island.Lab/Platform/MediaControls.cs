using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Island.Lab.Render;

namespace Island.Lab.Platform;

/// <summary>What is playing on this PC, as Windows knows it.</summary>
/// <param name="Length">Zero when the player does not say (a live stream).</param>
/// <param name="At">When <paramref name="Position"/> was true (UTC): while it plays, the position moves on from there.</param>
/// <param name="Art">The cover's key in <see cref="Images"/>, or null when there is none.</param>
public sealed record NowPlaying(string App, string Title, string Artist, string Album, bool Playing,
    TimeSpan Position, TimeSpan Length, DateTime At, bool CanPrevious, bool CanNext, string? Art, uint Accent);

public enum MediaCommand { Toggle, Previous, Next }

/// <summary>
/// The media controls Windows itself shows over the volume (GlobalSystemMediaTransportControls): Spotify, a browser
/// playing YouTube, any player that supports media keys. No account and no network: it only talks to Windows.
///
/// It is called through its COM interfaces directly (the slots below are the ones in Windows.Media.winmd), because the
/// .NET projection of the Windows SDK would add a large library to the island for these few calls. Everything runs on
/// one background thread, and the island only ever reads <see cref="Now"/>.
/// </summary>
public sealed unsafe class MediaControls : IDisposable
{
    public const uint NoAccent = 0xD8D8DE;

    volatile NowPlaying? _now;
    /// <summary>The latest look, or null when no player is open.</summary>
    public NowPlaying? Now => _now;

    readonly AutoResetEvent _wake = new(false);
    readonly ConcurrentQueue<MediaCommand> _commands = new();
    volatile bool _stop;

    public MediaControls() => new Thread(Run) { IsBackground = true, Name = "media" }.Start();

    /// <summary>Presses a button of the player that <see cref="Now"/> describes.</summary>
    public void Send(MediaCommand command) { _commands.Enqueue(command); _wake.Set(); }

    public void Dispose() { _stop = true; _wake.Set(); }

    // ================================================================ the background thread

    nint _manager;
    string _track = "";
    int _looks;             // looks since the track changed
    string? _art;
    uint _accent = NoAccent;
    TimeSpan _seenPosition;
    DateTime _seenAt;
    bool _complained;

    void Run()
    {
        RoInitialize(1 /* multithreaded */);
        while (!_stop)
        {
            try
            {
                if (_manager == 0) _manager = Manager();
                nint session = Session();
                try
                {
                    bool pressed = false;
                    while (_commands.TryDequeue(out var cmd))
                    {
                        if (session == 0) continue;
                        Await(Call(session, cmd switch { MediaCommand.Next => 16, MediaCommand.Previous => 17, _ => 20 }), result: false);
                        pressed = true;
                    }
                    if (pressed) Thread.Sleep(120);   // (the player needs a moment to say what it did)
                    _now = session == 0 ? null : Look(session);
                }
                finally { Release(session); }
                _complained = false;
            }
            catch (Exception ex)
            {
                // (a player that closes while we look; or the Windows service behind this restarted: ask for it again)
                if (!_complained) Diag.Log("media: " + ex.Message);
                _complained = true;
                _now = null;
                Release(_manager);
                _manager = 0;
            }
            _wake.WaitOne(1000);
        }
        Release(_manager);
    }

    static nint Manager()
    {
        const string cls = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
        Check(WindowsCreateString(cls, cls.Length, out nint name));
        try
        {
            var iid = new Guid("2050c4ee-11a0-57de-aed7-c97c70338245");
            Check(RoGetActivationFactory(name, iid, out nint statics));
            try { return Await(Call(statics, 6)); }
            finally { Release(statics); }
        }
        finally { WindowsDeleteString(name); }
    }

    /// <summary>The player to show: the one Windows calls current, unless it is silent and another one is playing.</summary>
    nint Session()
    {
        nint current = Call(_manager, 6);
        if (current != 0 && Playing(current)) return current;
        nint all = Call(_manager, 7);
        try
        {
            int n = CallInt(all, 7);
            for (int i = 0; i < n; i++)
            {
                nint s;
                Check(((delegate* unmanaged<nint, uint, nint*, int>)Slot(all, 6))(all, (uint)i, &s));
                if (s != 0 && Playing(s)) { Release(current); return s; }
                Release(s);
            }
        }
        finally { Release(all); }
        return current;
    }

    static bool Playing(nint session)
    {
        nint info = Call(session, 9);
        try { return CallInt(info, 7) == 4; }
        finally { Release(info); }
    }

    NowPlaying? Look(nint session)
    {
        string app = Text(session, 6);
        nint info = 0, controls = 0, time = 0, media = 0;
        try
        {
            info = Call(session, 9);
            bool playing = CallInt(info, 7) == 4;
            controls = Call(info, 6);
            bool next = CallBool(controls, 12), previous = CallBool(controls, 13);

            time = Call(session, 8);
            var start = TimeSpan.FromTicks(CallLong(time, 6));
            var length = TimeSpan.FromTicks(CallLong(time, 7)) - start;
            var position = TimeSpan.FromTicks(CallLong(time, 10)) - start;
            long at = CallLong(time, 11);

            media = Await(Call(session, 7));
            string title = Text(media, 6), artist = Text(media, 9), album = Text(media, 10);
            if (artist.Length == 0) artist = Text(media, 8);
            if (title.Length == 0 && artist.Length == 0) return null;

            string track = app + "\n" + title + "\n" + artist;
            if (track != _track) { _track = track; _looks = 0; _art = null; _accent = NoAccent; _seenAt = default; }

            // (some players never say when the position was read: then it was when it last changed)
            var now = DateTime.UtcNow;
            var stamp = at > 0 ? DateTime.FromFileTimeUtc(at) : default;
            if (now - stamp > TimeSpan.FromHours(12) || stamp > now)
            {
                if (position != _seenPosition || _seenAt == default || !playing) { _seenPosition = position; _seenAt = now; }
                stamp = _seenAt;
            }

            // The cover often arrives a moment after the title (until then a player may still give the last one's).
            if (_looks < 8 && (_art == null || _looks is 1 or 3)) Cover(media);
            _looks++;
            return new(AppName(app), title, artist, album, playing, position, length, stamp, previous, next, _art, _accent);
        }
        finally { Release(info); Release(controls); Release(time); Release(media); }
    }

    void Cover(nint media)
    {
        nint file = 0, stream = 0, raw = 0;
        try
        {
            file = Call(media, 15);
            if (file == 0) return;
            stream = Await(Call(file, 6));
            var iid = new Guid("0000000c-0000-0000-c000-000000000046"); // IStream
            Check(CreateStreamOverRandomAccessStream(stream, iid, out raw));
            using var all = new MemoryStream();
            var chunk = new byte[16384];
            fixed (byte* p = chunk)
                while (all.Length < 12_000_000)
                {
                    uint got = 0;
                    Check(((delegate* unmanaged<nint, byte*, uint, uint*, int>)Slot(raw, 3))(raw, p, 16384, &got));
                    if (got == 0) break;
                    all.Write(chunk, 0, (int)got);
                }
            var bytes = all.ToArray();
            if (bytes.Length == 0) return;
            string key = Images.Art + Convert.ToHexString(SHA1.HashData(bytes))[..16];
            if (key == _art || Images.PutArt(key, bytes) is not { } pic) return;
            _art = key;
            _accent = Accent(pic);
        }
        catch (Exception ex) { Diag.Log("cover: " + ex.Message); }
        finally { Release(raw); Release(stream); Release(file); }
    }

    /// <summary>The cover's own colour: its vivid pixels averaged, lifted so it reads on black.</summary>
    static uint Accent(Images.Pic pic)
    {
        double r = 0, g = 0, b = 0, sum = 0;
        int n = 0;
        for (int i = 0; i + 3 < pic.Px.Length; i += 4 * 7, n++)
        {
            double pb = pic.Px[i] / 255.0, pg = pic.Px[i + 1] / 255.0, pr = pic.Px[i + 2] / 255.0;
            double max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb));
            double k = (max - min) * (max - min) * max;
            r += pr * k; g += pg * k; b += pb * k; sum += k;
        }
        if (sum < n * 0.004) return NoAccent; // black and white
        double lift = 0.95 / Math.Max(r, Math.Max(g, b));
        // (a little white in it: a deep blue is bright by its number and dark to the eye)
        uint B(double v) => (uint)Math.Clamp((v * lift * 0.82 + 0.18) * 255, 0, 255);
        return B(r) << 16 | B(g) << 8 | B(b);
    }

    static readonly (string Part, string Name)[] Apps =
    [
        ("spotify", "Spotify"), ("youtube", "YouTube"), ("chrome", "Chrome"), ("msedge", "Edge"), ("brave", "Brave"), ("firefox", "Firefox"), ("308046B0AF4A39CB", "Firefox"),
        ("opera", "Opera"), ("vlc", "VLC"), ("ZuneMusic", "Media Player"), ("AppleMusic", "Apple Music"), ("deezer", "Deezer"),
    ];

    static string AppName(string id)
    {
        foreach (var (part, name) in Apps)
            if (id.Contains(part, StringComparison.OrdinalIgnoreCase)) return name;
        string s = id[(id.LastIndexOfAny(['!', '\\']) + 1)..];
        return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s[..^4] : s;
    }

    // ================================================================ COM by hand

    static void* Slot(nint obj, int slot) => (*(void***)obj)[slot];

    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    static void Release(nint obj) { if (obj != 0) Marshal.Release(obj); }

    /// <summary>A method that takes nothing and gives an object (possibly null).</summary>
    static nint Call(nint obj, int slot)
    {
        if (obj == 0) return 0;
        nint v = 0;
        Check(((delegate* unmanaged<nint, nint*, int>)Slot(obj, slot))(obj, &v));
        return v;
    }

    static int CallInt(nint obj, int slot)
    {
        if (obj == 0) return 0;
        int v = 0;
        Check(((delegate* unmanaged<nint, int*, int>)Slot(obj, slot))(obj, &v));
        return v;
    }

    static long CallLong(nint obj, int slot)
    {
        if (obj == 0) return 0;
        long v = 0;
        Check(((delegate* unmanaged<nint, long*, int>)Slot(obj, slot))(obj, &v));
        return v;
    }

    static bool CallBool(nint obj, int slot)
    {
        if (obj == 0) return false;
        byte v = 0;
        Check(((delegate* unmanaged<nint, byte*, int>)Slot(obj, slot))(obj, &v));
        return v != 0;
    }

    static string Text(nint obj, int slot)
    {
        nint h = Call(obj, slot);
        if (h == 0) return "";
        try { char* p = WindowsGetStringRawBuffer(h, out uint n); return new string(p, 0, (int)n).Trim(); }
        finally { WindowsDeleteString(h); }
    }

    /// <summary>Waits for an IAsyncOperation (2 s at most) and gives its result; releases the operation.</summary>
    static nint Await(nint op, bool result = true)
    {
        if (op == 0) return 0;
        nint info = 0;
        try
        {
            var iid = new Guid("00000036-0000-0000-c000-000000000046"); // IAsyncInfo
            Check(Marshal.QueryInterface(op, in iid, out info));
            int status = 0;
            for (int i = 0; i < 400 && (status = CallInt(info, 7)) == 0; i++) Thread.Sleep(i < 4 ? 1 : 5);
            if (status == 0) throw new TimeoutException("the player did not answer");
            if (status != 1) { Check(CallInt(info, 8)); throw new InvalidOperationException("the player refused"); }
            return result ? Call(op, 8) : 0;
        }
        finally { Release(info); Release(op); }
    }

    [DllImport("combase")] static extern int RoInitialize(int type);
    [DllImport("combase")] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out nint h);
    [DllImport("combase")] static extern int WindowsDeleteString(nint h);
    [DllImport("combase")] static extern char* WindowsGetStringRawBuffer(nint h, out uint length);
    [DllImport("shcore")] static extern int CreateStreamOverRandomAccessStream(nint stream, in Guid iid, out nint result);
}
