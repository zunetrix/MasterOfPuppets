namespace MasterOfPuppets;

internal sealed class XivLaunchEntry {
    public string Name { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public bool AutoLogin { get; set; } = true;
    public bool UseSteamServiceAccount { get; set; } = false;
    public bool UseOtp { get; set; } = false;
    public string RoamingPath { get; set; } = string.Empty;
    public string XivLauncherPath { get; set; } = string.Empty;
    public string ExtraArguments { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Returns a trimmed snapshot of this entry. Used by the launch queue so UI edits
    /// cannot alter a queue that is already running.
    /// </summary>
    public XivLaunchEntry Snapshot() => new() {
        Name = Name?.Trim() ?? string.Empty,
        UserName = UserName?.Trim() ?? string.Empty,
        AutoLogin = AutoLogin,
        UseSteamServiceAccount = UseSteamServiceAccount,
        UseOtp = UseOtp,
        RoamingPath = RoamingPath?.Trim() ?? string.Empty,
        XivLauncherPath = XivLauncherPath?.Trim() ?? string.Empty,
        ExtraArguments = ExtraArguments?.Trim() ?? string.Empty,
        Enabled = Enabled,
    };
}
