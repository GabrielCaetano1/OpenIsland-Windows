using System.Runtime.InteropServices;

namespace Island.Lab.Platform;

/// <summary>
/// Two short chimes, made here (no files): one rises when an agent needs you, one settles when an agent has finished.
/// Off unless you turn them on in Settings. Windows mixes them with its own sounds, at the volume you gave those.
/// </summary>
public static class Sounds
{
    const int Rate = 44100;
    /// <summary>(Windows reads the sound while it plays, so it stays where it is for good.)</summary>
    static nint _needs, _done;
    static long _last = long.MinValue / 2;

    public static void NeedsYou() => Play(ref _needs, [(0, 659.3), (0.13, 987.8)]);
    public static void Done() => Play(ref _done, [(0, 783.99), (0.12, 659.3), (0.24, 523.3)]);

    static void Play(ref nint sound, (double At, double Hz)[] notes)
    {
        // (several agents at the same moment are one sound)
        long now = Environment.TickCount64;
        if (now - _last < 1200) return;
        _last = now;
        if (sound == 0)
        {
            var wav = Wave(notes);
            sound = Marshal.AllocHGlobal(wav.Length);
            Marshal.Copy(wav, 0, sound, wav.Length);
        }
        const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4, SND_SYSTEM = 0x200000;
        bool ok = PlaySoundW(sound, 0, SND_ASYNC | SND_NODEFAULT | SND_MEMORY | SND_SYSTEM);
        Diag.Log($"sound played={ok}");
    }

    /// <summary>The notes as a WAV: soft bells that die away on their own.</summary>
    public static byte[] Wave((double At, double Hz)[] notes)
    {
        int n = (int)(Rate * (notes[^1].At + 0.55));
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++)
        {
            double v = 0;
            foreach (var (at, hz) in notes)
            {
                double t = i / (double)Rate - at;
                if (t < 0) continue;
                double a = Math.Min(1, t / 0.006) * Math.Exp(-t * 9);   // (6 ms to come in: no click)
                v += a * (Math.Sin(2 * Math.PI * hz * t) + 0.22 * Math.Sin(4 * Math.PI * hz * t) * Math.Exp(-t * 14));
            }
            v *= Math.Min(1, (n - i) / (Rate * 0.03));
            w.Write((short)(Math.Clamp(v * 0.2, -1, 1) * short.MaxValue));
        }
        w.Flush();
        return ms.ToArray();
    }

    [DllImport("winmm")] static extern bool PlaySoundW(nint sound, nint module, uint flags);
}
