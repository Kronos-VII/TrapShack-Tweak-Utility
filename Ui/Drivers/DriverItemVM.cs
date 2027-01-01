using TrapShack.Core.Drivers;

namespace TrapShack.Ui.Drivers;

/// <summary>One "update ready" row.</summary>
public sealed class OfferVM : DetailRow, IFindable
{
    public override Details Details => new(Name, Sub, new("You have", From), new("New version", To), new("Released", Dates), new("Checked by", Badge), new("From the maker", HasInfo ? Description : ""));

    string IFindable.Words => $"{Name} {Sub} {To}";
    public DriverOffer Offer { get; }
    public OfferVM(DriverOffer offer) { Offer = offer; _selected = true; }

    bool _selected;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    string _status = "";
    /// <summary>"", "Installing", "Done", "Failed" while/after installing.</summary>
    public string Status { get => _status; set { Set(ref _status, value); Raise(nameof(StatusGlyph)); } }
    string _statusText = "";
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }
    public string StatusGlyph => Status switch { "Done" => "", "Failed" => "", "Installing" => "", _ => "" };

    public string Name => Offer.DeviceName;
    public string Sub => string.Join(", ", new[] { Offer.Category, Offer.Provider, DriverVersion.Size(Offer.SizeBytes),
                                                   Offer.Source == OfferSource.AmdChipset ? "AMD's standard install, same as its installer's default" : "" }.Where(s => s.Length > 0));
    public string From => Offer.IsMissingDriver ? "No driver" : (Offer.CurrentVersion.Length > 0 ? Offer.CurrentVersion : "Unknown");
    public string To => Offer.NewVersion.Length > 0 ? Offer.NewVersion : "Newer";
    public string Dates => Offer.NewDate is { } nd
        ? (Offer.CurrentDate is { } cd ? $"{cd:MMM yyyy}  →  {nd:MMM yyyy}" : $"Released {nd:MMM yyyy}")
        : "";
    public string Badge => Offer.VerifiedBy;
    /// <summary>Every driver here is checked and nearly all by Microsoft, which the page says once. Only the exceptions carry a label.</summary>
    public string MarkWord => HasBadge ? Badge : "";
    public bool HasBadge => Badge.Length > 0 && Badge != "Microsoft verified";

    public bool HasInfo => Offer.Description.Length > 0 || Offer.InfoUrl.Length > 0;
    public bool HasInfoUrl => Offer.InfoUrl.Length > 0;
    public string Description => Offer.Description.Length > 0 ? Offer.Description
        : "The maker didn't include notes with this driver. Their page may have more.";
    bool _showInfo;
    public bool ShowInfo { get => _showInfo; set => Set(ref _showInfo, value); }
    public string Icon => Glyphs.ForCategory(Offer.Category);
}

/// <summary>One "managed by maker app" row.</summary>
public sealed class ToolVM : DetailRow, IFindable
{
    public override Details Details => new(Title, Detail, new("Software", Found), new("Good to know", Tool.Kind == ToolKind.Motherboard ? "Only update a BIOS when it fixes something you have. Follow the maker's own steps." : ""));
    string IFindable.Words => $"{Title} {Detail} {AppName} {Kind}";
    public MakerTool Tool { get; }
    public ToolVM(MakerTool t) => Tool = t;

    public string Title => Tool.Title;
    public string AppName => Tool.AppName;
    public string Detail => Tool.Detail;
    public string Kind => Tool.Kind switch
    {
        ToolKind.Graphics => "Graphics", ToolKind.Chipset => "Chipset", ToolKind.Motherboard => "Motherboard & BIOS",
        ToolKind.Laptop => "Laptop", _ => "Peripherals",
    };
    public string Icon => Tool.Kind switch
    {
        ToolKind.Graphics => "gpu", ToolKind.Chipset => "", ToolKind.Motherboard => "board", ToolKind.Laptop => "", _ => "",
    };
    public bool HasApp => Tool.App != null;
    public string AppButton => Tool.App != null ? "Open " + Tool.App.Name : "";
    public string Found => Tool.App != null ? $"{Tool.App.Name} installed" : (Tool.AppName.Length > 0 ? $"{Tool.AppName} not installed" : "");
    /// <summary>The page button shows when the app isn't installed, and always for the board (its BIOS page).</summary>
    public bool HasUrl => Tool.Url.Length > 0 && (Tool.App == null || Tool.Kind == ToolKind.Motherboard);
    public string UrlButton => Tool.UrlLabel;
}

/// <summary>One driver from the last install, checked against what Windows uses now.</summary>
public sealed class LastVM : DetailRow, IFindable
{
    public override Details Details => new(Name, Status, new DetailPart("Version", Change));
    string IFindable.Words => $"{Name} {Status}";
    public InstallHistory.Check Check { get; }
    public LastVM(InstallHistory.Check c) => Check = c;
    public string Name => Check.Entry.Device;
    public string Change => $"{(Check.Entry.From.Length > 0 ? Check.Entry.From : "No driver")}  →  {Check.Entry.To}";
    public string Status => Check.Text;
    public string Glyph => Check.Confirmed switch { true => "\uE73E", null => "\uE777", _ => "\uE7BA" };
    public string State => Check.Confirmed switch { true => "ok", null => "wait", _ => "bad" };
}

/// <summary>A saved driver that can be put back.</summary>
public sealed class SavedVM : DetailRow, IFindable
{
    public override Details Details => new(Name, Sub, new("In use now", Now), new("Putting it back", CanPutBack ? "A restore point and a copy of the driver you have now are made first." : State == "In use now" ? "This is the version in use, so there is nothing to put back." : "Its device isn't connected."));
    string IFindable.Words => $"{Name} {Sub} {State}";
    public SavedDriver Saved { get; }
    /// <param name="device">The device it is for, or null when it isn't connected.</param>
    public SavedVM(SavedDriver s, DeviceInfo? device)
    {
        Saved = s;
        Name = s.Device.Length > 0 ? s.Device : device?.Name is { Length: > 0 } n ? n : s.Provider.Length > 0 ? s.Provider + " driver" : "Driver";
        State = device == null ? "Not connected" : SavedDrivers.SameVersion(device.DriverVersion, s.Version) ? "In use now" : "";
        Now = device?.DriverVersion ?? "";
        Icon = Glyphs.ForCategory(DriverScanner.Category(device?.Class ?? ""));
    }
    public string Name { get; }
    public string Now { get; }
    public string Icon { get; }
    public string Sub => $"Version {Saved.Version}" + (Saved.Date is { } d ? $" from {d:MMM yyyy}" : "") + $", saved {Saved.Saved:d MMM yyyy}";
    public string State { get; }
    public bool HasState => State.Length > 0;
    public bool CanPutBack => !HasState;
}

/// <summary>One "up to date" row.</summary>
public sealed class DeviceVM : DetailRow, IFindable
{
    public override Details Details => new(Name, Sub, new("Version", Version), new("Age", Date));
    string IFindable.Words => $"{Name} {Sub} {Version}";
    public DeviceInfo Device { get; }
    public DeviceVM(DeviceInfo d) => Device = d;
    public string Name => Device.Name;
    public string Sub => string.Join(", ", new[] { DriverScanner.Category(Device.Class), Device.DriverProvider }.Where(s => s.Length > 0));
    public string Version => Device.DriverVersion;
    public string Icon => Glyphs.ForCategory(DriverScanner.Category(Device.Class));
    public string Date => AgeOf(Device, DateTime.Today);

    /// <summary>"Mar 2026, 9 months old". Windows' own drivers all carry a made-up date from 2006 and come with Windows updates, so they get no age.</summary>
    public static string AgeOf(DeviceInfo device, DateTime today)
    {
        if (device.DriverProvider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) return "Comes with Windows";
        if (device.DriverDate is not { } d) return "";
        if (d.Year < 2010 || d.Date > today) return d.Year < 2010 ? "" : d.ToString("MMM yyyy");   // some makers write an old date on purpose, so Windows never prefers theirs
        var months = (today.Year - d.Year) * 12 + today.Month - d.Month;
        return $"{d:MMM yyyy}, " + (months < 1 ? "new" : months < 24 ? Words.Count(months, "month") + " old" : Words.Count(months / 12, "year") + " old");
    }
}

static class Glyphs
{
    public static string ForCategory(string c) => c switch
    {
        "Network" => "", "Bluetooth" => "", "Audio" => "", "Chipset" => "", "USB" => "",
        "Storage" => "", "Camera" => "", "Input" => "", "Missing driver" => "", "Fingerprint" => "",
        "Graphics" => "gpu", "Monitor" => "\uE7F4", "USB device" => "\uE88E", "Sensors" => "\uE964",
        _ => "\uE950",
    };
}
