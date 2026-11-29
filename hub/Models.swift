import SwiftUI
import Foundation

enum HUDMode: String, CaseIterable, Identifiable, Codable {
    case dynamicIsland = "dynamicIsland"
    case sideRail = "sideRail"
    case hidden = "hidden"

    var id: String { rawValue }

    var titleCN: String {
        switch self {
        case .dynamicIsland: return "顶部横幅"
        case .sideRail: return "侧边面板"
        case .hidden: return "仅菜单栏"
        }
    }

    var iconName: String {
        switch self {
        case .dynamicIsland: return "dock.rectangle"
        case .sideRail: return "sidebar.right"
        case .hidden: return "menubar.rectangle"
        }
    }
}

enum IslandAnchor: String, CaseIterable, Identifiable, Codable {
    case topCenter = "topCenter"
    case topRight = "topRight"
    case freeDrag = "freeDrag"

    var id: String { rawValue }

    var titleCN: String {
        switch self {
        case .topCenter: return "窗口顶部居中"
        case .topRight: return "窗口右上角"
        case .freeDrag: return "自由拖拽"
        }
    }
}

enum SideRailEdge: String, CaseIterable, Identifiable, Codable {
    case rightEdge = "rightEdge"
    case leftEdge = "leftEdge"
    case freeDrag = "freeDrag"

    var id: String { rawValue }

    var titleCN: String {
        switch self {
        case .rightEdge: return "窗口右侧"
        case .leftEdge: return "窗口左侧"
        case .freeDrag: return "自由拖拽"
        }
    }
}

enum HUDVisibilityPolicy: String, CaseIterable, Identifiable, Codable {
    case followAntigravity = "followAntigravity"
    case alwaysOnTop = "alwaysOnTop"

    var id: String { rawValue }

    var titleCN: String {
        switch self {
        case .followAntigravity: return "跟随 Antigravity 窗口"
        case .alwaysOnTop: return "全局始终置顶"
        }
    }

    var subtitleCN: String {
        switch self {
        case .followAntigravity: return "切到其他软件自动隐藏，切回即跟随"
        case .alwaysOnTop: return "固定在屏幕最顶层，切窗口也不消失"
        }
    }

    var iconName: String {
        switch self {
        case .followAntigravity: return "macwindow.badge.plus"
        case .alwaysOnTop: return "pin.square.fill"
        }
    }
}

enum SmartRouterStatus: Equatable, Sendable {
    case active
    case installedInactive
    case notInstalled
}

enum AppAppearanceMode: String, CaseIterable, Identifiable, Codable {
    case system = "system"
    case dark = "dark"
    case light = "light"

    var id: String { rawValue }

    var titleCN: String {
        switch self {
        case .system: return "跟随系统"
        case .dark: return "深色模式"
        case .light: return "浅色模式"
        }
    }

    var iconName: String {
        switch self {
        case .system: return "circle.lefthalf.filled"
        case .dark: return "moon.stars.fill"
        case .light: return "sun.max.fill"
        }
    }

    var preferredColorScheme: ColorScheme? {
        switch self {
        case .system: return nil
        case .dark: return .dark
        case .light: return .light
        }
    }
}

/// Adaptive Apple-grade color tokens calibrated for high contrast in both Light & Dark Mode
struct HubPalette {
    let isDark: Bool

    init(colorScheme: ColorScheme) {
        self.isDark = (colorScheme == .dark)
    }

    var windowGradient: [Color] {
        isDark
            ? [Color(hex: "#0D111C"), Color(hex: "#131A2B")]
            : [Color(hex: "#F8FAFC"), Color(hex: "#EEF2F8")]
    }

    var hudSurface: Color {
        isDark ? Color(hex: "#0D111C").opacity(0.95) : Color.white.opacity(0.96)
    }

    var hudExpandedSurface: Color {
        isDark ? Color(hex: "#0D111C").opacity(0.97) : Color(hex: "#F8FAFC").opacity(0.98)
    }

    var cardSurface: Color {
        isDark ? Color.white.opacity(0.055) : Color.white
    }

    var subtleCardSurface: Color {
        isDark ? Color.white.opacity(0.04) : Color.white.opacity(0.86)
    }

    var innerSurface: Color {
        isDark ? Color.black.opacity(0.24) : Color(hex: "#F1F5F9")
    }

    var controlSurface: Color {
        isDark ? Color.white.opacity(0.075) : Color(hex: "#E2E8F0").opacity(0.75)
    }

    var border: Color {
        isDark ? Color.white.opacity(0.14) : Color(hex: "#CBD5E1").opacity(0.85)
    }

    var subtleBorder: Color {
        isDark ? Color.white.opacity(0.09) : Color(hex: "#E2E8F0")
    }

    var dividerOpacity: Double { isDark ? 0.16 : 0.7 }

    var textPrimary: Color {
        isDark ? .white : Color(hex: "#0F172A")
    }

    var textSecondary: Color {
        isDark ? Color.white.opacity(0.76) : Color(hex: "#334155")
    }

    var textMuted: Color {
        isDark ? Color.white.opacity(0.52) : Color(hex: "#64748B")
    }

    var textFaint: Color {
        isDark ? Color.white.opacity(0.38) : Color(hex: "#94A3B8")
    }

    var barTrack: Color {
        isDark ? Color.white.opacity(0.11) : Color(hex: "#E2E8F0")
    }

    var skyAccent: Color {
        isDark ? Color(hex: "#38BDF8") : Color(hex: "#0284C7")
    }

    var amberAccent: Color {
        isDark ? Color(hex: "#F59E0B") : Color(hex: "#D97706")
    }

    var purpleAccent: Color {
        isDark ? Color(hex: "#A855F7") : Color(hex: "#7C3AED")
    }

    var emeraldAccent: Color {
        isDark ? Color(hex: "#34D399") : Color(hex: "#059669")
    }

    var greenStatus: Color {
        isDark ? Color(hex: "#22C55E") : Color(hex: "#16A34A")
    }

    var indigoTabFill: Color {
        isDark ? Color(hex: "#6366F1").opacity(0.38) : Color(hex: "#4F46E5").opacity(0.13)
    }

    var indigoTabStroke: Color {
        isDark ? Color(hex: "#818CF8").opacity(0.72) : Color(hex: "#6366F1").opacity(0.55)
    }

    var indigoTabText: Color {
        isDark ? .white : Color(hex: "#3730A3")
    }

    var shadowOpacity: Double { isDark ? 0.45 : 0.16 }

    func quotaColor(remainingPct: Double) -> Color {
        if remainingPct <= 15 { return isDark ? Color(hex: "#F43F5E") : Color(hex: "#E11D48") }
        if remainingPct <= 40 { return isDark ? Color(hex: "#F59E0B") : Color(hex: "#D97706") }
        return isDark ? Color(hex: "#22C55E") : Color(hex: "#16A34A")
    }

    func pacingColor(for hex: String) -> Color {
        if isDark { return Color(hex: hex) }
        switch hex.uppercased() {
        case "#22C55E": return Color(hex: "#15803D")
        case "#38BDF8": return Color(hex: "#0369A1")
        case "#F59E0B": return Color(hex: "#B45309")
        case "#F43F5E": return Color(hex: "#BE123C")
        default: return Color(hex: hex)
        }
    }
}

enum OfficialQuotaStatus: Equatable, Sendable {
    case loading
    case loaded
    case needsCLIOnboarding
    case cliNotFound
    case unavailable(String)
}

struct QuotaBucket: Sendable, Equatable {
    var remainingPercent: Double   // 0.0 ... 100.0
    var resetText: String          // e.g. "51m后重置", "6d 2h后重置", "随时可用"
}

struct QuotaPacingInfo: Sendable, Equatable {
    let summary: String
    let colorHex: String
}

struct CachedAccountBadge: Codable, Sendable, Equatable {
    var planDisplayName: String?
    var accountEmail: String?
}

struct OfficialQuotaSnapshot: Sendable, Equatable {
    var status: OfficialQuotaStatus = .loading
    var accountEmail: String? = nil
    var planDisplayName: String? = nil     // e.g. "Google AI Ultra", "Google AI Pro"
    var gemini5h: QuotaBucket? = nil
    var geminiWeekly: QuotaBucket? = nil
    var claudeGpt5h: QuotaBucket? = nil
    var claudeGptWeekly: QuotaBucket? = nil
    var fetchedAt: Date? = nil

    var shortTierBadge: String? {
        guard let plan = planDisplayName?.lowercased() else { return nil }
        if plan.contains("ultra") { return "ULTRA" }
        if plan.contains("pro") { return "PRO" }
        if plan.contains("plus") { return "PLUS" }
        if plan.contains("enterprise") || plan.contains("workspace") { return "TEAM" }
        if plan.contains("free") { return "FREE" }
        return planDisplayName?.uppercased()
    }

    var tierAccentHex: String? {
        guard let badge = shortTierBadge else { return nil }
        switch badge {
        case "ULTRA": return "#F59E0B"   // Prestigious Gold
        case "PRO":   return "#38BDF8"   // Crisp Sky Blue
        case "PLUS":  return "#A855F7"   // Violet
        case "TEAM":  return "#34D399"   // Emerald
        default:      return "#94A3B8"   // Slate
        }
    }

    /// Composite remaining headroom score for multi-account smart recommendation
    var headroomScore: Double {
        guard status == .loaded else { return -1 }
        let gw = geminiWeekly?.remainingPercent ?? claudeGptWeekly?.remainingPercent ?? 0
        let g5 = gemini5h?.remainingPercent ?? gw
        let cw = claudeGptWeekly?.remainingPercent ?? gw
        return g5 * 0.45 + gw * 0.35 + cw * 0.20
    }
}

/// Compact 1-byte model family tag for zero-overhead turn parsing
enum ModelFamilyTag {
    static let other: UInt8 = 0
    static let gemini: UInt8 = 1
    static let claude: UInt8 = 2
    static let gpt: UInt8 = 3
}

struct TurnRecord: Sendable {
    let timestamp: TimeInterval
    let inputTokens: Int
    let cacheReadTokens: Int
    let outputTokens: Int
    let modelFamily: UInt8
}

struct DailyTokenPoint: Identifiable, Sendable, Equatable {
    let id: String         // "YYYY-MM-DD"
    let label: String      // "六", "日", ..., "今"
    let totalTokens: Int   // input + output
    let outputTokens: Int
    let isToday: Bool
}

struct ModelFamilyShare: Sendable, Equatable {
    var geminiTokens: Int = 0
    var claudeTokens: Int = 0
    var gptTokens: Int = 0
    var otherTokens: Int = 0

    var total: Int { geminiTokens + claudeTokens + gptTokens + otherTokens }
    var hasData: Bool { total > 0 }
    var geminiRatio: Double { total > 0 ? Double(geminiTokens) / Double(total) : 0 }
    var claudeRatio: Double { total > 0 ? Double(claudeTokens) / Double(total) : 0 }
    var gptRatio: Double { total > 0 ? Double(gptTokens) / Double(total) : 0 }
}

struct TokenMetrics: Sendable {
    var window5hInput: Int = 0
    var window5hCacheRead: Int = 0
    var window5hOutput: Int = 0
    var window5hTurns: Int = 0

    var todayInput: Int = 0
    var todayCacheRead: Int = 0
    var todayOutput: Int = 0
    var todayTurns: Int = 0

    var week7dInput: Int = 0
    var week7dCacheRead: Int = 0
    var week7dOutput: Int = 0
    var week7dTurns: Int = 0

    var monthInput: Int = 0
    var monthCacheRead: Int = 0
    var monthOutput: Int = 0
    var monthTurns: Int = 0

    var allTimeInput: Int = 0
    var allTimeCacheRead: Int = 0
    var allTimeOutput: Int = 0
    var allTimeTurns: Int = 0
    var conversationCount: Int = 0

    var latestOutputTokens: Int = 0
    var latestTurnTimestamp: TimeInterval? = nil

    var daily7d: [DailyTokenPoint] = []
    var todayModelShare: ModelFamilyShare = ModelFamilyShare()
    var monthModelShare: ModelFamilyShare = ModelFamilyShare()

    var todayTotalIO: Int { todayInput + todayOutput }
    var monthTotalIO: Int { monthInput + monthOutput }
    var allTimeTotalIO: Int { allTimeInput + allTimeOutput }

    var todayCacheHitPercent: Double? {
        let denom = todayInput + todayCacheRead
        guard denom > 0 else { return nil }
        return Double(todayCacheRead) / Double(denom) * 100.0
    }

    var monthCacheHitPercent: Double? {
        let denom = monthInput + monthCacheRead
        guard denom > 0 else { return nil }
        return Double(monthCacheRead) / Double(denom) * 100.0
    }

    var isRecentlyGenerating: Bool {
        guard let ts = latestTurnTimestamp else { return false }
        return Date().timeIntervalSince1970 - ts <= 45
    }

    var activityBadgeText: String {
        guard let ts = latestTurnTimestamp else { return "空闲" }
        let delta = Int(Date().timeIntervalSince1970 - ts)
        if delta <= 45 { return "⚡ 活跃生成中" }
        if delta <= 300 { return "✓ \(max(1, delta / 60))m前完成" }
        return "空闲"
    }
}

struct AntigravityInstanceState: Identifiable {
    let id: String                 // "primary" or sandbox slug
    let appDisplayName: String     // Dynamically discovered from actual .app name in /Applications!
    let homePath: String
    let appBundlePath: String
    let fallbackAccentHex: String

    var isRunning: Bool = false
    var pid: pid_t? = nil
    var memoryMB: Int = 0
    var isFrontmostAntigravity: Bool = false
    var metrics: TokenMetrics = TokenMetrics()
    var officialQuota: OfficialQuotaSnapshot = OfficialQuotaSnapshot()

    var accentColor: Color {
        Color(hex: officialQuota.tierAccentHex ?? fallbackAccentHex)
    }

    var tierBadgeText: String {
        if let badge = officialQuota.shortTierBadge {
            return badge
        }
        if officialQuota.status == .loading {
            return "同步中"
        }
        return id == "primary" ? "MAIN" : id.uppercased()
    }

    func displayEmail(masked: Bool) -> String? {
        guard let email = officialQuota.accountEmail, !email.isEmpty else { return nil }
        guard masked, let at = email.firstIndex(of: "@") else { return email }
        let user = String(email[..<at])
        let domain = String(email[at...])
        let prefix = String(user.prefix(min(3, max(1, user.count / 2))))
        return "\(prefix)***\(domain)"
    }
}

// MARK: - Formatting & Pacing Helpers

enum Formatters {
    static func compactTokens(_ count: Int) -> String {
        if count >= 1_000_000_000 {
            return String(format: "%.2fB", Double(count) / 1_000_000_000.0)
        } else if count >= 10_000_000 {
            return String(format: "%.1fM", Double(count) / 1_000_000.0)
        } else if count >= 1_000_000 {
            return String(format: "%.2fM", Double(count) / 1_000_000.0)
        } else if count >= 10_000 {
            return String(format: "%.1fk", Double(count) / 1_000.0)
        } else if count >= 1_000 {
            return String(format: "%.2fk", Double(count) / 1_000.0)
        }
        return "\(count)"
    }

    static func quotaPercent(_ pct: Double) -> String {
        let clamped = max(0, min(100, pct))
        if clamped == 100 || clamped == 0 {
            return "\(Int(clamped))%"
        }
        return String(format: "%.0f%%", clamped)
    }

    static func quotaPercentPrecise(_ pct: Double) -> String {
        let clamped = max(0, min(100, pct))
        if clamped == 100 || clamped == 0 {
            return "\(Int(clamped))%"
        }
        return String(format: "%.1f%%", clamped)
    }

    static func quotaBarColor(remainingPct: Double) -> Color {
        if remainingPct <= 15 { return Color(hex: "#F43F5E") }   // Crimson warning
        if remainingPct <= 40 { return Color(hex: "#F59E0B") }   // Amber caution
        return Color(hex: "#22C55E")                             // Fresh Apple Green
    }

    /// Parses reset countdown text like "6d 2h后重置", "24m后重置", "3h 15m后重置" into seconds
    static func parseResetSeconds(from text: String) -> Double? {
        if text.contains("随时可用") || text.contains("立即") { return 0 }
        let pattern = #"(\d+)\s*([dhms])"#
        guard let regex = try? NSRegularExpression(pattern: pattern, options: .caseInsensitive) else { return nil }
        let ns = text as NSString
        let matches = regex.matches(in: text, options: [], range: NSRange(location: 0, length: ns.length))
        guard !matches.isEmpty else { return nil }
        var total: Double = 0
        for m in matches where m.numberOfRanges >= 3 {
            let val = Double(ns.substring(with: m.range(at: 1))) ?? 0
            let unit = ns.substring(with: m.range(at: 2)).lowercased()
            switch unit {
            case "d": total += val * 86400
            case "h": total += val * 3600
            case "m": total += val * 60
            case "s": total += val
            default: break
            }
        }
        return total > 0 ? total : nil
    }

    /// Computes authentic quota pacing/runway insight from official remaining % and reset countdown
    static func quotaPacing(bucket: QuotaBucket, windowSeconds: Double) -> QuotaPacingInfo {
        let rem = max(0, min(100, bucket.remainingPercent))
        if rem >= 99.9 || bucket.resetText.contains("随时可用") {
            return QuotaPacingInfo(summary: "满额待命 · 随时可用", colorHex: "#22C55E")
        }
        if rem <= 5 {
            return QuotaPacingInfo(summary: "额度将耗尽 · 等待重置", colorHex: "#F43F5E")
        }
        guard let remSec = parseResetSeconds(from: bucket.resetText), windowSeconds > 0 else {
            if rem >= 60 { return QuotaPacingInfo(summary: "余量充足", colorHex: "#22C55E") }
            if rem >= 25 { return QuotaPacingInfo(summary: "正常消耗中", colorHex: "#F59E0B") }
            return QuotaPacingInfo(summary: "余量偏低", colorHex: "#F43F5E")
        }

        let remTimePct = max(0, min(100, (remSec / windowSeconds) * 100.0))
        let bufferPct = rem - remTimePct // positive = ahead of schedule (surplus)

        if bufferPct >= 15 {
            let surplus = Int(bufferPct.rounded())
            return QuotaPacingInfo(summary: "余量 +\(surplus)% · 可持续到重置", colorHex: "#22C55E")
        } else if bufferPct >= -5 {
            return QuotaPacingInfo(summary: "节奏均衡 · 可持续到重置", colorHex: "#38BDF8")
        } else if rem > 20 {
            return QuotaPacingInfo(summary: "消耗偏快 · 注意控制节奏", colorHex: "#F59E0B")
        } else {
            return QuotaPacingInfo(summary: "消耗较快 · 预计提前耗尽", colorHex: "#F43F5E")
        }
    }

    static func translateResetText(_ raw: String) -> String {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.isEmpty || trimmed.lowercased().contains("available") {
            return "随时可用"
        }
        var s = trimmed
            .replacingOccurrences(of: "Refreshes in ", with: "")
            .replacingOccurrences(of: "refreshes in ", with: "")
        let parts = s.split(separator: " ")
        if parts.count > 2 {
            s = parts.prefix(2).joined(separator: " ")
        }
        return "\(s)后重置"
    }

    static func relativeMinutes(_ date: Date?) -> String {
        guard let d = date else { return "同步中..." }
        let sec = Int(Date().timeIntervalSince(d))
        if sec < 15 { return "刚刚更新" }
        if sec < 60 { return "\(sec)秒前更新" }
        return "\(sec / 60)分钟前更新"
    }
}

extension Color {
    init(hex: String) {
        let cleaned = hex.trimmingCharacters(in: CharacterSet.alphanumerics.inverted)
        var int: UInt64 = 0
        Scanner(string: cleaned).scanHexInt64(&int)
        let r, g, b: Double
        switch cleaned.count {
        case 6:
            r = Double((int >> 16) & 0xFF) / 255.0
            g = Double((int >> 8) & 0xFF) / 255.0
            b = Double(int & 0xFF) / 255.0
        default:
            r = 0.2; g = 0.8; b = 0.9
        }
        self.init(red: r, green: g, blue: b)
    }
}
