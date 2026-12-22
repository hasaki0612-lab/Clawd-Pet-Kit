// SPDX-License-Identifier: MIT-0
// Clawd Standalone Desktop Pet v2.2.0 for Google Antigravity (macOS 12+, AppKit, swiftc).
// - Default home: top-right corner of Antigravity's centered input-box rim (read-only CGWindowListCopyWindowInfo;
//   zero injection), strolling strictly inside input-box left/right bounds and auto-returning home.
// - Interactive view: left-click jump, double-click ^ ^ cheer, drag & release return (hold Shift+Drag to
//   calibrate rim height), and right-click menu (Peek-a-Boo, Idle Previews, Work Previews, Anchor toggle, Quit).
// - Supports all 44 48x44 v4 animations: startup cloud-riding entrance (original pixel tween), one-shot
//   pull-out/stow laptop, multi-session 3-ball juggling (2+ active sessions), 0.3s context-cleanup broom
//   or headphones transitions, lively idle animations (build snowman in-place, Christmas gift mini-Clawd,
//   laptop coding, chill headphones, mini weights), and aligned soft-pastel pixel status chip.
import AppKit
import CoreGraphics
import Darwin
import Foundation

final class ClawdInteractiveView: NSView {
    weak var controller: ClawdPetController?
    private var dragStartScreen = NSPoint.zero
    private var dragStartOrigin = NSPoint.zero
    private var dragged = false

    override func mouseDown(with event: NSEvent) {
        dragged = false
        dragStartScreen = NSEvent.mouseLocation
        dragStartOrigin = window?.frame.origin ?? .zero
        if event.clickCount >= 2 {
            controller?.handleDoubleClick()
        }
    }

    override func mouseDragged(with event: NSEvent) {
        let cur = NSEvent.mouseLocation
        let dx = cur.x - dragStartScreen.x
        let dy = cur.y - dragStartScreen.y
        if !dragged && hypot(dx, dy) > 5 {
            dragged = true
            controller?.beginDrag()
        }
        if dragged {
            window?.setFrameOrigin(NSPoint(x: round(dragStartOrigin.x + dx), y: round(dragStartOrigin.y + dy)))
        }
    }

    override func mouseUp(with event: NSEvent) {
        if dragged {
            dragged = false
            let shift = event.modifierFlags.contains(.shift)
            controller?.endDrag(shiftCalibrate: shift)
        } else if event.clickCount == 1 {
            controller?.handleSingleClick()
        }
    }

    override func rightMouseDown(with event: NSEvent) {
        if let menu = controller?.buildContextMenu() {
            NSMenu.popUpContextMenu(menu, with: event, for: self)
        }
    }
}

final class ClawdPetController: NSObject {
    let window: NSWindow
    let rootView = ClawdInteractiveView()
    let imageView = NSImageView()
    let chipBg = NSView()
    let chipLabel = NSTextField(labelWithString: "")

    let gridW: CGFloat = 48.0
    let gridH: CGFloat = 44.0
    let winW: CGFloat = 260.0
    let winH: CGFloat = 200.0
    let frameW = 192
    let frameH = 176

    var strips: [String: [NSImage]] = [:]
    var scale: CGFloat = 2.0
    var anchorMode = "input-rim"
    var inputRimBottomOffset: CGFloat = 108.0
    var relX: CGFloat = 1.0 // Top-right home corner!

    var activeSessions: [String: Date] = [:]
    var agentState = "idle"
    var statusLabel = ""
    var compacting = false
    var compactProp = "broom"
    var wantIdleHeadphones = false
    var activeProp = "none"
    var propBeatPending = false
    var dragging = false
    var suspendedWork = false
    var flightMode = "" // "" | "freefall" | "hop" | "parachute" | "jetpack" | "wings"
    var flX: CGFloat = 0
    var flY: CGFloat = 0
    var flVx: CGFloat = 0
    var flVy: CGFloat = 0
    var flT: CGFloat = 0
    var flDur: CGFloat = 0.22
    var highFlightCount = 0
    var lowFlightCount = 0

    var animPhase = "cloud_ride"
    var nextPhase = "idle"
    var frameIdx = 0
    var manualCelebrate = false
    var typingCycles = 0
    var codingLoops = 0
    var idleCooldown = 145
    var mouseStillTicks = 0
    var idleShowsInWindow = 0
    var lastMouseLoc = NSPoint.zero
    var hasMouseLoc = false
    var lastIdleShow = ""
    var pendingIdleShow = ""
    var scootTargetRel: CGFloat = 1.0
    var scootMode = "" // "" | "scoot_left" | "return_home"
    var chillTicks = 0
    var cloudProgress: CGFloat = 0.0
    var cloudActive = true
    var spinIdx = 0
    var serverSocket: Int32 = -1
    var resumeWorkGen = 0
    let httpSem = DispatchSemaphore(value: 8)

    let readyLift: [CGFloat] = [0, 8, 9, 8, 0, 0]
    let jumpLift: [CGFloat] = [0, 8, 9, 4, 0]
    let spinner = ["·", "✢", "✳", "✶", "✻", "✽", "✽", "✻", "✶", "✳", "✢", "·"]

    override init() {
        let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
        let rect = NSRect(x: screen.maxX - 260 - 40, y: screen.minY, width: 260, height: 200)
        window = NSWindow(contentRect: rect, styleMask: [.borderless], backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.level = .floating
        window.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        window.hasShadow = false
        super.init()
        loadStrips()
        setupViews()
        syncAnchorToAntigravity()
        startTimers()
        startHttpLoop()
    }

    func findAntigravityFrame() -> NSRect? {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]],
              let primaryH = NSScreen.screens.first?.frame.height else { return nil }
        var best: NSRect?
        var bestArea: CGFloat = 0
        for info in list {
            guard let owner = info[kCGWindowOwnerName as String] as? String,
                  owner.localizedCaseInsensitiveContains("Antigravity"),
                  let b = info[kCGWindowBounds as String] as? [String: CGFloat],
                  let x = b["X"], let y = b["Y"], let w = b["Width"], let h = b["Height"],
                  w > 360, h > 260 else { continue }
            let area = w * h
            if area > bestArea {
                bestArea = area
                best = NSRect(x: x, y: primaryH - y - h, width: w, height: h)
            }
        }
        return best
    }

    func computeHomeOrigin() -> NSPoint {
        let sw = gridW * scale
        let sprLeft = (winW - sw) * 0.5
        if anchorMode == "input-rim", let agy = findAntigravityFrame() {
            let sideW: CGFloat = agy.width > 840 ? 250 : 20
            let paneLeft = agy.minX + sideW
            let paneW = max(220, agy.maxX - paneLeft)
            let compW = min(paneW - 48, 820)
            let trackLeft = paneLeft + (paneW - compW) * 0.5
            let trackRight = trackLeft + compW
            let minX = round(trackLeft + 22 - sprLeft - 14 * scale)
            let maxX = max(minX, round(trackRight - 24 - sprLeft - 30 * scale))
            let x = round(minX + (maxX - minX) * relX)
            let y = round(agy.minY + inputRimBottomOffset - 8 * scale)
            return NSPoint(x: x, y: y)
        }
        if let screen = NSScreen.main?.visibleFrame {
            return NSPoint(x: round(screen.maxX - winW - 24), y: round(screen.minY - 8 * scale))
        }
        return NSPoint(x: 400, y: 120)
    }

    func syncAnchorToAntigravity() {
        if dragging { return }
        let home = computeHomeOrigin()
        if cloudActive {
            let t = min(1.0, cloudProgress)
            let ease = 1.0 - pow(1.0 - t, 3.0)
            let x = (home.x - 180) + 180 * ease
            let y = (home.y + 110) - 110 * ease + sin(t * .pi * 3.0) * (1.0 - t) * 5.0
            window.setFrameOrigin(NSPoint(x: round(x), y: round(y)))
            return
        }
        if !flightMode.isEmpty {
            let dt: CGFloat = 0.016
            flT += dt
            if flightMode == "freefall" {
                flVy -= 1040 * dt
                flVx *= pow(0.28, dt)
                flX += flVx * dt
                flY += flVy * dt
                window.setFrameOrigin(NSPoint(x: round(flX), y: round(flY)))
                if flT >= flDur {
                    let strictlyHigh = flY > home.y + 58
                    if strictlyHigh {
                        let hi = ["parachute", "wings", "jetpack"]
                        flightMode = hi[highFlightCount % 3]; highFlightCount += 1
                    } else {
                        let lo = ["jetpack", "wings"]
                        flightMode = lo[lowFlightCount % 2]; lowFlightCount += 1
                    }
                    flT = 0; animPhase = flightMode; frameIdx = 0
                }
                return
            }
            if flightMode == "parachute" {
                flVy += (-86 - flVy) * min(1.0, dt * 7.5)
                if flVy > -24 { flVy = -24 }
                let targetVx = max(-125, min(125, (home.x - flX) * 1.4)) + sin(flT * 3.6) * 24
                flVx += (targetVx - flVx) * min(1.0, dt * 4.6)
                flX += flVx * dt; flY += flVy * dt
                window.setFrameOrigin(NSPoint(x: round(flX), y: round(flY)))
                if flY <= home.y { finishFlight(landAnim: "parachute_land", home: home) }
                return
            }
            if flightMode == "jetpack" || flightMode == "wings" {
                let isJet = (flightMode == "jetpack")
                let overY = home.y + (isJet ? 44 : 30)
                let distH = hypot(home.x - flX, home.y - flY)
                let ty = distH < 48 ? home.y : overY
                let ax = max(-860, min(860, (home.x - flX) * (isJet ? 6.8 : 5.4) - flVx * (isJet ? 4.4 : 4.0)))
                let ay = max(-860, min(860, (ty - flY) * (isJet ? 7.8 : 6.0) - flVy * (isJet ? 4.8 : 4.2)))
                flVx = max(-340, min(340, flVx + ax * dt))
                flVy = max(-340, min(340, flVy + ay * dt))
                flX += flVx * dt; flY += flVy * dt
                window.setFrameOrigin(NSPoint(x: round(flX), y: round(flY)))
                if distH < 18 || flT > 3.2 {
                    finishFlight(landAnim: isJet ? "jetpack_land" : "ta_da", home: home)
                }
                return
            }
        }
        window.setFrameOrigin(home)
    }

    func finishFlight(landAnim: String, home: NSPoint) {
        flightMode = ""
        window.setFrameOrigin(home)
        animPhase = landAnim; nextPhase = "idle"; frameIdx = 0
        if suspendedWork {
            resumeWorkGen += 1
            let gen = resumeWorkGen
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.70) { [weak self] in
                guard let self = self, self.resumeWorkGen == gen, !self.dragging, self.flightMode.isEmpty else { return }
                self.suspendedWork = false
                self.reconcileProp(); self.updateChip()
            }
        }
        updateChip()
    }

    func loadStrips() {
        let exeUrl = URL(fileURLWithPath: CommandLine.arguments[0]).deletingLastPathComponent()
        let assets = exeUrl.deletingLastPathComponent().appendingPathComponent("assets")
        let names = [
            "idle", "enter_laptop", "typing", "typing_blink", "exit_laptop",
            "wave", "jump", "ready", "walk_right", "walk_left",
            "waiting", "blocked", "lurk", "snooze", "stretch", "look16",
            "cloud_ride", "cloud_hop", "parachute", "parachute_land",
            "jetpack", "jetpack_brake", "jetpack_land", "wings", "weights",
            "drag_dangle", "freefall", "land_dust", "ta_da", "rim_duck",
            "enter_headphones", "headphones", "exit_headphones",
            "enter_sweep", "sweep", "exit_sweep",
            "enter_juggle", "juggle", "exit_juggle",
            "build_snowman", "christmas_gift",
            "enter_laptop_coding", "laptop_coding", "exit_laptop_coding"
        ]
        for name in names {
            let url = assets.appendingPathComponent("\(name).png")
            guard let img = NSImage(contentsOf: url), let cg = img.cgImage(forProposedRect: nil, context: nil, hints: nil) else { continue }
            let fw = cg.height >= frameH ? frameW : 144
            let fh = cg.height >= frameH ? frameH : min(128, cg.height)
            let count = max(1, cg.width / fw)
            var arr: [NSImage] = []
            for i in 0..<count {
                if let crop = cg.cropping(to: CGRect(x: i * fw, y: 0, width: fw, height: fh)) {
                    arr.append(NSImage(cgImage: crop, size: NSSize(width: gridW * scale, height: gridH * scale)))
                }
            }
            strips[name] = arr
        }
    }

    func setupViews() {
        rootView.frame = NSRect(x: 0, y: 0, width: winW, height: winH)
        rootView.controller = self
        let sw = gridW * scale, sh = gridH * scale
        imageView.frame = NSRect(x: round((winW - sw) / 2), y: 0, width: sw, height: sh)
        imageView.imageScaling = .scaleAxesIndependently

        chipBg.wantsLayer = true
        chipBg.layer?.cornerRadius = 0
        chipBg.layer?.borderWidth = 2
        chipBg.layer?.backgroundColor = NSColor(calibratedRed: 0.996, green: 0.953, blue: 0.929, alpha: 0.96).cgColor
        chipBg.layer?.borderColor = NSColor(calibratedRed: 0.910, green: 0.651, blue: 0.561, alpha: 1.0).cgColor
        chipBg.isHidden = true

        chipLabel.alignment = .center
        chipLabel.font = NSFont.monospacedSystemFont(ofSize: 10.5, weight: .semibold)
        chipLabel.textColor = NSColor(calibratedRed: 0.773, green: 0.420, blue: 0.306, alpha: 1.0)
        chipBg.addSubview(chipLabel)

        rootView.addSubview(imageView)
        rootView.addSubview(chipBg)
        window.contentView = rootView
        window.orderFrontRegardless()
        positionChip(lift: 0)
    }

    func buildContextMenu() -> NSMenu {
        let menu = NSMenu()
        menu.addItem(withTitle: "Peek-a-Boo (Rim Duck)", action: #selector(menuDuck), keyEquivalent: "").target = self
        menu.addItem(withTitle: "Replay Cloud Entrance", action: #selector(menuCloud), keyEquivalent: "").target = self
        menu.addItem(.separator())
        menu.addItem(withTitle: "Preview: Build Snowman", action: #selector(menuSnowman), keyEquivalent: "").target = self
        menu.addItem(withTitle: "Preview: Christmas Gift", action: #selector(menuChristmas), keyEquivalent: "").target = self
        menu.addItem(withTitle: "Preview: Laptop Coding", action: #selector(menuLaptopCoding), keyEquivalent: "").target = self
        menu.addItem(.separator())
        menu.addItem(withTitle: "Preview: Laptop Typing", action: #selector(menuWork), keyEquivalent: "").target = self
        menu.addItem(withTitle: "Preview: Multi-Project Juggle", action: #selector(menuJuggle), keyEquivalent: "").target = self
        menu.addItem(withTitle: "Preview: Context Cleanup", action: #selector(menuCompact), keyEquivalent: "").target = self
        menu.addItem(withTitle: "Set Idle", action: #selector(menuIdle), keyEquivalent: "").target = self
        menu.addItem(.separator())
        let anchorTitle = anchorMode == "input-rim" ? "Switch to Desktop Dock" : "Anchor to Antigravity Input Rim"
        menu.addItem(withTitle: anchorTitle, action: #selector(menuToggleAnchor), keyEquivalent: "").target = self
        menu.addItem(.separator())
        menu.addItem(withTitle: "Quit Clawd", action: #selector(menuQuit), keyEquivalent: "").target = self
        return menu
    }

    @objc func menuDuck() { if activeProp == "none" { cancelIdleShow(); animPhase = "rim_duck"; nextPhase = "idle"; frameIdx = 0 } }
    @objc func menuCloud() { cancelIdleShow(); cloudActive = true; cloudProgress = 0; relX = 1.0; animPhase = "cloud_ride"; frameIdx = 0 }
    @objc func menuSnowman() { triggerIdleShow("build_snowman") }
    @objc func menuChristmas() { triggerIdleShow("christmas_gift") }
    @objc func menuLaptopCoding() { triggerIdleShow("laptop_coding") }
    @objc func menuWork() { cancelIdleShow(); activeSessions.removeAll(); applyState("running", label: "Clauding…", sessionId: "demo-1") }
    @objc func menuJuggle() { cancelIdleShow(); activeSessions["demo-1"] = Date(); applyState("running", label: "Juggling…", sessionId: "demo-2") }
    @objc func menuCompact() { cancelIdleShow(); applyState("compacting", label: "Compacting…", sessionId: "demo-1") }
    @objc func menuIdle() { cancelIdleShow(); activeSessions.removeAll(); compacting = false; wantIdleHeadphones = false; applyState("idle", label: "", sessionId: "demo-1") }
    @objc func menuToggleAnchor() { anchorMode = (anchorMode == "input-rim") ? "dock" : "input-rim"; syncAnchorToAntigravity() }
    @objc func menuQuit() { NSApplication.shared.terminate(nil) }

    func cancelIdleShow() {
        pendingIdleShow = ""
        codingLoops = 0
        manualCelebrate = false
        if scootMode == "scoot_left" { scootMode = relX < 0.985 ? "return_home" : "" }
    }

    func triggerIdleShow(_ kind: String) {
        activeSessions.removeAll(); compacting = false; wantIdleHeadphones = false
        activeProp = "none"; agentState = "idle"; cancelIdleShow()
        lastIdleShow = kind
        idleShowsInWindow += 1
        if kind == "build_snowman" {
            animPhase = "build_snowman"; nextPhase = "idle"; frameIdx = 0
        } else if kind == "christmas_gift" || kind == "laptop_coding" {
            let safeRel: CGFloat = kind == "christmas_gift" ? 0.72 : 0.75
            if anchorMode == "input-rim" && relX > safeRel + 0.015 {
                pendingIdleShow = kind; scootTargetRel = safeRel; scootMode = "scoot_left"
                animPhase = "walk_left"; frameIdx = 0
            } else {
                animPhase = (kind == "christmas_gift") ? "christmas_gift" : "enter_laptop_coding"
                nextPhase = "idle"; frameIdx = 0; codingLoops = 0
            }
        } else if kind == "headphones" {
            wantIdleHeadphones = true; chillTicks = 0; reconcileProp()
        } else if kind == "weights" {
            animPhase = "weights"; nextPhase = "idle"; frameIdx = 0
        }
        updateChip()
    }

    func handleSingleClick() {
        mouseStillTicks = 0; idleShowsInWindow = 0
        if agentState == "snooze" { agentState = "idle"; animPhase = "stretch"; nextPhase = "idle"; frameIdx = 0; idleCooldown = 145; return }
        if activeProp == "none" && !cloudActive { animPhase = "jump"; nextPhase = "idle"; frameIdx = 0 }
    }

    func handleDoubleClick() {
        mouseStillTicks = 0; idleShowsInWindow = 0
        if agentState == "snooze" { agentState = "idle" }
        let busy = compacting || !activeSessions.isEmpty || agentState == "needs_input" || agentState == "blocked"
        if !busy && activeProp == "none" && !cloudActive && flightMode.isEmpty {
            cancelIdleShow()
            manualCelebrate = true
            animPhase = "ready"; nextPhase = "idle"; frameIdx = 0
        }
    }

    func beginDrag() {
        mouseStillTicks = 0; idleShowsInWindow = 0; if agentState == "snooze" { agentState = "idle" }
        cancelIdleShow()
        resumeWorkGen += 1
        cloudActive = false
        flightMode = ""
        dragging = true
        if compacting || !activeSessions.isEmpty || agentState == "needs_input" || agentState == "blocked" {
            suspendedWork = true
        }
        activeProp = "none"
        animPhase = "drag_dangle"
        frameIdx = 0
        updateChip()
    }

    func endDrag(shiftCalibrate: Bool) {
        dragging = false
        if shiftCalibrate && anchorMode == "input-rim", let agy = findAntigravityFrame() {
            let feetY = window.frame.minY + 8 * scale
            if feetY >= agy.minY + 24 && feetY <= agy.maxY - 60 {
                inputRimBottomOffset = round(feetY - agy.minY)
            }
            window.setFrameOrigin(computeHomeOrigin())
            animPhase = "idle"; frameIdx = 0
            if suspendedWork {
                resumeWorkGen += 1
                let gen = resumeWorkGen
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.70) { [weak self] in
                    guard let self = self, self.resumeWorkGen == gen, !self.dragging, self.flightMode.isEmpty else { return }
                    self.suspendedWork = false
                    self.reconcileProp(); self.updateChip()
                }
            }
            return
        }
        flX = window.frame.origin.x
        flY = window.frame.origin.y
        flVx = 0; flVy = 0; flT = 0; flDur = 0.21
        flightMode = "freefall"
        animPhase = "freefall"; nextPhase = "idle"; frameIdx = 0
        updateChip()
    }

    func positionChip(lift: CGFloat) {
        let textW = max(72, min(190, chipLabel.intrinsicContentSize.width + 16))
        let centerX = round(winW * 0.5 - 2.0 * scale)
        let baseY = round(22.0 * scale + 11.0 + lift)
        chipBg.frame = NSRect(x: round(centerX - textW * 0.5), y: baseY, width: textW, height: 22)
        chipLabel.frame = NSRect(x: 4, y: 2, width: textW - 8, height: 18)
    }

    func startTimers() {
        Timer.scheduledTimer(withTimeInterval: 0.095, repeats: true) { [weak self] _ in
            self?.step()
        }
        Timer.scheduledTimer(withTimeInterval: 0.016, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            if self.cloudActive {
                self.cloudProgress += 0.010
                if self.cloudProgress >= 1.0 {
                    self.cloudActive = false
                    self.animPhase = "cloud_hop"
                    self.nextPhase = "idle"
                    self.frameIdx = 0
                }
            } else if !self.dragging && self.flightMode.isEmpty && self.activeProp == "none" && self.agentState == "idle" {
                if self.scootMode == "scoot_left" {
                    self.relX = max(self.scootTargetRel, self.relX - 0.005)
                    if self.relX <= self.scootTargetRel + 0.01 {
                        self.relX = self.scootTargetRel
                        self.scootMode = ""
                        let pend = self.pendingIdleShow
                        self.pendingIdleShow = ""
                        self.codingLoops = 0; self.frameIdx = 0
                        self.animPhase = (pend == "christmas_gift") ? "christmas_gift" : "enter_laptop_coding"
                    }
                } else if self.scootMode == "return_home" {
                    self.relX = min(1.0, self.relX + 0.0035)
                    if self.relX >= 0.992 {
                        self.relX = 1.0; self.scootMode = ""
                        self.animPhase = "idle"; self.frameIdx = 0; self.idleCooldown = 55
                    }
                }
            }
            self.syncAnchorToAntigravity()
        }
        Timer.scheduledTimer(withTimeInterval: 0.14, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            self.spinIdx += 1
            let prevCount = self.activeSessions.count
            if prevCount > 0 {
                let cutoff = Date().addingTimeInterval(-120)
                self.activeSessions = self.activeSessions.filter { $0.value > cutoff }
                if self.activeSessions.count != prevCount {
                    if self.activeSessions.isEmpty && self.agentState == "running" {
                        self.agentState = "idle"
                    }
                    self.reconcileProp()
                    self.updateChip()
                }
            }
            if self.compacting || !self.activeSessions.isEmpty { self.updateChip() }
        }
    }

    func desiredProp() -> String {
        if compacting { return compactProp }
        if activeSessions.count >= 2 { return "juggle" }
        if activeSessions.count == 1 { return "laptop" }
        if agentState == "idle" && wantIdleHeadphones { return "headphones" }
        return "none"
    }

    func propEnter(_ p: String) -> String {
        switch p {
        case "laptop": return "enter_laptop"
        case "juggle": return "enter_juggle"
        case "broom": return "enter_sweep"
        case "headphones": return "enter_headphones"
        default: return "idle"
        }
    }

    func propLoop(_ p: String) -> String {
        switch p {
        case "laptop": return "typing"
        case "juggle": return "juggle"
        case "broom": return "sweep"
        case "headphones": return "headphones"
        default: return "idle"
        }
    }

    func propExit(_ p: String) -> String {
        switch p {
        case "laptop": return "exit_laptop"
        case "juggle": return "exit_juggle"
        case "broom": return "exit_sweep"
        case "headphones": return "exit_headphones"
        default: return "idle"
        }
    }

    func bareAnim() -> String {
        if agentState == "needs_input" { return "waiting" }
        if agentState == "blocked" { return "blocked" }
        if agentState == "ready" { return "ready" }
        return "idle"
    }

    func reconcileProp() {
        if cloudActive || dragging || !flightMode.isEmpty || suspendedWork { return }
        let want = desiredProp()
        if activeProp == want {
            let preserveIdle = [
                "build_snowman", "christmas_gift", "enter_laptop_coding", "laptop_coding", "exit_laptop_coding", "weights",
                "cloud_hop", "jump", "land_dust", "rim_duck", "parachute_land", "jetpack_land", "ta_da", "stretch", "wave"
            ]
            let keepManualReady = (bareAnim() == "idle" && animPhase == "ready" && manualCelebrate)
            if want == "none" && animPhase != bareAnim() && !keepManualReady && !(bareAnim() == "idle" && preserveIdle.contains(animPhase)) {
                animPhase = bareAnim(); frameIdx = 0
            }
            return
        }
        cancelIdleShow()
        if activeProp != "none" {
            let ex = propExit(activeProp)
            if animPhase != ex {
                animPhase = ex
                nextPhase = want != "none" ? "__prop_beat__" : bareAnim()
                frameIdx = 0
            } else {
                nextPhase = want != "none" ? "__prop_beat__" : bareAnim()
            }
            return
        }
        activeProp = want
        animPhase = propEnter(want)
        nextPhase = propLoop(want)
        frameIdx = 0
        typingCycles = 0
    }

    func updateChip() {
        if cloudActive || dragging { chipBg.isHidden = true; return }
        if compacting {
            chipLabel.stringValue = "\(spinner[spinIdx % spinner.count]) Compacting…"
            chipBg.isHidden = false
        } else if activeSessions.count >= 2 {
            chipLabel.stringValue = "\(spinner[spinIdx % spinner.count]) Juggling \(activeSessions.count) tasks…"
            chipBg.isHidden = false
        } else if agentState == "running" || activeSessions.count == 1 {
            let lbl = statusLabel.isEmpty ? "Clauding…" : statusLabel
            chipLabel.stringValue = "\(spinner[spinIdx % spinner.count]) \(lbl)"
            chipBg.isHidden = false
        } else if agentState == "needs_input" {
            chipLabel.stringValue = "? Waiting for input"
            chipBg.isHidden = false
        } else if agentState == "blocked" {
            chipLabel.stringValue = "⏺ " + (statusLabel.isEmpty ? "Blocked" : statusLabel)
            chipBg.isHidden = false
        } else if agentState == "ready" {
            chipLabel.stringValue = "✓ Done"
            chipBg.isHidden = false
        } else {
            chipBg.isHidden = true
        }
    }

    func step() {
        let arr = strips[animPhase] ?? strips["idle"] ?? []
        guard !arr.isEmpty else { return }

        let shownIdx = min(frameIdx, arr.count - 1)
        var lift: CGFloat = 0
        if animPhase == "ready" { lift = readyLift[frameIdx % readyLift.count] * scale }
        else if animPhase == "jump" { lift = jumpLift[frameIdx % jumpLift.count] * scale }
        else if animPhase == "juggle" || animPhase == "enter_juggle" || animPhase == "exit_juggle" { lift = 14 * scale }
        else if animPhase == "enter_laptop" && shownIdx == 7 { lift = 5 * scale }
        positionChip(lift: lift)

        if animPhase == "exit_laptop_coding" {
            imageView.image = arr[shownIdx]
            frameIdx += 1
            if frameIdx >= arr.count {
                animPhase = "idle"; frameIdx = 0; idleCooldown = 52
                if relX < 0.985 { scootMode = "return_home"; animPhase = "walk_right" }
            }
        } else if animPhase == "enter_laptop_coding" {
            imageView.image = arr[shownIdx]
            frameIdx += 1
            if frameIdx >= arr.count {
                animPhase = "laptop_coding"; frameIdx = 0; codingLoops = 0
            }
        } else if animPhase == "laptop_coding" {
            imageView.image = arr[frameIdx % arr.count]
            frameIdx += 1
            if frameIdx >= arr.count {
                frameIdx = 0; codingLoops += 1
                if codingLoops >= 2 { animPhase = "exit_laptop_coding"; frameIdx = 0 }
            }
        } else if animPhase == "build_snowman" || animPhase == "christmas_gift" {
            imageView.image = arr[shownIdx]
            frameIdx += 1
            if frameIdx >= arr.count {
                animPhase = "idle"; frameIdx = 0; idleCooldown = 52
                if relX < 0.985 { scootMode = "return_home"; animPhase = "walk_right" }
            }
        } else if animPhase == "weights" {
            imageView.image = arr[frameIdx % arr.count]
            frameIdx += 1
            if frameIdx >= arr.count * 2 { animPhase = "idle"; frameIdx = 0; idleCooldown = 52 }
        } else if animPhase.hasPrefix("exit_") {
            imageView.image = arr[shownIdx]
            frameIdx += 1
            if frameIdx >= arr.count {
                activeProp = "none"
                if nextPhase == "__prop_beat__" {
                    animPhase = "idle"; frameIdx = 0; propBeatPending = true
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.30) { [weak self] in
                        guard let self = self else { return }
                        self.propBeatPending = false
                        let w = self.desiredProp()
                        if w != "none" {
                            self.activeProp = w
                            self.animPhase = self.propEnter(w)
                            self.nextPhase = self.propLoop(w)
                            self.frameIdx = 0
                        }
                        self.updateChip()
                    }
                } else {
                    animPhase = nextPhase; frameIdx = 0
                }
            }
        } else if animPhase.hasPrefix("enter_") {
            imageView.image = arr[shownIdx]
            frameIdx += 1
            if frameIdx >= arr.count {
                animPhase = propLoop(activeProp); frameIdx = 0; typingCycles = 0
            }
        } else if animPhase == "cloud_hop" || animPhase == "jump" || animPhase == "land_dust" || animPhase == "rim_duck"
            || animPhase == "parachute_land" || animPhase == "jetpack_land" || animPhase == "ta_da" || animPhase == "stretch" {
            imageView.image = arr[shownIdx]
            frameIdx += 1
            if frameIdx >= arr.count {
                animPhase = suspendedWork ? "idle" : bareAnim(); frameIdx = 0
                if !suspendedWork { reconcileProp() }
                updateChip()
            }
        } else if animPhase == "typing" {
            let idx = frameIdx % arr.count
            if idx == 0 && frameIdx > 0 { typingCycles += 1 }
            if typingCycles > 0 && typingCycles % 3 == 0 && idx == 4, let blk = strips["typing_blink"]?.first {
                imageView.image = blk
            } else {
                imageView.image = arr[idx]
            }
            frameIdx += 1
        } else if animPhase == "ready" {
            imageView.image = arr[frameIdx % arr.count]
            frameIdx += 1
            if frameIdx >= arr.count * 2 && (agentState == "ready" || manualCelebrate) {
                if agentState == "ready" { agentState = "idle" }
                manualCelebrate = false
                animPhase = bareAnim(); frameIdx = 0
                reconcileProp(); updateChip()
            }
        } else {
            imageView.image = arr[frameIdx % arr.count]
            frameIdx += 1
            let curM = NSEvent.mouseLocation
            if !hasMouseLoc { hasMouseLoc = true; lastMouseLoc = curM }
            else {
                let moved = hypot(curM.x - lastMouseLoc.x, curM.y - lastMouseLoc.y)
                if moved >= 10 {
                    lastMouseLoc = curM; mouseStillTicks = 0; idleShowsInWindow = 0
                    if moved >= 42 && agentState == "snooze" && activeProp == "none" && activeSessions.isEmpty && !compacting {
                        agentState = "idle"; animPhase = "stretch"; nextPhase = "idle"; frameIdx = 0; idleCooldown = 145
                    }
                }
            }
            if animPhase == "headphones" && wantIdleHeadphones && !compacting && activeSessions.isEmpty {
                chillTicks += 1
                if chillTicks >= 44 { wantIdleHeadphones = false; chillTicks = 0; idleCooldown = Int.random(in: 190...310); reconcileProp() }
            } else if animPhase == "idle" && !cloudActive && !dragging && flightMode.isEmpty && scootMode.isEmpty && activeProp == "none" && agentState == "idle" && activeSessions.isEmpty && !compacting {
                mouseStillTicks += 1
                let needCatchup = (mouseStillTicks >= 680 && idleShowsInWindow < 2) || (mouseStillTicks >= 960 && idleShowsInWindow < 3)
                if needCatchup && idleCooldown > 70 { idleCooldown = 70 }
                if mouseStillTicks >= 1260 && idleShowsInWindow >= 3 {
                    agentState = "snooze"; animPhase = "snooze"; frameIdx = 0
                } else {
                    idleCooldown -= 1
                    if idleCooldown <= 0 {
                        let all = ["build_snowman", "laptop_coding", "christmas_gift", "headphones", "weights"].filter { $0 != lastIdleShow }
                        if let pick = all.randomElement() { triggerIdleShow(pick) }
                        idleCooldown = Int.random(in: 190...310)
                    }
                }
            } else if !cloudActive && !dragging && flightMode.isEmpty && activeSessions.isEmpty && !compacting && agentState == "idle" {
                mouseStillTicks += 1
            }
        }
    }

    func applyState(_ st: String, label: String, sessionId: String) {
        mouseStillTicks = 0; idleShowsInWindow = 0; manualCelebrate = false
        let sid = sessionId.isEmpty ? "default" : sessionId
        if !label.isEmpty { statusLabel = label }
        if st != "idle" { cancelIdleShow(); wantIdleHeadphones = false }
        if st == "compacting" {
            compacting = true; agentState = "compacting"
        } else if st == "running" {
            compacting = false; activeSessions[sid] = Date(); agentState = "running"
        } else {
            compacting = false; activeSessions.removeValue(forKey: sid)
            agentState = activeSessions.isEmpty ? st : "running"
        }
        if dragging || !flightMode.isEmpty {
            if compacting || !activeSessions.isEmpty || agentState == "needs_input" || agentState == "blocked" {
                suspendedWork = true
            }
            updateChip()
            return
        }
        reconcileProp()
        updateChip()
    }

    private func writeAll(_ fd: Int32, _ data: Data) {
        data.withUnsafeBytes { rawBuf in
            guard let base = rawBuf.baseAddress else { return }
            var sent = 0
            while sent < data.count {
                let n = Darwin.write(fd, base.advanced(by: sent), data.count - sent)
                if n > 0 {
                    sent += n
                } else if n < 0 && errno == EINTR {
                    continue
                } else {
                    break
                }
            }
        }
    }

    private func sendHttpResponse(_ fd: Int32, status: String, body: String) {
        let resp = "HTTP/1.1 \(status)\r\nContent-Type: application/json\r\nContent-Length: \(body.utf8.count)\r\nConnection: close\r\n\r\n\(body)"
        writeAll(fd, Data(resp.utf8))
    }

    private func handleHttpClient(_ cfd: Int32) {
        defer { Darwin.close(cfd) }

        var noSigPipe: Int32 = 1
        setsockopt(cfd, SOL_SOCKET, SO_NOSIGPIPE, &noSigPipe, socklen_t(MemoryLayout<Int32>.size))
        var tv = timeval(tv_sec: 1, tv_usec: 500_000)
        setsockopt(cfd, SOL_SOCKET, SO_RCVTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(cfd, SOL_SOCKET, SO_SNDTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))

        let maxHeaderBytes = 16 * 1024
        let maxBodyBytes = 64 * 1024
        let headerSep = Data([13, 10, 13, 10])

        var raw = Data()
        var chunk = [UInt8](repeating: 0, count: 4096)
        var headerRange: Range<Data.Index>? = nil

        while headerRange == nil {
            let n = Darwin.read(cfd, &chunk, chunk.count)
            if n > 0 {
                raw.append(chunk, count: n)
                headerRange = raw.range(of: headerSep)
                if headerRange == nil && raw.count > maxHeaderBytes {
                    sendHttpResponse(cfd, status: "431 Request Header Fields Too Large", body: "{\"ok\":false}")
                    return
                }
            } else if n < 0 && errno == EINTR {
                continue
            } else {
                return
            }
        }

        guard let sep = headerRange,
              let headerStr = String(data: raw.subdata(in: 0..<sep.lowerBound), encoding: .utf8) else {
            sendHttpResponse(cfd, status: "400 Bad Request", body: "{\"ok\":false}")
            return
        }

        let lines = headerStr.components(separatedBy: "\r\n")
        guard let reqLine = lines.first else {
            sendHttpResponse(cfd, status: "400 Bad Request", body: "{\"ok\":false}")
            return
        }
        let parts = reqLine.split(separator: " ", maxSplits: 2, omittingEmptySubsequences: true)
        guard parts.count >= 2 else {
            sendHttpResponse(cfd, status: "400 Bad Request", body: "{\"ok\":false}")
            return
        }
        let method = String(parts[0]).uppercased()
        let rawTarget = String(parts[1])
        let path = rawTarget.split(separator: "?", maxSplits: 1).first.map(String.init) ?? rawTarget

        var contentLength = 0
        for line in lines.dropFirst() {
            if let colon = line.firstIndex(of: ":") {
                let key = line[..<colon].trimmingCharacters(in: .whitespaces).lowercased()
                if key == "content-length" {
                    let valStr = line[line.index(after: colon)...].trimmingCharacters(in: .whitespaces)
                    guard let parsed = Int(valStr), parsed >= 0 else {
                        sendHttpResponse(cfd, status: "400 Bad Request", body: "{\"ok\":false}")
                        return
                    }
                    if parsed > maxBodyBytes {
                        sendHttpResponse(cfd, status: "413 Payload Too Large", body: "{\"ok\":false}")
                        return
                    }
                    contentLength = parsed
                }
            }
        }

        let bodyStart = sep.upperBound
        let neededTotal = bodyStart + contentLength
        while raw.count < neededTotal {
            let want = min(chunk.count, neededTotal - raw.count)
            let n = Darwin.read(cfd, &chunk, want)
            if n > 0 {
                raw.append(chunk, count: n)
            } else if n < 0 && errno == EINTR {
                continue
            } else {
                sendHttpResponse(cfd, status: "400 Bad Request", body: "{\"ok\":false}")
                return
            }
        }

        let bodyData = contentLength > 0 ? raw.subdata(in: bodyStart..<neededTotal) : Data()

        if method == "GET" && path == "/health" {
            let body = "{\"ok\":true,\"pet\":\"clawd\",\"version\":\"2.2.0\",\"mode\":\"standalone\",\"anchor\":\"input-rim\"}"
            sendHttpResponse(cfd, status: "200 OK", body: body)
        } else if method == "POST" && path == "/state" {
            guard !bodyData.isEmpty,
                  let obj = (try? JSONSerialization.jsonObject(with: bodyData)) as? [String: Any] else {
                sendHttpResponse(cfd, status: "400 Bad Request", body: "{\"ok\":false,\"error\":\"invalid_json\"}")
                return
            }
            if let rawState = obj["state"], !(rawState is String) {
                sendHttpResponse(cfd, status: "400 Bad Request", body: "{\"ok\":false,\"error\":\"invalid_state\"}")
                return
            }
            let st = (obj["state"] as? String) ?? "idle"
            let lbl = (obj["label"] as? String) ?? ""
            let sid = (obj["session_id"] as? String) ?? "default"
            DispatchQueue.main.async { self.applyState(st, label: lbl, sessionId: sid) }
            sendHttpResponse(cfd, status: "200 OK", body: "{\"ok\":true}")
        } else if (method == "GET" || method == "POST") && path == "/quit" {
            sendHttpResponse(cfd, status: "200 OK", body: "{\"ok\":true}")
            DispatchQueue.main.async { NSApplication.shared.terminate(nil) }
        } else {
            sendHttpResponse(cfd, status: "404 Not Found", body: "{\"ok\":false}")
        }
    }

    func startHttpLoop() {
        DispatchQueue.global(qos: .background).async { [weak self] in
            let fd = socket(AF_INET, SOCK_STREAM, 0)
            guard fd >= 0 else { return }
            var yes: Int32 = 1
            setsockopt(fd, SOL_SOCKET, SO_REUSEADDR, &yes, socklen_t(MemoryLayout<Int32>.size))
            var addr = sockaddr_in()
            addr.sin_family = sa_family_t(AF_INET)
            addr.sin_port = in_port_t(47831).bigEndian
            addr.sin_addr.s_addr = inet_addr("127.0.0.1")
            let bound = withUnsafePointer(to: &addr) {
                $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { bind(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
            }
            guard bound == 0, listen(fd, 8) == 0 else { Darwin.close(fd); return }
            self?.serverSocket = fd
            while true {
                let cfd = accept(fd, nil, nil)
                if cfd < 0 {
                    if errno == EINTR { continue }
                    break
                }
                guard let strongSelf = self else { Darwin.close(cfd); break }
                if strongSelf.httpSem.wait(timeout: .now()) == .success {
                    DispatchQueue.global(qos: .utility).async {
                        defer { strongSelf.httpSem.signal() }
                        strongSelf.handleHttpClient(cfd)
                    }
                } else {
                    Darwin.close(cfd)
                }
            }
        }
    }
}

func acquireSingleInstanceLock() -> Int32 {
    let lockUrl = FileManager.default.temporaryDirectory
        .appendingPathComponent("clawd-antigravity-standalone-\(getuid()).lock")
    let fd = Darwin.open(lockUrl.path, O_CREAT | O_RDWR, mode_t(0o600))
    guard fd >= 0 else { return -1 }
    if Darwin.flock(fd, LOCK_EX | LOCK_NB) != 0 {
        Darwin.close(fd)
        return -1
    }
    return fd
}

let singleInstanceLockFd = acquireSingleInstanceLock()
if singleInstanceLockFd < 0 {
    Darwin.exit(0)
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let controller = ClawdPetController()
app.run()
