// SPDX-License-Identifier: MIT-0
// Minimal native AppKit desktop pet for Google Antigravity (macOS 12+, swiftc).
// Default anchor: tracks visible Antigravity window bounds (read-only CGWindowListCopyWindowInfo)
// and perches along its bottom input-box top rim, falling back gracefully to the screen Dock edge.
import AppKit
import CoreGraphics
import Foundation

final class ClawdPetController: NSObject {
    let window: NSWindow
    let imageView = NSImageView()
    let chipLabel = NSTextField(labelWithString: "")
    var strips: [String: [NSImage]] = [:]
    var scale: CGFloat = 2.0 // compact 72x64 default
    var anchorMode = "input-rim"
    var inputRimBottomOffset: CGFloat = 108.0
    var relX: CGFloat = 0.78
    var agentState = "idle"
    var animPhase = "idle"
    var nextPhase = "idle"
    var frameIdx = 0
    var typingCycles = 0
    var hasLaptopOut = false
    var serverSocket: Int32 = -1

    override init() {
        let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
        let w: CGFloat = 220, h: CGFloat = 140
        let rect = NSRect(x: screen.maxX - w - 40, y: screen.minY, width: w, height: h)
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
                // Convert CG top-left coords to AppKit bottom-left coords
                best = NSRect(x: x, y: primaryH - y - h, width: w, height: h)
            }
        }
        return best
    }

    func syncAnchorToAntigravity() {
        let sw = 36 * scale
        let halfPad = (220 - sw) * 0.5
        if anchorMode == "input-rim", let agy = findAntigravityFrame() {
            let sideW: CGFloat = agy.width > 840 ? 250 : 28
            let minX = agy.minX + sideW + 24 - halfPad
            let maxX = max(minX, agy.maxX - 36 - sw - halfPad)
            let x = round(minX + (maxX - minX) * relX)
            let y = round(agy.minY + inputRimBottomOffset - 2 * scale)
            window.setFrameOrigin(NSPoint(x: x, y: y))
            return
        }
        if let screen = NSScreen.main?.visibleFrame {
            window.setFrameOrigin(NSPoint(x: round(screen.maxX - 220 - 40), y: round(screen.minY)))
        }
    }

    func loadStrips() {
        let exeUrl = URL(fileURLWithPath: CommandLine.arguments[0]).deletingLastPathComponent()
        let assets = exeUrl.deletingLastPathComponent().appendingPathComponent("assets")
        let names = ["idle", "enter_laptop", "typing", "typing_blink", "exit_laptop", "wave", "jump", "ready", "walk_right", "walk_left", "waiting", "blocked", "lurk", "snooze", "stretch", "look16"]
        for name in names {
            let url = assets.appendingPathComponent("\(name).png")
            guard let img = NSImage(contentsOf: url), let cg = img.cgImage(forProposedRect: nil, context: nil, hints: nil) else { continue }
            let fw = 144, fh = 128
            let count = max(1, cg.width / fw)
            var arr: [NSImage] = []
            for i in 0..<count {
                if let crop = cg.cropping(to: CGRect(x: i * fw, y: 0, width: fw, height: min(fh, cg.height))) {
                    arr.append(NSImage(cgImage: crop, size: NSSize(width: 36 * scale, height: 32 * scale)))
                }
            }
            strips[name] = arr
        }
    }

    func setupViews() {
        let root = NSView(frame: NSRect(x: 0, y: 0, width: 220, height: 140))
        let sw = 36 * scale, sh = 32 * scale
        imageView.frame = NSRect(x: (220 - sw) / 2, y: 0, width: sw, height: sh)
        imageView.imageScaling = .scaleAxesIndependently
        chipLabel.frame = NSRect(x: 10, y: sh + 6, width: 200, height: 22)
        chipLabel.alignment = .center
        chipLabel.font = NSFont.monospacedSystemFont(ofSize: 11, weight: .medium)
        chipLabel.textColor = NSColor(calibratedRed: 0.85, green: 0.46, blue: 0.34, alpha: 1.0)
        chipLabel.isHidden = true
        root.addSubview(imageView)
        root.addSubview(chipLabel)
        window.contentView = root
        window.orderFrontRegardless()
    }

    func startTimers() {
        Timer.scheduledTimer(withTimeInterval: 0.10, repeats: true) { [weak self] _ in
            self?.step()
        }
        Timer.scheduledTimer(withTimeInterval: 0.15, repeats: true) { [weak self] _ in
            self?.syncAnchorToAntigravity()
        }
    }

    func step() {
        let arr = strips[animPhase] ?? strips["idle"] ?? []
        guard !arr.isEmpty else { return }
        if animPhase == "enter_laptop" {
            imageView.image = arr[min(frameIdx, arr.count - 1)]
            frameIdx += 1
            if frameIdx >= arr.count { animPhase = "typing"; frameIdx = 0; typingCycles = 0 }
        } else if animPhase == "exit_laptop" {
            imageView.image = arr[min(frameIdx, arr.count - 1)]
            frameIdx += 1
            if frameIdx >= arr.count { animPhase = nextPhase; frameIdx = 0 }
        } else if animPhase == "typing" {
            let idx = frameIdx % arr.count
            if idx == 0 && frameIdx > 0 { typingCycles += 1 }
            if typingCycles > 0 && typingCycles % 3 == 0 && idx == 4, let blk = strips["typing_blink"]?.first {
                imageView.image = blk
            } else {
                imageView.image = arr[idx]
            }
            frameIdx += 1
        } else {
            imageView.image = arr[frameIdx % arr.count]
            frameIdx += 1
        }
    }

    func applyState(_ st: String, label: String) {
        let wasOut = hasLaptopOut
        agentState = st
        if st == "running" {
            if !hasLaptopOut { animPhase = "enter_laptop"; frameIdx = 0; hasLaptopOut = true }
            chipLabel.stringValue = "✶ " + (label.isEmpty ? "Clauding…" : label)
            chipLabel.isHidden = false
        } else {
            let target = (st == "needs_input") ? "waiting" : st
            if wasOut { animPhase = "exit_laptop"; nextPhase = target; frameIdx = 0; hasLaptopOut = false }
            else { animPhase = target; frameIdx = 0 }
            chipLabel.isHidden = (st == "idle")
            if st == "ready" { chipLabel.stringValue = "✓ Done" }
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
            guard bound == 0, listen(fd, 8) == 0 else { close(fd); return }
            self?.serverSocket = fd
            while true {
                let cfd = accept(fd, nil, nil)
                if cfd < 0 { break }
                var buf = [UInt8](repeating: 0, count: 4096)
                let n = read(cfd, &buf, buf.count)
                let req = n > 0 ? String(bytes: buf[0..<n], encoding: .utf8) ?? "" : ""
                if req.contains("GET /health") {
                    let body = "{\"ok\":true,\"pet\":\"clawd\",\"mode\":\"standalone\",\"anchor\":\"input-rim\"}"
                    let resp = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: \(body.utf8.count)\r\n\r\n\(body)"
                    _ = resp.withCString { write(cfd, $0, strlen($0)) }
                } else if req.contains("POST /state") {
                    if let range = req.range(of: "\r\n\r\n") {
                        let jsonStr = String(req[range.upperBound...])
                        if let data = jsonStr.data(using: .utf8),
                           let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
                            let st = (obj["state"] as? String) ?? "idle"
                            let lbl = (obj["label"] as? String) ?? ""
                            DispatchQueue.main.async { self?.applyState(st, label: lbl) }
                        }
                    }
                    let resp = "HTTP/1.1 200 OK\r\nContent-Length: 11\r\n\r\n{\"ok\":true}"
                    _ = resp.withCString { write(cfd, $0, strlen($0)) }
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
