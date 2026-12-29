import AppKit
import Carbon.HIToolbox

/// Keeps Google Chat running when its last window is closed with Cmd+W.
/// A Chrome web app quits with its last window, so hide the app instead.
@MainActor
final class CloseShortcut: NSObject {
    private let targetBundleID: String
    private lazy var hotKey = HotKey(keyCode: kVK_ANSI_W, modifiers: cmdKey) { [weak self] in self?.pressed() }

    init(targetBundleID: String) {
        self.targetBundleID = targetBundleID
        super.init()
        NSWorkspace.shared.notificationCenter.addObserver(
            self, selector: #selector(appActivated), name: NSWorkspace.didActivateApplicationNotification, object: nil)
        hotKey.isEnabled = isTarget(NSWorkspace.shared.frontmostApplication)
    }

    @objc private func appActivated(_ notification: Notification) {
        let app = notification.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
        hotKey.isEnabled = isTarget(app)
    }

    private func pressed() {
        guard let app = NSWorkspace.shared.frontmostApplication, isTarget(app) else { return }
        closeWindowOrHide(app)
    }

    private func isTarget(_ app: NSRunningApplication?) -> Bool {
        app?.bundleIdentifier == targetBundleID
    }
}

/// Closes the focused window when the app has another one, and hides the app when it is the last.
@MainActor
func closeWindowOrHide(_ app: NSRunningApplication) {
    let root = AXUIElementCreateApplication(app.processIdentifier)
    if let focused = root.element(kAXFocusedWindowAttribute) {
        let hasOther = root.elements(kAXWindowsAttribute).contains {
            !CFEqual($0, focused) && $0.value(kAXSubroleAttribute) as? String == kAXStandardWindowSubrole
        }
        if hasOther, let button = focused.element(kAXCloseButtonAttribute),
           AXUIElementPerformAction(button, kAXPressAction as CFString) == .success { return }
    }
    app.hide()
}
