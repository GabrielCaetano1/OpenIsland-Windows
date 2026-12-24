namespace Island.Lab.Platform;

/// <summary>
/// Whether Claude is open on this PC: the app (also while it sits in the notification area) or Claude Code in a terminal.
/// Looks every second and a half, and only while the island is set to come and go with it.
/// </summary>
public static class ClaudeWatch
{
    /// <summary>Dev (ISLAND_CLAUDE=name.exe): watches another program instead, to check this without closing Claude.</summary>
    static readonly string Exe = Environment.GetEnvironmentVariable("ISLAND_CLAUDE") ?? "claude.exe";
    static readonly ManualResetEventSlim _go = new(false);
    static bool _started;

    /// <summary>Claude is open. True until the first look says otherwise.</summary>
    public static volatile bool Running = true;

    public static bool On
    {
        get => _go.IsSet;
        set
        {
            if (!value) { _go.Reset(); return; }
            if (_go.IsSet) return;
            Look();
            _go.Set();
            if (_started) return;
            _started = true;
            new Thread(Loop) { IsBackground = true, Name = "ClaudeWatch", Priority = ThreadPriority.BelowNormal }.Start();
        }
    }

    static void Look()
    {
        // (not the copies the island itself starts for your side questions)
        try { Running = Processes.AnyNamed(Exe, exceptChildOf: Environment.ProcessId); }
        catch (Exception ex) { Diag.Log("claude watch: " + ex.Message); }
    }

    static void Loop()
    {
        while (true) { _go.Wait(); Look(); Thread.Sleep(1500); }
    }
}
