import AppKit

/// Speech bubble for the menu bar, laid out like Dooray's icon: colored when running,
/// gray when not, with a red dot at the bottom right for unread messages.
func statusIcon(for state: ChatState) -> NSImage {
    let image = NSImage(size: NSSize(width: 18, height: 18), flipped: false) { _ in
        let isActive = state == .read || state == .unread
        let bubbleColor = isActive
            ? NSColor(srgbRed: 0.07, green: 0.62, blue: 0.31, alpha: 1)
            : NSColor(srgbRed: 0.60, green: 0.63, blue: 0.67, alpha: 1)

        bubbleColor.setFill()
        NSBezierPath(roundedRect: NSRect(x: 1, y: 4, width: 16, height: 13), xRadius: 4, yRadius: 4).fill()
        let tail = NSBezierPath()
        tail.move(to: NSPoint(x: 4, y: 5))
        tail.line(to: NSPoint(x: 4, y: 0.8))
        tail.line(to: NSPoint(x: 9, y: 5))
        tail.close()
        tail.fill()

        NSColor.white.setFill()
        if state == .needsPermission {
            NSBezierPath(roundedRect: NSRect(x: 8, y: 9.2, width: 2, height: 5.3), xRadius: 1, yRadius: 1).fill()
            NSBezierPath(ovalIn: NSRect(x: 7.9, y: 6.2, width: 2.2, height: 2.2)).fill()
        } else {
            NSBezierPath(roundedRect: NSRect(x: 4.5, y: 11.6, width: 9, height: 1.7), xRadius: 0.85, yRadius: 0.85).fill()
            NSBezierPath(roundedRect: NSRect(x: 4.5, y: 8, width: 6, height: 1.7), xRadius: 0.85, yRadius: 0.85).fill()
        }

        if state == .unread {
            let dot = NSRect(x: 9.5, y: 0.5, width: 8, height: 8)
            // Clear a ring around the dot so it stands apart from the bubble.
            NSGraphicsContext.current?.compositingOperation = .clear
            NSBezierPath(ovalIn: dot.insetBy(dx: -1, dy: -1)).fill()
            NSGraphicsContext.current?.compositingOperation = .sourceOver
            NSColor(srgbRed: 0.90, green: 0.15, blue: 0.12, alpha: 1).setFill()
            NSBezierPath(ovalIn: dot).fill()
        }
        return true
    }
    image.isTemplate = false
    return image
}
