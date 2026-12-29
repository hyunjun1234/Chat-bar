import AppKit
import ApplicationServices

/// Reads the badge text the Dock shows on an app's icon. Needs the Accessibility permission.
final class DockBadgeReader {
    private var cached: (item: AXUIElement, appURL: URL)?

    func read(appURL: URL) -> BadgeReading {
        if let cached, cached.appURL == appURL, let reading = badge(of: cached.item, appURL: appURL) {
            return reading
        }
        cached = nil
        guard let item = findItem(appURL: appURL) else { return .unavailable }
        cached = (item, appURL)
        return badge(of: item, appURL: appURL) ?? .unavailable
    }

    /// `nil` when the item is gone or now belongs to another app.
    private func badge(of item: AXUIElement, appURL: URL) -> BadgeReading? {
        guard isItem(item, for: appURL) else { return nil }
        var value: CFTypeRef?
        switch AXUIElementCopyAttributeValue(item, "AXStatusLabel" as CFString, &value) {
        case .success: return .label(value as? String)
        case .noValue, .attributeUnsupported: return .label(nil)
        default: return nil
        }
    }

    private func findItem(appURL: URL) -> AXUIElement? {
        guard let dock = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.dock").first
        else { return nil }
        let root = AXUIElementCreateApplication(dock.processIdentifier)
        for list in children(of: root) {
            for item in children(of: list) where isItem(item, for: appURL) { return item }
        }
        return nil
    }

    private func isItem(_ item: AXUIElement, for appURL: URL) -> Bool {
        guard let url = attribute("AXURL", of: item) as? URL else { return false }
        return url.standardizedFileURL.path == appURL.standardizedFileURL.path
    }

    private func children(of element: AXUIElement) -> [AXUIElement] {
        attribute(kAXChildrenAttribute, of: element) as? [AXUIElement] ?? []
    }

    private func attribute(_ name: String, of element: AXUIElement) -> CFTypeRef? {
        // A hung Dock must not freeze the menu bar icon for the default 6 seconds.
        AXUIElementSetMessagingTimeout(element, 0.5)
        var value: CFTypeRef?
        return AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success ? value : nil
    }
}
