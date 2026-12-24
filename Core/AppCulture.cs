using System.Globalization;

namespace TrapShack.Core;

/// <summary>
/// The app speaks English, so its dates and numbers do too, whatever language Windows is in. Otherwise "3 Jan 2026"
/// mixes in month names of that language, and on Thai or Saudi PCs backup folders and dates get another calendar's year.
/// Your choice between a 12 and a 24 hour clock is kept.
/// </summary>
public static class AppCulture
{
    public static void Use()
    {
        var hours24 = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('H');
        var english = new CultureInfo("en-US", false);
        english.DateTimeFormat.ShortTimePattern = hours24 ? "HH:mm" : "h:mm tt";
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.ReadOnly(english);
    }
}
