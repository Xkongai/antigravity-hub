import SwiftUI

struct FloatingHUDView: View {
    @ObservedObject var vm: HubViewModel
    @ObservedObject var settings: SettingsStore
    var onOpenControlCenter: () -> Void
    var onToggleExpand: () -> Void
    var onSwitchMode: (HUDMode) -> Void

    private var effectiveColorScheme: ColorScheme {
        settings.resolvedColorScheme
    }

    private var pal: HubPalette {
        HubPalette(colorScheme: effectiveColorScheme)
    }

    var body: some View {
        Group {
            if vm.runningInstances.isEmpty {
                EmptyView()
            } else {
                switch settings.hudMode {
                case .dynamicIsland:
                    topBannerView
                case .sideRail:
                    sidePanelView
                case .hidden:
                    EmptyView()
                }
            }
        }
        .preferredColorScheme(effectiveColorScheme)
        .environment(\.colorScheme, effectiveColorScheme)
    }

    // MARK: - Mode 1: Draggable Top Banner

    private var topBannerView: some View {
        let running = vm.runningInstances
        let active = vm.focusedRunningInstance ?? running[0]
        let accent = active.accentColor
        let q = active.officialQuota

        return VStack(spacing: 6) {
            HStack(spacing: 8) {
                Image(systemName: "line.3.horizontal")
                    .font(.system(size: 9, weight: .bold))
                    .foregroundColor(pal.textFaint)
                    .help("按住可自由拖动横幅位置")

                Circle()
                    .fill(pal.greenStatus)
                    .frame(width: 7, height: 7)
                    .shadow(color: pal.greenStatus.opacity(0.6), radius: 3)

                Text(active.tierBadgeText)
                    .font(.system(size: 9.5, weight: .heavy))
                    .foregroundColor(.black)
                    .fixedSize()
                    .padding(.horizontal, 7)
                    .padding(.vertical, 2.5)
                    .background(accent)
                    .clipShape(Capsule())

                if let email = active.displayEmail(masked: settings.maskEmailForPrivacy) {
                    Text(email)
                        .font(.system(size: 10.5, weight: .medium))
                        .foregroundColor(pal.textPrimary.opacity(0.9))
                        .lineLimit(1)
                        .fixedSize()
                } else {
                    Text(active.appDisplayName)
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(pal.textPrimary)
                        .fixedSize()
                }

                dividerLine

                if q.status == .loaded {
                    if q.gemini5h != nil || q.geminiWeekly != nil {
                        HStack(spacing: 5) {
                            Text("Gemini")
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(pal.textMuted)
                                .fixedSize()
                            if let g5 = q.gemini5h {
                                quotaTag(label: "5h", pct: g5.remainingPercent)
                            }
                            if let gw = q.geminiWeekly {
                                quotaTag(label: "周", pct: gw.remainingPercent)
                            }
                        }
                    }

                    if q.claudeGpt5h != nil || q.claudeGptWeekly != nil {
                        dividerLine
                        HStack(spacing: 5) {
                            Text("Claude")
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(pal.textMuted)
                                .fixedSize()
                            if let c5 = q.claudeGpt5h {
                                quotaTag(label: "5h", pct: c5.remainingPercent)
                            }
                            if let cw = q.claudeGptWeekly {
                                quotaTag(label: "周", pct: cw.remainingPercent)
                            }
                        }
                    }
                } else if q.status == .loading {
                    Text("自动同步额度中...")
                        .font(.system(size: 10))
                        .foregroundColor(pal.textMuted)
                        .fixedSize()
                } else if q.status == .needsCLIOnboarding {
                    Button {
                        vm.openCLIOnboarding(active)
                    } label: {
                        HStack(spacing: 3) {
                            Image(systemName: "person.crop.circle.badge.exclamationmark")
                                .font(.system(size: 8.5))
                            Text("请先登录账号")
                                .font(.system(size: 9.5, weight: .bold))
                                .fixedSize()
                        }
                        .foregroundColor(.black)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 2.5)
                        .background(Color(hex: "#F59E0B"))
                        .clipShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .help("该客户端尚未登录 Google 账号，点击打开客户端登录后将全自动同步")
                } else {
                    Button {
                        vm.refreshOfficialQuotas(force: true)
                    } label: {
                        HStack(spacing: 3) {
                            Image(systemName: "arrow.clockwise")
                                .font(.system(size: 8.5))
                            Text("重连额度")
                                .font(.system(size: 9.5, weight: .semibold))
                                .fixedSize()
                        }
                        .foregroundColor(pal.textSecondary)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 2.5)
                        .background(pal.controlSurface)
                        .clipShape(Capsule())
                    }
                    .buttonStyle(.plain)
                }

                dividerLine

                HStack(spacing: 6) {
                    HStack(spacing: 2) {
                        Text("今")
                            .font(.system(size: 9.5))
                            .foregroundColor(pal.textMuted)
                            .fixedSize()
                        Text(Formatters.compactTokens(active.metrics.todayTotalIO))
                            .font(.system(size: 10.5, weight: .bold).monospacedDigit())
                            .foregroundColor(pal.skyAccent)
                            .fixedSize()
                    }
                    .help("今日 Token（自然日 00:00 至今）")

                    HStack(spacing: 2) {
                        Text("月")
                            .font(.system(size: 9.5))
                            .foregroundColor(pal.textMuted)
                            .fixedSize()
                        Text(Formatters.compactTokens(active.metrics.monthTotalIO))
                            .font(.system(size: 10.5, weight: .bold).monospacedDigit())
                            .foregroundColor(pal.amberAccent)
                            .fixedSize()
                    }
                    .help("本月 Token（自然月 1 日至今）")
                }

                Button {
                    onToggleExpand()
                } label: {
                    HStack(spacing: 3) {
                        if running.count > 1 {
                            Text("\(running.count)")
                                .font(.system(size: 9, weight: .bold).monospacedDigit())
                                .foregroundColor(pal.textPrimary)
                                .padding(.horizontal, 4.5)
                                .padding(.vertical, 1)
                                .background(pal.controlSurface)
                                .clipShape(Capsule())
                        }
                        Image(systemName: vm.hudExpanded ? "chevron.up.circle.fill" : "chevron.down.circle.fill")
                            .font(.system(size: 13))
                            .foregroundColor(pal.textSecondary)
                    }
                }
                .buttonStyle(.plain)
                .help("展开详情 / 打开工作台")
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 6)
            .frame(height: 36)
            .background(
                ZStack {
                    pal.hudSurface
                    LinearGradient(
                        colors: [accent.opacity(pal.isDark ? 0.14 : 0.11), Color.clear],
                        startPoint: .leading,
                        endPoint: .trailing
                    )
                }
            )
            .overlay(
                Capsule()
                    .stroke(accent.opacity(pal.isDark ? 0.65 : 0.8), lineWidth: 1.2)
            )
            .clipShape(Capsule())
            .shadow(color: .black.opacity(pal.shadowOpacity), radius: 10, y: 4)

            if vm.hudExpanded {
                VStack(spacing: 8) {
                    ForEach(running) { inst in
                        expandedRunningRow(inst, isMulti: running.count > 1)
                    }

                    HStack {
                        Button {
                            onSwitchMode(.sideRail)
                        } label: {
                            Label("切侧边面板", systemImage: "sidebar.right")
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(pal.textSecondary)
                        }
                        .buttonStyle(.plain)

                        Spacer()

                        Button {
                            settings.hudVisibilityPolicy = (settings.hudVisibilityPolicy == .followAntigravity) ? .alwaysOnTop : .followAntigravity
                            vm.onHUDLayoutNeedUpdate?()
                        } label: {
                            let isPinned = (settings.hudVisibilityPolicy == .alwaysOnTop)
                            Label(isPinned ? "全局置顶中" : "跟随窗口中", systemImage: isPinned ? "pin.fill" : "macwindow")
                                .font(.system(size: 9.5, weight: .semibold))
                                .foregroundColor(isPinned ? pal.amberAccent : pal.textSecondary)
                                .padding(.horizontal, 7)
                                .padding(.vertical, 3)
                                .background(isPinned ? pal.amberAccent.opacity(0.16) : pal.controlSurface)
                                .clipShape(Capsule())
                        }
                        .buttonStyle(.plain)
                        .help("点击切换：跟随 Antigravity 窗口 / 全局始终置顶")

                        Spacer()

                        Button {
                            onOpenControlCenter()
                        } label: {
                            Label("打开工作台", systemImage: "slider.horizontal.3")
                                .font(.system(size: 10, weight: .semibold))
                                .foregroundColor(pal.skyAccent)
                        }
                        .buttonStyle(.plain)
                    }
                    .padding(.horizontal, 4)
                    .padding(.top, 2)
                }
                .padding(11)
                .frame(width: 468)
                .background(pal.hudExpandedSurface)
                .overlay(
                    RoundedRectangle(cornerRadius: 12)
                        .stroke(pal.border, lineWidth: 1)
                )
                .clipShape(RoundedRectangle(cornerRadius: 12))
                .shadow(color: .black.opacity(pal.shadowOpacity), radius: 12, y: 6)
            }
        }
        .padding(4)
    }

    private func quotaTag(label: String, pct: Double) -> some View {
        let color = pal.quotaColor(remainingPct: pct)
        return HStack(spacing: 2) {
            Text(label)
                .font(.system(size: 9.5))
                .foregroundColor(pal.textMuted)
                .fixedSize()
            Text(Formatters.quotaPercent(pct))
                .font(.system(size: 10.5, weight: .bold).monospacedDigit())
                .foregroundColor(color)
                .fixedSize()
        }
    }

    private func expandedRunningRow(_ inst: AntigravityInstanceState, isMulti: Bool) -> some View {
        let q = inst.officialQuota
        return VStack(alignment: .leading, spacing: 6) {
            Button {
                if isMulti { vm.focusOrLaunch(inst) }
                onToggleExpand()
            } label: {
                HStack(spacing: 6) {
                    Circle().fill(pal.greenStatus).frame(width: 6.5, height: 6.5)
                    Text(inst.appDisplayName)
                        .font(.system(size: 11.5, weight: .bold))
                        .foregroundColor(pal.textPrimary)
                    if let plan = q.planDisplayName {
                        Text(plan)
                            .font(.system(size: 9, weight: .bold))
                            .foregroundColor(.black)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 1.5)
                            .background(inst.accentColor)
                            .clipShape(Capsule())
                    }
                    Spacer()
                    if let email = inst.displayEmail(masked: settings.maskEmailForPrivacy) {
                        Text(email)
                            .font(.system(size: 10).monospaced())
                            .foregroundColor(pal.textMuted)
                    }
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)

            if q.status == .loaded {
                VStack(spacing: 7) {
                    if q.gemini5h != nil || q.geminiWeekly != nil {
                        HStack(spacing: 12) {
                            if let g5 = q.gemini5h {
                                miniBar(label: "Gemini 5h", bucket: g5)
                            }
                            if let gw = q.geminiWeekly {
                                miniBar(label: "Gemini 周", bucket: gw)
                            }
                        }
                    }
                    if q.claudeGpt5h != nil || q.claudeGptWeekly != nil {
                        HStack(spacing: 12) {
                            if let c5 = q.claudeGpt5h {
                                miniBar(label: "Claude/GPT 5h", bucket: c5)
                            }
                            if let cw = q.claudeGptWeekly {
                                miniBar(label: "Claude/GPT 周", bucket: cw)
                            }
                        }
                    }
                }
            } else if q.status == .needsCLIOnboarding {
                HStack(spacing: 8) {
                    Text("该客户端尚未登录 Google 账号，登录后将自动同步额度")
                        .font(.system(size: 9.5))
                        .foregroundColor(pal.amberAccent)
                    Spacer()
                    Button {
                        vm.openCLIOnboarding(inst)
                    } label: {
                        HStack(spacing: 3) {
                            Image(systemName: "person.crop.circle")
                                .font(.system(size: 8.5))
                            Text("去登录")
                                .font(.system(size: 9.5, weight: .bold))
                        }
                        .foregroundColor(.black)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3.5)
                        .background(Color(hex: "#F59E0B"))
                        .clipShape(RoundedRectangle(cornerRadius: 5))
                    }
                    .buttonStyle(.plain)
                }
            } else if q.status == .loading {
                Text("正在自动同步官方额度...")
                    .font(.system(size: 9.5))
                    .foregroundColor(pal.textMuted)
            }

            HStack {
                Text("今日 Token(自然日) \(Formatters.compactTokens(inst.metrics.todayTotalIO))  ·  本月(自然月) \(Formatters.compactTokens(inst.metrics.monthTotalIO))")
                    .font(.system(size: 9.5).monospacedDigit())
                    .foregroundColor(pal.textMuted)
                Spacer()
                if isMulti {
                    Button("切窗口 →") {
                        vm.focusOrLaunch(inst)
                        onToggleExpand()
                    }
                    .font(.system(size: 9.5, weight: .medium))
                    .foregroundColor(pal.skyAccent)
                    .buttonStyle(.plain)
                } else if let hit = inst.metrics.todayCacheHitPercent {
                    Text("缓存 \(Int(hit.rounded()))%")
                        .font(.system(size: 9.5, weight: .medium).monospacedDigit())
                        .foregroundColor(pal.emeraldAccent)
                }
            }
        }
        .padding(9)
        .background(inst.isFrontmostAntigravity ? inst.accentColor.opacity(pal.isDark ? 0.14 : 0.08) : pal.cardSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 9)
                .stroke(inst.isFrontmostAntigravity ? inst.accentColor.opacity(0.65) : pal.subtleBorder, lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 9))
    }

    private func miniBar(label: String, bucket: QuotaBucket) -> some View {
        let c = pal.quotaColor(remainingPct: bucket.remainingPercent)
        let frac = max(0, min(1, bucket.remainingPercent / 100.0))
        return VStack(alignment: .leading, spacing: 3) {
            HStack(spacing: 4) {
                Text(label)
                    .font(.system(size: 9.5, weight: .medium))
                    .foregroundColor(pal.textSecondary)
                    .lineLimit(1)
                    .fixedSize()
                Spacer(minLength: 2)
                Text(bucket.resetText)
                    .font(.system(size: 8.5).monospacedDigit())
                    .foregroundColor(pal.textMuted)
                    .lineLimit(1)
                Text(Formatters.quotaPercent(bucket.remainingPercent))
                    .font(.system(size: 10, weight: .bold).monospacedDigit())
                    .foregroundColor(c)
                    .lineLimit(1)
                    .fixedSize()
            }
            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule().fill(pal.barTrack).frame(height: 4.5)
                    Capsule().fill(c).frame(width: max(frac > 0 ? 4 : 0, geo.size.width * CGFloat(frac)), height: 4.5)
                }
            }
            .frame(height: 4.5)
        }
        .frame(maxWidth: .infinity)
    }

    private var dividerLine: some View {
        Rectangle()
            .fill(pal.border)
            .frame(width: 1, height: 13)
    }

    // MARK: - Mode 2: Draggable Side Floating Card

    private var sidePanelView: some View {
        let running = vm.runningInstances
        return VStack(spacing: 9) {
            HStack(spacing: 6) {
                Image(systemName: "line.3.horizontal")
                    .font(.system(size: 9, weight: .bold))
                    .foregroundColor(pal.textFaint)
                    .help("按住可自由拖动侧边面板")
                Image(systemName: "square.stack.3d.up.fill")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundStyle(
                        LinearGradient(
                            colors: [Color(hex: "#38BDF8"), Color(hex: "#F59E0B")],
                            startPoint: .topLeading,
                            endPoint: .bottomTrailing
                        )
                    )
                Text("Antigravity Hub")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(pal.textPrimary)
                Spacer()
                if running.count > 1 {
                    Text("\(running.count) 运行中")
                        .font(.system(size: 9.5, weight: .semibold).monospacedDigit())
                        .foregroundColor(pal.greenStatus)
                }
            }
            .padding(.horizontal, 2)

            ForEach(running) { inst in
                sideInstanceCard(inst, isMulti: running.count > 1)
            }

            Divider().opacity(pal.dividerOpacity)

            HStack {
                Button {
                    onSwitchMode(.dynamicIsland)
                } label: {
                    Label("切顶部横幅", systemImage: "dock.rectangle")
                        .font(.system(size: 10, weight: .medium))
                        .foregroundColor(pal.textSecondary)
                }
                .buttonStyle(.plain)

                Spacer()

                Button {
                    onOpenControlCenter()
                } label: {
                    Label("工作台", systemImage: "slider.horizontal.3")
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundColor(pal.skyAccent)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(11)
        .frame(width: 242)
        .background(pal.hudSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .stroke(pal.border, lineWidth: 1.1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 14))
        .shadow(color: .black.opacity(pal.shadowOpacity), radius: 14, y: 5)
        .padding(4)
    }

    private func sideInstanceCard(_ inst: AntigravityInstanceState, isMulti: Bool) -> some View {
        let q = inst.officialQuota
        return VStack(alignment: .leading, spacing: 7) {
            Button {
                if isMulti { vm.focusOrLaunch(inst) }
            } label: {
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 5) {
                        Circle().fill(pal.greenStatus).frame(width: 6.5, height: 6.5)
                        Text(inst.appDisplayName)
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(pal.textPrimary)
                            .lineLimit(1)
                        Spacer()
                        Text(inst.tierBadgeText)
                            .font(.system(size: 8.5, weight: .heavy))
                            .foregroundColor(.black)
                            .fixedSize()
                            .padding(.horizontal, 6)
                            .padding(.vertical, 1.5)
                            .background(inst.accentColor)
                            .clipShape(Capsule())
                    }

                    if let email = inst.displayEmail(masked: settings.maskEmailForPrivacy) {
                        Text(email)
                            .font(.system(size: 9.5).monospaced())
                            .foregroundColor(pal.textMuted)
                            .lineLimit(1)
                    }
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)

            if q.status == .loaded {
                VStack(spacing: 6) {
                    if let g5 = q.gemini5h {
                        sideQuotaRow(name: "Gemini 5h", bucket: g5)
                    }
                    if let gw = q.geminiWeekly {
                        sideQuotaRow(name: "Gemini 周", bucket: gw)
                    }
                    if let c5 = q.claudeGpt5h {
                        sideQuotaRow(name: "Claude 5h", bucket: c5)
                    }
                    if let cw = q.claudeGptWeekly {
                        sideQuotaRow(name: "Claude 周", bucket: cw)
                    }
                }
            } else if q.status == .loading {
                Text("正在自动同步官方额度...")
                    .font(.system(size: 10))
                    .foregroundColor(pal.textMuted)
            } else if q.status == .needsCLIOnboarding {
                Button {
                    vm.openCLIOnboarding(inst)
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "person.crop.circle")
                            .font(.system(size: 9))
                        Text("去客户端登录 Google 账号")
                            .font(.system(size: 9.5, weight: .semibold))
                    }
                    .foregroundColor(.black)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 5.5)
                    .background(Color(hex: "#F59E0B"))
                    .clipShape(RoundedRectangle(cornerRadius: 6))
                }
                .buttonStyle(.plain)
                .help("在 Antigravity 客户端完成 Google 登录后，Hub 将全自动同步官方额度")
            } else {
                Button {
                    vm.refreshOfficialQuotas(force: true)
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "arrow.clockwise")
                            .font(.system(size: 9))
                        Text("点击重试同步额度")
                            .font(.system(size: 9.5, weight: .medium))
                    }
                    .foregroundColor(pal.textSecondary)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 5)
                    .background(pal.controlSurface)
                    .clipShape(RoundedRectangle(cornerRadius: 6))
                }
                .buttonStyle(.plain)
            }

            Divider().opacity(pal.dividerOpacity)

            HStack(spacing: 6) {
                VStack(alignment: .leading, spacing: 1) {
                    Text("今日 Token")
                        .font(.system(size: 9, weight: .semibold))
                        .foregroundColor(pal.textSecondary)
                    Text("(自然日)")
                        .font(.system(size: 8))
                        .foregroundColor(pal.textMuted)
                    Text(Formatters.compactTokens(inst.metrics.todayTotalIO))
                        .font(.system(size: 11, weight: .bold).monospacedDigit())
                        .foregroundColor(pal.skyAccent)
                        .padding(.top, 1)
                }
                Spacer()
                VStack(alignment: .trailing, spacing: 1) {
                    Text("本月 Token")
                        .font(.system(size: 9, weight: .semibold))
                        .foregroundColor(pal.textSecondary)
                    Text("(自然月)")
                        .font(.system(size: 8))
                        .foregroundColor(pal.textMuted)
                    Text(Formatters.compactTokens(inst.metrics.monthTotalIO))
                        .font(.system(size: 11, weight: .bold).monospacedDigit())
                        .foregroundColor(pal.amberAccent)
                        .padding(.top, 1)
                }
            }
        }
        .padding(10)
        .background(inst.isFrontmostAntigravity ? inst.accentColor.opacity(pal.isDark ? 0.12 : 0.06) : pal.innerSurface)
        .overlay(
            RoundedRectangle(cornerRadius: 10)
                .stroke(inst.isFrontmostAntigravity ? inst.accentColor.opacity(pal.isDark ? 0.7 : 0.85) : pal.subtleBorder, lineWidth: 1.2)
        )
        .clipShape(RoundedRectangle(cornerRadius: 10))
    }

    private func sideQuotaRow(name: String, bucket: QuotaBucket) -> some View {
        let color = pal.quotaColor(remainingPct: bucket.remainingPercent)
        let frac = max(0, min(1, bucket.remainingPercent / 100.0))

        return VStack(alignment: .leading, spacing: 2.5) {
            HStack(spacing: 4) {
                Text(name)
                    .font(.system(size: 9.5, weight: .medium))
                    .foregroundColor(pal.textSecondary)
                Text("余 \(Formatters.quotaPercent(bucket.remainingPercent))")
                    .font(.system(size: 9.5, weight: .bold).monospacedDigit())
                    .foregroundColor(color)
                Spacer()
                Text(bucket.resetText)
                    .font(.system(size: 8.5).monospacedDigit())
                    .foregroundColor(pal.textMuted)
            }
            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule().fill(pal.barTrack).frame(height: 4.5)
                    Capsule().fill(color).frame(width: max(4, geo.size.width * CGFloat(frac)), height: 4.5)
                }
            }
            .frame(height: 4.5)
        }
    }
}
