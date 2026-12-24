using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Island.Lab.Island;

namespace Island.Lab.Platform;

/// <summary>A question Claude Code is asking you right now ("may I run this?"), held open until you answer it here or there.</summary>
public sealed class HeldAsk(string session, string tool, string cwd, JsonElement input)
{
    public readonly string Id = Guid.NewGuid().ToString("N"), Session = session, Tool = tool, Cwd = cwd;
    public readonly JsonElement Input = input;
    public readonly DateTime At = DateTime.UtcNow;
    /// <summary>It is over: answered (here, or in Claude, which then hangs up), or Claude stopped waiting.</summary>
    public volatile bool Gone;
    internal readonly TaskCompletionSource<JsonObject?> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Your answer. False when it came too late.</summary>
    public bool Answer(bool allow, string? why = null, JsonNode? input = null)
    {
        if (Gone) return false;
        var d = new JsonObject { ["behavior"] = allow ? "allow" : "deny" };
        if (!allow) d["message"] = why ?? "The user denied this from the island. Don't try it again: ask them how they want to go on.";
        else if (input != null) d["updatedInput"] = input;
        return Reply.TrySetResult(d);
    }

    /// <summary>Leaves the question to Claude's own window.</summary>
    public void Release() => Reply.TrySetResult(null);
}

/// <summary>
/// Lets you answer Claude Code's permission requests from the island. Claude Code tells a hook (PermissionRequest, in
/// ~/.claude/settings.json) and shows its own question at the same time; the first answer counts, and the other side is
/// called off. The hook is an address on this PC: while the island is closed nobody answers there, and Claude goes on as
/// if there were no hook. The island never answers by itself.
///
/// Only programs of this PC reach the address, and only with the key written in the hook, so a web page cannot fake a
/// question. The hook is in the settings file only while the island runs, with a new key each time: left there with
/// nobody listening, another program could take the address and answer in your place.
/// </summary>
public static class Approvals
{
    const string PathName = "/island-permission", KeyHeader = "X-Island-Key";
    const int FirstPort = 47813, MaxBody = 8 << 20;

    /// <summary>Claude Code's settings. Dev: ISLAND_CLAUDE_SETTINGS=file; with test preferences and no such file, none.</summary>
    static readonly string? SettingsFile = Environment.GetEnvironmentVariable("ISLAND_CLAUDE_SETTINGS")
        ?? (Environment.GetEnvironmentVariable("ISLAND_PREFS") != null ? null
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json"));

    static readonly ConcurrentDictionary<string, HeldAsk> _held = new();
    static volatile TcpListener? _listener;
    static byte[] _key = [];
    const int MaxConnections = 64;
    static int _connections;

    public static bool On => _listener != null;

    /// <summary>The questions waiting for you, oldest first.</summary>
    public static List<HeldAsk> Waiting()
    {
        if (_held.IsEmpty) return [];
        var l = _held.Values.Where(h => !h.Gone).ToList();
        l.Sort((a, b) => a.At.CompareTo(b.At));
        return l;
    }

    /// <summary>At start: puts the hook in and listens, if you turned it on. A hook left by a crash is replaced, or taken out.</summary>
    public static void Load()
    {
        if (SettingsFile == null) return;
        try { if (Prefs.Approve) Start(); else TakeOut(); }
        catch (Exception ex) { Diag.Log("approvals: " + ex.Message); }
    }

    /// <summary>At exit: the hook this island put in goes, and Claude asks on its own again. Uninstalling takes out any.</summary>
    public static void Unload(bool force = false)
    {
        if (SettingsFile == null || !_placed && !force) return;
        try { TakeOut(); } catch (Exception ex) { Diag.Log("approvals: " + ex.Message); }
        Close();
    }

    /// <summary>Your switch. Returns what to tell you: it only says off once the hook is really out.</summary>
    public static string Switch(bool on)
    {
        if (SettingsFile == null) return T("Not while testing", "Não durante um teste");
        if (on && On) return T("Already on", "Já está ligado");
        try
        {
            if (on) Start(); else { TakeOut(); Close(); }
            Prefs.SetApprove(on);
            return on ? T("On. Claude's settings were updated", "Ligado. Os ajustes do Claude foram atualizados") : T("Off. The hook was taken out of Claude's settings", "Desligado. O gancho saiu dos ajustes do Claude");
        }
        catch (InvalidDataException) { return T("Claude's settings file can't be read", "Não consigo ler o arquivo de ajustes do Claude"); }
        catch (Exception ex) { Diag.Log("approvals: " + ex.Message); return T("Couldn't change Claude's settings", "Não consegui mudar os ajustes do Claude"); }
    }

    static bool _placed;

    static void TakeOut()
    {
        if (!File.Exists(SettingsFile)) return;
        if (Read(out _) is not { } root) throw new InvalidDataException("not a JSON object");
        if (Ours(root) != null) Edit(Remove);
        _placed = false;
        File.Delete(Backup(Target()));   // (as it was again: the copy is of no use, and may hold what you keep in there)
    }

    static void Start()
    {
        string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        int port = FirstPort;
        while (true)
            try { Listen(port, key); break; }
            catch (SocketException) when (port < FirstPort + 10) { port++; }
        try { Edit(root => { Remove(root); Add(root, port, key); }, backup: true); _placed = true; }
        catch { Close(); throw; }
    }

    // ---------------------------------------------------------------- the settings file

    /// <summary>The file itself, also when it is kept elsewhere through a link.</summary>
    static string Target() => File.Exists(SettingsFile) ? new FileInfo(SettingsFile!).ResolveLinkTarget(true)?.FullName ?? SettingsFile! : SettingsFile!;
    static string Backup(string file) => file + ".island-backup";

    static JsonObject? Read(out string text)
    {
        text = File.ReadAllText(SettingsFile!);
        try { return JsonNode.Parse(text) as JsonObject; }
        catch (JsonException) { return null; }   // (not ours to repair)
    }

    /// <summary>Changes the file and nothing else in it. If Claude writes to it meanwhile, starts over from what Claude wrote.</summary>
    static void Edit(Action<JsonObject> change, bool backup = false)
    {
        string file = Target();
        for (int tries = 0; ; tries++)
        {
            bool there = File.Exists(file);
            string was = "\n";
            var root = there ? Read(out was) : new JsonObject();
            if (root == null) throw new InvalidDataException("not a JSON object");
            if (backup && there && Ours(root) == null) File.Copy(file, Backup(file), true);
            change(root);
            string nl = was.Contains("\r\n") ? "\r\n" : "\n", tmp = $"{file}.{Guid.NewGuid():N}.tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            try
            {
                File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = nl, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + (was.EndsWith('\n') ? nl : ""));
                if (there && File.ReadAllText(file) != was && tries < 5) continue;
                if (there) File.Replace(tmp, file, null); else File.Move(tmp, file);   // (Replace keeps who may read it)
                return;
            }
            finally { File.Delete(tmp); }
        }
    }

    static bool IsOurs(JsonNode? hook) => hook is JsonObject h && h["url"] is JsonValue v && v.TryGetValue(out string? u) && u.EndsWith(PathName, StringComparison.Ordinal);

    static JsonObject? Ours(JsonObject root) =>
        ((root["hooks"] as JsonObject)?["PermissionRequest"] as JsonArray)?.SelectMany(g => (g as JsonObject)?["hooks"] as JsonArray ?? []).FirstOrDefault(IsOurs) as JsonObject;

    static void Remove(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks || hooks["PermissionRequest"] is not JsonArray groups) return;
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            if ((groups[i] as JsonObject)?["hooks"] is not JsonArray list || !list.Any(IsOurs)) continue;
            for (int k = list.Count - 1; k >= 0; k--) if (IsOurs(list[k])) list.RemoveAt(k);
            if (list.Count == 0) groups.RemoveAt(i);
        }
        if (groups.Count == 0) hooks.Remove("PermissionRequest");
    }

    static void Add(JsonObject root, int port, string key)
    {
        if (root["hooks"] is not JsonObject hooks) root["hooks"] = hooks = new JsonObject();
        if (hooks["PermissionRequest"] is not JsonArray groups) hooks["PermissionRequest"] = groups = new JsonArray();
        groups.Add((JsonNode)new JsonObject
        {
            ["matcher"] = "",
            ["hooks"] = new JsonArray(new JsonObject
            {
                ["type"] = "http", ["url"] = $"http://127.0.0.1:{port}{PathName}",
                ["headers"] = new JsonObject { [KeyHeader] = key }, ["timeout"] = 3600,
            }),
        });
    }

    // ---------------------------------------------------------------- the address

    static void Listen(int port, string key)
    {
        var l = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        l.Start();
        _key = Encoding.ASCII.GetBytes(key);
        _listener = l;
        _ = Accept(l);
        Diag.Log($"approvals: listening on {port}");
    }

    static void Close()
    {
        var l = _listener; _listener = null;
        l?.Stop();
        foreach (var h in _held.Values) h.Release();
        Diag.Log("approvals: closed");
    }

    static async Task Accept(TcpListener l)
    {
        while (_listener == l)
            try
            {
                var c = await l.AcceptTcpClientAsync();
                if (Interlocked.Increment(ref _connections) > MaxConnections) { Interlocked.Decrement(ref _connections); c.Dispose(); continue; }
                _ = Task.Run(async () => { try { await Serve(c)(); } finally { Interlocked.Decrement(ref _connections); } });
            }
            // (a caller that gave up at the door: the next one is let in at once, or many of them would keep Claude waiting)
            catch (SocketException ex) when (_listener == l && ex.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionAborted) { }
            catch (SocketException) when (_listener == l) { await Task.Delay(200); }
            catch (Exception ex) when (ex is ObjectDisposedException or SocketException or InvalidOperationException) { return; }
    }

    static Func<Task> Serve(TcpClient client) => async () =>
    {
        using var _ = client;
        try
        {
            var s = client.GetStream();
            using var slow = new CancellationTokenSource(5000);
            var (ok, body) = await Request(s, slow.Token);
            if (!ok || body == null) { await Respond(s, "403 Forbidden", "{}"); return; }
            using var doc = JsonDocument.Parse(body);
            var o = doc.RootElement;
            if (Str(o, "hook_event_name") != "PermissionRequest" || Str(o, "session_id") is not { } session || Str(o, "tool_name") is not { } tool)
            { await Respond(s, "200 OK", "{}"); return; }

            var ask = new HeldAsk(session, tool, Str(o, "cwd") ?? "", o.TryGetProperty("tool_input", out var ti) ? ti.Clone() : default);
            _held[ask.Id] = ask;
            JsonObject? decision = null;
            try
            {
                var gone = Closed(s);
                if (await Task.WhenAny(ask.Reply.Task, gone) == ask.Reply.Task) decision = await ask.Reply.Task;
                else { Diag.Log($"approvals: {tool} was settled in Claude"); return; }
            }
            finally { ask.Gone = true; _held.TryRemove(ask.Id, out var _); }
            Diag.Log($"approvals: {tool} {decision?["behavior"]?.GetValue<string>() ?? "left to Claude"}");
            await Respond(s, "200 OK", decision == null ? "{}" : new JsonObject
            {
                ["hookSpecificOutput"] = new JsonObject { ["hookEventName"] = "PermissionRequest", ["decision"] = decision },
            }.ToJsonString());
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or ObjectDisposedException or SocketException or FormatException)
        { Diag.Log("approvals: " + ex.GetType().Name); }
    };

    /// <summary>Completes when the other side hangs up.</summary>
    static async Task Closed(NetworkStream s)
    {
        var b = new byte[64];
        try { while (await s.ReadAsync(b) > 0) { } } catch { }
    }

    static async Task<(bool Ok, byte[]? Body)> Request(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[32768]; int n = 0, head;
        while ((head = buf.AsSpan(0, n).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (n == buf.Length) return (false, null);
            int r = await s.ReadAsync(buf.AsMemory(n), ct);
            if (r == 0) return (false, null);
            n += r;
        }
        var lines = Encoding.ASCII.GetString(buf, 0, head).Split("\r\n");
        if (!lines[0].StartsWith($"POST {PathName} ", StringComparison.Ordinal)) return (false, null);
        string? key = null; int len = -1;
        foreach (var l in lines.Skip(1))
        {
            int c = l.IndexOf(':'); if (c < 0) continue;
            string name = l[..c], value = l[(c + 1)..].Trim();
            if (name.Equals(KeyHeader, StringComparison.OrdinalIgnoreCase)) key = value;
            else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && int.TryParse(value, out int v)) len = v;
        }
        if (key == null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(key), _key) || len is < 0 or > MaxBody) return (false, null);
        var body = new byte[len];
        int have = Math.Min(len, n - head - 4);
        buf.AsSpan(head + 4, have).CopyTo(body);
        await s.ReadExactlyAsync(body.AsMemory(have), ct);
        return (true, body);
    }

    static async Task Respond(NetworkStream s, string status, string json)
    {
        var b = Encoding.UTF8.GetBytes(json);
        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {b.Length}\r\nConnection: close\r\n\r\n"));
        await s.WriteAsync(b);
    }

    static string? Str(JsonElement o, string p) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
