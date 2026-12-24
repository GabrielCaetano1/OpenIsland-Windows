using System.Text.Json;
using System.Text.Json.Nodes;
using Island.Lab.Platform;

namespace Island.Lab.Island;

// GitHub's Copilot in the terminal keeps a folder for each conversation, ~/.copilot/session-state/<id>: inuse.<pid>.lock says
// which process has it open, workspace.yaml its name and folder, and events.jsonl grows as things happen. Only those three are read.
public sealed partial class OtherAgents
{
    public const string Copilot = "Copilot";

    static string CopilotState => Path.Combine(
        DevHome == null && Environment.GetEnvironmentVariable("COPILOT_HOME") is { Length: > 0 } own ? own : Path.Combine(Home, ".copilot"), "session-state");

    sealed class CopilotTalk(string dir)
    {
        public readonly string Dir = dir, Id = Path.GetFileName(dir);
        public int Pid;
        public long Length = -1, Offset = -1;
        public DateTime Named, StartedAt, Since;
        public string Cwd = "", Status = "idle";
        public string? Title, Prompt, WaitingFor;
        public bool Busy, MoreToDo;
        /// <summary>What it asked and you have not answered: a permission (by its request) or a question (by its tool call).</summary>
        public readonly Dictionary<string, string?> Asks = new();
        public AgentData Data = new();
        public AgentData? Snap;
    }

    readonly Dictionary<string, CopilotTalk> _cpTalks = new(StringComparer.OrdinalIgnoreCase);
    byte[] _cpBuf = new byte[1 << 16];

    void CloseCopilot() => _cpTalks.Clear();

    /// <summary>The conversations open right now: the ones whose lock names a Copilot that is running.</summary>
    void FindCopilot()
    {
        var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // (taking a conversation up writes its lock, so the folder's date changes: the ones left alone longest are not looked into)
        if (_copilot.Count > 0 && Directory.Exists(CopilotState))
            foreach (var d in new DirectoryInfo(CopilotState).EnumerateDirectories().OrderByDescending(d => d.LastWriteTimeUtc).Take(40))
                try
                {
                    foreach (var f in d.EnumerateFiles("inuse.*.lock"))
                    {
                        if (f.Name.Split('.') is not [_, var n, _] || !int.TryParse(n, out int pid)) continue;
                        // (one left behind by a Copilot that was killed: its number may be another's by now, started after the lock)
                        if (DevHome == null && !_copilot.Any(p => p.Pid == pid && f.LastWriteTimeUtc > p.Started.AddSeconds(-5))) continue;
                        open.Add(d.FullName);
                        if (!_cpTalks.TryGetValue(d.FullName, out var t)) _cpTalks[d.FullName] = t = new CopilotTalk(d.FullName);
                        t.Pid = pid;
                    }
                }
                catch (IOException) { }
        foreach (var gone in _cpTalks.Keys.Where(k => !open.Contains(k)).ToList()) _cpTalks.Remove(gone);
    }

    void ReadCopilot(List<SessionInfo> list)
    {
        foreach (var t in _cpTalks.Values)
        {
            try { Follow(t); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // (opened and never used: not there, as with the others)
        foreach (var t in _cpTalks.Values.Where(t => t.Prompt != null).OrderByDescending(t => t.Since).Take(MaxEach))
        {
            if (t.Snap == null || t.Snap.Version != t.Data.Version || t.Snap.Context != t.Data.Context) t.Snap = t.Data.Clone();
            list.Add(new SessionInfo(t.Id, t.Pid, NameOf(t.Cwd, Copilot), t.Cwd, t.Status, t.WaitingFor, t.Title, t.Prompt, t.Snap, t.Since, t.StartedAt, Source: Copilot));
        }
    }

    void Follow(CopilotTalk t)
    {
        var about = new FileInfo(Path.Combine(t.Dir, "workspace.yaml"));
        if (about.Exists && about.LastWriteTimeUtc != t.Named)
        {
            t.Named = about.LastWriteTimeUtc;
            var lines = ReadText(about.FullName).Split('\n');
            if (Yaml(lines, "cwd") is { } cwd) t.Cwd = cwd;
            if (Yaml(lines, "name") is { } name) t.Title = Safe.Plain(name);
        }
        var log = new FileInfo(Path.Combine(t.Dir, "events.jsonl"));
        if (!log.Exists || log.Length == t.Length) return;
        long len = log.Length;
        bool midLine = false;
        if (t.Offset > len) { t.Offset = -1; t.Data = new(); t.Snap = null; t.Asks.Clear(); }   // (written anew)
        if (t.Offset < 0) { t.Offset = Math.Max(0, len - 2 * 1024 * 1024); midLine = t.Offset > 0; }
        t.Offset = Jsonl.Read(log.FullName, t.Offset, ref _cpBuf, default, line => Event(t, line), () => _stop.IsSet, midLine);
        t.Length = len;
    }

    static string ReadText(string file)
    {
        using var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return r.ReadToEnd();
    }

    /// <summary>A line <c>key: value</c> at the start of the file's lines, its quotes undone.</summary>
    static string? Yaml(string[] lines, string key)
    {
        int i = Array.FindIndex(lines, l => l.StartsWith(key + ":", StringComparison.Ordinal));
        if (i < 0) return null;
        string v = lines[i][(key.Length + 1)..].Trim();
        if (v is ['|' or '>', ..]) v = i + 1 < lines.Length ? lines[i + 1].Trim() : "";   // (text on the lines below: the first one)
        else if (v is ['\'', .., '\'']) v = v[1..^1].Replace("''", "'");
        else if (v is ['"', .., '"']) try { v = JsonSerializer.Deserialize<string>(v) ?? ""; } catch (JsonException) { v = v[1..^1]; }
        return v.Length > 0 ? v : null;
    }

    static void Event(CopilotTalk t, ReadOnlyMemory<byte> line)
    {
        var s = line.Span;
        // (its instructions and settings are most of the file, and nothing to show)
        if (s.Length < 10 || s.StartsWith("{\"type\":\"system."u8) || s.StartsWith("{\"type\":\"instruction."u8) || s.StartsWith("{\"type\":\"session.tool_baseline"u8)) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object || Str(o, "type") is not { } type || !o.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object) return;
            if (Str(o, "agentId") != null || Str(d, "parentToolCallId") != null) return;   // (what an agent of its own does)
            var at = o.TryGetProperty("timestamp", out var ts) && ts.ValueKind == JsonValueKind.String && ts.TryGetDateTimeOffset(out var when) ? when.UtcDateTime : DateTime.UtcNow;
            Apply(t, type, d, at);
            string now = !t.Busy ? "idle" : t.Asks.Count > 0 ? "waiting" : "busy";
            if (now != t.Status || t.Since == default || type == "user.message") { t.Status = now; t.Since = at; }
            t.WaitingFor = now == "waiting" ? t.Asks.Values.Last() : null;
        }
        catch (JsonException) { }
    }

    static void Apply(CopilotTalk t, string type, JsonElement d, DateTime at)
    {
        switch (type)
        {
            case "session.start":
            case "session.resume":   // (closed in the middle of something, it doesn't go on with it by itself)
                if (t.StartedAt == default) t.StartedAt = at;
                t.Busy = false; t.Asks.Clear();
                break;
            case "session.shutdown":
            case "session.error":
            case "session.idle":
            case "abort":
                t.Busy = false; t.Asks.Clear();
                break;
            case "user.message":
                // (it also tells itself things this way: a "source" that isn't you)
                if (Str(d, "source") is { Length: > 0 } from && from != "user" || Str(d, "content") is not { } said || said.Trim().Length == 0) break;
                said = Safe.Plain(said, lines: true).Trim();
                if (t.StartedAt == default) t.StartedAt = at;
                t.Prompt = said; t.Busy = true; t.Asks.Clear();
                t.Data.AddChat(true, said);
                break;
            case "assistant.turn_start":
                t.Busy = true; t.MoreToDo = false;
                break;
            case "assistant.message":
                t.MoreToDo = d.TryGetProperty("toolRequests", out var wants) && wants.ValueKind == JsonValueKind.Array && wants.GetArrayLength() > 0;
                if (Str(d, "model") is { Length: > 0 } model) t.Data.Model = model;
                t.Data.AddChat(false, Safe.Plain(Str(d, "content") ?? "", lines: true));
                break;
            case "assistant.turn_end":
                t.Busy = t.MoreToDo;   // (a turn that used tools is followed by the one that reads what they said)
                break;
            case "session.usage_record":
                if (d.TryGetProperty("usage", out var u) && Str(u, "interactionType") is null or "conversation-agent" && u.ValueKind == JsonValueKind.Object
                    && u.TryGetProperty("inputTokens", out var tok) && tok.TryGetInt64(out long ctx) && ctx > 0) t.Data.Context = ctx;
                break;
            case "tool.execution_start":
            {
                string tool = Str(d, "toolName") ?? "tool";
                d.TryGetProperty("arguments", out var args);
                if (tool is "ask_user" or "exit_plan_mode" && Str(d, "toolCallId") is { } call)
                    t.Asks[call] = args.ValueKind == JsonValueKind.Object && (Str(args, "message") ?? Str(args, "question")) is { } q ? Short(q)
                        : tool == "exit_plan_mode" ? T("its plan is ready", "o plano está pronto") : null;
                if (CopilotStep(tool, args, d, out string known) is { } step) t.Data.AddLog(Safe.Plain(step), known);
                break;
            }
            case "tool.execution_complete":
                if (Str(d, "toolCallId") is { } done) t.Asks.Remove(done);
                if (d.TryGetProperty("fileEdits", out var edits) && edits.ValueKind == JsonValueKind.Array)
                    foreach (var e in edits.EnumerateArray())
                        if (Str(e, "path") is { } path) Changed(t.Data, path);
                break;
            case "permission.requested":
                if (Str(d, "requestId") is { } id) t.Asks[id] = d.TryGetProperty("permissionRequest", out var p) ? Permission(p) : null;
                break;
            case "permission.completed":
                if (Str(d, "requestId") is { } answered) t.Asks.Remove(answered);
                break;
        }
    }

    static void Changed(AgentData d, string path)
    {
        int k = d.Changes.FindIndex(ch => string.Equals(ch.Path, path, StringComparison.OrdinalIgnoreCase));
        var ch = new FileChange(path, k >= 0 ? d.Changes[k].Edits + 1 : 1);
        if (k >= 0) d.Changes.RemoveAt(k);
        d.Changes.Insert(0, ch);
        if (d.Changes.Count > 30) d.Changes.RemoveAt(d.Changes.Count - 1);
        d.Version++;
    }

    static string Short(string s)
    {
        s = Safe.Plain(s).Trim();
        return s.Length > 60 ? s[..59] + "…" : s;
    }

    static string? Permission(JsonElement p)
    {
        string? S(string n) => p.ValueKind == JsonValueKind.Object ? Str(p, n) : null;
        string File() => Path.GetFileName((S("fileName") ?? S("path") ?? "").Replace('/', '\\'));
        return S("kind") switch
        {
            "shell" => T("wants to run ", "quer executar ") + Short(S("fullCommandText") ?? T("a command", "um comando")),
            "write" => T("wants to change ", "quer alterar ") + Short(File() is { Length: > 0 } f ? f : T("a file", "um arquivo")),
            "read" => T("wants to read ", "quer ler ") + Short(File() is { Length: > 0 } f ? f : T("a file", "um arquivo")),
            "url" => T("wants to open ", "quer abrir ") + Short(S("url") ?? T("a web page", "uma página da web")),
            "mcp" => T("wants to use ", "quer usar ") + Short(S("toolTitle") ?? S("toolName") ?? T("a tool", "uma ferramenta")),
            _ => S("intention") is { Length: > 0 } i ? Short(i) : null,
        };
    }

    /// <summary>The step in the island's words; null for the ones that say nothing to you.</summary>
    static string? CopilotStep(string tool, JsonElement args, JsonElement d, out string known)
    {
        known = tool;
        if (Str(d, "mcpToolName") is { } theirs) return $"{Str(d, "mcpServerName") ?? "MCP"} · {theirs}";
        switch (tool)
        {
            case "report_intent": return null;
            case "read_powershell" or "read_bash": known = "Bash"; return T("Following the command", "Acompanhando o comando");
            case "stop_powershell" or "stop_bash": known = "Bash"; return T("Stopping the command", "Parando o comando");
            case "exit_plan_mode": known = "ExitPlanMode"; return T("Showing you its plan", "Mostrando o plano a você");
            case "apply_patch":
            {
                // *** Update File: src/app.ts
                known = "Edit";
                string patch = args.ValueKind == JsonValueKind.String ? args.GetString()! : args.ValueKind == JsonValueKind.Object ? Str(args, "input") ?? Str(args, "patch") ?? "" : "";
                var files = patch.Split('\n').Where(l => l.StartsWith("*** ") && l.Contains(" File: ")).Select(l => (New: l.StartsWith("*** Add"), Name: Path.GetFileName(l[(l.IndexOf(" File: ") + 7)..].Trim().Replace('/', '\\')))).ToList();
                if (files.Count == 0) return T("Editing files", "Editando arquivos");
                if (files.Count == 1 && files[0].New) known = "Write";
                return (known == "Write" ? T("Writing ", "Escrevendo ") : T("Editing ", "Editando ")) + files[0].Name + (files.Count > 1 ? T($" and {files.Count - 1} more", $" e mais {files.Count - 1}") : "");
            }
        }
        string same = tool switch
        {
            "powershell" => "bash", "view" => "read", "create" => "write", "str_replace" or "str_replace_editor" => "edit", "rg" => "grep", "web_fetch" => "webfetch", "web_search" => "websearch",
            "ask_user" => "question", "update_todo" => "todowrite", _ => tool,
        };
        var input = args.ValueKind == JsonValueKind.Object ? JsonObject.Create(args) : null;
        if (same is "read" or "write" or "edit" && Str(input?["path"]) is { } path) input = new JsonObject { ["filePath"] = path };
        if (same == "skill" && Str(input?["skill"]) is { } skill) input = new JsonObject { ["name"] = skill };
        string step = Step(same, input, out known);
        // (a tool the island has no words for: Copilot's own)
        return known == tool && Str(d, "toolTitle") is { Length: > 0 } title ? title : step;
    }

    static string? Str(JsonElement o, string p) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
