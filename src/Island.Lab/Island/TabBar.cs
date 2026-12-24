using System.Diagnostics;
using Island.Lab.Motion;

namespace Island.Lab.Island;

/// <summary>One page of the dashboard.</summary>
public sealed record TabDef(string Id, string En, string InPt) { public string Name => T(En, InPt); }

/// <summary>
/// The dashboard's pages. (Which one is open is not saved: the settings.json of the full island, with its tabs, tasks
/// and notes, is neither read nor written any more.)
/// </summary>
public sealed class TabBar
{
    public static readonly TabDef[] All = 
    [
        new("agents", "Agents", "Agentes"), new("music", "Music", "Música"), new("usage", "Usage", "Uso"),
        new("projects", "Projects", "Projetos"), new("servers", "Servers", "Servidores"), new("pocket", "Pocket", "Bolso"),
        new("settings", "Settings", "Ajustes"),   // (a gear, after the others)
    ];

    /// <summary>A calm spring: about 1% overshoot, no visible bounce (rows gliding).</summary>
    public static readonly SpringSpec Calm = new(0.52f, 0.82f);

    public string Selected { get; private set; } = "agents";

    public void Select(IslandModel m, string id)
    {
        if (id == Selected || !All.Any(d => d.Id == id)) return;
        Selected = id;
        m.TabFade.Snap(0); m.TabFade.To(1);
        m.Bloub.React(Mascot.BloubState.Swirl, m.Clock, 0.9);
        if (id == "servers") m.Servers.Opened(m);
    }

    /// <summary>The folders you used Claude Code in lately, newest first.</summary>
    public List<string> Projects { get; private set; } = [];
    double _projectsAt = -100;

    public void Update(IslandModel m)
    {
        if (m.Mode != Mode.Full || Selected != "projects" || m.Clock - _projectsAt < 20) return;
        _projectsAt = m.Clock;
        if (Showcase.On) Projects = Showcase.RecentProjects();
        else Task.Run(() => Projects = Platform.Shell.RecentProjects(6));
    }

    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Diag.Log("open: " + ex.Message); }
    }

    public static void Reveal(string path) => Platform.Shell.Reveal(path);
}
