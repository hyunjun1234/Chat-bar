// Draws AppIcon.icns, windows/ChatBar/ChatBar.ico and the README images. Run from the repository root:
//   swiftc Sources/ChatBar/ChatState.swift Sources/ChatBar/StatusIcon.swift Tools/make-images.swift -o .build/make-images && .build/make-images
import AppKit

@main
struct MakeImages {
    static func main() throws {
        let iconset = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("ChatBar-\(getpid()).iconset")
        try FileManager.default.createDirectory(at: iconset, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: iconset) }
        for size in [16, 32, 128, 256, 512] {
            for scale in [1, 2] {
                let name = "icon_\(size)x\(size)\(scale == 2 ? "@2x" : "").png"
                try write(size * scale, size * scale, to: iconset.appendingPathComponent(name)) { appIcon(side: CGFloat(size * scale)) }
            }
        }
        let iconutil = try Process.run(URL(fileURLWithPath: "/usr/bin/iconutil"),
                                       arguments: ["-c", "icns", iconset.path, "-o", "AppIcon.icns"])
        iconutil.waitUntilExit()

        try ico(sizes: [16, 20, 24, 32, 40, 48, 64, 256]).write(to: URL(fileURLWithPath: "windows/ChatBar/ChatBar.ico"))

        try write(256, 256, to: URL(fileURLWithPath: "images/icon.png")) { appIcon(side: 256) }
        let states: [(ChatState, String)] = [(.read, "read"), (.unread, "unread"), (.offline, "offline"), (.needsPermission, "permission")]
        for (state, name) in states {
            try write(72, 72, to: URL(fileURLWithPath: "images/\(name).png")) {
                statusIcon(for: state).draw(in: NSRect(x: 0, y: 0, width: 72, height: 72))
            }
        }
        try write(1400, 300, to: URL(fileURLWithPath: "images/menubar.png")) { menuBar(width: 1400, height: 300) }
    }

    static func appIcon(side: CGFloat) {
        let unit = side / 1024
        let transform = NSAffineTransform()
        transform.scale(by: unit)
        transform.concat()

        let plate = NSBezierPath(roundedRect: NSRect(x: 100, y: 100, width: 824, height: 824), xRadius: 185, yRadius: 185)
        NSGradient(starting: NSColor(srgbRed: 0.05, green: 0.52, blue: 0.26, alpha: 1),
                   ending: NSColor(srgbRed: 0.16, green: 0.74, blue: 0.42, alpha: 1))!.draw(in: plate, angle: 90)

        NSColor.white.setFill()
        NSBezierPath(roundedRect: NSRect(x: 262, y: 372, width: 500, height: 390), xRadius: 120, yRadius: 120).fill()
        let tail = NSBezierPath()
        tail.move(to: NSPoint(x: 350, y: 400))
        tail.line(to: NSPoint(x: 350, y: 262))
        tail.line(to: NSPoint(x: 510, y: 400))
        tail.close()
        tail.fill()

        let green = NSColor(srgbRed: 0.09, green: 0.62, blue: 0.33, alpha: 1)
        green.setFill()
        NSBezierPath(roundedRect: NSRect(x: 366, y: 606, width: 292, height: 50), xRadius: 25, yRadius: 25).fill()
        NSBezierPath(roundedRect: NSRect(x: 366, y: 492, width: 190, height: 50), xRadius: 25, yRadius: 25).fill()

        let dot = NSRect(x: 590, y: 262, width: 230, height: 230)
        NSBezierPath(ovalIn: dot.insetBy(dx: -30, dy: -30)).fill()
        NSColor(srgbRed: 0.92, green: 0.18, blue: 0.14, alpha: 1).setFill()
        NSBezierPath(ovalIn: dot).fill()
    }

    /// The right end of a menu bar, enlarged, with the unread icon in it.
    static func menuBar(width: CGFloat, height: CGFloat) {
        let frame = NSRect(x: 0, y: 0, width: width, height: height)
        NSBezierPath(roundedRect: frame, xRadius: 28, yRadius: 28).addClip()
        NSGradient(starting: NSColor(srgbRed: 0.36, green: 0.55, blue: 0.78, alpha: 1),
                   ending: NSColor(srgbRed: 0.70, green: 0.82, blue: 0.90, alpha: 1))!.draw(in: frame, angle: 60)
        let bar = NSRect(x: 0, y: height - 120, width: width, height: 120)
        NSColor(white: 1, alpha: 0.72).setFill()
        bar.fill()

        let ink = NSColor(white: 0.12, alpha: 1)
        let clock = NSAttributedString(string: "12월 29일 (화) 오후 9:41", attributes: [
            .font: NSFont.systemFont(ofSize: 50, weight: .medium), .foregroundColor: ink])
        var x = width - 44 - clock.size().width
        clock.draw(at: NSPoint(x: x, y: bar.midY - clock.size().height / 2))
        for name in ["magnifyingglass", "battery.75percent", "wifi"] {
            let style = NSImage.SymbolConfiguration(pointSize: 48, weight: .medium).applying(.init(paletteColors: [ink]))
            guard let symbol = NSImage(systemSymbolName: name, accessibilityDescription: nil)?.withSymbolConfiguration(style) else { continue }
            x -= symbol.size.width + 42
            symbol.draw(in: NSRect(x: x, y: bar.midY - symbol.size.height / 2, width: symbol.size.width, height: symbol.size.height))
        }
        x -= 66 + 42
        statusIcon(for: .unread).draw(in: NSRect(x: x, y: bar.midY - 33, width: 66, height: 66))
    }

    /// A Windows icon file: bitmaps for the small sizes, which .NET cannot read as PNG, and a PNG for 256.
    static func ico(sizes: [Int]) -> Data {
        func little<T: FixedWidthInteger>(_ value: T) -> Data { withUnsafeBytes(of: value.littleEndian) { Data($0) } }
        var directory = little(UInt16(0)) + little(UInt16(1)) + little(UInt16(sizes.count))
        var images = Data()
        for size in sizes {
            // The macOS icon has a wide margin. Windows icons fill their square.
            let rep = render(size, size) {
                let zoom = NSAffineTransform()
                zoom.scale(by: 1024 / 840)
                zoom.translateX(by: -92 * CGFloat(size) / 1024, yBy: -92 * CGFloat(size) / 1024)
                zoom.concat()
                appIcon(side: CGFloat(size))
            }
            var image = Data()
            if size == 256 {
                image = rep.representation(using: .png, properties: [:])!
            } else {
                image += little(UInt32(40)) + little(Int32(size)) + little(Int32(size * 2)) + little(UInt16(1)) + little(UInt16(32))
                image += Data(count: 24)
                for y in (0..<size).reversed() {
                    for x in 0..<size {
                        let pixel = rep.bitmapData! + y * rep.bytesPerRow + x * 4
                        let alpha = Int(pixel[3])
                        let plain = (0..<3).map { alpha == 0 ? 0 : UInt8(min(255, Int(pixel[$0]) * 255 / alpha)) }
                        image += [plain[2], plain[1], plain[0], pixel[3]]
                    }
                }
                image += Data(count: (size + 31) / 32 * 4 * size)
            }
            let side = UInt8(size % 256)
            directory += [side, side, 0, 0] + little(UInt16(1)) + little(UInt16(32))
            directory += little(UInt32(image.count)) + little(UInt32(6 + 16 * sizes.count + images.count))
            images += image
        }
        return directory + images
    }

    static func write(_ width: Int, _ height: Int, to url: URL, draw: () -> Void) throws {
        try render(width, height, draw: draw).representation(using: .png, properties: [:])!.write(to: url)
    }

    static func render(_ width: Int, _ height: Int, draw: () -> Void) -> NSBitmapImageRep {
        let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: width, pixelsHigh: height, bitsPerSample: 8,
                                   samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                   colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        draw()
        NSGraphicsContext.restoreGraphicsState()
        return rep
    }
}
