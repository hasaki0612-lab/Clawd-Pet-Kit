// SPDX-License-Identifier: MIT-0
// Clawd Standalone Desktop Pet v2.0.0 for Google Antigravity (macOS 12+, AppKit, swiftc).
// - Default home: top-right corner of Antigravity's input-box rim (read-only CGWindowListCopyWindowInfo;
//   zero injection), strolling strictly inside input-box left/right bounds and auto-returning home.
// - Supports all 39 48x44 v3 animations: startup cloud-riding entrance (original pixel tween), one-shot
//   pull-out/stow laptop, multi-session 3-ball juggling (2+ active sessions), 0.3s context-cleanup broom
//   or headphones transitions, idle headphones chill, and aligned soft-pastel pixel status chip.
import AppKit
import CoreGraphics
import Foundation

final class ClawdPetController: NSObject {
    let window: NSWindow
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

    var animPhase = "cloud_ride"
    var nextPhase = "idle"
    var frameIdx = 0
    var typingCycles = 0
    var cloudProgress: CGFloat = 0.0
    var cloudActive = true
    var spinIdx = 0
    var serverSocket: Int32 = -1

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
            let sideW: CGFloat = agy.width > 840 ? 250 : 28
            let trackLeft = agy.minX + sideW + 24
            let trackRight = agy.maxX - 36
            let minX = round(trackLeft + 14 - sprLeft - 11 * scale)
            let maxX = max(minX, round(trackRight - 10 - sprLeft - 39 * scale))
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
        let home = computeHomeOrigin()
        if cloudActive {
            let t = min(1.0, cloudProgress)
            let ease = 1.0 - pow(1.0 - t, 3.0)
            let x = (home.x - 120) + 120 * ease
            let y = (home.y + 42) - 42 * ease + sin(t * .pi * 2.5) * (1.0 - t) * 7.0
            window.setFrameOrigin(NSPoint(x: round(x), y: round(y)))
            return
        }
        window.setFrameOrigin(home)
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
            "enter_juggle", "juggle", "exit_juggle"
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
        let root = NSView(frame: NSRect(x: 0, y: 0, width: winW, height: winH))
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

        root.addSubview(imageView)
        root.addSubview(chipBg)
        window.contentView = root
        window.orderFrontRegardless()
        positionChip(lift: 0)
    }

    func positionChip(lift: CGFloat) {
        let textW = max(72, min(190, chipLabel.intrinsicContentSize.width + 16))
        let centerX = round(winW * 0.5 - 2.0 * scale) // dead-center on torso x=22!
        let baseY = round(22.0 * scale + 11.0 + lift) // snug 11px above head top!
        chipBg.frame = NSRect(x: round(centerX - textW * 0.5), y: baseY, width: textW, height: 22)
        chipLabel.frame = NSRect(x: 4, y: 2, width: textW - 8, height: 18)
    }

    func startTimers() {
        Timer.scheduledTimer(withTimeInterval: 0.095, repeats: true) { [weak self] _ in
            self?.step()
        }
        Timer.scheduledTimer(withTimeInterval: 0.032, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            if self.cloudActive {
                self.cloudProgress += 0.024
                if self.cloudProgress >= 1.0 {
                    self.cloudActive = false
                    self.animPhase = "cloud_hop"
                    self.nextPhase = "idle"
                    self.frameIdx = 0
                }
            }
            self.syncAnchorToAntigravity()
        }
        Timer.scheduledTimer(withTimeInterval: 0.14, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            self.spinIdx += 1
            let cutoff = Date().addingTimeInterval(-120)
            self.activeSessions = self.activeSessions.filter { $0.value > cutoff }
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
        if cloudActive { return }
        let want = desiredProp()
        if activeProp == want {
            if want == "none" && animPhase != bareAnim() { animPhase = bareAnim(); frameIdx = 0 }
            return
        }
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
        if cloudActive { chipBg.isHidden = true; return }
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

        if animPhase.hasPrefix("exit_") {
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
        } else if animPhase == "cloud_hop" {
            imageView.image = arr[shownIdx]
            frameIdx += 1
            if frameIdx >= arr.count {
                animPhase = "idle"; frameIdx = 0
                reconcileProp(); updateChip()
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
            if frameIdx >= arr.count * 2 && agentState == "ready" {
                agentState = "idle"; animPhase = "idle"; frameIdx = 0; updateChip()
            }
        } else {
            imageView.image = arr[frameIdx % arr.count]
            frameIdx += 1
        }
    }

    func applyState(_ st: String, label: String, sessionId: String) {
        let sid = sessionId.isEmpty ? "default" : sessionId
        if !label.isEmpty { statusLabel = label }
        if st == "compacting" {
            compacting = true; agentState = "compacting"
        } else if st == "running" {
            compacting = false; activeSessions[sid] = Date(); agentState = "running"
        } else {
            compacting = false; activeSessions.removeValue(forKey: sid)
            agentState = activeSessions.isEmpty ? st : "running"
        }
        reconcileProp()
        updateChip()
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
            guard bound == 0, listen(fd, 8) == 0 else { close(fd); return }
            self?.serverSocket = fd
            while true {
                let cfd = accept(fd, nil, nil)
                if cfd < 0 { break }
                var buf = [UInt8](repeating: 0, count: 4096)
                let n = read(cfd, &buf, buf.count)
                let req = n > 0 ? String(bytes: buf[0..<n], encoding: .utf8) ?? "" : ""
                if req.contains("GET /health") {
                    let body = "{\"ok\":true,\"pet\":\"clawd\",\"version\":\"2.0.0\",\"mode\":\"standalone\",\"anchor\":\"input-rim\"}"
                    let resp = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: \(body.utf8.count)\r\n\r\n\(body)"
                    _ = resp.withCString { write(cfd, $0, strlen($0)) }
                } else if req.contains("POST /state") {
                    if let range = req.range(of: "\r\n\r\n") {
                        let jsonStr = String(req[range.upperBound...])
                        if let data = jsonStr.data(using: .utf8),
                           let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
                            let st = (obj["state"] as? String) ?? "idle"
                            let lbl = (obj["label"] as? String) ?? ""
                            let sid = (obj["session_id"] as? String) ?? "default"
                            DispatchQueue.main.async { self?.applyState(st, label: lbl, sessionId: sid) }
                        }
                    }
                    let resp = "HTTP/1.1 200 OK\r\nContent-Length: 11\r\n\r\n{\"ok\":true}"
                    _ = resp.withCString { write(cfd, $0, strlen($0)) }
                } else if req.contains("/quit") {
                    let resp = "HTTP/1.1 200 OK\r\nContent-Length: 11\r\n\r\n{\"ok\":true}"
                    _ = resp.withCString { write(cfd, $0, strlen($0)) }
                    DispatchQueue.main.async { NSApplication.shared.terminate(nil) }
                }
                close(cfd)
            }
        }
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let controller = ClawdPetController()
app.run()
