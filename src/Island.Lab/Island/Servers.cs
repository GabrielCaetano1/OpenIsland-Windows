using System.Runtime.InteropServices;
using Island.Lab.Motion;
using Island.Lab.Platform;

namespace Island.Lab.Island;

/// <summary>The dev servers listening on localhost, and which Claude session started each one.</summary>
public sealed class Servers
{
    /// <param name="Session">The Claude Code session that started it, when we can tell (its session id).</param>
    public sealed record ServerItem(int Port, int Pid, string Process, string Kind, DateTime? Started, bool Web, string? Session = null);
    public List<ServerItem> List = new();
    public bool Loaded;
    double _serversAt = -100;
    /// <summary>Stop needs a second click: (port, until when).</summary>
    public (int Port, double Until) ConfirmStop = (0, 0);
    int _confirmPid;

    /// <summary>A server as the panel draws it: it springs in, eases out once it stops, and shows its buttons on hover.</summary>
    public sealed class ServerAnim(ServerItem item)
    {
        public ServerItem Item = item;
        public readonly Spring Show = new(0, SpringSpec.Bounce, 0.004f);
        public readonly Spring Hover = new(0, SpringSpec.Content, 0.004f);
        public readonly Spring Confirm = new(0, SpringSpec.Bounce, 0.004f);
        /// <summary>Its place in its session's card (relative to the card), so it glides when a neighbour leaves.</summary>
        public readonly Spring X = new(0, SpringSpec.Content, 0.05f), Y = new(0, SpringSpec.Content, 0.05f), W = new(0, SpringSpec.Content, 0.05f);
        public bool Placed;

        /// <summary>Moves it to its slot (the first time, it simply starts there).</summary>
        public void Place(float x, float y, float w)
        {
            if (!Placed) { X.Snap(x); Y.Snap(y); W.Snap(w); Placed = true; return; }
            X.To(x); Y.To(y); W.To(w);
        }
    }
    readonly Dictionary<int, ServerAnim> _serverAnims = new();
    /// <summary>What the panel draws, by port: the running servers and the ones still easing out.</summary>
    public readonly List<ServerAnim> Shown = new();
    List<ServerItem>? _serversSeen;
    bool _serversSnap;
    readonly HashSet<int> _showcaseStopped = new();
    public readonly Spring Scroll = new(0, new SpringSpec(0.3f, 1f), 0.1f);
    public float ScrollMax;

    public void Wheel(float delta) => Scroll.To(Math.Clamp(Scroll.Target - delta * 0.6f, 0, ScrollMax));

    void Step(IslandModel m, float dt)
    {
        if (!ReferenceEquals(_serversSeen, List))
        {
            _serversSeen = List;
            foreach (var s in List)
            {
                if (!_serverAnims.TryGetValue(s.Port, out var a))
                {
                    _serverAnims[s.Port] = a = new ServerAnim(s);
                    if (_serversSnap) a.Show.Snap(1); // opening the tab: everything is simply there
                }
                a.Item = s;
                a.Show.To(1, SpringSpec.Bounce);
            }
            foreach (var (port, a) in _serverAnims)
                if (!List.Any(s => s.Port == port)) a.Show.To(0, SpringSpec.Quick);
            if (Loaded) _serversSnap = false;
        }
        string? hov = m.HoverHit;
        bool confirming = m.Clock < ConfirmStop.Until;
        bool changed = false;
        foreach (var a in _serverAnims.Values)
        {
            string tail = ":" + a.Item.Port;
            bool hot = hov != null && hov.StartsWith("srv:") && hov.EndsWith(tail);
            bool sure = confirming && ConfirmStop.Port == a.Item.Port;
            a.Hover.To(hot || sure ? 1 : 0);
            a.Confirm.To(sure ? 1 : 0);
            a.Show.Step(dt); a.Hover.Step(dt); a.Confirm.Step(dt);
            a.X.Step(dt); a.Y.Step(dt); a.W.Step(dt);
            if (a.Show.Target == 0 && a.Show.Value < 0.01f) { _serverAnims.Remove(a.Item.Port); changed = true; }
        }
        if (changed || Shown.Count != _serverAnims.Count)
        {
            Shown.Clear();
            Shown.AddRange(_serverAnims.Values.OrderBy(a => a.Item.Port));
        }
        Scroll.To(Math.Clamp(Scroll.Target, 0, ScrollMax));
        Scroll.Step(dt);
    }

    static readonly HashSet<string> DevProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "node", "bun", "deno", "python", "python3", "pythonw", "uvicorn", "gunicorn", "dotnet", "java", "javaw", "ruby", "php", "php-cgi",
        "go", "air", "hugo", "nginx", "httpd", "caddy", "docker", "com.docker.backend", "wslrelay", "postgres", "mysqld", "redis-server",
        "mongod", "esbuild", "vite", "next-server", "rails", "flask", "jupyter", "jupyter-lab", "streamlit", "ollama", "LM Studio", "cargo",
    };

    static readonly Dictionary<int, string> KnownPorts = new()
    {
        [3000] = "Dev server", [3001] = "Dev server", [4000] = "Dev server", [4200] = "Angular", [4321] = "Astro", [5000] = "Flask / dev server",
        [5173] = "Vite", [5174] = "Vite", [4173] = "Vite preview", [6006] = "Storybook", [8000] = "Django / uvicorn", [8080] = "HTTP server",
        [8081] = "Metro", [8888] = "Jupyter", [19000] = "Expo", [1313] = "Hugo", [9229] = "Node inspector", [11434] = "Ollama",
        [5432] = "PostgreSQL", [3306] = "MySQL", [6379] = "Redis", [27017] = "MongoDB", [1234] = "LM Studio",
    };

    /// <summary>Databases, on whatever port they were given: there is no page to open.</summary>
    static readonly Dictionary<string, string> Databases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["postgres"] = "PostgreSQL", ["mysqld"] = "MySQL", ["redis-server"] = "Redis", ["mongod"] = "MongoDB",
    };

    static readonly HashSet<int> NotWeb = [5432, 3306, 6379, 27017, 9229];

    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern uint GetExtendedTcpTable(nint table, ref int size, bool order, int af, int tableClass, uint reserved);

    /// <summary>(port, pid) of every listening TCP socket, IPv4 and IPv6.</summary>
    static IEnumerable<(int port, int pid)> Listeners()
    {
        foreach (var (af, rowSize, portOff, pidOff) in new[] { (2, 24, 8, 20), (23, 56, 20, 52) })
        {
            int size = 0;
            GetExtendedTcpTable(0, ref size, false, af, 3 /* TCP_TABLE_OWNER_PID_LISTENER */, 0);
            if (size <= 0) continue;
            nint buf = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buf, ref size, false, af, 3, 0) != 0) continue;
                int n = Marshal.ReadInt32(buf);
                for (int i = 0; i < n; i++)
                {
                    nint row = buf + 4 + i * rowSize;
                    int raw = Marshal.ReadInt32(row + portOff);
                    yield return (((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF), Marshal.ReadInt32(row + pidOff));
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }

    public void Refresh(IslandModel m)
    {
        if (Showcase.On)
        {
            var now = DateTime.Now;
            List = new List<ServerItem>
            {
                new(4321, 0, "node", "Astro", now.AddMinutes(-7), true, "sc-orbit"),
                new(5173, 0, "node", "Vite", now.AddMinutes(-42), true, "sc-aurora"),
                new(5432, 0, "postgres", "PostgreSQL", now.AddDays(-1), false),
                new(6006, 0, "node", "Storybook", now.AddMinutes(-18), true, "sc-aurora"),
                new(6379, 0, "redis-server", "Redis", now.AddDays(-1), false),
                new(8000, 0, "python", "uvicorn", now.AddHours(-2), true, "sc-pixel"),
            }.Where(s => !_showcaseStopped.Contains(s.Port)).ToList();
            Loaded = true;
            return;
        }
        var sessions = m.Team.Agents.Where(a => !a.Gone && a.Cwd.Length > 0)
            .Select(a => new Owner(a.SessionId, a.Pid, a.Cwd.TrimEnd('\\', '/').Replace('/', '\\'), a.StartedAt)).ToList();
        Task.Run(() =>
        {
            try
            {
                var names = new Dictionary<int, (string name, DateTime? at)>();
                var parents = sessions.Count > 0 ? Processes.Parents() : [];
                var list = new List<ServerItem>();
                foreach (var (port, pid) in Listeners().Distinct())
                {
                    if (pid <= 4) continue;
                    if (!names.TryGetValue(pid, out var info))
                    {
                        try { using var p = System.Diagnostics.Process.GetProcessById(pid); DateTime? at = null; try { at = p.StartTime; } catch { } info = (p.ProcessName, at); }
                        catch { info = ("", null); }
                        names[pid] = info;
                    }
                    if (info.name.Length == 0 || list.Any(s => s.Port == port)) continue;
                    bool known = KnownPorts.TryGetValue(port, out var kind);
                    bool dev = DevProcesses.Contains(info.name) || known && port >= 1024;
                    // anything a Claude session started counts too (your own app.exe on :8090)
                    if (!dev && port < 1024) continue;
                    string? session = SessionOf(pid, sessions, parents);
                    if (!dev && session == null) continue;
                    list.Add(new(port, pid, info.name, kind ?? Databases.GetValueOrDefault(info.name) ?? info.name, info.at, !NotWeb.Contains(port) && !Databases.ContainsKey(info.name), session));
                }
                List = list.OrderBy(s => s.Port).Take(24).ToList();
            }
            catch (Exception ex) { Diag.Log("servers: " + ex.Message); }
            Loaded = true;
        });
    }

    sealed record Owner(string Id, int Pid, string Cwd, DateTime StartedAt);

    /// <summary>
    /// Which Claude Code session started the server <paramref name="pid"/>: a session it still descends from, else
    /// the session whose project folder it runs in or names on its command line (a server started in the
    /// background outlives the shell that launched it, so its process tree no longer reaches the session).
    /// </summary>
    static string? SessionOf(int pid, List<Owner> sessions, Dictionary<int, int> parents)
    {
        if (sessions.Count == 0) return null;
        var self = Processes.Peek(pid);
        if (self == null) return null;

        // up the tree, as long as each parent is older than its child (pids get reused)
        var tree = new List<Processes.Info> { self };
        for (int cur = pid, hops = 0; hops < 12 && parents.TryGetValue(cur, out int up) && up > 4; cur = up, hops++)
        {
            if (sessions.FirstOrDefault(s => s.Pid == up) is { } direct && Processes.Created(up) <= tree[^1].Created) return direct.Id;
            var p = Processes.Peek(up);
            if (p == null || p.Created > tree[^1].Created) break;
            tree.Add(p);
        }

        // the nearest process that runs in a project folder, else names one on its command line (a server can borrow
        // another project's tools, like its vite, to serve this folder); the deepest folder wins
        foreach (var p in tree.Take(4))
            foreach (bool byCwd in new[] { true, false })
            {
                Owner? best = null;
                foreach (var s in sessions)
                {
                    if (byCwd ? !InFolder(p.Cwd, s.Cwd) : !Names(p.CommandLine, s.Cwd)) continue;
                    // two sessions in one folder: the one most recently started before the server
                    if (best == null || s.Cwd.Length > best.Cwd.Length
                        || s.Cwd.Length == best.Cwd.Length && Before(s, self.Created) && (!Before(best, self.Created) || s.StartedAt > best.StartedAt))
                        best = s;
                }
                if (best != null) return best.Id;
            }
        return null;

        static bool Before(Owner s, DateTime at) => s.StartedAt <= at;
    }

    static bool InFolder(string? path, string folder)
    {
        if (string.IsNullOrEmpty(path)) return false;
        path = path.TrimEnd('\\');
        return path.Equals(folder, StringComparison.OrdinalIgnoreCase)
            || path.Length > folder.Length && path[folder.Length] == '\\' && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
    }

    static bool Names(string? commandLine, string folder)
    {
        if (string.IsNullOrEmpty(commandLine)) return false;
        commandLine = commandLine.Replace('/', '\\');
        for (int i = commandLine.IndexOf(folder, StringComparison.OrdinalIgnoreCase); i >= 0;
             i = commandLine.IndexOf(folder, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = i + folder.Length;
            if (end == commandLine.Length || commandLine[end] is '\\' or '"' or '\'' or ' ') return true;
        }
        return false;
    }

    public void StopServer(IslandModel m, ServerItem s)
    {
        if (ConfirmStop.Port != s.Port || _confirmPid != s.Pid || m.Clock > ConfirmStop.Until) { ConfirmStop = (s.Port, m.Clock + 3); _confirmPid = s.Pid; return; }
        ConfirmStop = (0, 0);
        try
        {
            // the demo stops nothing real: the sample server just leaves
            if (Showcase.On) _showcaseStopped.Add(s.Port);
            else
            {
                // (the process you confirmed, and still the one behind that port)
                if (!Listeners().Any(l => l.port == s.Port && l.pid == s.Pid)) { m.ShowToast(T("It is no longer running", "Já não está rodando")); _serversAt = m.Clock - 1.5; return; }
                using var p = System.Diagnostics.Process.GetProcessById(s.Pid); p.Kill();
            }
            List = List.Where(x => x.Port != s.Port).ToList(); // eases out now, not at the next look
            m.ShowToast(Pt ? $"{s.Kind} parado em :{s.Port}" : $"Stopped {s.Kind} on :{s.Port}");
            m.Bloub.React(Mascot.BloubState.Comet, m.Clock, 1.4);
        }
        catch (Exception ex) { m.ShowToast(T("Couldn't stop it", "Não consegui parar")); Diag.Log("stop server: " + ex.Message); }
        _serversAt = m.Clock - 1.5; // look again soon
    }

    // ================================================================ while its page is open

    /// <summary>The page was just opened: look now, and show what is there without the entrance.</summary>
    public void Opened(IslandModel m) { _serversAt = m.Clock; _serversSnap = true; _showcaseStopped.Clear(); Scroll.Snap(0); Refresh(m); }

    /// <summary>Looks again every 2.5 s, only while the page is on screen.</summary>
    public void Update(IslandModel m, float dt)
    {
        bool open = m.Mode == Mode.Full && m.Tabs.Selected == "servers";
        if (open && m.Clock - _serversAt > 2.5) { _serversAt = m.Clock; Refresh(m); }
        if (open || Shown.Count > 0) Step(m, dt);
    }
}
