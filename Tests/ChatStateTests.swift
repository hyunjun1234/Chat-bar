import AppKit

var failures = 0
func expect(_ actual: ChatState, _ expected: ChatState, _ name: String) {
    if actual == expected { print("ok    \(name)") } else {
        failures += 1
        print("FAIL  \(name): expected \(expected), got \(actual)")
    }
}

@main
struct ChatStateTests {
    static func main() {
        // No permission must never look like "no unread messages".
        expect(nextState(previous: .read, trusted: false, running: true, reading: .unavailable), .needsPermission, "no permission")
        expect(nextState(previous: .unread, trusted: false, running: false, reading: .unavailable), .needsPermission, "no permission, chat closed")

        expect(nextState(previous: .needsPermission, trusted: true, running: true, reading: .label(nil)), .read, "permission just granted")
        expect(nextState(previous: .unread, trusted: true, running: true, reading: .label(nil)), .read, "badge cleared")
        expect(nextState(previous: .unread, trusted: true, running: true, reading: .label("")), .read, "empty badge")
        expect(nextState(previous: .read, trusted: true, running: true, reading: .label("3")), .unread, "count badge")
        expect(nextState(previous: .read, trusted: true, running: true, reading: .label("99+")), .unread, "capped count badge")
        expect(nextState(previous: .read, trusted: true, running: true, reading: .label("•")), .unread, "dot badge without a count")

        // Chat closed wins over whatever the Dock said last.
        expect(nextState(previous: .unread, trusted: true, running: false, reading: .unavailable), .offline, "closed while unread")
        expect(nextState(previous: .unread, trusted: true, running: false, reading: .label("3")), .offline, "closed, stale badge")

        // A failed read (Dock restarting) keeps what was shown.
        expect(nextState(previous: .unread, trusted: true, running: true, reading: .unavailable), .unread, "failed read keeps unread")
        expect(nextState(previous: .read, trusted: true, running: true, reading: .unavailable), .read, "failed read keeps read")
        expect(nextState(previous: .offline, trusted: true, running: true, reading: .unavailable), .offline, "chat starting, not in Dock yet")
        expect(nextState(previous: .needsPermission, trusted: true, running: true, reading: .unavailable), .offline, "permission granted but read failed")

        iconTests()
        if failures > 0 { print("\(failures) failed"); exit(1) }
        print("all passed")
    }

    /// The four icons must be distinguishable; with a path argument, also writes them out enlarged.
    static func iconTests() {
        let states: [ChatState] = [.needsPermission, .offline, .read, .unread]
        let bitmaps = states.map { bitmap(statusIcon(for: $0), scale: 2) }
        for i in states.indices {
            for j in states.indices where j > i {
                let same = bitmaps[i].tiffRepresentation == bitmaps[j].tiffRepresentation
                if same { failures += 1 }
                print("\(same ? "FAIL " : "ok   ") icon \(states[i]) differs from \(states[j])")
            }
        }
        if CommandLine.arguments.count > 1 {
            let dir = URL(fileURLWithPath: CommandLine.arguments[1])
            for state in states {
                let png = bitmap(statusIcon(for: state), scale: 12).representation(using: .png, properties: [:])!
                try! png.write(to: dir.appendingPathComponent("\(state).png"))
            }
        }
    }

    static func bitmap(_ image: NSImage, scale: Int) -> NSBitmapImageRep {
        let rep = NSBitmapImageRep(
            bitmapDataPlanes: nil, pixelsWide: Int(image.size.width) * scale, pixelsHigh: Int(image.size.height) * scale,
            bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
            colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        rep.size = image.size
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        image.draw(in: NSRect(origin: .zero, size: image.size))
        NSGraphicsContext.restoreGraphicsState()
        return rep
    }
}
