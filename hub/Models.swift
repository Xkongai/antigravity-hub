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
    var resetDate: Date? = nil     // Exact UTC reset timestamp from official JSON `reset_time`
}

struct QuotaPacingInfo: Sendable, Equatable {
    let summary: String
    let colorHex: String
    var detail: String? = nil             // e.g. "实耗 14.2%/天" (Weekly actual burn rate)
    var baselinePercent: Double? = nil    // Linear 7-day remaining-time standard line % (0...100)
    var dailyBudgetText: String? = nil    // e.g. "剩余日均可用 15.3%/天（均摊标准 14.3%/天）"
    var standardDeltaText: String? = nil  // e.g. "较标准 +6%" / "较标准 -72%"
    var standardDeltaHex: String? = nil   // Semantic color for standard-line delta
    var resetScheduleText: String? = nil  // e.g. "周日 09:08重置 (4d 20h)" (Weekly header with exact weekday)
    var runwayTooltip: String? = nil      // Optional hover tooltip showing raw theoretical runway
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

    /// Computes authentic quota pacing & Claude-style weekly depletion ETA ("按当前进度预计多久用完")
    /// from official remaining % and exact reset timestamp.
    /// - 5-hour windows stay concise (status pacing only).
    /// - Weekly windows (>= 24h) calculate linear burn rate, projected time-to-exhaustion (ETA + clock),
    ///   projected remaining % at reset, and the progress-bar timeline baseline marker.
    static func quotaPacing(bucket: QuotaBucket, windowSeconds: Double) -> QuotaPacingInfo {
        let rem = max(0, min(100, bucket.remainingPercent))
        let isWeekly = windowSeconds >= 86400

        if rem >= 99.9 || bucket.resetText.contains("随时可用") {
            return QuotaPacingInfo(
                summary: isWeekly ? "满额待命 · 尚未消耗" : "满额待命 · 随时可用",
                colorHex: "#22C55E",
                dailyBudgetText: isWeekly ? "剩余日均可用 14.3%/天（7日均摊标准）" : nil,
                standardDeltaText: isWeekly ? "满额 100%" : nil,
                standardDeltaHex: isWeekly ? "#22C55E" : nil
            )
        }
        let remSec: Double? = {
            if let rd = bucket.resetDate {
                let delta = rd.timeIntervalSince(Date())
                return delta > 0 ? delta : nil
            }
            return parseResetSeconds(from: bucket.resetText)
        }()

        let effectiveResetDate: Date? = {
            if let rd = bucket.resetDate, rd.timeIntervalSince(Date()) > 0 { return rd }
            if let rs = remSec, rs > 0 { return Date().addingTimeInterval(rs) }
            return nil
        }()

        let compactCountdown: String? = {
            let trimmed = bucket.resetText
                .replacingOccurrences(of: "后重置", with: "")
                .trimmingCharacters(in: .whitespacesAndNewlines)
            if !trimmed.isEmpty && !trimmed.contains("随时") && !trimmed.contains("同步") && !trimmed.contains("即将") {
                return trimmed
            }
            if let rs = remSec, rs > 0 {
                return formatRunoutDuration(rs)
            }
            return nil
        }()

        let weeklyResetHeader: String? = {
            guard isWeekly, let rd = effectiveResetDate else { return nil }
            let clock = formatWeekdayClock(rd)
            if let cd = compactCountdown {
                return "\(clock)重置 (\(cd))"
            }
            return "\(clock)重置"
        }()

        let resetDayShort: String = {
            guard let rd = effectiveResetDate else { return "重置" }
            return formatWeekdayShort(rd)
        }()

        if rem <= 0.1 {
            let waitText: String = {
                if let rd = effectiveResetDate {
                    return "本周已耗尽 · 等\(formatWeekdayClock(rd))重置"
                }
                return "本周已耗尽 · 等待 \(bucket.resetText)"
            }()
            return QuotaPacingInfo(
                summary: isWeekly ? waitText : "额度已耗尽 · 等待重置",
                colorHex: "#F43F5E",
                dailyBudgetText: isWeekly ? "剩余日均可用 0%/天 · 等待本周刷新" : nil,
                standardDeltaText: isWeekly ? "已耗尽" : nil,
                standardDeltaHex: isWeekly ? "#F43F5E" : nil,
                resetScheduleText: weeklyResetHeader
            )
        }

        guard let remSec = remSec, windowSeconds > 0, remSec <= windowSeconds * 1.05 else {
            if rem <= 5 { return QuotaPacingInfo(summary: "额度将耗尽 · 等待重置", colorHex: "#F43F5E") }
            if rem >= 60 { return QuotaPacingInfo(summary: "余量充足", colorHex: "#22C55E") }
            if rem >= 25 { return QuotaPacingInfo(summary: "正常消耗中", colorHex: "#F59E0B") }
            return QuotaPacingInfo(summary: "余量偏低", colorHex: "#F43F5E")
        }

        let remTimePct = max(0, min(100, (remSec / windowSeconds) * 100.0))

        // 5-hour window: keep concise pacing insight (no weekly ETA clutter)
        if !isWeekly {
            if rem <= 5 {
                return QuotaPacingInfo(summary: "额度将耗尽 · 等待重置", colorHex: "#F43F5E")
            }
            let bufferPct = rem - remTimePct
            if bufferPct >= 15 {
                return QuotaPacingInfo(summary: "余量 +\(Int(bufferPct.rounded()))% · 可持续到重置", colorHex: "#22C55E")
            } else if bufferPct >= -5 {
                return QuotaPacingInfo(summary: "节奏均衡 · 可持续到重置", colorHex: "#38BDF8")
            } else if rem > 20 {
                return QuotaPacingInfo(summary: "消耗偏快 · 注意控制节奏", colorHex: "#F59E0B")
            } else {
                return QuotaPacingInfo(summary: "消耗较快 · 预计提前耗尽", colorHex: "#F43F5E")
            }
        }

        // Weekly window: Claude-style weekday reset schedule, depletion forecast (only say "用完" when exhausting BEFORE reset!),
        // 7-day standard line & safe remaining daily budget
        let used = 100.0 - rem
        let elapsedSec = max(0, windowSeconds - remSec)
        let remDays = remSec / 86400.0
        let standardDailyPct = 100.0 / max(1.0, windowSeconds / 86400.0) // 14.2857%/day for 7 days
        let diffFromStandard = rem - remTimePct
        let diffRounded = Int(diffFromStandard.rounded())
        let standardDeltaText: String = {
            if diffRounded > 0 { return "较标准 +\(diffRounded)%" }
            if diffRounded < 0 { return "较标准 \(diffRounded)%" }
            return "贴合标准线"
        }()
        let standardDeltaHex: String = {
            if diffFromStandard >= 5 { return "#22C55E" }
            if diffFromStandard >= -5 { return "#38BDF8" }
            if diffFromStandard >= -20 { return "#F59E0B" }
            return "#F43F5E"
        }()
        let dailyBudgetText: String = {
            if remDays >= 1.0 {
                let safePerDay = rem / remDays
                let safeStr = String(format: "%.1f%%", safePerDay)
                let stdStr = String(format: "%.1f%%", standardDailyPct)
                if safePerDay < standardDailyPct - 0.5 {
                    return "剩余日均可用 \(safeStr)/天（控在此内不提前耗尽）"
                } else {
                    return "剩余日均可用 \(safeStr)/天（7日均摊标准 \(stdStr)/天）"
                }
            } else {
                let remHours = max(1, Int((remSec / 3600.0).rounded()))
                return "距重置不足1天 · 余下 \(remHours)h 共可用 \(Formatters.quotaPercentPrecise(rem))"
            }
        }()

        // Guard against "Reset Burst" false alarms right after a weekly cycle resets (< 30m elapsed)
        if elapsedSec < 1800 {
            if used < 1.0 {
                return QuotaPacingInfo(
                    summary: "新周期刚启动 · 消耗极低",
                    colorHex: "#22C55E",
                    baselinePercent: remTimePct,
                    dailyBudgetText: dailyBudgetText,
                    standardDeltaText: standardDeltaText,
                    standardDeltaHex: standardDeltaHex,
                    resetScheduleText: weeklyResetHeader
                )
            }
            return QuotaPacingInfo(
                summary: "新周期刚启动 · 使用满 30m 后测算进度",
                colorHex: "#38BDF8",
                baselinePercent: remTimePct,
                dailyBudgetText: dailyBudgetText,
                standardDeltaText: standardDeltaText,
                standardDeltaHex: standardDeltaHex,
                resetScheduleText: weeklyResetHeader
            )
        }

        if used < 0.5 {
            return QuotaPacingInfo(
                summary: "消耗极低 · 轻松撑至\(resetDayShort)重置（预计剩 99%）",
                colorHex: "#22C55E",
                detail: "实耗 <0.5%/天",
                baselinePercent: remTimePct,
                dailyBudgetText: dailyBudgetText,
                standardDeltaText: standardDeltaText,
                standardDeltaHex: standardDeltaHex,
                resetScheduleText: weeklyResetHeader
            )
        }

        let burnRatePerSec = used / elapsedSec
        let burnRatePerDay = burnRatePerSec * 86400.0
        let rateChip = burnRatePerDay >= 100
            ? String(format: "实耗 %.0f%%/天", burnRatePerDay)
            : String(format: "实耗 %.1f%%/天", burnRatePerDay)

        let runoutSec = rem / burnRatePerSec
        let etaStr = formatRunoutDuration(runoutSec)
        let remStr = formatRunoutDuration(remSec)
        let projectedRemAtReset = max(0, min(99, rem - burnRatePerSec * remSec))
        let remAtResetInt = Int(projectedRemAtReset.rounded())

        if runoutSec < remSec {
            // Burning faster than weekly reset -> will ACTUALLY exhaust BEFORE reset!
            let etaDate = Date().addingTimeInterval(runoutSec)
            let etaClock = formatWeekdayClock(etaDate)
            let isUrgent = (runoutSec <= 18 * 3600) || (rem <= 20)
            let resetClockTip = effectiveResetDate.map { formatWeekdayClock($0) } ?? bucket.resetText
            return QuotaPacingInfo(
                summary: "预计\(etaClock)用完（\(etaStr)后 · 早于重置前）",
                colorHex: isUrgent ? "#F43F5E" : "#F59E0B",
                detail: rateChip,
                baselinePercent: remTimePct,
                dailyBudgetText: dailyBudgetText,
                standardDeltaText: standardDeltaText,
                standardDeltaHex: standardDeltaHex,
                resetScheduleText: weeklyResetHeader,
                runwayTooltip: "按当前\(rateChip)，剩余 \(Formatters.quotaPercentPrecise(rem)) 仅够约 \(etaStr)，早于 \(resetClockTip) 重置"
            )
        } else if runoutSec < remSec * 1.35 {
            // Tight / on-pace -> lasts through reset with slim margin (never say "runs out in 5d" when resetting in 4d!)
            let summaryText = remAtResetInt >= 1
                ? "可撑至\(resetDayShort)重置 · 不会用完（预计剩 \(remAtResetInt)%）"
                : "节奏紧凑 · 预计刚好撑至\(resetDayShort)重置"
            return QuotaPacingInfo(
                summary: summaryText,
                colorHex: "#38BDF8",
                detail: rateChip,
                baselinePercent: remTimePct,
                dailyBudgetText: dailyBudgetText,
                standardDeltaText: standardDeltaText,
                standardDeltaHex: standardDeltaHex,
                resetScheduleText: weeklyResetHeader,
                runwayTooltip: "若不重置，按当前\(rateChip)理论够用 \(etaStr)（长于距重置的 \(remStr)）"
            )
        } else {
            // Comfortable surplus -> easily lasts past weekly reset
            return QuotaPacingInfo(
                summary: "可轻松撑至\(resetDayShort)重置 · 不会用完（预计剩 \(remAtResetInt)%）",
                colorHex: "#22C55E",
                detail: rateChip,
                baselinePercent: remTimePct,
                dailyBudgetText: dailyBudgetText,
                standardDeltaText: standardDeltaText,
                standardDeltaHex: standardDeltaHex,
                resetScheduleText: weeklyResetHeader,
                runwayTooltip: "若不重置，按当前\(rateChip)理论够用 \(etaStr)（远超距重置的 \(remStr)）"
            )
        }
    }

    static func formatRunoutDuration(_ seconds: Double) -> String {
        let clamped = max(60, seconds)
        if clamped > 30 * 86400 {
            return ">30天"
        }
        let totalMins = Int((clamped / 60.0).rounded())
        let days = totalMins / (24 * 60)
        let hours = (totalMins % (24 * 60)) / 60
        let mins = totalMins % 60
        if days > 0 {
            return hours > 0 ? "\(days)d \(hours)h" : "\(days)d"
        } else if hours > 0 {
            return mins > 0 ? "\(hours)h \(mins)m" : "\(hours)h"
        } else {
            return "\(max(1, mins))m"
        }
    }

    static func formatWeekdayShort(_ date: Date) -> String {
        let cal = Calendar.current
        if cal.isDateInToday(date) { return "今天" }
        if cal.isDateInTomorrow(date) { return "明天" }
        let weekdays = ["周日", "周一", "周二", "周三", "周四", "周五", "周六"]
        let wd = cal.component(.weekday, from: date)
        let todayWd = cal.component(.weekday, from: Date())
        let wdName = (wd >= 1 && wd <= 7) ? weekdays[wd - 1] : ""
        if wd == todayWd && date.timeIntervalSinceNow > 5 * 86400 {
            return "下\(wdName)"
        }
        return wdName
    }

    static func formatWeekdayClock(_ date: Date) -> String {
        let hhmm = DateFormatter()
        hhmm.dateFormat = "HH:mm"
        return "\(formatWeekdayShort(date)) \(hhmm.string(from: date))"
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
