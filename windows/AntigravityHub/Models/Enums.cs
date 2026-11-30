namespace AntigravityHub.Models;

public enum HudMode
{
    DynamicIsland,
    SideRail,
    Hidden
}

public enum IslandAnchor
{
    TopCenter,
    TopRight,
    FreeDrag
}

public enum SideRailEdge
{
    RightEdge,
    LeftEdge,
    FreeDrag
}

public enum HudVisibilityPolicy
{
    FollowAntigravity,
    AlwaysOnTop
}

public enum HudBannerStyle
{
    Solid,
    Gradient
}

public enum HubRunMode
{
    BundledWithAntigravity,
    AlwaysResident
}

public enum AntigravityBindingStatus
{
    Bound,
    NotBound,
    OfficialNotFound
}

public enum SmartRouterStatus
{
    Active,
    InstalledInactive,
    NotInstalled
}

public enum AppAppearanceMode
{
    System,
    Dark,
    Light
}

public enum OfficialQuotaStatusKind
{
    Loading,
    Loaded,
    NeedsLogin,
    CliNotFound,
    CliOutdated,
    Unavailable
}

public static class EnumDisplayExtensions
{
    public static string TitleCN(this HudMode mode) => mode switch
    {
        HudMode.DynamicIsland => "顶部横幅",
        HudMode.SideRail => "侧边面板",
        HudMode.Hidden => "仅托盘图标",
        _ => "顶部横幅"
    };

    public static string TitleCN(this IslandAnchor anchor) => anchor switch
    {
        IslandAnchor.TopCenter => "窗口顶部居中",
        IslandAnchor.TopRight => "窗口右上角",
        IslandAnchor.FreeDrag => "自由拖拽",
        _ => "窗口顶部居中"
    };

    public static string TitleCN(this SideRailEdge edge) => edge switch
    {
        SideRailEdge.RightEdge => "窗口右侧",
        SideRailEdge.LeftEdge => "窗口左侧",
        SideRailEdge.FreeDrag => "自由拖拽",
        _ => "窗口右侧"
    };

    public static string TitleCN(this HudVisibilityPolicy policy) => policy switch
    {
        HudVisibilityPolicy.FollowAntigravity => "跟随 Antigravity 窗口",
        HudVisibilityPolicy.AlwaysOnTop => "全局始终置顶",
        _ => "跟随 Antigravity 窗口"
    };

    public static string SubtitleCN(this HudVisibilityPolicy policy) => policy switch
    {
        HudVisibilityPolicy.FollowAntigravity => "切到其他软件自动隐藏，切回即跟随",
        HudVisibilityPolicy.AlwaysOnTop => "固定在屏幕最顶层，切窗口也不消失",
        _ => string.Empty
    };

    public static string TitleCN(this AppAppearanceMode mode) => mode switch
    {
        AppAppearanceMode.System => "跟随系统",
        AppAppearanceMode.Dark => "深色模式",
        AppAppearanceMode.Light => "浅色模式",
        _ => "跟随系统"
    };

    public static string TitleCN(this HudBannerStyle style) => style switch
    {
        HudBannerStyle.Solid => "纯色背景（推荐）",
        HudBannerStyle.Gradient => "流光渐变",
        _ => "纯色背景（推荐）"
    };

    public static string TitleCN(this HubRunMode mode) => mode switch
    {
        HubRunMode.BundledWithAntigravity => "随 Antigravity 一起启停（推荐）",
        HubRunMode.AlwaysResident => "独立托盘常驻（类似 Mac）",
        _ => "随 Antigravity 一起启停（推荐）"
    };

    public static string SubtitleCN(this HubRunMode mode) => mode switch
    {
        HubRunMode.BundledWithAntigravity => "自动绑定 Antigravity 图标：打开即启动，全部关闭后自动退出（平时 0 后台）",
        HubRunMode.AlwaysResident => "保持常驻右下角托盘随时待命，不改动桌面快捷方式，可配合开机自启使用",
        _ => string.Empty
    };
}
