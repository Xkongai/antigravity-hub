import Foundation
import Darwin

/// Queries the official documented Antigravity CLI (`agy --print "/usage" --output-format json`)
/// non-interactively with ZERO tokens spent (`num_turns: 0`) and ZERO first-time CLI activation!
///
/// Works out-of-the-box on every signed-in Antigravity Desktop account & isolated sandbox
/// — even brand-new sandboxes that have never opened interactive `agy` CLI once.
/// Optionally enriches account email & subscription tier (Pro / Ultra) once when already onboarded.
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

    func fetchOfficialQuota(
        forHomePath homePath: String,
        needMetadata: Bool = false,
        timeoutSeconds: TimeInterval = 22.0
    ) -> OfficialQuotaSnapshot {
        guard let agyPath = resolveAgyBinaryPath() else {
            return OfficialQuotaSnapshot(status: .cliNotFound)
        }

        if homePath != realHome {
            unlockSandboxKeychainIfNeeded(homePath: homePath)
        }

        // Primary path: 100% official documented non-interactive JSON mode.
        // Zero CLI onboarding wizard, zero Terminal popups, zero tokens spent, exact floating-point quotas + UTC reset times.
        var snap = fetchViaPrintJSON(agyPath: agyPath, homePath: homePath, timeoutSeconds: timeoutSeconds)

        if snap.status == .loaded {
            // Optional synchronous metadata enrichment (used by --cli-report).
            // Live GUI calls fetchOfficialQuota(needMetadata: false) first so UI updates immediately,
            // then enriches email & tier asynchronously via fetchAccountMetadata(forHomePath:).
            if needMetadata && isCLIOnboarded(homePath: homePath) {
                let meta = peekAccountBannerIfOnboarded(agyPath: agyPath, homePath: homePath, timeoutSeconds: 12.5)
                if let email = meta.email { snap.accountEmail = email }
                if let plan = meta.plan { snap.planDisplayName = plan }
            }
            return snap
        }

        // If user genuinely isn't signed into Google in this sandbox yet, report immediately.
        if snap.status == .needsCLIOnboarding {
            return snap
        }

        // Fallback for older pre-1.5 agy versions that might not support `--print /usage --output-format json`,
        // ONLY if already onboarded (never force a wizard).
        if isCLIOnboarded(homePath: homePath) {
            let legacy = fetchViaInteractivePTY(agyPath: agyPath, homePath: homePath, timeoutSeconds: timeoutSeconds)
            if legacy.status == .loaded {
                return legacy
            }
        }

        return snap
    }

    /// Standalone non-blocking metadata fetcher (email & Pro/Ultra/Free plan tier) for already-onboarded sandboxes.
    /// Called asynchronously AFTER fresh JSON quotas are already rendered to the UI so banner peeking never delays quota updates.
    func fetchAccountMetadata(
        forHomePath homePath: String,
        timeoutSeconds: TimeInterval = 12.5
    ) -> (email: String?, plan: String?) {
        guard let agyPath = resolveAgyBinaryPath(),
              isCLIOnboarded(homePath: homePath) else {
            return (nil, nil)
        }
        if homePath != realHome {
            unlockSandboxKeychainIfNeeded(homePath: homePath)
        }
        return peekAccountBannerIfOnboarded(agyPath: agyPath, homePath: homePath, timeoutSeconds: timeoutSeconds)
    }

    // MARK: - Primary Engine: Official `agy --print "/usage" --output-format json`

    private struct AgyPrintResponse: Decodable {
        let status: String?
        let error: String?
        let command: AgyPrintCommand?
    }

    private struct AgyPrintCommand: Decodable {
        let name: String?
        let data: AgyUsageData?
    }

    private struct AgyUsageData: Decodable {
        let groups: [AgyUsageGroup]?
    }

    private struct AgyUsageGroup: Decodable {
        let name: String?
        let buckets: [AgyUsageBucket]?
    }

    private struct AgyUsageBucket: Decodable {
        let id: String?
        let name: String?
        let description: String?
        let window: String?
        let remaining_fraction: Double?
        let reset_time: String?
    }

    private func fetchViaPrintJSON(
        agyPath: String,
        homePath: String,
        timeoutSeconds: TimeInterval
    ) -> OfficialQuotaSnapshot {
        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()

        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: agyPath)
        proc.arguments = [
            "--print", "/usage",
            "--output-format", "json",
            "--print-timeout", "\(max(10, Int(timeoutSeconds) - 2))s"
        ]
        proc.currentDirectoryURL = URL(fileURLWithPath: homePath)

        var env = ProcessInfo.processInfo.environment
        env["HOME"] = homePath
        env["NO_COLOR"] = "1"
        proc.environment = env
        proc.standardInput = FileHandle.nullDevice
        proc.standardOutput = stdoutPipe
        proc.standardError = stderrPipe

        do {
            try proc.run()
        } catch {
            return OfficialQuotaSnapshot(status: .unavailable("启动 agy CLI 失败"))
        }

        let outFD = stdoutPipe.fileHandleForReading.fileDescriptor
        let errFD = stderrPipe.fileHandleForReading.fileDescriptor
        _ = fcntl(outFD, F_SETFL, fcntl(outFD, F_GETFL, 0) | O_NONBLOCK)
        _ = fcntl(errFD, F_SETFL, fcntl(errFD, F_GETFL, 0) | O_NONBLOCK)

        var outBuf = Data()
        var errBuf = Data()
        var outEOF = false
        var errEOF = false
        var authRequired = false
        var chunk = [UInt8](repeating: 0, count: 16384)
        let authNeedle = Data("Authentication required".utf8)
        let oauthNeedle = Data("accounts.google.com/o/oauth2".utf8)
        let start = Date()

        while Date().timeIntervalSince(start) < timeoutSeconds {
            var pfds: [pollfd] = []
            if !outEOF { pfds.append(pollfd(fd: outFD, events: Int16(POLLIN), revents: 0)) }
            if !errEOF { pfds.append(pollfd(fd: errFD, events: Int16(POLLIN), revents: 0)) }
            if pfds.isEmpty { break }

            let ready = pfds.withUnsafeMutableBufferPointer { buf -> Int32 in
                guard let base = buf.baseAddress else { return 0 }
                return poll(base, nfds_t(buf.count), 120)
            }

            if ready > 0 {
                for pfd in pfds {
                    if (pfd.revents & Int16(POLLIN | POLLHUP | POLLERR)) != 0 {
                        let n = read(pfd.fd, &chunk, chunk.count)
                        if n > 0 {
                            if pfd.fd == outFD {
                                outBuf.append(contentsOf: chunk[0..<n])
                            } else {
                                errBuf.append(contentsOf: chunk[0..<n])
                            }
                        } else if n == 0 {
                            if pfd.fd == outFD { outEOF = true } else { errEOF = true }
                        }
                    }
                }
            }

            if outBuf.range(of: authNeedle) != nil
                || errBuf.range(of: authNeedle) != nil
                || outBuf.range(of: oauthNeedle) != nil
                || errBuf.range(of: oauthNeedle) != nil {
                authRequired = true
                break
            }

            if !proc.isRunning && outEOF && errEOF {
                break
            }
        }

        // Drain any trailing bytes once process finishes
        if !proc.isRunning {
            while !outEOF {
                let n = read(outFD, &chunk, chunk.count)
                if n > 0 { outBuf.append(contentsOf: chunk[0..<n]) } else { break }
            }
            while !errEOF {
                let n = read(errFD, &chunk, chunk.count)
                if n > 0 { errBuf.append(contentsOf: chunk[0..<n]) } else { break }
            }
        } else {
            terminateProcessTree(proc)
        }

        try? stdoutPipe.fileHandleForReading.close()
        try? stderrPipe.fileHandleForReading.close()

        if authRequired {
            var snap = OfficialQuotaSnapshot(status: .needsCLIOnboarding)
            snap.fetchedAt = Date()
            return snap
        }

        let outText = String(data: outBuf, encoding: .utf8) ?? ""
        let errText = String(data: errBuf, encoding: .utf8) ?? ""
        return parsePrintJSONOutput(stdout: outText, stderr: errText)
    }

    private func parsePrintJSONOutput(stdout: String, stderr: String) -> OfficialQuotaSnapshot {
        var snap = OfficialQuotaSnapshot()
        snap.fetchedAt = Date()

        // Extract the JSON payload line (agy prints one compact JSON object to stdout)
        let lines = stdout
            .components(separatedBy: .newlines)
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { $0.hasPrefix("{") && $0.hasSuffix("}") }

        let decoder = JSONDecoder()
        var decoded: AgyPrintResponse? = nil
        for line in lines.reversed() {
            if let data = line.data(using: .utf8),
               let obj = try? decoder.decode(AgyPrintResponse.self, from: data),
               obj.command?.data?.groups != nil || obj.status != nil {
                decoded = obj
                break
            }
        }

        // Fallback: try parsing from first '{' to last '}' in case JSON spans lines
        if decoded == nil,
           let firstBrace = stdout.firstIndex(of: "{"),
           let lastBrace = stdout.lastIndex(of: "}"),
           firstBrace < lastBrace {
            let sub = String(stdout[firstBrace...lastBrace])
            if let data = sub.data(using: .utf8) {
                decoded = try? decoder.decode(AgyPrintResponse.self, from: data)
            }
        }

        guard let resp = decoded else {
            let combined = (stdout + "\n" + stderr).lowercased()
            if combined.contains("authentication required") || combined.contains("unauthenticated") || combined.contains("not signed in") {
                snap.status = .needsCLIOnboarding
            } else {
                snap.status = .unavailable("官方额度同步中，正在自动重试...")
            }
            return snap
        }

        if let groups = resp.command?.data?.groups {
            for group in groups {
                let gName = (group.name ?? "").lowercased()
                let isGemini = gName.contains("gemini")
                let isClaudeOrGpt = gName.contains("claude") || gName.contains("gpt")

                for b in (group.buckets ?? []) {
                    guard let frac = b.remaining_fraction else { continue }
                    let pct = min(100.0, max(0.0, frac * 100.0))
                    let parsedResetDate: Date? = {
                        guard let raw = b.reset_time?.trimmingCharacters(in: .whitespacesAndNewlines),
                              !raw.isEmpty,
                              !raw.hasPrefix("1970-"),
                              !raw.hasPrefix("0001-") else { return nil }
                        return parseISO8601Date(raw)
                    }()
                    let reset = formatResetCountdown(isoTime: b.reset_time, description: b.description, pct: pct)
                    let bucket = QuotaBucket(remainingPercent: pct, resetText: reset, resetDate: parsedResetDate)

                    let win = (b.window ?? "").lowercased()
                    let bid = (b.id ?? "").lowercased()
                    let bname = (b.name ?? "").lowercased()
                    let isWeekly = win == "weekly" || bid.contains("weekly") || bname.contains("weekly")
                    let isFiveHour = win == "5h" || bid.contains("5h") || bname.contains("five hour")

                    if isGemini || bid.hasPrefix("gemini") {
                        if isWeekly { snap.geminiWeekly = bucket }
                        else if isFiveHour { snap.gemini5h = bucket }
                    } else if isClaudeOrGpt || bid.hasPrefix("3p") || bid.contains("claude") {
                        if isWeekly { snap.claudeGptWeekly = bucket }
                        else if isFiveHour { snap.claudeGpt5h = bucket }
                    }
                }
            }
        }

        if snap.gemini5h != nil || snap.geminiWeekly != nil || snap.claudeGptWeekly != nil || snap.claudeGpt5h != nil {
            snap.status = .loaded
        } else if let err = resp.error?.lowercased(),
                  err.contains("auth") || err.contains("sign in") || err.contains("unauthenticated") {
            snap.status = .needsCLIOnboarding
        } else {
            snap.status = .unavailable("官方额度同步中，正在自动重试...")
        }
        return snap
    }

    private func formatResetCountdown(isoTime: String?, description: String?, pct: Double) -> String {
        if pct >= 99.95 {
            return "随时可用"
        }
        if let raw = isoTime?.trimmingCharacters(in: .whitespacesAndNewlines), !raw.isEmpty {
            if raw.hasPrefix("1970-") || raw.hasPrefix("0001-") {
                return "随时可用"
            }
            if let date = parseISO8601Date(raw) {
                let remaining = date.timeIntervalSince(Date())
                if remaining <= 30 {
                    return "即将重置"
                }
                let totalMinutes = Int(ceil(remaining / 60.0))
                let days = totalMinutes / (24 * 60)
                let hours = (totalMinutes % (24 * 60)) / 60
                let mins = totalMinutes % 60
                if days > 0 {
                    return hours > 0 ? "\(days)d \(hours)h后重置" : "\(days)d后重置"
                } else if hours > 0 {
                    return mins > 0 ? "\(hours)h \(mins)m后重置" : "\(hours)h后重置"
                } else {
                    return "\(max(1, mins))m后重置"
                }
            }
        }
        if let desc = description,
           let match = firstMatch(in: desc, pattern: #"refresh in\s+([0-9a-zA-Z, ]+?)(?:\.|$)"#) {
            let normalized = match
                .replacingOccurrences(of: "days", with: "d")
                .replacingOccurrences(of: "day", with: "d")
                .replacingOccurrences(of: "hours", with: "h")
                .replacingOccurrences(of: "hour", with: "h")
                .replacingOccurrences(of: "minutes", with: "m")
                .replacingOccurrences(of: "minute", with: "m")
                .replacingOccurrences(of: ",", with: "")
                .replacingOccurrences(of: #"\s+"#, with: " ", options: .regularExpression)
                .trimmingCharacters(in: .whitespaces)
            return Formatters.translateResetText(normalized)
        }
        return "同步中"
    }

    private func parseISO8601Date(_ raw: String) -> Date? {
        let f1 = ISO8601DateFormatter()
        f1.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let d = f1.date(from: raw) { return d }
        let f2 = ISO8601DateFormatter()
        f2.formatOptions = [.withInternetDateTime]
        return f2.date(from: raw)
    }

    // MARK: - One-Time Silent Banner Metadata Peek (Only for Already-Onboarded Sandboxes)

    private func isCLIOnboarded(homePath: String) -> Bool {
        let fm = FileManager.default
        let onboardingPath = (homePath as NSString).appendingPathComponent(".gemini/antigravity-cli/cache/onboarding.json")
        if let data = try? Data(contentsOf: URL(fileURLWithPath: onboardingPath)),
           let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
           let done = obj["onboardingComplete"] as? Bool {
            return done
        }
        let settingsPath = (homePath as NSString).appendingPathComponent(".gemini/antigravity-cli/settings.json")
        return fm.fileExists(atPath: settingsPath)
    }

    private func peekAccountBannerIfOnboarded(
        agyPath: String,
        homePath: String,
        timeoutSeconds: TimeInterval
    ) -> (email: String?, plan: String?) {
        let stdinPipe = Pipe()
        let stdoutPipe = Pipe()

        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/script")
        proc.arguments = [
            "-q", "/dev/null",
            "/bin/sh", "-c",
            "stty cols 160 rows 55 2>/dev/null; exec \"\(agyPath)\""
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
            return (nil, nil)
        }

        let readFD = stdoutPipe.fileHandleForReading.fileDescriptor
        _ = fcntl(readFD, F_SETFL, fcntl(readFD, F_GETFL, 0) | O_NONBLOCK)

        var rawBuf = Data()
        var chunk = [UInt8](repeating: 0, count: 16384)
        let start = Date()
        var shortcutsSeenAt: Date? = nil
        let shortcutsNeedle = Data("shortcuts".utf8)
        let colorSchemeNeedle = Data("Choose your color scheme".utf8)
        let planPattern = #"\(\s*(Google AI [A-Za-z0-9 +]+|Google Workspace[^)]*|Free[^)]*)\s*\)"#

        while Date().timeIntervalSince(start) < timeoutSeconds {
            var pfd = pollfd(fd: readFD, events: Int16(POLLIN), revents: 0)
            if poll(&pfd, 1, 150) > 0 && (pfd.revents & Int16(POLLIN)) != 0 {
                let n = read(readFD, &chunk, chunk.count)
                if n > 0 { rawBuf.append(contentsOf: chunk[0..<n]) }
                else if n == 0 { break }
            }
            if !proc.isRunning { break }
            if rawBuf.range(of: colorSchemeNeedle) != nil { break }

            let now = Date()
            if shortcutsSeenAt == nil && rawBuf.range(of: shortcutsNeedle) != nil {
                shortcutsSeenAt = now
            }

            // Wait until the full closing parenthesis of "(Google AI Pro)" / "(Google AI Ultra)" arrives
            // (can take ~5-8s when agy falls back from AICode to CCPA) — String(decoding:as:) never drops partial UTF-8 chunks!
            let cleanedSoFar = stripANSI(String(decoding: rawBuf, as: UTF8.self))
            let hasFullPlan = firstMatch(in: cleanedSoFar, pattern: planPattern) != nil
            let shortcutsSettled = shortcutsSeenAt.map { now.timeIntervalSince($0) >= 10.5 } ?? false
            if hasFullPlan || shortcutsSettled {
                usleep(220_000)
                while true {
                    let n = read(readFD, &chunk, chunk.count)
                    if n > 0 { rawBuf.append(contentsOf: chunk[0..<n]) } else { break }
                }
                break
            }
        }

        terminateProcessTree(proc)
        try? stdinPipe.fileHandleForWriting.close()
        try? stdoutPipe.fileHandleForReading.close()

        let cleaned = stripANSI(String(decoding: rawBuf, as: UTF8.self))
        let email = firstMatch(in: cleaned, pattern: #"Account:\s*([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})"#)
            ?? firstMatch(in: cleaned, pattern: #"([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})"#)
        let plan = firstMatch(in: cleaned, pattern: #"\(\s*(Google AI [A-Za-z0-9 +]+|Google Workspace[^)]*|Free[^)]*)\s*\)"#)
            .map { $0.replacingOccurrences(of: #"\s+"#, with: " ", options: .regularExpression).trimmingCharacters(in: .whitespaces) }
        return (email, plan)
    }

    // MARK: - Legacy PTY Fallback (Only for Older agy Versions Without JSON Print Support)

    private func fetchViaInteractivePTY(
        agyPath: String,
        homePath: String,
        timeoutSeconds: TimeInterval
    ) -> OfficialQuotaSnapshot {
        let stdinPipe = Pipe()
        let stdoutPipe = Pipe()

        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/script")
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
        _ = fcntl(readFD, F_SETFL, fcntl(readFD, F_GETFL, 0) | O_NONBLOCK)

        var rawBuf = Data()
        let start = Date()
        var shortcutsSeenAt: Date? = nil
        var sentUsage = false
        var sentUsageAt: Date? = nil
        var sentSecondEnter = false
        var readChunk = [UInt8](repeating: 0, count: 16384)

        let googleAINeedle = Data("Google AI".utf8)
        let workspaceNeedle = Data("Google Workspace".utf8)
        let shortcutsNeedle = Data("shortcuts".utf8)
        let colorSchemeNeedle = Data("Choose your color scheme".utf8)
        let modelsQuotaNeedle = Data("Models & Quota".utf8)
        let claudeNeedle = Data("CLAUDE AND GPT MODELS".utf8)
        let withinGroupNeedle = Data("Within each group".utf8)
        let fiveHourNeedle = Data("Five Hour Limit Remaining".utf8)

        while Date().timeIntervalSince(start) < timeoutSeconds {
            var pfd = pollfd(fd: readFD, events: Int16(POLLIN), revents: 0)
            if poll(&pfd, 1, 150) > 0 && (pfd.revents & Int16(POLLIN)) != 0 {
                let n = read(readFD, &readChunk, readChunk.count)
                if n > 0 { rawBuf.append(contentsOf: readChunk[0..<n]) }
                else if n == 0 { break }
            }
            if !proc.isRunning { break }

            let now = Date()
            if !sentUsage && rawBuf.range(of: colorSchemeNeedle) != nil { break }

            if shortcutsSeenAt == nil && rawBuf.range(of: shortcutsNeedle) != nil {
                shortcutsSeenAt = now
            }

            let hasPlanBanner = (rawBuf.range(of: googleAINeedle) != nil || rawBuf.range(of: workspaceNeedle) != nil)
            let shortcutsSettled = shortcutsSeenAt.map { now.timeIntervalSince($0) >= 4.8 } ?? false
            if !sentUsage && (hasPlanBanner || shortcutsSettled) {
                usleep(260_000)
                while true {
                    let n = read(readFD, &readChunk, readChunk.count)
                    if n > 0 { rawBuf.append(contentsOf: readChunk[0..<n]) } else { break }
                }
                let cmdText = Array("/usage".utf8)
                _ = write(writeFD, cmdText, cmdText.count)
                usleep(180_000)
                let enterKey: [UInt8] = [0x0D]
                _ = write(writeFD, enterKey, enterKey.count)
                sentUsage = true
                sentUsageAt = Date()
            }

            if sentUsage && !sentSecondEnter,
               let suAt = sentUsageAt,
               now.timeIntervalSince(suAt) >= 2.8,
               rawBuf.range(of: modelsQuotaNeedle) == nil {
                let enterKey: [UInt8] = [0x0D]
                _ = write(writeFD, enterKey, enterKey.count)
                sentSecondEnter = true
            }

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

        terminateProcessTree(proc)
        try? stdinPipe.fileHandleForWriting.close()
        try? stdoutPipe.fileHandleForReading.close()

        return parseLegacyPTYOutput(String(data: rawBuf, encoding: .utf8) ?? "")
    }

    private func terminateProcessTree(_ proc: Process) {
        guard proc.isRunning else { return }
        let pid = proc.processIdentifier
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

    // MARK: - Legacy ANSI Stripping & Parsing

    private func stripANSI(_ input: String) -> String {
        let pattern = #"\x1B\[[0-9;?]*[A-Za-z]|\x1B\][^\x07]*\x07|\x1B[()][A-Z0-9]|\r"#
        guard let regex = try? NSRegularExpression(pattern: pattern, options: []) else {
            return input
        }
        let range = NSRange(input.startIndex..., in: input)
        return regex.stringByReplacingMatches(in: input, options: [], range: range, withTemplate: " ")
    }

    private func parseLegacyPTYOutput(_ raw: String) -> OfficialQuotaSnapshot {
        let cleaned = stripANSI(raw)
        var snap = OfficialQuotaSnapshot()
        snap.fetchedAt = Date()

        if let email = firstMatch(in: cleaned, pattern: #"Account:\s*([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})"#)
            ?? firstMatch(in: cleaned, pattern: #"([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})"#) {
            snap.accountEmail = email
        }

        if let plan = firstMatch(in: cleaned, pattern: #"\(\s*(Google AI [A-Za-z0-9 +]+|Google Workspace[^)]*|Free[^)]*)\s*\)"#) {
            snap.planDisplayName = plan.replacingOccurrences(of: #"\s+"#, with: " ", options: .regularExpression)
                .trimmingCharacters(in: .whitespaces)
        }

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
        } else {
            snap.status = .unavailable("官方额度同步中，正在自动重试...")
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
