import Foundation
import UserNotifications

/// Manages standard macOS LaunchAgent (`~/Library/LaunchAgents/com.antigravity.hub.plist`)
/// for clean Launch-at-Login support (opt-in, zero system hacks, cleanly removed on uninstall).
enum LaunchAgentManager {
    static let label = "com.antigravity.hub.app"

    static var plistPath: String {
        let dir = (NSHomeDirectory() as NSString).appendingPathComponent("Library/LaunchAgents")
        return (dir as NSString).appendingPathComponent("\(label).plist")
    }

    static var isEnabled: Bool {
        FileManager.default.fileExists(atPath: plistPath)
    }

    @discardableResult
    static func setEnabled(_ enabled: Bool) -> Bool {
        let fm = FileManager.default
        let path = plistPath
        if !enabled {
            try? fm.removeItem(atPath: path)
            return true
        }

        let dir = (path as NSString).deletingLastPathComponent
        try? fm.createDirectory(atPath: dir, withIntermediateDirectories: true)

        let binaryPath = "/Applications/Antigravity Hub.app/Contents/MacOS/AntigravityHub"
        let plistContent = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
            <key>Label</key>
            <string>\(label)</string>
            <key>ProgramArguments</key>
            <array>
                <string>\(binaryPath)</string>
            </array>
            <key>RunAtLoad</key>
            <true/>
            <key>KeepAlive</key>
            <false/>
            <key>ProcessType</key>
            <string>Interactive</string>
        </dict>
        </plist>
        """
        do {
            try plistContent.write(toFile: path, atomically: true, encoding: .utf8)
            return true
        } catch {
            NSLog("Failed to write LaunchAgent plist: \(error)")
            return false
        }
    }
}

/// Sends deduplicated native macOS low-quota alerts when 5-hour or weekly remaining quota
/// drops below 15% (caution) or 5% (critical), reminding the user to trigger Zero-Quota Handover.
@MainActor
final class LowQuotaNotifier {
    static let shared = LowQuotaNotifier()
    private var notifiedKeys: Set<String> = []
    private var didRequestAuth = false

    func requestPermissionIfNeeded() {
        guard !didRequestAuth else { return }
        // Only call UNUserNotificationCenter when running inside a real .app bundle
        guard Bundle.main.bundlePath.hasSuffix(".app") else { return }
        didRequestAuth = true
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { _, _ in }
    }

    func evaluate(instance: AntigravityInstanceState, enabled: Bool) {
        guard enabled, instance.officialQuota.status == .loaded else { return }
        guard Bundle.main.bundlePath.hasSuffix(".app") else { return }

        let checks: [(label: String, bucket: QuotaBucket?)] = [
            ("Gemini 5h", instance.officialQuota.gemini5h),
            ("Gemini 周额度", instance.officialQuota.geminiWeekly),
            ("Claude/GPT 5h", instance.officialQuota.claudeGpt5h),
            ("Claude/GPT 周额度", instance.officialQuota.claudeGptWeekly)
        ]

        for (label, maybeBucket) in checks {
            guard let bucket = maybeBucket else { continue }
            let pct = bucket.remainingPercent
            let baseKey = "\(instance.id):\(label)"
            let warnKey = "\(baseKey):15:\(bucket.resetText)"
            let critKey = "\(baseKey):5:\(bucket.resetText)"

            // Clear old dedup keys once quota resets above 30%
            if pct > 30 {
                notifiedKeys = notifiedKeys.filter { !$0.hasPrefix(baseKey) }
                continue
            }

            if pct <= 5.0 && !notifiedKeys.contains(critKey) {
                notifiedKeys.insert(critKey)
                notifiedKeys.insert(warnKey)
                postNotification(
                    title: "🚨 \(instance.appDisplayName) 额度即将耗尽",
                    body: "\(label) 仅剩 \(Formatters.quotaPercentPrecise(pct))（\(bucket.resetText)），建议立即使用「零额度无损交接」切号续跑！"
                )
            } else if pct <= 15.0 && !notifiedKeys.contains(warnKey) {
                notifiedKeys.insert(warnKey)
                postNotification(
                    title: "⚠️ \(instance.appDisplayName) 低额度预警",
                    body: "\(label) 剩余 \(Formatters.quotaPercentPrecise(pct))（\(bucket.resetText)），请注意节奏或准备切号。"
                )
            }
        }
    }

    func sendTestAlert() {
        guard Bundle.main.bundlePath.hasSuffix(".app") else { return }
        requestPermissionIfNeeded()
        postNotification(
            title: "⚠️ Antigravity Hub 低额度预警已就绪",
            body: "当任意运行中账号的 5 小时或周额度低于 15% / 5% 时，系统将自动提醒您交接切号。"
        )
    }

    private func postNotification(title: String, body: String) {
        let content = UNMutableNotificationContent()
        content.title = title
        content.body = body
        content.sound = .default
        let req = UNNotificationRequest(identifier: UUID().uuidString, content: content, trigger: nil)
        UNUserNotificationCenter.current().add(req, withCompletionHandler: nil)
    }
}
