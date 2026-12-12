using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// Hides one page of the Settings app. Windows keeps every hidden page in a single text value ("hide:home;aicomponents"),
/// so this adds and removes just its own page and never disturbs the others.
/// </summary>
public sealed class SettingsPageAction : TweakAction
{
    public const string KeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    public const string ValueName = "SettingsPageVisibility";
    const string Prefix = "hide:";

    readonly RegistryHive _hive;
    readonly string _page;

    public SettingsPageAction(RegistryHive hive, string page) { _hive = hive; _page = page; }

    public RegistryHive Hive => _hive;
    public override bool NeedsAdmin => _hive != RegistryHive.CurrentUser;

    public override string Describe() => $"{RegText.Hive(_hive)}\\{KeyPath}  →  {ValueName} hides \"{_page}\"";

    string Current => RegUtil.ReadString(_hive, KeyPath, ValueName) ?? "";

    List<string> Hidden() => Current.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
        ? Current[Prefix.Length..].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
        : new List<string>();

    bool IsMine(string page) => string.Equals(page, _page, StringComparison.OrdinalIgnoreCase);

    public override bool IsApplied() => Hidden().Any(IsMine);

    public override string? Capture() => IsApplied() ? "hidden" : "shown";

    public override void Apply()
    {
        if (Current.StartsWith("showonly:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("This PC already has a policy that shows only certain Settings pages, so it was left alone.");
        Write(Hidden().Append(_page));
    }

    public override void Revert(string? saved)
    {
        if (IsApplied()) Write(Hidden().Where(p => !IsMine(p)));
    }

    void Write(IEnumerable<string> pages)
    {
        var list = pages.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        using var b = RegUtil.Base(_hive);
        using var k = b.CreateSubKey(KeyPath, true);
        if (list.Count > 0) k.SetValue(ValueName, Prefix + string.Join(";", list), RegistryValueKind.String);
        else k.DeleteValue(ValueName, false);
    }
}
