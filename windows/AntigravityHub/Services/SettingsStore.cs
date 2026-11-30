using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using AntigravityHub.Models;

namespace AntigravityHub.Services;

public sealed class ShortcutBackupEntry
{
    public string TargetPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public string IconLocation { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public sealed class SettingsData
{
    public HudMode HudMode { get; set; } = HudMode.DynamicIsland;
    public HudBannerStyle HudBannerStyle { get; set; } = HudBannerStyle.Solid;
    public HubRunMode RunMode { get; set; } = HubRunMode.BundledWithAntigravity;
    public bool HasCompletedFirstRunAutoBind { get; set; }
    public AppAppearanceMode AppearanceMode { get; set; } = AppAppearanceMode.System;
    public IslandAnchor IslandAnchor { get; set; } = IslandAnchor.TopCenter;
    public SideRailEdge SideRailEdge { get; set; } = SideRailEdge.RightEdge;
    public bool OnlyShowWhenAntigravityActive { get; set; } = true;
    public bool ShowTrayTooltipQuota { get; set; } = true;
    public bool MaskEmailForPrivacy { get; set; }
    public bool EnableMultiAccountEnhancements { get; set; }
    public bool ControlCenterPinned { get; set; }
    public bool EnableLowQuotaAlerts { get; set; } = true;

    public double? CustomIslandLeft { get; set; }
    public double? CustomIslandTop { get; set; }
    public double? CustomSideLeft { get; set; }
    public double? CustomSideTop { get; set; }
    public double? CustomControlCenterLeft { get; set; }
    public double? CustomControlCenterTop { get; set; }
    public string? OfficialProtocolBackupCommand { get; set; }

    public Dictionary<string, CachedAccountBadge> CachedBadgesByHome { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ShortcutBackupEntry> ShortcutBackups { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class SettingsStore : INotifyPropertyChanged
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static SettingsStore Shared { get; } = new();

    private readonly string _settingsFilePath;
    private readonly SettingsData _data;

    public event PropertyChangedEventHandler? PropertyChanged;

    private SettingsStore()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "AntigravityHub");
        Directory.CreateDirectory(dir);
        _settingsFilePath = Path.Combine(dir, "settings.json");
        _data = LoadFromDisk();
    }

    public HudMode HudMode
    {
        get => _data.HudMode;
        set { if (_data.HudMode != value) { _data.HudMode = value; Save(); OnChanged(); } }
    }

    public HudBannerStyle HudBannerStyle
    {
        get => _data.HudBannerStyle;
        set { if (_data.HudBannerStyle != value) { _data.HudBannerStyle = value; Save(); OnChanged(); } }
    }

    public HubRunMode RunMode
    {
        get => _data.RunMode;
        set { if (_data.RunMode != value) { _data.RunMode = value; Save(); OnChanged(); } }
    }

    public bool HasCompletedFirstRunAutoBind
    {
        get => _data.HasCompletedFirstRunAutoBind;
        set { if (_data.HasCompletedFirstRunAutoBind != value) { _data.HasCompletedFirstRunAutoBind = value; Save(); OnChanged(); } }
    }

    public AppAppearanceMode AppearanceMode
    {
        get => _data.AppearanceMode;
        set { if (_data.AppearanceMode != value) { _data.AppearanceMode = value; Save(); OnChanged(); } }
    }

    public IslandAnchor IslandAnchor
    {
        get => _data.IslandAnchor;
        set { if (_data.IslandAnchor != value) { _data.IslandAnchor = value; Save(); OnChanged(); } }
    }

    public SideRailEdge SideRailEdge
    {
        get => _data.SideRailEdge;
        set { if (_data.SideRailEdge != value) { _data.SideRailEdge = value; Save(); OnChanged(); } }
    }

    public bool OnlyShowWhenAntigravityActive
    {
        get => _data.OnlyShowWhenAntigravityActive;
        set
        {
            if (_data.OnlyShowWhenAntigravityActive != value)
            {
                _data.OnlyShowWhenAntigravityActive = value;
                Save();
                OnChanged();
                OnChanged(nameof(HudVisibilityPolicy));
            }
        }
    }

    public HudVisibilityPolicy HudVisibilityPolicy
    {
        get => OnlyShowWhenAntigravityActive ? HudVisibilityPolicy.FollowAntigravity : HudVisibilityPolicy.AlwaysOnTop;
        set => OnlyShowWhenAntigravityActive = value == HudVisibilityPolicy.FollowAntigravity;
    }

    public bool ShowTrayTooltipQuota
    {
        get => _data.ShowTrayTooltipQuota;
        set { if (_data.ShowTrayTooltipQuota != value) { _data.ShowTrayTooltipQuota = value; Save(); OnChanged(); } }
    }

    public bool MaskEmailForPrivacy
    {
        get => _data.MaskEmailForPrivacy;
        set { if (_data.MaskEmailForPrivacy != value) { _data.MaskEmailForPrivacy = value; Save(); OnChanged(); } }
    }

    public bool EnableMultiAccountEnhancements
    {
        get => _data.EnableMultiAccountEnhancements;
        set { if (_data.EnableMultiAccountEnhancements != value) { _data.EnableMultiAccountEnhancements = value; Save(); OnChanged(); } }
    }

    public bool ControlCenterPinned
    {
        get => _data.ControlCenterPinned;
        set { if (_data.ControlCenterPinned != value) { _data.ControlCenterPinned = value; Save(); OnChanged(); } }
    }

    public bool EnableLowQuotaAlerts
    {
        get => _data.EnableLowQuotaAlerts;
        set { if (_data.EnableLowQuotaAlerts != value) { _data.EnableLowQuotaAlerts = value; Save(); OnChanged(); } }
    }

    public bool LaunchAtLogin
    {
        get => StartupManager.IsEnabled;
        set
        {
            if (StartupManager.SetEnabled(value))
            {
                OnChanged();
            }
        }
    }

    public string? OfficialProtocolBackupCommand
    {
        get => _data.OfficialProtocolBackupCommand;
        set
        {
            if (_data.OfficialProtocolBackupCommand != value)
            {
                _data.OfficialProtocolBackupCommand = value;
                Save();
                OnChanged();
            }
        }
    }

    public double? CustomIslandLeft
    {
        get => _data.CustomIslandLeft;
        set { _data.CustomIslandLeft = value; Save(); OnChanged(); }
    }

    public double? CustomIslandTop
    {
        get => _data.CustomIslandTop;
        set { _data.CustomIslandTop = value; Save(); OnChanged(); }
    }

    public double? CustomSideLeft
    {
        get => _data.CustomSideLeft;
        set { _data.CustomSideLeft = value; Save(); OnChanged(); }
    }

    public double? CustomSideTop
    {
        get => _data.CustomSideTop;
        set { _data.CustomSideTop = value; Save(); OnChanged(); }
    }

    public double? CustomControlCenterLeft
    {
        get => _data.CustomControlCenterLeft;
        set { _data.CustomControlCenterLeft = value; Save(); OnChanged(); }
    }

    public double? CustomControlCenterTop
    {
        get => _data.CustomControlCenterTop;
        set { _data.CustomControlCenterTop = value; Save(); OnChanged(); }
    }

    public CachedAccountBadge? GetCachedBadge(string homePath) =>
        _data.CachedBadgesByHome.TryGetValue(homePath, out var badge) ? badge : null;

    public void SaveCachedBadge(string homePath, string? planDisplayName, string? accountEmail)
    {
        if (string.IsNullOrWhiteSpace(planDisplayName) && string.IsNullOrWhiteSpace(accountEmail))
            return;

        if (!_data.CachedBadgesByHome.TryGetValue(homePath, out var cur))
        {
            cur = new CachedAccountBadge();
            _data.CachedBadgesByHome[homePath] = cur;
        }

        if (!string.IsNullOrWhiteSpace(planDisplayName)) cur.PlanDisplayName = planDisplayName;
        if (!string.IsNullOrWhiteSpace(accountEmail)) cur.AccountEmail = accountEmail;
        Save();
    }

    public ShortcutBackupEntry? GetShortcutBackup(string shortcutPath) =>
        _data.ShortcutBackups.TryGetValue(shortcutPath, out var entry) ? entry : null;

    public void SaveShortcutBackup(string shortcutPath, ShortcutBackupEntry entry)
    {
        _data.ShortcutBackups[shortcutPath] = entry;
        Save();
    }

    public void RemoveShortcutBackup(string shortcutPath)
    {
        if (_data.ShortcutBackups.Remove(shortcutPath))
        {
            Save();
        }
    }

    public IReadOnlyDictionary<string, ShortcutBackupEntry> GetAllShortcutBackups() => _data.ShortcutBackups;

    public void ResetAllWindowPositions()
    {
        _data.IslandAnchor = IslandAnchor.TopCenter;
        _data.SideRailEdge = SideRailEdge.RightEdge;
        _data.CustomIslandLeft = null;
        _data.CustomIslandTop = null;
        _data.CustomSideLeft = null;
        _data.CustomSideTop = null;
        _data.CustomControlCenterLeft = null;
        _data.CustomControlCenterTop = null;
        Save();
        OnChanged(string.Empty);
    }

    private SettingsData LoadFromDisk()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                var json = File.ReadAllText(_settingsFilePath);
                var loaded = JsonSerializer.Deserialize<SettingsData>(json, JsonOptions);
                if (loaded != null)
                {
                    loaded.CachedBadgesByHome ??= new Dictionary<string, CachedAccountBadge>(StringComparer.OrdinalIgnoreCase);
                    loaded.ShortcutBackups ??= new Dictionary<string, ShortcutBackupEntry>(StringComparer.OrdinalIgnoreCase);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupt settings file
        }
        return new SettingsData();
    }

    private void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(_data, JsonOptions);
            var tmp = _settingsFilePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _settingsFilePath, overwrite: true);
        }
        catch
        {
            // Non-fatal settings write failure
        }
    }

    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
