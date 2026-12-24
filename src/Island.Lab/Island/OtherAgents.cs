using System.Text.Json;
using System.Text.Json.Nodes;
using Island.Lab.Platform;

namespace Island.Lab.Island;

/// <summary>
/// The conversations of Antigravity, Copilot and OpenCode, to watch them beside Claude Code's. Only while those programs run,
/// and only by reading what they keep of them in your user folder (never written, never their sign-in files):
/// <list type="bullet">
/// <item>OpenCode: <c>~/.local/share/opencode/opencode.db</c>. An answer without its end time is one being written.</item>
/// <item>Antigravity: <c>~/.gemini/antigravity*/conversation_summaries.db</c>, and the state of each conversation's last step.</item>
/// <item>Copilot (in the terminal): <c>~/.copilot/session-state/&lt;id&gt;/events.jsonl</c>, where it writes each thing as it happens.</item>
/// </list>
/// Conversations another agent started are left out, as Claude's subagents are.
/// </summary>
public sealed partial class OtherAgents : IDisposable
{
    public const string OpenCode = "OpenCode", Antigravity = "Antigravity";
    const int MaxEach = 3;

    /// <summary>Dev (ISLAND_AGENTS_HOME=folder): another user folder, as if the programs were running since 1970.</summary>
    static readonly string? DevHome = Environment.GetEnvironmentVariable("ISLAND_AGENTS_HOME");
    static readonly string Home = DevHome ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly HashSet<string> Exes = new(StringComparer.OrdinalIgnoreCase) { "opencode.exe", "Antigravity.exe", "agy.exe", "copilot.exe" };

    volatile IReadOnlyList<SessionInfo> _snapshot = [];
    public IReadOnlyList<SessionInfo> Snapshot => _snapshot;
    readonly ManualResetEventSlim _stop = new(false);

    /// <summary>A program that is open: its process, when it started and the folder it works in.</summary>
    readonly record struct Proc(int Pid, DateTime Started, string? Cwd);

    public OtherAgents()
    {
        if (Showcase.On) return;
        new Thread(Loop) { IsBackground = true, Name = "OtherAgents", Priority = ThreadPriority.BelowNormal }.Start();
    }

    List<Proc> _open = [], _anti = [], _copilot = [];
    bool Any => _open.Count + _anti.Count + _copilot.Count > 0;

    void Loop()
    {
        long lookAt = 0;
        if (_stop.Wait(1500)) return;   // (Claude's conversations take their places first)
        do
        {
            try
            {
                if (!Prefs.Others) { if (_snapshot.Count > 0) _snapshot = []; CloseAll(); continue; }
                if (Environment.TickCount64 >= lookAt) { lookAt = Environment.TickCount64 + 4000; Look(); }
                // (another language: the steps are worded again)
                if (_worded != Lang.Version) { _worded = Lang.Version; _ocVersion = -1; CloseCopilot(); if (_copilot.Count > 0) FindCopilot(); }
                if (_open.Count == 0) CloseOpenCode();
                if (_anti.Count == 0) CloseAntigravity();
                if (_copilot.Count == 0) CloseCopilot();
                if (!Any) { if (_snapshot.Count > 0) _snapshot = []; continue; }
                var list = new List<SessionInfo>();
                if (_open.Count > 0) try { ReadOpenCode(list); } catch (Exception ex) { Once(ex); CloseOpenCode(); }
                if (_anti.Count > 0) try { ReadAntigravity(list); } catch (Exception ex) { Once(ex); CloseAntigravity(); }
                if (_copilot.Count > 0) try { ReadCopilot(list); } catch (Exception ex) { Once(ex); CloseCopilot(); }
                list.Sort((a, b) => b.StatusSince.CompareTo(a.StatusSince));
                _snapshot = list;
            }
            catch (Exception ex) { Once(ex); }
        }
        while (!_stop.Wait(Any ? 1000 : 4000));
        CloseAll();
    }

    string? _said;
    void Once(Exception ex) { if (ex.Message != _said) Diag.Log("other agents: " + (_said = ex.Message)); }

    void Look()
    {
        if (DevHome != null) { _open = [new(0, DateTime.UnixEpoch, null)]; _anti = _copilot = _open; FindCopilot(); return; }
        var found = Processes.Named(Exes);
        // (a window program is many processes with one name: the first of them is the one the others come from)
        List<Proc> Of(Func<string, bool> mine) => found.Where(p => mine(p.Exe) && !found.Any(q => q.Pid == p.Parent && mine(q.Exe)))
            .Select(p => (p.Pid, Info: Processes.Peek(p.Pid))).Where(p => p.Info != null).Select(p => new Proc(p.Pid, p.Info!.Created, p.Info.Cwd)).ToList();
        _open = Of(e => e.StartsWith("opencode", StringComparison.OrdinalIgnoreCase));
        _anti = Of(e => e.StartsWith("a", StringComparison.OrdinalIgnoreCase));
        // (its lock names the very process, so the ones started by another Copilot count too)
        _copilot = found.Where(p => p.Exe.StartsWith("copilot", StringComparison.OrdinalIgnoreCase)).Select(p => (p.Pid, At: Processes.Created(p.Pid)))
            .Where(p => p.At != null).Select(p => new Proc(p.Pid, p.At!.Value, null)).ToList();
        FindCopilot();
    }

    /// <summary>What was used since the program opened, today at most: older conversations are only history.</summary>
    static DateTime Since(List<Proc> open)
    {
        var first = open.Min(p => p.Started);
        return DevHome != null ? first : first > DateTime.UtcNow.AddHours(-12) ? first : DateTime.UtcNow.AddHours(-12);
    }

    static int PidFor(List<Proc> open, string cwd) =>
        (open.FirstOrDefault(p => p.Cwd != null && p.Cwd.TrimEnd('\\', '/').Equals(cwd.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) is { Pid: not 0 } same ? same : open[0]).Pid;

    static string NameOf(string cwd, string program) => Path.GetFileName(cwd.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : program;

    static DateTime Ms(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(ms, 0, 253402300799999)).UtcDateTime;

    // ================================================================ OpenCode

    Sqlite? _ocDb;
    long _ocVersion = -1;
    int _worded = Lang.Version;
    HashSet<string> _ocTables = [];
    List<OcSession> _ocSessions = [];
    readonly Dictionary<string, AgentData> _ocData = new();

    /// <summary>One conversation; <c>New</c>: kept in the tables of OpenCode's newer versions.</summary>
    sealed record OcSession(string Id, string Cwd, string? Title, long Updated, long Created, bool New)
    {
        public bool Busy, Asks;
        /// <summary>When its last message or step was written.</summary>
        public long Moved;
        public string? Prompt;
        public AgentData Data = new();
    }

    void CloseOpenCode() { _ocDb?.Dispose(); _ocDb = null; _ocVersion = -1; _ocSessions = []; _ocData.Clear(); }

    void ReadOpenCode(List<SessionInfo> list)
    {
        if (_ocDb == null)
        {
            var data = DevHome == null && Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } xdg ? xdg : Path.Combine(Home, ".local", "share");
            _ocDb = Sqlite.Open(Path.Combine(data, "opencode", "opencode.db"));
            if (_ocDb == null) return;
            _ocTables = _ocDb.Query("select name from sqlite_master where type='table'", r => r.Text(0) ?? "").ToHashSet();
            _ocVersion = -1;
        }
        long v = _ocDb.Version();
        if (v != _ocVersion)
        {
            _ocVersion = v;
            long since = new DateTimeOffset(Since(_open)).ToUnixTimeMilliseconds();
            var found = new List<OcSession>();
            foreach (var (table, messages, isNew) in new[] { ("session", "message", false), ("session_v2", "session_message", true) })
                if (_ocTables.Contains(table) && _ocTables.Contains(messages))
                    found.AddRange(_ocDb.Query($"select id, directory, title, time_updated, time_created from {table} where parent_id is null and time_archived is null and time_updated >= ? order by time_updated desc limit {3 * MaxEach}",
                        r => new OcSession(r.Text(0) ?? "", r.Text(1) ?? "", r.Text(2), r.Int(3), r.Int(4), isNew), since));
            foreach (var s in found)
                s.Moved = _ocDb.Query(s.New ? "select max(time_updated) from session_message where session_id = ? and type in ('user', 'assistant')" : "select max(time_updated) from message where session_id = ?", r => r.Int(0), s.Id)[0];
            // (opened and never used: not there. In both kinds of table: as the one with the latest message tells it)
            _ocSessions = found.Where(s => s.Moved > 0).OrderByDescending(s => s.Moved).DistinctBy(s => s.Id).Take(MaxEach).ToList();
            foreach (var s in _ocSessions)
            {
                if (s.New) NewMessages(_ocDb, s); else OldMessages(_ocDb, s);
                if (_ocTables.Contains("todo"))
                    s.Data.Todos = _ocDb.Query("select content, status from todo where session_id = ? and status <> 'cancelled' order by position limit 40", r => new TodoItem(r.Text(0) ?? "", r.Text(1) ?? "pending", null), s.Id);
                s.Data = Same(s.Id, s.Data);
            }
            foreach (var gone in _ocData.Keys.Where(k => _ocSessions.All(s => s.Id != k)).ToList()) _ocData.Remove(gone);
        }
        foreach (var s in _ocSessions)
        {
            // (cut off in the middle, it never wrote its end: silence that long is not work)
            bool busy = s.Busy && (DateTime.UtcNow - Ms(Math.Max(s.Moved, s.Updated))).TotalMinutes < 30;
            list.Add(new SessionInfo(s.Id, PidFor(_open, s.Cwd), NameOf(s.Cwd, OpenCode), s.Cwd, busy ? s.Asks ? "waiting" : "busy" : "idle", null,
                s.Title, s.Prompt, s.Data, Ms(s.Updated), Ms(s.Created), Source: OpenCode));
        }
    }

    /// <summary>The data as it was when nothing in it changed, so the island neither redraws nor scrolls for nothing.</summary>
    AgentData Same(string id, AgentData now)
    {
        if (_ocData.TryGetValue(id, out var was))
        {
            bool feed = was.Feed.SequenceEqual(now.Feed);
            if (feed && was.Todos.SequenceEqual(now.Todos) && was.Context == now.Context) return was;
            now.Version = was.Version + 1;
            now.LogVersion = was.LogVersion + (was.Log.LastOrDefault() == now.Log.LastOrDefault() && was.Log.Count == now.Log.Count ? 0 : 1);
        }
        return _ocData[id] = now;
    }

    // (tool results can be megabytes; what is that long is not read)
    const string Data = "case when length(data) < 400000 then data end";

    /// <summary>messages, each with its parts in a table of their own (up to 1.x)</summary>
    static void OldMessages(Sqlite db, OcSession s)
    {
        var rows = db.Query($"select id, {Data}, time_updated from message where session_id = ? order by time_created desc, id desc limit 24", r => (Id: r.Text(0) ?? "", Data: r.Text(1), At: r.Int(2)), s.Id);
        rows.Reverse();
        foreach (var (id, data, at) in rows)
        {
            if (Parse(data) is not { } o) continue;
            bool user = Str(o["role"]) == "user";
            var parts = db.Query($"select {Data}, time_updated from part where message_id = ? order by id", r => (Data: r.Text(0), At: r.Int(1)), id);
            s.Moved = Math.Max(s.Moved, at);
            foreach (var p in parts) s.Moved = Math.Max(s.Moved, p.At);
            Message(s, user, o, parts.Select(p => Parse(p.Data)).OfType<JsonObject>(), Str(o["modelID"]));
        }
    }

    /// <summary>messages that carry their parts inside (2.x)</summary>
    static void NewMessages(Sqlite db, OcSession s)
    {
        var rows = db.Query($"select type, {Data}, time_updated from session_message where session_id = ? and type in ('user', 'assistant') order by seq desc limit 24", r => (Type: r.Text(0), Data: r.Text(1), At: r.Int(2)), s.Id);
        rows.Reverse();
        foreach (var (type, data, at) in rows)
        {
            if (Parse(data) is not { } o) continue;
            s.Moved = Math.Max(s.Moved, at);
            bool user = type == "user";
            var parts = user ? [new JsonObject { ["type"] = "text", ["text"] = Str(o["text"]) }] : (o["content"] as JsonArray)?.OfType<JsonObject>() ?? [];
            Message(s, user, o, parts, Str(o["model"]) ?? Str((o["model"] as JsonObject)?["id"]) ?? Str((o["model"] as JsonObject)?["modelID"]));
        }
    }

    static void Message(OcSession s, bool user, JsonObject o, IEnumerable<JsonObject> parts, string? model)
    {
        var d = s.Data;
        s.Asks = false;
        foreach (var p in parts)
        {
            switch (Str(p["type"]))
            {
                case "text" when p["synthetic"] is not JsonValue v || !v.TryGetValue(out bool syn) || !syn:
                    string text = Safe.Plain(Str(p["text"]) ?? "", lines: true);
                    if (user && text.Trim().Length > 0) s.Prompt = text.Trim();
                    d.AddChat(user, text);
                    break;
                case "tool":
                {
                    string tool = Str(p["tool"]) ?? Str(p["name"]) ?? "tool";
                    var state = p["state"] as JsonObject;
                    d.AddLog(Safe.Plain(Step(tool, state?["input"], out string known)), known);
                    if (known is "Edit" or "Write" && state?["input"] is JsonObject i && Str(i["filePath"]) is { } path)
                    {
                        int k = d.Changes.FindIndex(ch => string.Equals(ch.Path, path, StringComparison.OrdinalIgnoreCase));
                        var ch = new FileChange(path, k >= 0 ? d.Changes[k].Edits + 1 : 1);
                        if (k >= 0) d.Changes.RemoveAt(k);
                        d.Changes.Insert(0, ch);
                    }
                    if (tool == "question" && Str(state?["status"]) is "running" or "pending") s.Asks = true;
                    break;
                }
            }
        }
        if (user) { s.Busy = true; return; }   // (it has your message: it is about to answer)
        d.Model = model?[(model.LastIndexOf('/') + 1)..] ?? d.Model;
        if (o["tokens"] is JsonObject t)
        {
            long N(JsonNode? n) => n is JsonValue v && v.TryGetValue(out double x) ? (long)x : 0;
            long ctx = N(t["input"]) + N((t["cache"] as JsonObject)?["read"]) + N((t["cache"] as JsonObject)?["write"]);
            if (ctx > 0) d.Context = ctx;
        }
        // an answer without an end is being written; one that ended on a tool goes on with what the tool said
        bool ended = (o["time"] as JsonObject)?["completed"] is JsonValue;
        s.Busy = o["error"] is not JsonObject && (!ended || Str(o["finish"]) == "tool-calls");
    }

    /// <summary>A step in the words the island uses for Claude's (the tools do the same things under other names).</summary>
    static string Step(string tool, JsonNode? input, out string known)
    {
        known = tool switch
        {
            "bash" or "shell" => "Bash", "read" => "Read", "edit" or "multiedit" or "patch" or "apply_patch" => "Edit", "write" => "Write", "grep" => "Grep", "glob" or "list" => "Glob",
            "webfetch" => "WebFetch", "websearch" => "WebSearch", "task" => "Agent", "todowrite" or "todoread" => "TodoWrite", "skill" => "Skill", "question" => "AskUserQuestion", _ => tool,
        };
        var o = input as JsonObject;
        var a = new JsonObject();
        foreach (var (theirs, ours) in new[] { ("filePath", "file_path"), ("command", "command"), ("description", "description"), ("pattern", "pattern"), ("url", "url"), ("query", "query"), ("name", "skill"), ("path", "pattern") })
            if (Str(o?[theirs]) is { Length: > 0 } v && a[ours] == null) a[ours] = v;
        if (known == "Edit" && a["file_path"] == null) return T("Editing files", "Editando arquivos");
        using var doc = JsonDocument.Parse(a.ToJsonString());
        return ClaudeSessions.Describe(known, doc.RootElement);
    }

    static JsonObject? Parse(string? json)
    {
        if (json == null) return null;
        try { return JsonNode.Parse(json) as JsonObject; } catch (JsonException) { return null; }
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    // ================================================================ Antigravity

    readonly Dictionary<string, Sqlite> _agDb = new();

    void CloseAntigravity() { foreach (var d in _agDb.Values) d.Dispose(); _agDb.Clear(); }

    void ReadAntigravity(List<SessionInfo> list)
    {
        var found = new List<SessionInfo>();
        foreach (var name in new[] { "antigravity", "antigravity-cli" })
        {
            string root = Path.Combine(Home, ".gemini", name);
            if (!_agDb.TryGetValue(root, out var db))
            {
                if (Sqlite.Open(Path.Combine(root, "conversation_summaries.db")) is not { } opened) continue;
                _agDb[root] = db = opened;
            }
            var since = Since(_anti);
            var rows = db.Query("select conversation_id, title, last_modified_time, workspace_uris, status, not_fully_idle from conversation_summaries " +
                $"where coalesce(parent_conversation_id, '') = '' and coalesce(nesting_depth, 0) = 0 and coalesce(killed, 0) = 0 and last_modified_time >= ? order by last_modified_time desc limit {MaxEach}",
                r => (Id: r.Text(0) ?? "", Title: r.Text(1), At: r.Text(2), Where: r.Text(3), Status: r.Text(4) ?? "", Active: r.Int(5) != 0), since.ToString("yyyy-MM-dd HH:mm:ss"));
            foreach (var c in rows)
            {
                if (!DateTimeOffset.TryParse(c.At, System.Globalization.CultureInfo.InvariantCulture, out var at)) continue;
                var (busy, asks) = LastStep(Path.Combine(root, "conversations", c.Id + ".db"), c.Id);
                busy |= c.Active || c.Status is "CASCADE_RUN_STATUS_RUNNING" or "CASCADE_RUN_STATUS_BUSY";
                string cwd = Folder(c.Where);
                found.Add(new SessionInfo(c.Id, _anti[0].Pid, NameOf(cwd, Antigravity), cwd, asks ? "waiting" : busy ? "busy" : "idle", null,
                    c.Title is { Length: > 0 } ti ? Safe.Plain(ti) : null, null, NoData, at.UtcDateTime, at.UtcDateTime, Source: Antigravity));
            }
        }
        list.AddRange(found.OrderByDescending(s => s.StatusSince).DistinctBy(s => s.Id).Take(MaxEach));
    }

    static readonly AgentData NoData = new();

    /// <summary>Whether the conversation's last step is still going, or waits for you (the numbers are Antigravity's own CORTEX_STEP_STATUS).</summary>
    static (bool Busy, bool Asks) LastStep(string file, string id)
    {
        if (id.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-')) return default;
        try
        {
            using var db = Sqlite.Open(file);
            var last = db?.Query("select status from steps order by idx desc limit 1", r => r.Int(0));
            // (a step left going when the program was closed: nothing was written to the file since)
            bool fresh = DevHome != null || (DateTime.UtcNow - new[] { file, file + "-wal" }.Max(f => File.GetLastWriteTimeUtc(f))).TotalMinutes < 30;
            return last is [var s, ..] && fresh ? (s is 1 or 2 or 8 or 11 /* pending, running, generating, queued */, s == 9 /* waiting */) : default;
        }
        catch (IOException) { return default; }
    }

    /// <summary>The first folder of <c>["file:///c%3A/Projects/x"]</c>.</summary>
    static string Folder(string? uris)
    {
        try
        {
            if (uris is not { Length: > 0 } || (JsonNode.Parse(uris) as JsonArray)?.Select(Str).FirstOrDefault(u => u?.StartsWith("file:///") == true) is not { } uri) return "";
            string p = Uri.UnescapeDataString(uri[8..]).Replace('/', '\\');
            return p.Length > 1 && p[1] == ':' ? char.ToUpperInvariant(p[0]) + p[1..] : "";
        }
        catch (JsonException) { return ""; }
    }

    void CloseAll() { CloseOpenCode(); CloseAntigravity(); CloseCopilot(); }

    public void Dispose() => _stop.Set();
}
