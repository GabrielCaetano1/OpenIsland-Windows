using System.Diagnostics;
using System.Text.Json;

namespace Island.Lab.Island;

/// <summary>
/// Your real Claude plan limits — the 5-hour, weekly and Fable windows that <c>/usage</c> shows. Every Claude API
/// response carries them, and Claude Code reports them as a <c>rate_limit_event</c> in stream-json output.
/// We read them from the copies the island runs for side questions, and otherwise from a tiny probe (Haiku, no tools,
/// no MCP, no saved session, about 650 tokens), only when you click the card: nothing asks on its own.
/// The Fable limit (<c>seven_day_overage_included</c>, "Fable limit" in Claude Code) only comes back on a Fable
/// reply, so the probe asks Fable instead (~$0.01) when that number is stale. On a plan without Fable it is refused
/// (at no cost) with no number at all: Haiku is asked then, and Fable not again until the island restarts.
/// </summary>
public sealed class ClaudeLimits
{
    public float? FiveHour, Week, Fable;                // 0..1 used
    public DateTime? FiveResets, WeekResets, FableResets; // local time
    public DateTime UpdatedAt = DateTime.MinValue;
    public string? Error;
    /// <summary>Your plan has no Fable allowance: Claude only answers with it on usage credits.</summary>
    public bool FableNeedsCredits { get; private set; }
    public bool Probing => _probing != 0;

    int _probing;
    DateTime _lastProbe = DateTime.MinValue, _fableAt = DateTime.MinValue, _fableTried = DateTime.MinValue;
    bool _askFable;
    readonly object _lock = new();

    public bool Known => FiveHour != null || Week != null || Fable != null;

    /// <summary>Applies a stream-json <c>rate_limit_event</c> (from a probe or any island agent).</summary>
    public void Apply(JsonElement e)
    {
        if (!e.TryGetProperty("rate_limit_info", out var info)) return;
        bool windows = info.TryGetProperty("unifiedWindows", out var win);
        // a Fable request refused because the Fable allowance is used up names it, without a window
        bool fableOut = info.TryGetProperty("rateLimitType", out var type) && type.ValueKind == JsonValueKind.String && type.ValueEquals("seven_day_overage_included")
                        && info.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.String && st.ValueEquals("rejected");
        if (!windows && !fableOut) return;
        lock (_lock)
        {
            if (windows)
            {
                if (Read(win, "five_hour") is var (f, fr)) { FiveHour = f; FiveResets = fr; }
                if (Read(win, "seven_day") is var (w, wr)) { Week = w; WeekResets = wr; }
                if (Read(win, "seven_day_overage_included") is var (fb, fbr)) { Fable = fb; FableResets = fbr; _fableAt = DateTime.Now; }
            }
            if (fableOut && !(windows && win.TryGetProperty("seven_day_overage_included", out _)))
            {
                Fable = 1; _fableAt = DateTime.Now;
                if (info.TryGetProperty("resetsAt", out var r) && r.TryGetInt64(out var t)) FableResets = DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime;
            }
            UpdatedAt = DateTime.Now;
            Error = null;
        }
    }

    static (float, DateTime?)? Read(JsonElement win, string key)
    {
        if (!win.TryGetProperty(key, out var o) || !o.TryGetProperty("utilization", out var u) || !u.TryGetDouble(out var used)) return null;
        DateTime? resets = o.TryGetProperty("resetsAt", out var r) && r.TryGetInt64(out var t) ? DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime : null;
        return ((float)used, resets);
    }

    /// <summary>
    /// Refreshes in the background if the numbers are older than <paramref name="maxAge"/>, asking Fable (for the Fable
    /// limit too) if that one is older than <paramref name="fableAge"/> and Fable was not already asked that recently.
    /// </summary>
    public void Refresh(TimeSpan maxAge, TimeSpan fableAge)
    {
        if (Showcase.On) { Showcase.Limits(this); return; }
        var now = DateTime.Now;
        bool fable = !FableNeedsCredits && now - _fableAt > fableAge && now - _fableTried > fableAge;
        // (only your click asks: after a failed check, signing in and clicking again must really check again)
        if (now - UpdatedAt < maxAge && !fable || now - _lastProbe < TimeSpan.FromSeconds(_failed ? 5 : 45)) return;
        if (Interlocked.Exchange(ref _probing, 1) == 1) return;
        _lastProbe = now;
        _askFable = fable;
        Error = null;
        if (fable) _fableTried = now;
        new Thread(Probe) { IsBackground = true, Name = "ClaudeLimits", Priority = ThreadPriority.BelowNormal }.Start();
    }

    bool _failed;

    void Probe()
    {
        var before = UpdatedAt;
        try
        {
            if (_askFable) Ask("fable");
            // Fable refused, or its reply came without the windows: Haiku always has the other two
            if (UpdatedAt == before && Error == null) Ask("haiku");
            if (UpdatedAt == before) Error ??= T("Couldn't read your limits", "Não consegui ler seus limites");
        }
        catch (Exception ex) { Error = "Couldn't run claude"; Diag.Log("limits probe: " + ex.Message); }
        finally
        {
            _failed = UpdatedAt == before;
            Diag.Log("limits probe: " + (_failed ? Error : "ok") + (FableNeedsCredits ? " (Fable needs credits)" : ""));
            Interlocked.Exchange(ref _probing, 0);
        }
    }

    /// <summary>One tiny question to <paramref name="model"/>, for the limits that come with its answer.</summary>
    void Ask(string model)
    {
        var psi = new ProcessStartInfo(AgentRunner.ClaudeExe())
        {
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var a in new[] { "-p", "ok", "--model", model, "--system-prompt", "Reply with: ok", "--tools", "",
                                  "--strict-mcp-config", "--setting-sources", "", "--disable-slash-commands",
                                  "--no-session-persistence", "--output-format", "stream-json", "--verbose" })
            psi.ArgumentList.Add(a);
        foreach (var k in psi.Environment.Keys.ToList())
            if (k.StartsWith("CLAUDE_CODE_", StringComparison.OrdinalIgnoreCase) || k.Equals("CLAUDECODE", StringComparison.OrdinalIgnoreCase))
                psi.Environment.Remove(k);
        Diag.Log($"limits probe: asking {model}");
        using var p = Process.Start(psi)!;
        // it is a background errand: it must never take the processor from what you are doing (or from the island)
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        p.StandardInput.Close();
        _ = p.StandardError.ReadToEndAsync();
        var read = Task.Run(() =>
        {
            string? line;
            while ((line = p.StandardOutput.ReadLine()) != null)
            {
                // the result line closes the reply: every limit it carried has been read by now
                if (line.Contains("\"type\":\"result\""))
                {
                    if (line.Contains("\"is_error\":true")) Diag.Log($"limits probe: {model} refused: {line[..Math.Min(line.Length, 300)]}");
                    if (line.Contains("authenticat", StringComparison.OrdinalIgnoreCase) || line.Contains("/login")) Error = T("Claude's sign-in has expired", "O login do Claude expirou");
                    break;
                }
                if (!line.Contains("rate_limit_event")) continue;
                if (model == "fable" && line.Contains("\"credits_required\"")) FableNeedsCredits = true;
                try { using var doc = JsonDocument.Parse(line); Apply(doc.RootElement); } catch { }
            }
        });
        // the numbers are all we came for: Claude shutting down afterwards (0.7 s on a good day, 30 s on a bad one)
        // is not worth waiting for, and "Checking your limits..." stays up for as long as this runs
        if (!read.Wait(30000)) Error = T("Limits check timed out", "A consulta demorou demais");
        try { if (!p.HasExited) p.Kill(true); } catch { }
    }
}
