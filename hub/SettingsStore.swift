import Cocoa
import Combine
import Foundation
import SwiftUI

@MainActor
final class SettingsStore: ObservableObject {
    static let shared = SettingsStore()

    private let defaults = UserDefaults.standard
    private var themeObserver: NSObjectProtocol?

    @Published var hudMode: HUDMode {
        didSet { defaults.set(hudMode.rawValue, forKey: "hub.hudMode") }
    }

    @Published var appearanceMode: AppAppearanceMode {
        didSet {
            defaults.set(appearanceMode.rawValue, forKey: "hub.appearanceMode")
            refreshSystemAppearance()
        }
    }

    /// Live macOS system Dark Mode state (never relies on SwiftUI's buggy `.preferredColorScheme(nil)`).
    @Published private(set) var systemIsDark: Bool = false

    var onSystemAppearanceChanged: (() -> Void)?

    /// Always returns an explicit, non-nil `.light` or `.dark` ColorScheme so switching
    /// Dark -> System (or live macOS Light <-> Dark toggles) works 100% instantaneously.
    var resolvedColorScheme: ColorScheme {
        switch appearanceMode {
        case .dark: return .dark
        case .light: return .light
        case .system: return systemIsDark ? .dark : .light
        }
    }

    func refreshSystemAppearance() {
        let isDark = Self.detectSystemIsDark()
        if systemIsDark != isDark {
            systemIsDark = isDark
            onSystemAppearanceChanged?()
        }
    }

    static func detectSystemIsDark() -> Bool {
        // Primary: live AppKit system appearance (updates immediately on Light <-> Dark & Auto Day/Night,
        // as long as NSApp.appearance stays nil and overrides are only applied to individual panels).
        if let app = NSApp, app.appearance == nil {
            let match = app.effectiveAppearance.bestMatch(from: [.darkAqua, .aqua])
            if match == .darkAqua { return true }
            if match == .aqua { return false }
        }
        // Fallback: live CoreFoundation global preference (avoids UserDefaults in-process caching)
        if let val = CFPreferencesCopyAppValue("AppleInterfaceStyle" as CFString, kCFPreferencesAnyApplication) as? String {
            return val.lowercased() == "dark"
        }
        return false
    }

    @Published var islandAnchor: IslandAnchor {
        didSet { defaults.set(islandAnchor.rawValue, forKey: "hub.islandAnchor") }
    }

    @Published var sideRailEdge: SideRailEdge {
        didSet { defaults.set(sideRailEdge.rawValue, forKey: "hub.sideRailEdge") }
    }

    @Published var onlyShowWhenAntigravityActive: Bool {
        didSet { defaults.set(onlyShowWhenAntigravityActive, forKey: "hub.onlyShowWhenActive") }
    }

    var hudVisibilityPolicy: HUDVisibilityPolicy {
        get { onlyShowWhenAntigravityActive ? .followAntigravity : .alwaysOnTop }
        set { onlyShowWhenAntigravityActive = (newValue == .followAntigravity) }
    }

    @Published var showMenuBarText: Bool {
        didSet { defaults.set(showMenuBarText, forKey: "hub.showMenuBarText") }
    }

    @Published var maskEmailForPrivacy: Bool {
        didSet { defaults.set(maskEmailForPrivacy, forKey: "hub.maskEmailForPrivacy") }
    }

    /// Opt-in multi-account collaboration extras (live background worker status + smart switch recommendation).
    /// Defaults to false so single-account users get an ultra-clean interface.
    @Published var enableMultiAccountEnhancements: Bool {
        didSet { defaults.set(enableMultiAccountEnhancements, forKey: "hub.enableMultiAccountEnhancements") }
    }

    /// Keeps the draggable Control Center window pinned above other windows when enabled.
    @Published var controlCenterPinned: Bool {
        didSet { defaults.set(controlCenterPinned, forKey: "hub.controlCenterPinned") }
    }

    /// Standard macOS LaunchAgent (`~/Library/LaunchAgents/com.antigravity.hub.app.plist`)
    @Published var launchAtLogin: Bool {
        didSet {
            LaunchAgentManager.setEnabled(launchAtLogin)
        }
    }

    /// Native macOS notifications when 5h or weekly remaining quota drops <= 15% / <= 5%
    @Published var enableLowQuotaAlerts: Bool {
        didSet {
            defaults.set(enableLowQuotaAlerts, forKey: "hub.enableLowQuotaAlerts")
            if enableLowQuotaAlerts {
                LowQuotaNotifier.shared.requestPermissionIfNeeded()
            }
        }
    }

    @Published var customIslandOrigin: CGPoint? {
        didSet {
            if let pt = customIslandOrigin {
                defaults.set(["x": pt.x, "y": pt.y], forKey: "hub.customIslandOrigin")
            } else {
                defaults.removeObject(forKey: "hub.customIslandOrigin")
            }
        }
    }

    /// Top edge Y coordinate (Cocoa screen coordinates) for free-dragged Top Banner so expand/collapse never jumps
    @Published var customIslandTopY: Double? {
        didSet {
            if let v = customIslandTopY {
                defaults.set(v, forKey: "hub.customIslandTopY")
            } else {
                defaults.removeObject(forKey: "hub.customIslandTopY")
            }
        }
    }

    @Published var customSideOrigin: CGPoint? {
        didSet {
            if let pt = customSideOrigin {
                defaults.set(["x": pt.x, "y": pt.y], forKey: "hub.customSideOrigin")
            } else {
                defaults.removeObject(forKey: "hub.customSideOrigin")
            }
        }
    }

    @Published var customControlCenterOrigin: CGPoint? {
        didSet {
            if let pt = customControlCenterOrigin {
                defaults.set(["x": pt.x, "y": pt.y], forKey: "hub.customControlCenterOrigin")
            } else {
                defaults.removeObject(forKey: "hub.customControlCenterOrigin")
            }
        }
    }

    private var cachedBadgesByHome: [String: CachedAccountBadge] = [:]

    func cachedBadge(forHome homePath: String) -> CachedAccountBadge? {
        cachedBadgesByHome[homePath]
    }

    func saveCachedBadge(forHome homePath: String, planDisplayName: String?, accountEmail: String?) {
        guard planDisplayName != nil || accountEmail != nil else { return }
        var cur = cachedBadgesByHome[homePath] ?? CachedAccountBadge()
        if let p = planDisplayName, !p.isEmpty { cur.planDisplayName = p }
        if let e = accountEmail, !e.isEmpty { cur.accountEmail = e }
        cachedBadgesByHome[homePath] = cur
        if let data = try? JSONEncoder().encode(cachedBadgesByHome) {
            defaults.set(data, forKey: "hub.cachedAccountBadges")
        }
    }

    func resetAllWindowPositions() {
        islandAnchor = .topCenter
        sideRailEdge = .rightEdge
        customIslandOrigin = nil
        customIslandTopY = nil
        customSideOrigin = nil
        customControlCenterOrigin = nil
    }

    private init() {
        let rawMode = defaults.string(forKey: "hub.hudMode") ?? HUDMode.dynamicIsland.rawValue
        self.hudMode = HUDMode(rawValue: rawMode) ?? .dynamicIsland

        let rawAppearance = defaults.string(forKey: "hub.appearanceMode") ?? AppAppearanceMode.system.rawValue
        self.appearanceMode = AppAppearanceMode(rawValue: rawAppearance) ?? .system

        let rawAnchor = defaults.string(forKey: "hub.islandAnchor") ?? IslandAnchor.topCenter.rawValue
        self.islandAnchor = IslandAnchor(rawValue: rawAnchor) ?? .topCenter

        let rawEdge = defaults.string(forKey: "hub.sideRailEdge") ?? SideRailEdge.rightEdge.rawValue
        self.sideRailEdge = SideRailEdge(rawValue: rawEdge) ?? .rightEdge

        if defaults.object(forKey: "hub.onlyShowWhenActive") != nil {
            self.onlyShowWhenAntigravityActive = defaults.bool(forKey: "hub.onlyShowWhenActive")
        } else {
            self.onlyShowWhenAntigravityActive = true
        }

        if defaults.object(forKey: "hub.showMenuBarText") != nil {
            self.showMenuBarText = defaults.bool(forKey: "hub.showMenuBarText")
        } else {
            self.showMenuBarText = true
        }

        self.maskEmailForPrivacy = defaults.bool(forKey: "hub.maskEmailForPrivacy")
        self.enableMultiAccountEnhancements = defaults.bool(forKey: "hub.enableMultiAccountEnhancements")
        self.controlCenterPinned = defaults.bool(forKey: "hub.controlCenterPinned")
        self.launchAtLogin = LaunchAgentManager.isEnabled
        if defaults.object(forKey: "hub.enableLowQuotaAlerts") != nil {
            self.enableLowQuotaAlerts = defaults.bool(forKey: "hub.enableLowQuotaAlerts")
        } else {
            self.enableLowQuotaAlerts = true
        }

        if let dict = defaults.dictionary(forKey: "hub.customIslandOrigin") as? [String: Double],
           let x = dict["x"], let y = dict["y"] {
            self.customIslandOrigin = CGPoint(x: x, y: y)
        } else {
            self.customIslandOrigin = nil
        }

        if defaults.object(forKey: "hub.customIslandTopY") != nil {
            self.customIslandTopY = defaults.double(forKey: "hub.customIslandTopY")
        } else {
            self.customIslandTopY = nil
        }

        if let dict = defaults.dictionary(forKey: "hub.customSideOrigin") as? [String: Double],
           let x = dict["x"], let y = dict["y"] {
            self.customSideOrigin = CGPoint(x: x, y: y)
        } else {
            self.customSideOrigin = nil
        }

        if let dict = defaults.dictionary(forKey: "hub.customControlCenterOrigin") as? [String: Double],
           let x = dict["x"], let y = dict["y"] {
            self.customControlCenterOrigin = CGPoint(x: x, y: y)
        } else {
            self.customControlCenterOrigin = nil
        }

        if let data = defaults.data(forKey: "hub.cachedAccountBadges"),
           let decoded = try? JSONDecoder().decode([String: CachedAccountBadge].self, from: data) {
            self.cachedBadgesByHome = decoded
        }

        self.systemIsDark = Self.detectSystemIsDark()
        self.themeObserver = DistributedNotificationCenter.default().addObserver(
            forName: NSNotification.Name("AppleInterfaceThemeChangedNotification"),
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor in
                // Small delay so macOS global domain & effectiveAppearance settle before reading
                self?.refreshSystemAppearance()
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { [weak self] in
                    self?.refreshSystemAppearance()
                }
            }
        }
    }
}
