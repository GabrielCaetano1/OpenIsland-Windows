using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace Island.Lab.Platform;

/// <summary>
/// Care with what comes from a transcript or a web page. Paths, commands and names there were written by a model or by a
/// stranger: they are shown as they are, never run together into a command line, and never reach the network by themselves.
/// </summary>
public static class Safe
{
    /// <summary>A plain path on a drive of this PC: no quotes, no control characters, no network share.</summary>
    public static bool IsLocalPath(string p) =>
        p.Length > 3 && char.IsAsciiLetter(p[0]) && p[1] == ':' && p[2] is '\\' or '/' && !p.Any(ch => ch < ' ' || ch is '"' or '<' or '>' or '|' or '?' or '*');

    /// <summary>
    /// The text with whatever doesn't show, or turns the text around, made visible (□): nothing may hide in what you allow.
    /// </summary>
    public static string Plain(string text, bool lines = false)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var r in text.EnumerateRunes())
        {
            if (r.Value == '\n' && lines) { sb.Append('\n'); continue; }
            if (r.Value is '\n' or '\t') { sb.Append(' '); continue; }
            if (r.Value == '\r') continue;
            var cat = Rune.GetUnicodeCategory(r);
            bool hidden = cat is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.OtherNotAssigned
                || r.Value is 0x115F or 0x1160 or 0x3164 or 0xFFA0 or 0x2800;
            if (hidden) sb.Append('□'); else sb.Append(r.ToString());
        }
        return sb.ToString();
    }

    public static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    public static readonly string PowerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    // ---------------------------------------------------------------- the web

    /// <summary>A web client that never talks to this PC or the local network, wherever a page or a redirect points it.</summary>
    public static HttpClient Web(TimeSpan timeout, long maxBytes) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = true, MaxAutomaticRedirections = 5,
        ConnectCallback = async (ctx, ct) =>
        {
            string host = ctx.DnsEndPoint.Host.Trim('[', ']');
            var all = await Dns.GetHostAddressesAsync(host, ct);
            // (the proxy set in Windows may well be on the local network)
            bool proxy = ctx.InitialRequestMessage.RequestUri is { } u && HttpClient.DefaultProxy.GetProxy(u) is { } p
                && p.Port == ctx.DnsEndPoint.Port && p.IdnHost.Equals(host, StringComparison.OrdinalIgnoreCase);
            var ok = proxy ? all : all.Where(IsPublic).ToArray();
            if (ok.Length == 0) throw new HttpRequestException("not a public address");
            var s = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await s.ConnectAsync(ok, ctx.DnsEndPoint.Port, ct); return new NetworkStream(s, ownsSocket: true); }
            catch { s.Dispose(); throw; }
        },
    }) { Timeout = timeout, MaxResponseContentBufferSize = maxBytes };

    public static bool IsPublic(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a)) return false;
        var b = a.GetAddressBytes();
        if (b.Length == 4)
            return !(b[0] is 0 or 10 or >= 224 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] is >= 64 and < 128);
        return !(a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || a.IsIPv6UniqueLocal || a.Equals(IPAddress.IPv6Any));
    }
}
