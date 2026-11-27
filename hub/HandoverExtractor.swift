import Foundation

struct RecentConversationSummary: Identifiable, Hashable, Sendable {
    let id: String                 // "<instanceId>:<conversationId>"
    let instanceId: String
    let instanceName: String
    let homePath: String
    let conversationId: String
    let brainDirPath: String
    let transcriptPath: String
    let lastModified: Date
    let previewTitle: String

    var displayLabel: String {
        let rel = Self.relativeAge(lastModified)
        return "[\(instanceName)] \(rel) · \(previewTitle)"
    }

    private static func relativeAge(_ date: Date) -> String {
        let sec = max(0, Int(Date().timeIntervalSince(date)))
        if sec < 90 { return "刚刚" }
        if sec < 3600 { return "\(sec / 60)分钟前" }
        if sec < 86400 { return "\(sec / 3600)小时前" }
        return "\(sec / 86400)天前"
    }
}

struct ZeroQuotaHandoverResult: Sendable {
    let handoverFilePath: String
    let pastePrompt: String
    let userTurnsExtracted: Int
    let editedFilesCount: Int
}

/// Zero-quota lossless handover extractor.
/// Even when Account A hits 0% quota and can no longer reply, this reads Account A's local
/// transcript.jsonl + markdown artifacts directly from disk (< 30ms, zero tokens spent),
/// writes a clean local HANDOVER snapshot, and generates a ready-to-paste prompt for Account B.
final class HandoverExtractor: @unchecked Sendable {

    func discoverRecentConversations(for instances: [AntigravityInstanceState], limit: Int = 8) -> [RecentConversationSummary] {
        let fm = FileManager.default
        struct Candidate {
            let inst: AntigravityInstanceState
            let convId: String
            let brainDir: String
            let transcript: String
            let mtime: Date
        }

        var candidates: [Candidate] = []
        for inst in instances {
            let brainRoot = (inst.homePath as NSString).appendingPathComponent(".gemini/antigravity/brain")
            guard let subdirs = try? fm.contentsOfDirectory(atPath: brainRoot) else { continue }
            for dir in subdirs {
                if dir.hasPrefix(".") || dir == "tempmediaStorage" { continue }
                let brainDir = (brainRoot as NSString).appendingPathComponent(dir)
                let transcript = (brainDir as NSString).appendingPathComponent(".system_generated/logs/transcript.jsonl")
                guard fm.fileExists(atPath: transcript),
                      let attrs = try? fm.attributesOfItem(atPath: transcript),
                      let mdate = attrs[.modificationDate] as? Date else {
                    continue
                }
                candidates.append(Candidate(
                    inst: inst,
                    convId: dir,
                    brainDir: brainDir,
                    transcript: transcript,
                    mtime: mdate
                ))
            }
        }

        candidates.sort { $0.mtime > $1.mtime }
        let top = candidates.prefix(limit)

        return top.map { c in
            let preview = extractLatestUserPreview(fromTranscript: c.transcript) ?? "会话 \(String(c.convId.prefix(8)))"
            return RecentConversationSummary(
                id: "\(c.inst.id):\(c.convId)",
                instanceId: c.inst.id,
                instanceName: c.inst.appDisplayName,
                homePath: c.inst.homePath,
                conversationId: c.convId,
                brainDirPath: c.brainDir,
                transcriptPath: c.transcript,
                lastModified: c.mtime,
                previewTitle: preview
            )
        }
    }

    func generateZeroQuotaHandover(for conv: RecentConversationSummary) -> ZeroQuotaHandoverResult? {
        return autoreleasepool {
            guard let data = try? Data(contentsOf: URL(fileURLWithPath: conv.transcriptPath)),
                  let content = String(data: data, encoding: .utf8) else {
                return nil
            }

            var userRequests: [String] = []
            var assistantReplies: [String] = []
            var editedFilesOrdered: [String] = []
            var editedFilesSet: Set<String> = []
            var allTouchedPaths: [String] = []

            let editTools: Set<String> = [
                "edit_file", "write_file", "replace_file_content",
                "multi_replace_file_content", "write_to_file"
            ]

            for rawLine in content.split(separator: "\n", omittingEmptySubsequences: true) {
                guard let lineData = rawLine.data(using: .utf8),
                      let obj = try? JSONSerialization.jsonObject(with: lineData, options: []) as? [String: Any],
                      let type = obj["type"] as? String else {
                    continue
                }

                if type == "USER_INPUT" {
                    let source = (obj["source"] as? String) ?? ""
                    if source == "USER_EXPLICIT" || source.isEmpty,
                       let text = obj["content"] as? String {
                        let clean = Self.cleanUserPrompt(text)
                        if !clean.isEmpty {
                            userRequests.append(clean)
                        }
                    }
                } else if type == "PLANNER_RESPONSE" {
                    if let text = obj["content"] as? String {
                        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
                        if trimmed.count >= 8 {
                            assistantReplies.append(trimmed)
                        }
                    }
                    if let toolCalls = obj["tool_calls"] as? [[String: Any]] {
                        for tc in toolCalls {
                            let name = (tc["name"] as? String) ?? ""
                            guard let args = tc["args"] as? [String: Any] else { continue }
                            let candidatePath = (args["Path"] as? String)
                                ?? (args["TargetFile"] as? String)
                                ?? (args["AbsolutePath"] as? String)
                                ?? (args["path"] as? String)
                            if let p = candidatePath,
                               p.hasPrefix("/"),
                               !p.contains("/.system_generated/"),
                               !p.contains("/.user_uploaded/") {
                                allTouchedPaths.append(p)
                                if editTools.contains(name) {
                                    if editedFilesSet.contains(p) {
                                        editedFilesOrdered.removeAll { $0 == p }
                                    } else {
                                        editedFilesSet.insert(p)
                                    }
                                    editedFilesOrdered.append(p)
                                }
                            }
                        }
                    }
                }
            }

            let recentUsers = Array(userRequests.suffix(6))
            let recentReplies = Array(assistantReplies.suffix(2))
            let recentEditedFiles = Array(editedFilesOrdered.suffix(15).reversed())

            // Discover markdown artifacts inside the conversation's brain directory
            let fm = FileManager.default
            var mdArtifacts: [String] = []
            if let items = try? fm.contentsOfDirectory(atPath: conv.brainDirPath) {
                for item in items.sorted() where item.hasSuffix(".md") && !item.hasPrefix(".") {
                    mdArtifacts.append((conv.brainDirPath as NSString).appendingPathComponent(item))
                }
            }

            // Detect likely project / git workspace root from edited or touched paths
            let detectedWorkspace = Self.detectWorkspaceRoot(from: recentEditedFiles + allTouchedPaths.suffix(20).reversed())
            let gitSnapshot = detectedWorkspace.flatMap { Self.readOnlyGitSnapshot(in: $0) }

            // Save persistent local handover Markdown snapshot
            let handoverDir = (NSHomeDirectory() as NSString).appendingPathComponent(".antigravity-hub/handovers")
            try? fm.createDirectory(atPath: handoverDir, withIntermediateDirectories: true)
            let df = DateFormatter()
            df.dateFormat = "yyyyMMdd_HHmmss"
            let stamp = df.string(from: Date())
            let shortConv = String(conv.conversationId.prefix(8))
            let handoverPath = (handoverDir as NSString).appendingPathComponent("HANDOVER_\(stamp)_\(shortConv).md")

            let mdContent = Self.buildHandoverMarkdown(
                conv: conv,
                workspace: detectedWorkspace,
                gitSnapshot: gitSnapshot,
                recentUsers: recentUsers,
                recentReplies: recentReplies,
                editedFiles: recentEditedFiles,
                artifacts: mdArtifacts
            )
            try? mdContent.write(toFile: handoverPath, atomically: true, encoding: .utf8)

            // Build concise, high-signal ready-to-paste prompt for Account B
            let prompt = Self.buildReadyToPastePrompt(
                conv: conv,
                handoverPath: handoverPath,
                workspace: detectedWorkspace,
                recentUsers: recentUsers,
                lastReply: recentReplies.last,
                editedFiles: recentEditedFiles,
                artifacts: mdArtifacts
            )

            return ZeroQuotaHandoverResult(
                handoverFilePath: handoverPath,
                pastePrompt: prompt,
                userTurnsExtracted: recentUsers.count,
                editedFilesCount: recentEditedFiles.count
            )
        }
    }

    // MARK: - Helpers

    private func extractLatestUserPreview(fromTranscript path: String) -> String? {
        guard let fh = FileHandle(forReadingAtPath: path) else { return nil }
        defer { try? fh.close() }
        let fileSize = (try? fh.seekToEnd()) ?? 0
        let readBytes: UInt64 = min(fileSize, 131_072) // Read last 128KB for speed
        let offset = fileSize > readBytes ? fileSize - readBytes : 0
        try? fh.seek(toOffset: offset)
        guard let data = try? fh.readToEnd(),
              let text = String(data: data, encoding: .utf8) else { return nil }

        var latest: String? = nil
        for rawLine in text.split(separator: "\n", omittingEmptySubsequences: true) {
            guard rawLine.contains("\"USER_INPUT\""),
                  let ld = rawLine.data(using: .utf8),
                  let obj = try? JSONSerialization.jsonObject(with: ld, options: []) as? [String: Any],
                  (obj["type"] as? String) == "USER_INPUT",
                  let content = obj["content"] as? String else { continue }
            let src = (obj["source"] as? String) ?? ""
            guard src == "USER_EXPLICIT" || src.isEmpty else { continue }
            let clean = Self.cleanUserPrompt(content)
            if !clean.isEmpty { latest = clean }
        }
        guard let found = latest else { return nil }
        let singleLine = found.replacingOccurrences(of: #"\s+"#, with: " ", options: .regularExpression)
        if singleLine.count <= 24 { return singleLine }
        return String(singleLine.prefix(24)) + "…"
    }

    private static func cleanUserPrompt(_ raw: String) -> String {
        var s = raw
        if let startRange = s.range(of: "<USER_REQUEST>"),
           let endRange = s.range(of: "</USER_REQUEST>"),
           startRange.upperBound < endRange.lowerBound {
            s = String(s[startRange.upperBound..<endRange.lowerBound])
        }
        if let metaRange = s.range(of: "<ADDITIONAL_METADATA>") {
            s = String(s[..<metaRange.lowerBound])
        }
        return s.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private static func truncate(_ text: String, maxChars: Int) -> String {
        if text.count <= maxChars { return text }
        return String(text.prefix(maxChars)) + "…(已截断，完整内容见交接快照)"
    }

    private static func detectWorkspaceRoot(from paths: [String]) -> String? {
        let fm = FileManager.default
        let home = NSHomeDirectory()
        for p in paths {
            // Skip brain/artifact internal paths
            if p.contains("/.gemini/antigravity/brain/") { continue }
            var cur = (p as NSString).deletingLastPathComponent
            for _ in 0..<8 {
                if cur.isEmpty || cur == "/" || cur == home { break }
                let gitDir = (cur as NSString).appendingPathComponent(".git")
                if fm.fileExists(atPath: gitDir) {
                    return cur
                }
                let parent = (cur as NSString).deletingLastPathComponent
                if parent == cur { break }
                cur = parent
            }
        }
        // Fallback to parent directory of most recent non-brain edited file
        for p in paths where !p.contains("/.gemini/antigravity/brain/") {
            let dir = (p as NSString).deletingLastPathComponent
            if !dir.isEmpty && dir != "/" { return dir }
        }
        return nil
    }

    private static func readOnlyGitSnapshot(in workspace: String) -> String? {
        let fm = FileManager.default
        guard fm.fileExists(atPath: (workspace as NSString).appendingPathComponent(".git")) else {
            return nil
        }

        func runGit(_ args: [String]) -> String {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/git")
            p.arguments = ["-C", workspace] + args
            let pipe = Pipe()
            p.standardOutput = pipe
            p.standardError = FileHandle.nullDevice
            do {
                try p.run()
                let data = pipe.fileHandleForReading.readDataToEndOfFile()
                p.waitUntilExit()
                return String(data: data, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            } catch {
                return ""
            }
        }

        let branch = runGit(["rev-parse", "--abbrev-ref", "HEAD"])
        let status = runGit(["status", "--short"])
        let log = runGit(["log", "-n", "3", "--oneline"])
        if branch.isEmpty && status.isEmpty && log.isEmpty { return nil }

        var out = ""
        if !branch.isEmpty { out += "- 分支：`\(branch)`\n" }
        if !log.isEmpty { out += "- 最近提交：\n```\n\(log)\n```\n" }
        if !status.isEmpty { out += "- 未提交变更：\n```\n\(status)\n```\n" }
        return out
    }

    private static func buildHandoverMarkdown(
        conv: RecentConversationSummary,
        workspace: String?,
        gitSnapshot: String?,
        recentUsers: [String],
        recentReplies: [String],
        editedFiles: [String],
        artifacts: [String]
    ) -> String {
        var lines: [String] = []
        lines.append("# Antigravity Hub 零额度无损交接快照")
        lines.append("")
        lines.append("- **来源客户端**：\(conv.instanceName)")
        lines.append("- **原会话 ID**：`\(conv.conversationId)`")
        lines.append("- **原对话完整日志**：`\(conv.transcriptPath)`")
        if let ws = workspace {
            lines.append("- **推测项目目录**：`\(ws)`")
        }
        if !artifacts.isEmpty {
            lines.append("- **原会话文档产物**：")
            for a in artifacts { lines.append("  - `\(a)`") }
        }
        lines.append("")

        if let git = gitSnapshot {
            lines.append("## Git 工作区现状")
            lines.append(git)
        }

        lines.append("## 最近用户需求记录（按时间顺序）")
        if recentUsers.isEmpty {
            lines.append("_（未提取到文字输入）_")
        } else {
            for (idx, u) in recentUsers.enumerated() {
                lines.append("\(idx + 1). \(truncate(u, maxChars: 600))")
            }
        }
        lines.append("")

        lines.append("## 上一个账号最后进展摘要")
        if recentReplies.isEmpty {
            lines.append("_（无助手文字回复）_")
        } else {
            for (idx, r) in recentReplies.enumerated() {
                lines.append("### 回复 \(idx + 1)")
                lines.append(truncate(r, maxChars: 1400))
                lines.append("")
            }
        }

        if !editedFiles.isEmpty {
            lines.append("## 最近修改/写入的文件")
            for f in editedFiles {
                lines.append("- `\(f)`")
            }
            lines.append("")
        }

        return lines.joined(separator: "\n")
    }

    private static func buildReadyToPastePrompt(
        conv: RecentConversationSummary,
        handoverPath: String,
        workspace: String?,
        recentUsers: [String],
        lastReply: String?,
        editedFiles: [String],
        artifacts: [String]
    ) -> String {
        var lines: [String] = []
        lines.append("请无缝接手我在另一个 Antigravity 客户端（\(conv.instanceName)）刚做到一半的任务。以下交接包由本地日志零额度直提，原账号无需再对话：")
        lines.append("")
        lines.append("### 1. 完整上下文文件（可直接读取）")
        lines.append("- 交接快照：`\(handoverPath)`")
        lines.append("- 原会话日志：`\(conv.transcriptPath)`")
        if let ws = workspace {
            lines.append("- 项目目录：`\(ws)`")
        }
        if !artifacts.isEmpty {
            lines.append("- 原会话产物：\(artifacts.map { "`\($0)`" }.joined(separator: ", "))")
        }
        lines.append("")

        if !recentUsers.isEmpty {
            lines.append("### 2. 我最近提出的核心需求")
            for (idx, u) in recentUsers.suffix(4).enumerated() {
                let compact = u.replacingOccurrences(of: #"\s+"#, with: " ", options: .regularExpression)
                lines.append("\(idx + 1). \(truncate(compact, maxChars: 220))")
            }
            lines.append("")
        }

        if let reply = lastReply {
            lines.append("### 3. 上一个窗口最后停在的进度")
            lines.append(truncate(reply, maxChars: 550))
            lines.append("")
        }

        if !editedFiles.isEmpty {
            lines.append("### 4. 最近修改过的文件")
            for f in editedFiles.prefix(8) {
                lines.append("- `\(f)`")
            }
            lines.append("")
        }

        lines.append("请先读取上述交接快照和关键代码（如需更完整细节可直接查看原会话 `transcript.jsonl` 末尾），简短确认当前进度与下一步计划，然后直接帮我接着完成！")
        return lines.joined(separator: "\n")
    }
}
