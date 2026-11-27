import Cocoa
import SwiftUI

struct MonthlyReportSnapshot {
    let monthTitle: String
    let tierBadge: String
    let maskedEmail: String?
    let monthTotalTokens: Int
    let monthInputTokens: Int
    let monthOutputTokens: Int
    let monthCacheReadTokens: Int
    let monthTurns: Int
    let todayTotalTokens: Int
    let cacheHitPercent: Double?
    let modelShare: ModelFamilyShare
    let daily7d: [DailyTokenPoint]
    let estimatedAPISavedUSD: Double
}

/// Renders a share-ready 2x Retina "Monthly AI Compute Report Card" PNG featuring real local
/// token usage, cache hit efficiency, estimated equivalent API value, and creator branding.
@MainActor
enum ReportCardExporter {

    /// Conservative blended API rate estimate (USD) based on public frontier LLM pricing
    /// (Non-cached input ~$1.25/M, output ~$10.0/M, cache read ~$0.15/M — clearly labeled as estimate).
    static func estimateEquivalentAPIValueUSD(input: Int, output: Int, cacheRead: Int) -> Double {
        let inCost = (Double(input) / 1_000_000.0) * 1.25
        let outCost = (Double(output) / 1_000_000.0) * 10.00
        let cacheCost = (Double(cacheRead) / 1_000_000.0) * 0.15
        return max(0.0, inCost + outCost + cacheCost)
    }

    static func buildSnapshot(from vm: HubViewModel) -> MonthlyReportSnapshot {
        let scope = vm.instances
        let mIn = scope.reduce(0) { $0 + $1.metrics.monthInput }
        let mOut = scope.reduce(0) { $0 + $1.metrics.monthOutput }
        let mCache = scope.reduce(0) { $0 + $1.metrics.monthCacheRead }
        let mTurns = scope.reduce(0) { $0 + $1.metrics.monthTurns }
        let tTotal = scope.reduce(0) { $0 + $1.metrics.todayTotalIO }

        var combinedShare = ModelFamilyShare()
        for inst in scope {
            combinedShare.geminiTokens += inst.metrics.monthModelShare.geminiTokens
            combinedShare.claudeTokens += inst.metrics.monthModelShare.claudeTokens
            combinedShare.gptTokens += inst.metrics.monthModelShare.gptTokens
            combinedShare.otherTokens += inst.metrics.monthModelShare.otherTokens
        }

        let denom = mIn + mCache
        let cacheHit: Double? = denom > 0 ? (Double(mCache) / Double(denom) * 100.0) : nil
        let usd = estimateEquivalentAPIValueUSD(input: mIn, output: mOut, cacheRead: mCache)

        let df = DateFormatter()
        df.dateFormat = "yyyy年M月"
        let monthTitle = df.string(from: Date())

        let primary = vm.focusedRunningInstance ?? vm.instances.first
        let tier = primary?.officialQuota.planDisplayName ?? primary?.tierBadgeText ?? "Antigravity"
        let email = primary?.displayEmail(masked: true)

        return MonthlyReportSnapshot(
            monthTitle: monthTitle,
            tierBadge: tier,
            maskedEmail: email,
            monthTotalTokens: mIn + mOut,
            monthInputTokens: mIn,
            monthOutputTokens: mOut,
            monthCacheReadTokens: mCache,
            monthTurns: mTurns,
            todayTotalTokens: tTotal,
            cacheHitPercent: cacheHit,
            modelShare: combinedShare,
            daily7d: vm.aggregatedDaily7d,
            estimatedAPISavedUSD: usd
        )
    }

    @discardableResult
    static func exportReportCard(from vm: HubViewModel, customOutputPath: String? = nil, copyToClipboard: Bool = true) -> String? {
        let snap = buildSnapshot(from: vm)
        let cardView = MonthlyReportCardView(snap: snap)
        let renderer = ImageRenderer(content: cardView)
        renderer.scale = 2.0

        guard let cgImage = renderer.cgImage else { return nil }
        let rep = NSBitmapImageRep(cgImage: cgImage)
        guard let pngData = rep.representation(using: .png, properties: [:]) else { return nil }

        let targetPath: String
        if let custom = customOutputPath {
            targetPath = custom
        } else {
            let df = DateFormatter()
            df.dateFormat = "yyyyMM"
            let ym = df.string(from: Date())
            let desktop = (NSHomeDirectory() as NSString).appendingPathComponent("Desktop")
            targetPath = (desktop as NSString).appendingPathComponent("Antigravity_AI算力战报_\(ym).png")
        }

        do {
            try pngData.write(to: URL(fileURLWithPath: targetPath))
            if copyToClipboard, let nsImg = NSImage(data: pngData) {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.writeObjects([nsImg])
            }
            return targetPath
        } catch {
            NSLog("Failed to save monthly report card: \(error)")
            return nil
        }
    }
}

private struct MonthlyReportCardView: View {
    let snap: MonthlyReportSnapshot

    private static let darkBrandLogo: NSImage? = {
        guard let url = Bundle.main.url(forResource: "brand-logo-dark", withExtension: "png") else { return nil }
        return NSImage(contentsOf: url)
    }()

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            // Top Header
            HStack(alignment: .center) {
                HStack(spacing: 10) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 10)
                            .fill(
                                LinearGradient(
                                    colors: [Color(hex: "#38BDF8"), Color(hex: "#6366F1"), Color(hex: "#F59E0B")],
                                    startPoint: .topLeading,
                                    endPoint: .bottomTrailing
                                )
                            )
                            .frame(width: 36, height: 36)
                        Image(systemName: "square.stack.3d.up.fill")
                            .font(.system(size: 17, weight: .bold))
                            .foregroundColor(.white)
                    }
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Antigravity AI 算力战报")
                            .font(.system(size: 18, weight: .heavy))
                            .foregroundColor(.white)
                        Text("\(snap.monthTitle)（自然月实测数据）")
                            .font(.system(size: 11, weight: .medium))
                            .foregroundColor(.white.opacity(0.6))
                    }
                }
                Spacer()
                Text(snap.tierBadge)
                    .font(.system(size: 11, weight: .heavy))
                    .foregroundColor(.black)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 4)
                    .background(Color(hex: "#F59E0B"))
                    .clipShape(Capsule())
            }

            // Hero Block: Total Monthly Tokens + Equivalent API Value
            HStack(spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("本月总 Token (自然月)")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(Color(hex: "#38BDF8"))
                    Text(Formatters.compactTokens(snap.monthTotalTokens))
                        .font(.system(size: 36, weight: .heavy).monospacedDigit())
                        .foregroundColor(.white)
                    Text("含输出 \(Formatters.compactTokens(snap.monthOutputTokens)) · 共 \(snap.monthTurns) 轮对话")
                        .font(.system(size: 10.5).monospacedDigit())
                        .foregroundColor(.white.opacity(0.58))
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(14)
                .background(
                    LinearGradient(
                        colors: [Color(hex: "#38BDF8").opacity(0.16), Color(hex: "#6366F1").opacity(0.10)],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    )
                )
                .overlay(
                    RoundedRectangle(cornerRadius: 14)
                        .stroke(Color(hex: "#38BDF8").opacity(0.4), lineWidth: 1)
                )
                .clipShape(RoundedRectangle(cornerRadius: 14))

                VStack(alignment: .leading, spacing: 4) {
                    Text("等效 API 价值估算")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(Color(hex: "#F59E0B"))
                    Text(String(format: "$%.0f", snap.estimatedAPISavedUSD))
                        .font(.system(size: 36, weight: .heavy).monospacedDigit())
                        .foregroundColor(Color(hex: "#FBBF24"))
                    Text("订阅回本利器 · 保守参考值")
                        .font(.system(size: 10.5))
                        .foregroundColor(.white.opacity(0.58))
                }
                .frame(width: 170, alignment: .leading)
                .padding(14)
                .background(
                    LinearGradient(
                        colors: [Color(hex: "#F59E0B").opacity(0.16), Color(hex: "#D97706").opacity(0.06)],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    )
                )
                .overlay(
                    RoundedRectangle(cornerRadius: 14)
                        .stroke(Color(hex: "#F59E0B").opacity(0.45), lineWidth: 1)
                )
                .clipShape(RoundedRectangle(cornerRadius: 14))
            }

            // 3 Crisp KPI Pills
            HStack(spacing: 10) {
                kpiTile(title: "今日 Token (自然日)", value: Formatters.compactTokens(snap.todayTotalTokens), color: Color(hex: "#38BDF8"))
                kpiTile(title: "Prompt 缓存命中", value: snap.cacheHitPercent.map { String(format: "%.1f%%", $0) } ?? "-", color: Color(hex: "#34D399"))
                kpiTile(title: "缓存复用 Token", value: Formatters.compactTokens(snap.monthCacheReadTokens), color: Color(hex: "#A855F7"))
            }

            // 7-Day Sparkline Bar Chart
            if !snap.daily7d.isEmpty {
                let maxVal = max(1, snap.daily7d.map { $0.totalTokens }.max() ?? 1)
                VStack(alignment: .leading, spacing: 8) {
                    HStack {
                        Text("近 7 天算力曲线 (自然日)")
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(.white.opacity(0.9))
                        Spacer()
                        if snap.modelShare.hasData {
                            let labeled = snap.modelShare.geminiTokens + snap.modelShare.claudeTokens + snap.modelShare.gptTokens
                            let denom = max(1, labeled > 0 ? labeled : snap.modelShare.total)
                            let gPct = Int((Double(snap.modelShare.geminiTokens) / Double(denom) * 100).rounded())
                            let cPct = max(0, min(100 - gPct, Int((Double(snap.modelShare.claudeTokens) / Double(denom) * 100).rounded())))
                            Text("本月模型：Gemini \(gPct)% · Claude \(cPct)%")
                                .font(.system(size: 10, weight: .medium).monospacedDigit())
                                .foregroundColor(.white.opacity(0.6))
                        }
                    }

                    HStack(alignment: .bottom, spacing: 10) {
                        ForEach(snap.daily7d) { pt in
                            let ratio = CGFloat(pt.totalTokens) / CGFloat(maxVal)
                            let h = pt.totalTokens > 0 ? max(6, ratio * 52) : 4
                            VStack(spacing: 4) {
                                Text(pt.totalTokens > 0 ? Formatters.compactTokens(pt.totalTokens) : "-")
                                    .font(.system(size: 9).monospacedDigit())
                                    .foregroundColor(pt.isToday ? Color(hex: "#38BDF8") : .white.opacity(0.5))
                                RoundedRectangle(cornerRadius: 4)
                                    .fill(
                                        pt.isToday
                                            ? LinearGradient(colors: [Color(hex: "#38BDF8"), Color(hex: "#6366F1")], startPoint: .top, endPoint: .bottom)
                                            : LinearGradient(colors: [Color.white.opacity(0.38), Color.white.opacity(0.16)], startPoint: .top, endPoint: .bottom)
                                    )
                                    .frame(height: h)
                                Text(pt.label)
                                    .font(.system(size: 9.5, weight: pt.isToday ? .bold : .regular))
                                    .foregroundColor(pt.isToday ? .white : .white.opacity(0.55))
                            }
                            .frame(maxWidth: .infinity)
                        }
                    }
                    .frame(height: 86, alignment: .bottom)
                }
                .padding(14)
                .background(Color.white.opacity(0.05))
                .overlay(RoundedRectangle(cornerRadius: 12).stroke(Color.white.opacity(0.1), lineWidth: 1))
                .clipShape(RoundedRectangle(cornerRadius: 12))
            }

            // Branded Attribution Footer (Designed for Viral Sharing!)
            HStack(alignment: .center) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("由 Antigravity Hub 本地生成 · 开源项目 github.com/Xkongai/antigravity-hub")
                        .font(.system(size: 9.5, weight: .medium))
                        .foregroundColor(.white.opacity(0.55))
                    Text("* 等效 API 价值按公开大模型标准单价及缓存折扣保守估算，仅供个人算力回顾参考")
                        .font(.system(size: 8.5))
                        .foregroundColor(.white.opacity(0.36))
                }
                Spacer()
                if let logo = Self.darkBrandLogo {
                    Image(nsImage: logo)
                        .resizable()
                        .interpolation(.high)
                        .aspectRatio(contentMode: .fit)
                        .frame(height: 20)
                } else {
                    Text("小孔的AI奇异点")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(Color(hex: "#F59E0B"))
                }
            }
            .padding(.top, 2)
        }
        .padding(24)
        .frame(width: 520)
        .background(
            ZStack {
                LinearGradient(
                    colors: [Color(hex: "#090D16"), Color(hex: "#121B2F"), Color(hex: "#0D1220")],
                    startPoint: .topLeading,
                    endPoint: .bottomTrailing
                )
                RadialGradient(
                    colors: [Color(hex: "#38BDF8").opacity(0.14), Color.clear],
                    center: .topTrailing,
                    startRadius: 10,
                    endRadius: 280
                )
                RadialGradient(
                    colors: [Color(hex: "#F59E0B").opacity(0.10), Color.clear],
                    center: .bottomLeading,
                    startRadius: 10,
                    endRadius: 260
                )
            }
        )
        .overlay(
            RoundedRectangle(cornerRadius: 20)
                .stroke(
                    LinearGradient(
                        colors: [Color(hex: "#38BDF8").opacity(0.5), Color(hex: "#F59E0B").opacity(0.5)],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    ),
                    lineWidth: 1.4
                )
        )
        .clipShape(RoundedRectangle(cornerRadius: 20))
        .preferredColorScheme(.dark)
    }

    private func kpiTile(title: String, value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title)
                .font(.system(size: 9.5))
                .foregroundColor(.white.opacity(0.55))
            Text(value)
                .font(.system(size: 17, weight: .bold).monospacedDigit())
                .foregroundColor(color)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .background(Color.white.opacity(0.05))
        .overlay(RoundedRectangle(cornerRadius: 10).stroke(Color.white.opacity(0.09), lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: 10))
    }
}
