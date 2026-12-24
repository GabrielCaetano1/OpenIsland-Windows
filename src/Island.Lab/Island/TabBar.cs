using System.Diagnostics;
using Island.Lab.Motion;

namespace Island.Lab.Island;

/// <summary>One page of the dashboard.</summary>
public sealed record TabDef(string Id, string Name);

/// <summary>
/// The dashboard's two pages: your Claude usage and the Pocket. (Which one is open is not saved: the settings.json of
/// the full island, with its tabs, tasks and notes, is neither read nor written any more.)
/// </summary>
public sealed class TabBar
{
    public static readonly TabDef[] All = [new("usage", "Usage"), new("pocket", "Pocket")];

    /// <summary>A calm spring: about 1% overshoot, no visible bounce (rows gliding).</summary>
    public static readonly SpringSpec Calm = new(0.52f, 0.82f);

    public string Selected { get; private set; } = "usage";

    public void Select(IslandModel m, string id)
    {
        if (id == Selected || !All.Any(d => d.Id == id)) return;
        Selected = id;
        m.TabFade.Snap(0); m.TabFade.To(1);
        m.Bloub.React(Mascot.BloubState.Swirl, m.Clock, 0.9);
    }

    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Diag.Log("open: " + ex.Message); }
    }

    public static void Reveal(string path)
    {
        try { Process.Start("explorer.exe", $"/select,\"{path}\""); }
        catch (Exception ex) { Diag.Log("reveal: " + ex.Message); }
    }
}
