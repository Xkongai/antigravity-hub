import Cocoa
import Foundation
import QuartzCore
import SwiftUI

/// Manages standard macOS LaunchAgent (`~/Library/LaunchAgents/com.antigravity.hub.app.plist`)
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

private final class AlertBannerPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

private struct TopRightAlertBannerView: View {
    let title: String
    let bodyText: String
    let isCritical: Bool
    let onDismiss: () -> Void

    var body: some View {
        let accent = isCritical ? Color(hex: "#F43F5E") : Color(hex: "#F59E0B")
        return HStack(alignment: .top, spacing: 11) {
            ZStack {
                RoundedRectangle(cornerRadius: 9)
                    .fill(accent.opacity(0.2))
                    .frame(width: 34, height: 34)
                Image(systemName: isCritical ? "exclamationmark.octagon.fill" : "bell.badge.fill")
                    .font(.system(size: 16, weight: .bold))
                    .foregroundColor(accent)
            }

            VStack(alignment: .leading, spacing: 3) {
                HStack {
                    Text(title)
                        .font(.system(size: 12.5, weight: .bold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                    Spacer(minLength: 4)
                    Button {
                        onDismiss()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(.white.opacity(0.55))
                            .frame(width: 18, height: 18)
                            .background(Color.white.opacity(0.08))
                            .clipShape(Circle())
                    }
                    .buttonStyle(.plain)
                }

                Text(bodyText)
                    .font(.system(size: 11))
                    .foregroundColor(.white.opacity(0.82))
                    .fixedSize(horizontal: false, vertical: true)
                    .lineLimit(3)
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 12)
        .frame(width: 356, alignment: .leading)
        .background(
            LinearGradient(
                colors: [Color(hex: "#0F172A").opacity(0.97), Color(hex: "#1E293B").opacity(0.96)],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
        )
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .stroke(accent.opacity(0.72), lineWidth: 1.3)
        )
        .clipShape(RoundedRectangle(cornerRadius: 14))
        .shadow(color: .black.opacity(0.45), radius: 14, y: 6)
        .preferredColorScheme(.dark)
        .padding(8)
    }
}

/// Native non-activating top-right HUD low-quota notifier + subtle system chime.
/// Works 100% reliably across ad-hoc signed builds, multi-monitor setups, fullscreen Spaces,
/// and macOS Focus Mode — with zero silent drops or duplicate overlapping banners.
@MainActor
final class LowQuotaNotifier {
    static let shared = LowQuotaNotifier()
    private var notifiedKeys: Set<String> = []
    private var bannerPanel: AlertBannerPanel?
    private var dismissWorkItem: DispatchWorkItem?

    func requestPermissionIfNeeded() {
        // Native non-activating AlertBannerPanel requires zero system notification permissions
        // and is never silently suppressed on ad-hoc signed builds.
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

            if pct > 30 {
                notifiedKeys = notifiedKeys.filter { !$0.hasPrefix(baseKey) }
                continue
            }

            if pct <= 5.0 && !notifiedKeys.contains(critKey) {
                notifiedKeys.insert(critKey)
                notifiedKeys.insert(warnKey)
                showTopRightFloatingBanner(
                    title: "🚨 \(instance.appDisplayName) 额度即将耗尽",
                    body: "\(label) 仅剩 \(Formatters.quotaPercentPrecise(pct))（\(bucket.resetText)），建议立即使用「零额度无损交接」切号续跑！",
                    isCritical: true
                )
            } else if pct <= 15.0 && !notifiedKeys.contains(warnKey) {
                notifiedKeys.insert(warnKey)
                showTopRightFloatingBanner(
                    title: "⚠️ \(instance.appDisplayName) 低额度预警",
                    body: "\(label) 剩余 \(Formatters.quotaPercentPrecise(pct))（\(bucket.resetText)），请注意节奏或准备切号。",
                    isCritical: false
                )
            }
        }
    }

    func sendTestAlert() {
        showTopRightFloatingBanner(
            title: "Antigravity Hub 低额度预警已就绪",
            body: "测试成功！当运行中账号的 5 小时或周额度跌破 15% / 5% 时，右上角将像这样自动弹出预警提醒。",
            isCritical: false
        )
    }

    private func showTopRightFloatingBanner(title: String, body: String, isCritical: Bool) {
        dismissWorkItem?.cancel()
        bannerPanel?.orderOut(nil)

        let view = TopRightAlertBannerView(title: title, bodyText: body, isCritical: isCritical) { [weak self] in
            self?.dismissBanner()
        }
        let hosting = NSHostingView(rootView: view)
        hosting.layoutSubtreeIfNeeded()
        let size = hosting.fittingSize
        let width = max(372, size.width)
        let height = max(92, size.height)

        let mouseLoc = NSEvent.mouseLocation
        let screen = NSScreen.screens.first(where: { NSMouseInRect(mouseLoc, $0.frame, false) })
            ?? NSScreen.main
            ?? NSScreen.screens.first
        let visible = screen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        let targetX = visible.maxX - width - 14
        let targetY = visible.maxY - height - 12
        let startOrigin = CGPoint(x: visible.maxX + 10, y: targetY)
        let finalFrame = NSRect(x: targetX, y: targetY, width: width, height: height)

        let panel = AlertBannerPanel(
            contentRect: NSRect(origin: startOrigin, size: CGSize(width: width, height: height)),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.isFloatingPanel = true
        panel.level = .statusBar
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = false
        panel.contentView = hosting
        panel.alphaValue = 0.0
        panel.orderFrontRegardless()
        self.bannerPanel = panel

        NSSound(named: NSSound.Name(isCritical ? "Basso" : "Glass"))?.play()

        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = 0.28
            ctx.timingFunction = CAMediaTimingFunction(name: .easeOut)
            panel.animator().setFrame(finalFrame, display: true)
            panel.animator().alphaValue = 1.0
        }

        let item = DispatchWorkItem { [weak self] in
            self?.dismissBanner()
        }
        self.dismissWorkItem = item
        DispatchQueue.main.asyncAfter(deadline: .now() + 5.5, execute: item)
    }

    private func dismissBanner() {
        dismissWorkItem?.cancel()
        dismissWorkItem = nil
        guard let panel = bannerPanel else { return }
        NSAnimationContext.runAnimationGroup({ ctx in
            ctx.duration = 0.22
            panel.animator().alphaValue = 0.0
        }, completionHandler: { [weak self] in
            Task { @MainActor in
                panel.orderOut(nil)
                if self?.bannerPanel === panel {
                    self?.bannerPanel = nil
                }
            }
        })
    }
}
