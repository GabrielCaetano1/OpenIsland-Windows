global using static Island.Lab.Island.Lang;
using System.Runtime.InteropServices;

namespace Island.Lab.Island;

/// <summary>
/// The language of the island's words: Portuguese or English, side by side where each text is used. It follows Windows
/// unless you pick one in Settings. (The app runs without .NET's culture data, so the names of days and months are here.)
/// </summary>
public static class Lang
{
    static readonly bool SystemPt = (GetUserDefaultUILanguage() & 0x3FF) == 0x16 /* LANG_PORTUGUESE */;

    /// <summary>The words are in Portuguese.</summary>
    public static bool Pt { get; private set; } = SystemPt;
    /// <summary>Grows when the language changes: what was already put into words is worded again.</summary>
    public static volatile int Version;

    /// <summary>0: as Windows, 1: Portuguese, 2: English.</summary>
    public static void Use(int choice)
    {
        bool pt = choice == 0 ? SystemPt : choice == 1;
        if (pt == Pt) return;
        Pt = pt; Version++;
    }

    public static string T(string en, string pt) => Pt ? pt : en;

    /// <summary>A number as this language writes it (1.5 or 1,5).</summary>
    public static string Dec(string number) => Pt ? number.Replace('.', ',') : number;

    static readonly string[] Days = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"],
        Months = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    public static string Day(DateTime t) => Pt ? Days[(int)t.DayOfWeek] : t.ToString("ddd");
    public static string MonthDay(DateTime t) => Pt ? $"{t.Day} {Months[t.Month - 1]}" : t.ToString("MMM d");

    [DllImport("kernel32")] static extern ushort GetUserDefaultUILanguage();
}
