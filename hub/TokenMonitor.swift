import Foundation

/// High-performance incremental scanner for Antigravity transcript.jsonl files across sandboxes.
/// Uses file mtime + byte-offset caching so steady-state polling takes < 1ms CPU.
final class TokenMonitor: @unchecked Sendable {
    private struct FileCache {
        var mtime: TimeInterval
        var fileSize: UInt64
        var byteOffset: UInt64
        var records: [TurnRecord]
    }

    private let lock = NSLock()
    private var fileCaches: [String: FileCache] = [:]

    func collectMetrics(forHomePath homePath: String) -> TokenMetrics {
        let brainRoot = (homePath as NSString).appendingPathComponent(".gemini/antigravity/brain")
        let fm = FileManager.default
        let nowDate = Date()
        let cal = Calendar.current
        let todayStartDate = cal.startOfDay(for: nowDate)
        let startOfToday = todayStartDate.timeIntervalSince1970

        // Prepare 7 calendar day buckets ending today
        let weekdayCN = ["日", "一", "二", "三", "四", "五", "六"]
        var dayStarts: [TimeInterval] = []
        var dayIDs: [String] = []
        var dayLabels: [String] = []
        let df = DateFormatter()
        df.dateFormat = "yyyy-MM-dd"
        for offset in (-6...0) {
            let d = cal.date(byAdding: .day, value: offset, to: todayStartDate) ?? todayStartDate
            dayStarts.append(d.timeIntervalSince1970)
            dayIDs.append(df.string(from: d))
            if offset == 0 {
                dayLabels.append("今")
            } else {
                let wd = cal.component(.weekday, from: d) // 1 = Sun ... 7 = Sat
                dayLabels.append(weekdayCN[(wd - 1) % 7])
            }
        }
        var dayTotals = [Int](repeating: 0, count: 7)
        var dayOutputs = [Int](repeating: 0, count: 7)

        guard let subdirs = try? fm.contentsOfDirectory(atPath: brainRoot) else {
            var empty = TokenMetrics()
            empty.daily7d = (0..<7).map { i in
                DailyTokenPoint(id: dayIDs[i], label: dayLabels[i], totalTokens: 0, outputTokens: 0, isToday: i == 6)
            }
            return empty
        }

        var transcriptPaths: [String] = []
        transcriptPaths.reserveCapacity(subdirs.count)
        for dir in subdirs {
            if dir.hasPrefix(".") { continue }
            let path = "\(brainRoot)/\(dir)/.system_generated/logs/transcript.jsonl"
            if fm.fileExists(atPath: path) {
                transcriptPaths.append(path)
            }
        }

        let now = nowDate.timeIntervalSince1970
        let cutoff5h = now - 5 * 3600
        let cutoff7d = now - 7 * 86400
        let firstDayStart = dayStarts[0]
        let monthComps = cal.dateComponents([.year, .month], from: nowDate)
        let startOfMonth = cal.date(from: monthComps)?.timeIntervalSince1970 ?? startOfToday

        var metrics = TokenMetrics()
        metrics.conversationCount = transcriptPaths.count

        for path in transcriptPaths {
            let records = autoreleasepool {
                loadOrUpdateRecords(atPath: path)
            }
            for rec in records {
                let io = rec.inputTokens + rec.outputTokens
                metrics.allTimeInput += rec.inputTokens
                metrics.allTimeCacheRead += rec.cacheReadTokens
                metrics.allTimeOutput += rec.outputTokens
                metrics.allTimeTurns += 1

                if rec.timestamp >= startOfMonth {
                    metrics.monthInput += rec.inputTokens
                    metrics.monthCacheRead += rec.cacheReadTokens
                    metrics.monthOutput += rec.outputTokens
                    metrics.monthTurns += 1
                    Self.accumulateModelShare(&metrics.monthModelShare, family: rec.modelFamily, tokens: io)
                }

                if rec.timestamp >= cutoff7d {
                    metrics.week7dInput += rec.inputTokens
                    metrics.week7dCacheRead += rec.cacheReadTokens
                    metrics.week7dOutput += rec.outputTokens
                    metrics.week7dTurns += 1
                }

                if rec.timestamp >= firstDayStart {
                    let idx = min(6, max(0, Int((rec.timestamp - firstDayStart) / 86400.0)))
                    // Guard against DST shifts by checking exact bucket boundaries
                    var bucketIdx = idx
                    if bucketIdx < 6 && rec.timestamp >= dayStarts[bucketIdx + 1] {
                        bucketIdx += 1
                    } else if bucketIdx > 0 && rec.timestamp < dayStarts[bucketIdx] {
                        bucketIdx -= 1
                    }
                    dayTotals[bucketIdx] += io
                    dayOutputs[bucketIdx] += rec.outputTokens
                }

                if rec.timestamp >= startOfToday {
                    metrics.todayInput += rec.inputTokens
                    metrics.todayCacheRead += rec.cacheReadTokens
                    metrics.todayOutput += rec.outputTokens
                    metrics.todayTurns += 1
                    Self.accumulateModelShare(&metrics.todayModelShare, family: rec.modelFamily, tokens: io)
                }

                if rec.timestamp >= cutoff5h {
                    metrics.window5hInput += rec.inputTokens
                    metrics.window5hCacheRead += rec.cacheReadTokens
                    metrics.window5hOutput += rec.outputTokens
                    metrics.window5hTurns += 1
                }

                if metrics.latestTurnTimestamp == nil || rec.timestamp >= metrics.latestTurnTimestamp! {
                    metrics.latestTurnTimestamp = rec.timestamp
                    metrics.latestOutputTokens = rec.outputTokens
                }
            }
        }

        metrics.daily7d = (0..<7).map { i in
            DailyTokenPoint(
                id: dayIDs[i],
                label: dayLabels[i],
                totalTokens: dayTotals[i],
                outputTokens: dayOutputs[i],
                isToday: i == 6
            )
        }

        return metrics
    }

    private static func accumulateModelShare(_ share: inout ModelFamilyShare, family: UInt8, tokens: Int) {
        switch family {
        case ModelFamilyTag.gemini: share.geminiTokens += tokens
        case ModelFamilyTag.claude: share.claudeTokens += tokens
        case ModelFamilyTag.gpt: share.gptTokens += tokens
        default: share.otherTokens += tokens
        }
    }

    private func loadOrUpdateRecords(atPath path: String) -> [TurnRecord] {
        guard let attrs = try? FileManager.default.attributesOfItem(atPath: path),
              let mdate = attrs[.modificationDate] as? Date,
              let sizeNum = attrs[.size] as? NSNumber else {
            return []
        }
        let mtime = mdate.timeIntervalSince1970
        let fileSize = sizeNum.uint64Value

        lock.lock()
        let existing = fileCaches[path]
        lock.unlock()

        if let cache = existing, cache.mtime == mtime && cache.fileSize == fileSize {
            return cache.records
        }

        var records: [TurnRecord]
        var startOffset: UInt64 = 0
        if let cache = existing, fileSize >= cache.byteOffset {
            records = cache.records
            startOffset = cache.byteOffset
        } else {
            records = []
            startOffset = 0
        }

        guard let fh = FileHandle(forReadingAtPath: path) else {
            return records
        }
        defer { try? fh.close() }

        if startOffset > 0 {
            do {
                try fh.seek(toOffset: startOffset)
            } catch {
                startOffset = 0
                records = []
            }
        }

        guard let chunkData = try? fh.readToEnd(), !chunkData.isEmpty else {
            lock.lock()
            fileCaches[path] = FileCache(mtime: mtime, fileSize: fileSize, byteOffset: fileSize, records: records)
            lock.unlock()
            return records
        }

        var lastNewlineOffset = chunkData.count
        if let lastNL = chunkData.lastIndex(of: 0x0A) {
            lastNewlineOffset = lastNL + 1
        } else {
            if let rec = parseLine(chunkData) {
                var tmp = records
                tmp.append(rec)
                return tmp
            }
            return records
        }

        let completeSlice = chunkData.prefix(lastNewlineOffset)
        var lineStart = completeSlice.startIndex
        for idx in completeSlice.indices {
            if completeSlice[idx] == 0x0A {
                if idx > lineStart {
                    let lineData = completeSlice[lineStart..<idx]
                    if let rec = parseLine(lineData) {
                        records.append(rec)
                    }
                }
                lineStart = completeSlice.index(after: idx)
            }
        }

        let newOffset = startOffset + UInt64(lastNewlineOffset)
        lock.lock()
        fileCaches[path] = FileCache(mtime: mtime, fileSize: fileSize, byteOffset: newOffset, records: records)
        lock.unlock()
        return records
    }

    private static let outputTokenNeedle = Data("\"output_tokens\"".utf8)
    private static let inputTokenNeedle = Data("\"input_tokens\"".utf8)

    private func parseLine(_ lineData: Data.SubSequence) -> TurnRecord? {
        if lineData.range(of: Self.outputTokenNeedle) == nil &&
           lineData.range(of: Self.inputTokenNeedle) == nil {
            return nil
        }

        guard let obj = try? JSONSerialization.jsonObject(with: Data(lineData), options: []) as? [String: Any] else {
            return nil
        }

        let outTokens = (obj["output_tokens"] as? Int) ?? 0
        let inTokens = (obj["input_tokens"] as? Int) ?? 0
        let cacheTokens = (obj["cache_read_tokens"] as? Int) ?? 0
        guard outTokens > 0 || inTokens > 0 else { return nil }

        let modelStr = ((obj["model"] as? String) ?? "").lowercased()
        let family: UInt8
        if modelStr.contains("gemini") {
            family = ModelFamilyTag.gemini
        } else if modelStr.contains("claude") {
            family = ModelFamilyTag.claude
        } else if modelStr.contains("gpt") || modelStr.contains("o1") || modelStr.contains("o3") {
            family = ModelFamilyTag.gpt
        } else {
            family = ModelFamilyTag.other
        }

        let tsString = (obj["created_at"] as? String) ?? ""
        let ts = Self.parseISO8601Fast(tsString)
        return TurnRecord(
            timestamp: ts,
            inputTokens: inTokens,
            cacheReadTokens: cacheTokens,
            outputTokens: outTokens,
            modelFamily: family
        )
    }

    private static func parseISO8601Fast(_ s: String) -> TimeInterval {
        let bytes = Array(s.utf8)
        if bytes.count >= 20 && bytes[4] == 45 && bytes[7] == 45 && bytes[10] == 84 && bytes[13] == 58 && bytes[16] == 58 {
            func d(_ i: Int) -> Int32 { Int32(bytes[i] &- 48) }
            let year = d(0)*1000 + d(1)*100 + d(2)*10 + d(3)
            let mon  = d(5)*10 + d(6)
            let day  = d(8)*10 + d(9)
            let hour = d(11)*10 + d(12)
            let min  = d(14)*10 + d(15)
            let sec  = d(17)*10 + d(18)

            var tmVal = tm()
            tmVal.tm_year = year - 1900
            tmVal.tm_mon = mon - 1
            tmVal.tm_mday = day
            tmVal.tm_hour = hour
            tmVal.tm_min = min
            tmVal.tm_sec = sec
            let t = timegm(&tmVal)
            if t > 0 {
                if bytes.count >= 25 && (bytes[19] == 43 || bytes[19] == 45) {
                    let sign: TimeInterval = bytes[19] == 43 ? 1 : -1
                    let tzH = Double(d(20)*10 + d(21))
                    let tzM = Double(d(23)*10 + d(24))
                    return TimeInterval(t) - sign * (tzH * 3600 + tzM * 60)
                }
                return TimeInterval(t)
            }
        }
        let fmt = ISO8601DateFormatter()
        fmt.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let date = fmt.date(from: s) { return date.timeIntervalSince1970 }
        fmt.formatOptions = [.withInternetDateTime]
        return fmt.date(from: s)?.timeIntervalSince1970 ?? 0
    }
}
