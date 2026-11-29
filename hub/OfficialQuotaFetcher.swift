import Foundation
import Darwin

/// Queries the official documented Antigravity CLI (`agy` -> `/usage`) inside a controlling PTY
/// via macOS `/usr/bin/script`, returning exact official remaining quotas (Gemini 5h/weekly &
/// Claude/GPT 5h/weekly), reset countdowns, Google account email, and subscription tier (Pro / Ultra).
final class OfficialQuotaFetcher: @unchecked Sendable {
    private let realHome = NSHomeDirectory()

    func resolveAgyBinaryPath() -> String? {
        let candidates = [
            "\(realHome)/.local/bin/agy",
            "/opt/homebrew/bin/agy",
            "/usr/local/bin/agy",
            "/usr/bin/agy"
        ]
        let fm = FileManager.default
        for c in candidates where fm.isExecutableFile(atPath: c) {
            return c
        }
        return nil
    }

    func fetchOfficialQuota(forHomePath homePath: String, timeoutSeconds: TimeInterval = 22.0) -> OfficialQuotaSnapshot {
        guard let agyPath = resolveAgyBinaryPath() else {
            return OfficialQuotaSnapshot(status: .cliNotFound)
        }

        if homePath != realHome {
            unlockSandboxKeychainIfNeeded(homePath: homePath)
        }

        let stdinPipe = Pipe()
        let stdoutPipe = Pipe()

        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/script")
        // /usr/bin/script allocates a real controlling TTY (setsid + TIOCSCTTY) so agy TUI runs cleanly
        proc.arguments = [
            "-q", "/dev/null",
            "/bin/sh", "-c",
            "stty cols 160 rows 45 2>/dev/null; exec \"\(agyPath)\""
        ]
        proc.currentDirectoryURL = URL(fileURLWithPath: homePath)

        var env = ProcessInfo.processInfo.environment
        env["HOME"] = homePath
        env["TERM"] = "xterm-256color"
        proc.environment = env
        proc.standardInput = stdinPipe
        proc.standardOutput = stdoutPipe
        proc.standardError = stdoutPipe

        do {
            try proc.run()
        } catch {
            return OfficialQuotaSnapshot(status: .unavailable("启动 agy CLI 失败"))
        }

        let readFD = stdoutPipe.fileHandleForReading.fileDescriptor
        let writeFD = stdinPipe.fileHandleForWriting.fileDescriptor
        let flags = fcntl(readFD, F_GETFL, 0)
        _ = fcntl(readFD, F_SETFL, flags | O_NONBLOCK)

        var rawBuf = Data()
        let start = Date()
        var shortcutsSeenAt: Date? = nil
        var sentUsage = false
        var sentUsageAt: Date? = nil
        var sentSecondEnter = false
        var detectedOnboarding = false
        var readChunk = [UInt8](repeating: 0, count: 16384)

        let googleAINeedle = Data("Google AI".utf8)
        let workspaceNeedle = Data("Google Workspace".utf8)
        let shortcutsNeedle = Data("shortcuts".utf8)
        let tokyoNeedle = Data("tokyo night".utf8)
        let colorSchemeNeedle = Data("Choose your color scheme".utf8)
        let tosNeedle = Data("Terms of Service".utf8)
        let modelsQuotaNeedle = Data("Models & Quota".utf8)
        let claudeNeedle = Data("CLAUDE AND GPT MODELS".utf8)
        let withinGroupNeedle = Data("Within each group".utf8)
        let fiveHourNeedle = Data("Five Hour Limit Remaining".utf8)

        while Date().timeIntervalSince(start) < timeoutSeconds {
            var pfd = pollfd(fd: readFD, events: Int16(POLLIN), revents: 0)
            let ready = poll(&pfd, 1, 150)
            if ready > 0 && (pfd.revents & Int16(POLLIN)) != 0 {
                let n = read(readFD, &readChunk, readChunk.count)
                if n > 0 {
                    rawBuf.append(contentsOf: readChunk[0..<n])
                } else if n == 0 {
                    break
                }
            }

            if !proc.isRunning {
                break
            }

            let now = Date()
            let elapsed = now.timeIntervalSince(start)

            // Detect genuine first-time CLI onboarding wizard (never auto-accept ToS)
            if !sentUsage && elapsed > 1.8 {
                if rawBuf.range(of: colorSchemeNeedle) != nil
                    || rawBuf.range(of: tokyoNeedle) != nil
                    || rawBuf.range(of: tosNeedle) != nil {
                    detectedOnboarding = true
                    break
                }
            }

            if shortcutsSeenAt == nil && rawBuf.range(of: shortcutsNeedle) != nil {
                shortcutsSeenAt = now
            }

            // Wait until subscription banner "(Google AI ...)" appears (typically ~4.5s)
            // or 4.8s after "? for shortcuts" first rendered (for Free / slower accounts)
            let hasPlanBanner = (rawBuf.range(of: googleAINeedle) != nil || rawBuf.range(of: workspaceNeedle) != nil)
            let shortcutsSettled = shortcutsSeenAt.map { now.timeIntervalSince($0) >= 4.8 } ?? false
            if !sentUsage && (hasPlanBanner || shortcutsSettled) {
                usleep(260_000)
                // Drain any trailing bytes of the tier name (e.g. "Ultra" / "Pro") before sending /usage
                while true {
                    let n = read(readFD, &readChunk, readChunk.count)
                    if n > 0 { rawBuf.append(contentsOf: readChunk[0..<n]) } else { break }
                }
                // Split "/usage" and "\r" so the slash-command dropdown never swallows Enter
                let cmdText = Array("/usage".utf8)
                _ = write(writeFD, cmdText, cmdText.count)
                usleep(180_000)
                let enterKey: [UInt8] = [0x0D]
                _ = write(writeFD, enterKey, enterKey.count)
                sentUsage = true
                sentUsageAt = Date()
            }

            // Safety net: if autocomplete menu ate the first Enter and "Models & Quota" hasn't opened after 2.8s, press Enter once more
            if sentUsage && !sentSecondEnter,
               let suAt = sentUsageAt,
               now.timeIntervalSince(suAt) >= 2.8,
               rawBuf.range(of: modelsQuotaNeedle) == nil {
                let enterKey: [UInt8] = [0x0D]
                _ = write(writeFD, enterKey, enterKey.count)
                sentSecondEnter = true
            }

            // ANSI-safe completion check: finish promptly (~5s total) once both Gemini & Claude/GPT quota blocks finish rendering
            if sentUsage, let claudeRange = rawBuf.range(of: claudeNeedle) {
                let afterClaude = rawBuf[claudeRange.upperBound...]
                let claudeFinished = rawBuf.range(of: withinGroupNeedle) != nil
                    || (afterClaude.range(of: fiveHourNeedle) != nil && afterClaude.contains(UInt8(ascii: "%")))
                if claudeFinished {
                    usleep(280_000)
                    while true {
                        let n = read(readFD, &readChunk, readChunk.count)
                        if n > 0 { rawBuf.append(contentsOf: readChunk[0..<n]) } else { break }
                    }
                    break
                }
            }
        }

        // Clean termination of entire child process group (script + agy)
        if proc.isRunning {
            let pid = proc.processIdentifier
            // Terminate child processes spawned under script first
            let pkill = Process()
            pkill.executableURL = URL(fileURLWithPath: "/usr/bin/pkill")
            pkill.arguments = ["-9", "-P", "\(pid)"]
            pkill.standardOutput = FileHandle.nullDevice
            pkill.standardError = FileHandle.nullDevice
            try? pkill.run()
            pkill.waitUntilExit()

            kill(pid, SIGKILL)
            proc.waitUntilExit()
        }
        try? stdinPipe.fileHandleForWriting.close()
        try? stdoutPipe.fileHandleForReading.close()

        if detectedOnboarding {
            var snap = OfficialQuotaSnapshot(status: .needsCLIOnboarding)
            snap.fetchedAt = Date()
            return snap
        }

        let rawString = String(data: rawBuf, encoding: .utf8) ?? ""
        return parseOfficialOutput(rawString)
    }

    private func unlockSandboxKeychainIfNeeded(homePath: String) {
        let keyFile = (homePath as NSString).appendingPathComponent(".keychain_secret")
        let kcPath = (homePath as NSString).appendingPathComponent("Library/Keychains/login.keychain-db")
        guard let secret = try? String(contentsOfFile: keyFile, encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines),
              !secret.isEmpty,
              FileManager.default.fileExists(atPath: kcPath) else { return }

        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/usr/bin/security")
        task.arguments = ["unlock-keychain", "-p", secret, kcPath]
        task.standardOutput = FileHandle.nullDevice
        task.standardError = FileHandle.nullDevice
        try? task.run()
        task.waitUntilExit()
    }

    // MARK: - ANSI Stripping & Parsing

    private func stripANSI(_ input: String) -> String {
        let pattern = #"\x1B\[[0-9;?]*[A-Za-z]|\x1B\][^\x07]*\x07|\x1B[()][A-Z0-9]|\r"#
        guard let regex = try? NSRegularExpression(pattern: pattern, options: []) else {
            return input
        }
        let range = NSRange(input.startIndex..., in: input)
        return regex.stringByReplacingMatches(in: input, options: [], range: range, withTemplate: " ")
    }

    private func parseOfficialOutput(_ raw: String) -> OfficialQuotaSnapshot {
        let cleaned = stripANSI(raw)
        var snap = OfficialQuotaSnapshot()
        snap.fetchedAt = Date()

        // 1. Account Email
        if let email = firstMatch(in: cleaned, pattern: #"Account:\s*([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})"#)
            ?? firstMatch(in: cleaned, pattern: #"([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})"#) {
            snap.accountEmail = email
        }

        // 2. Official Subscription Tier (e.g. "(Google AI Ultra)", "(Google AI Pro)")
        if let plan = firstMatch(in: cleaned, pattern: #"\(\s*(Google AI [A-Za-z0-9 +]+|Google Workspace[^)]*|Free[^)]*)\s*\)"#) {
            snap.planDisplayName = plan.replacingOccurrences(of: #"\s+"#, with: " ", options: .regularExpression)
                .trimmingCharacters(in: .whitespaces)
        }

        // 3. Parse GEMINI MODELS & CLAUDE AND GPT MODELS sections
        if let gemRange = cleaned.range(of: "GEMINI MODELS") {
            let afterGem = String(cleaned[gemRange.upperBound...])
            let gemSection: String
            let claudeSection: String
            if let claudeRange = afterGem.range(of: "CLAUDE AND GPT MODELS") {
                gemSection = String(afterGem[..<claudeRange.lowerBound])
                claudeSection = String(afterGem[claudeRange.upperBound...])
            } else {
                gemSection = afterGem
                claudeSection = ""
            }

            let (gWeek, g5h) = parseModelGroupSection(gemSection)
            snap.geminiWeekly = gWeek
            snap.gemini5h = g5h

            if !claudeSection.isEmpty {
                let (cWeek, c5h) = parseModelGroupSection(claudeSection)
                snap.claudeGptWeekly = cWeek
                snap.claudeGpt5h = c5h
            }
        }

        if snap.gemini5h != nil || snap.geminiWeekly != nil {
            snap.status = .loaded
        } else if cleaned.contains("Choose your color scheme")
            || cleaned.contains("Terms of Service")
            || cleaned.localizedCaseInsensitiveContains("Sign in with Google")
            || cleaned.localizedCaseInsensitiveContains("Visit the following URL")
            || cleaned.localizedCaseInsensitiveContains("Press Enter to sign in") {
            snap.status = .needsCLIOnboarding
        } else if cleaned.contains("Signing in...") || cleaned.contains("Loading quota summary") {
            // Transient cold-start auth/sync after process restart — NEVER misclassify as needsCLIOnboarding!
            snap.status = .unavailable("CLI 冷启动连接中，正在自动重试...")
        } else {
            snap.status = .unavailable("暂未读取到官方额度，正在自动重试...")
        }

        return snap
    }

    private func parseModelGroupSection(_ section: String) -> (weekly: QuotaBucket?, fiveHour: QuotaBucket?) {
        var weekly: QuotaBucket? = nil
        var fiveHour: QuotaBucket? = nil

        if let wRange = section.range(of: "Weekly Limit Remaining") {
            let sub: String
            if let fRange = section.range(of: "Five Hour Limit Remaining") {
                sub = String(section[wRange.upperBound..<fRange.lowerBound])
            } else {
                sub = String(section[wRange.upperBound...])
            }
            weekly = parseBucket(sub)
        }

        if let fRange = section.range(of: "Five Hour Limit Remaining") {
            let sub = String(section[fRange.upperBound...])
            fiveHour = parseBucket(sub)
        }

        return (weekly, fiveHour)
    }

    private func parseBucket(_ text: String) -> QuotaBucket? {
        guard let pctStr = firstMatch(in: text, pattern: #"([0-9]+(?:\.[0-9]+)?)\s*%"#),
              let pct = Double(pctStr) else {
            return nil
        }

        let reset: String
        if let refreshMatch = firstMatch(in: text, pattern: #"Refreshes in\s+([0-9a-zA-Z ]+?)(?:\n|\||│|CLAUDE|GEMINI|Five|Weekly|Within|$)"#) {
            reset = Formatters.translateResetText(refreshMatch)
        } else if text.contains("Quota available") || pct >= 99.95 {
            reset = "随时可用"
        } else {
            reset = "同步中"
        }

        return QuotaBucket(remainingPercent: pct, resetText: reset)
    }

    private func firstMatch(in text: String, pattern: String) -> String? {
        guard let regex = try? NSRegularExpression(pattern: pattern, options: []) else { return nil }
        let range = NSRange(text.startIndex..., in: text)
        guard let match = regex.firstMatch(in: text, options: [], range: range),
              match.numberOfRanges >= 2,
              let r = Range(match.range(at: 1), in: text) else {
            return nil
        }
        return String(text[r]).trimmingCharacters(in: .whitespacesAndNewlines)
    }
}
