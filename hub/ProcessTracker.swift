import Cocoa
import Foundation

struct ActiveAntigravityWindowInfo: Sendable {
    let pid: pid_t
    let cgBounds: CGRect
    let isSystemFrontmost: Bool
}

struct DiscoveredProcessInfo: Sendable {
    let pid: pid_t
    let sandboxHome: String?
    let memoryMB: Int
}

/// Dynamically discovers all installed Antigravity apps & sandboxes by inspecting real /Applications/*.app
/// launcher bundles (never hardcoding user-chosen names like "Pro 2" or "Ultra"), tracks live PIDs,
/// memory RSS, and active window geometry with zero macOS permission popups.
final class ProcessTracker: @unchecked Sendable {
    private let realHome = NSHomeDirectory()

    private let palette = [
        "#38BDF8", // Sky
        "#A855F7", // Purple
        "#F59E0B", // Amber Gold
        "#34D399", // Emerald
        "#FB7185"  // Rose
    ]

    /// Maps sandboxHome path -> actual user-chosen .app Display Name & Path in /Applications
    private func discoverCustomAppNamesBySandbox() -> [String: (name: String, path: String)] {
        var map: [String: (name: String, path: String)] = [:]
        let fm = FileManager.default
        let appsDir = "/Applications"
        guard let items = try? fm.contentsOfDirectory(atPath: appsDir) else { return map }

        for item in items where item.hasSuffix(".app") {
            if item == "Antigravity.app" || item == "Antigravity Hub.app" || item == "Antigravity Router.app" {
                continue
            }
            let appPath = "\(appsDir)/\(item)"
            let scptPath = "\(appPath)/Contents/Resources/Scripts/main.scpt"
            guard fm.fileExists(atPath: scptPath) else { continue }

            // Use macOS osadecompile to reliably decode UTF-16 AppleScript bundle targets
            let task = Process()
            task.executableURL = URL(fileURLWithPath: "/usr/bin/osadecompile")
            task.arguments = [scptPath]
            let pipe = Pipe()
            task.standardOutput = pipe
            task.standardError = FileHandle.nullDevice
            do {
                try task.run()
                let data = pipe.fileHandleForReading.readDataToEndOfFile()
                task.waitUntilExit()
                let scriptText = String(data: data, encoding: .utf8) ?? ""
                if let range = scriptText.range(of: #"\.antigravity-[a-zA-Z0-9_-]+-home"#, options: .regularExpression) {
                    let dirName = String(scriptText[range])
                    let fullSandbox = (realHome as NSString).appendingPathComponent(dirName)
                    let cleanAppName = String(item.dropLast(4)) // exact user-chosen app name
                    map[fullSandbox] = (name: cleanAppName, path: appPath)
                }
            } catch {
                continue
            }
        }
        return map
    }

    func discoverInstalledInstances() -> [AntigravityInstanceState] {
        var result: [AntigravityInstanceState] = []
        let customApps = discoverCustomAppNamesBySandbox()

        // 1. Official Primary App
        result.append(AntigravityInstanceState(
            id: "primary",
            appDisplayName: "Antigravity",
            homePath: realHome,
            appBundlePath: "/Applications/Antigravity.app",
            fallbackAccentHex: palette[0]
        ))

        // 2. All isolated sandboxes (~/.antigravity-*-home) that still have an installed .app launcher (or active process)
        let fm = FileManager.default
        let activeHomes = Set(scanRunningProcesses().compactMap { $0.sandboxHome })
        if let entries = try? fm.contentsOfDirectory(atPath: realHome) {
            let sandboxes = entries
                .filter { $0.hasPrefix(".antigravity-") && $0.hasSuffix("-home") }
                .sorted()

            var colorIdx = 1
            for dir in sandboxes {
                let fullPath = (realHome as NSString).appendingPathComponent(dir)
                var isDir: ObjCBool = false
                guard fm.fileExists(atPath: fullPath, isDirectory: &isDir), isDir.boolValue else { continue }

                let slug = dir
                    .replacingOccurrences(of: ".antigravity-", with: "")
                    .replacingOccurrences(of: "-home", with: "")

                let appName: String
                let appPath: String
                let launcherExists: Bool
                if let matched = customApps[fullPath] {
                    appName = matched.name
                    appPath = matched.path
                    launcherExists = fm.fileExists(atPath: matched.path)
                } else {
                    let pretty = slug.prefix(1).uppercased() + slug.dropFirst()
                    appName = "Antigravity \(pretty)"
                    appPath = "/Applications/\(appName).app"
                    launcherExists = fm.fileExists(atPath: appPath)
                }

                // Skip removed / orphaned sandbox backups whose .app launcher was uninstalled (unless still running)
                guard launcherExists || activeHomes.contains(fullPath) else { continue }

                let color = palette[colorIdx % palette.count]
                colorIdx += 1
                result.append(AntigravityInstanceState(
                    id: slug,
                    appDisplayName: appName,
                    homePath: fullPath,
                    appBundlePath: appPath,
                    fallbackAccentHex: color
                ))
            }
        }

        return result
    }

    func scanRunningProcesses() -> [DiscoveredProcessInfo] {
        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/bin/ps")
        task.arguments = ["-eo", "pid=,rss=,args="]
        let pipe = Pipe()
        task.standardOutput = pipe
        task.standardError = FileHandle.nullDevice
        do {
            try task.run()
        } catch {
            return []
        }

        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        task.waitUntilExit()
        guard let output = String(data: data, encoding: .utf8) else { return [] }

        var mainPIDs: [pid_t: String?] = [:]
        var rssBySandboxKey: [String: Int] = [:]

        for rawLine in output.split(separator: "\n") {
            let line = rawLine.trimmingCharacters(in: .whitespaces)
            guard line.contains("/Applications/Antigravity.app/Contents/") else { continue }

            let parts = line.split(maxSplits: 2, omittingEmptySubsequences: true, whereSeparator: { $0 == " " || $0 == "\t" })
            guard parts.count == 3,
                  let pid = pid_t(parts[0]),
                  let rssKB = Int(parts[1]) else { continue }
            let args = String(parts[2])

            let sandbox = extractSandboxHome(from: args)
            let key = sandbox ?? "primary"
            rssBySandboxKey[key, default: 0] += rssKB

            if args.hasPrefix("/Applications/Antigravity.app/Contents/MacOS/Antigravity") {
                mainPIDs[pid] = sandbox
            }
        }

        return mainPIDs.map { (pid, sandbox) in
            let key = sandbox ?? "primary"
            let mb = max(1, (rssBySandboxKey[key] ?? 0) / 1024)
            return DiscoveredProcessInfo(pid: pid, sandboxHome: sandbox, memoryMB: mb)
        }
    }

    func detectActiveAntigravityWindow(knownPIDs: Set<pid_t>) -> ActiveAntigravityWindowInfo? {
        guard !knownPIDs.isEmpty else { return nil }

        let frontApp = NSWorkspace.shared.frontmostApplication
        let frontPID = frontApp?.processIdentifier
        let isAntigravityOrHubFront: Bool = {
            if let fp = frontPID, knownPIDs.contains(fp) { return true }
            if frontApp?.bundleIdentifier == Bundle.main.bundleIdentifier { return true }
            return false
        }()

        let options: CGWindowListOption = [.optionOnScreenOnly, .excludeDesktopElements]
        guard let list = CGWindowListCopyWindowInfo(options, kCGNullWindowID) as? [[String: Any]] else {
            return nil
        }

        for w in list {
            guard let layer = w[kCGWindowLayer as String] as? Int, layer == 0,
                  let pid = w[kCGWindowOwnerPID as String] as? Int32,
                  knownPIDs.contains(pid),
                  let bDict = w[kCGWindowBounds as String] as? [String: Any],
                  let x = bDict["X"] as? Double,
                  let y = bDict["Y"] as? Double,
                  let width = bDict["Width"] as? Double,
                  let height = bDict["Height"] as? Double,
                  width >= 300 && height >= 200 else {
                continue
            }

            return ActiveAntigravityWindowInfo(
                pid: pid,
                cgBounds: CGRect(x: x, y: y, width: width, height: height),
                isSystemFrontmost: isAntigravityOrHubFront
            )
        }

        return nil
    }

    func focusOrLaunch(instance: AntigravityInstanceState) {
        if let pid = instance.pid,
           let running = NSRunningApplication(processIdentifier: pid),
           !running.isTerminated {
            running.unhide()
            if #available(macOS 14.0, *) {
                running.activate(options: [.activateAllWindows])
            } else {
                running.activate(options: [.activateIgnoringOtherApps, .activateAllWindows])
            }
            return
        }

        let appURL = URL(fileURLWithPath: instance.appBundlePath)
        if FileManager.default.fileExists(atPath: instance.appBundlePath) {
            let config = NSWorkspace.OpenConfiguration()
            NSWorkspace.shared.openApplication(at: appURL, configuration: config, completionHandler: nil)
        }
    }

    func openCLIOnboardingInTerminal(for instance: AntigravityInstanceState) {
        let home = instance.homePath
        let agyPath = OfficialQuotaFetcher().resolveAgyBinaryPath() ?? "\(realHome)/.local/bin/agy"
        let safeId = instance.id.replacingOccurrences(of: "[^a-zA-Z0-9_-]", with: "_", options: .regularExpression)
        let cmdPath = "/tmp/antigravity_hub_activate_\(safeId).command"

        let qHome = shellSingleQuote(home)
        let qAgy = shellSingleQuote(agyPath)
        let qName = shellSingleQuote(instance.appDisplayName)

        let scriptContent = """
        #!/usr/bin/env bash
        trap 'rm -f "$0"' EXIT
        SANDBOX_HOME=\(qHome)
        AGY_BIN=\(qAgy)
        APP_LABEL=\(qName)

        clear
        echo "============================================================"
        echo "  Antigravity Hub — 激活官方额度同步: $APP_LABEL"
        echo "============================================================"
        echo "请在下方官方 CLI 首次向导中完成一次性确认："
        echo "  1. 选主题界面直接按 [回车] (Next)"
        echo "  2. 条款确认界面按方向键选中 [Done] 后按 [回车]"
        echo "  3. 进入 CLI 主界面看到输入框后，按 Ctrl+C 退出或直接关闭本窗口"
        echo "     Antigravity Hub 将在数秒内自动同步该账号的精准额度！"
        echo "============================================================"
        echo ""

        if [ ! -x "$AGY_BIN" ]; then
            echo "❌ 未找到官方 agy CLI：$AGY_BIN"
            echo "请先确认已安装 agy CLI 后重试。按任意键关闭..."
            read -r -n 1
            exit 1
        fi

        KEY_FILE="$SANDBOX_HOME/.keychain_secret"
        KC="$SANDBOX_HOME/Library/Keychains/login.keychain-db"
        if [ -f "$KEY_FILE" ] && [ -f "$KC" ]; then
            PASS=$(cat "$KEY_FILE")
            security unlock-keychain -p "$PASS" "$KC" 2>/dev/null || true
        fi

        export HOME="$SANDBOX_HOME"
        cd "$SANDBOX_HOME" 2>/dev/null || true
        "$AGY_BIN"
        """

        do {
            try scriptContent.write(toFile: cmdPath, atomically: true, encoding: .utf8)
            try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: cmdPath)
            let url = URL(fileURLWithPath: cmdPath)
            let terminalURL = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.apple.Terminal")
                ?? URL(fileURLWithPath: "/System/Applications/Utilities/Terminal.app")
            let config = NSWorkspace.OpenConfiguration()
            config.activates = true
            NSWorkspace.shared.open([url], withApplicationAt: terminalURL, configuration: config, completionHandler: nil)
        } catch {
            NSLog("Failed to launch CLI onboarding .command: \(error)")
        }
    }

    private func shellSingleQuote(_ value: String) -> String {
        "'" + value.replacingOccurrences(of: "'", with: "'\\''") + "'"
    }

    private func extractSandboxHome(from args: String) -> String? {
        guard let range = args.range(of: "--user-data-dir=") else { return nil }
        let afterFlag = String(args[range.upperBound...])
        guard let libRange = afterFlag.range(of: "/Library/Application Support") else { return nil }
        let homePath = String(afterFlag[..<libRange.lowerBound]).trimmingCharacters(in: CharacterSet(charactersIn: "\"' "))
        if homePath.isEmpty || homePath == realHome { return nil }
        return homePath
    }
}
