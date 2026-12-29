import AppKit
import ApplicationServices
import ServiceManagement

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    /// Google Chat installed as a Chrome web app. Override with:
    /// defaults write com.local.chatbar targetBundleID <bundle id>
    private let targetBundleID = UserDefaults.standard.string(forKey: "targetBundleID")
        ?? "com.google.Chrome.app.pommaclcbfghclhalboakcipcmmndhcj"

    private let reader = DockBadgeReader()
    private var statusItem: NSStatusItem!
    private var timer: Timer?
    private var closeShortcut: CloseShortcut?
    private var state: ChatState?

    func applicationDidFinishLaunching(_ notification: Notification) {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = statusItem.button {
            button.target = self
            button.action = #selector(statusItemClicked)
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }

        requestPermission()
        refresh()
        closeShortcut = CloseShortcut(targetBundleID: targetBundleID)

        let timer = Timer(timeInterval: 2, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refresh() }
        }
        timer.tolerance = 0.5
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    // MARK: - State

    private func refresh() {
        let trusted = AXIsProcessTrusted()
        let chat = NSRunningApplication.runningApplications(withBundleIdentifier: targetBundleID).first
        var reading = BadgeReading.unavailable
        if trusted, let url = chat?.bundleURL { reading = reader.read(appURL: url) }

        let new = nextState(previous: state ?? .offline, trusted: trusted, running: chat != nil, reading: reading)
        guard new != state else { return }
        state = new
        statusItem.button?.image = statusIcon(for: new)
        statusItem.button?.toolTip = tooltip(for: new)
        statusItem.button?.setAccessibilityLabel(tooltip(for: new))
    }

    private func tooltip(for state: ChatState) -> String {
        switch state {
        case .needsPermission: return "Chat Bar: 손쉬운 사용 권한이 필요합니다"
        case .offline: return "Google Chat: 꺼짐"
        case .read: return "Google Chat: 안 읽은 메시지 없음"
        case .unread: return "Google Chat: 안 읽은 메시지 있음"
        }
    }

    // MARK: - Clicks

    @objc private func statusItemClicked() {
        let event = NSApp.currentEvent
        let isSecondary = event?.type == .rightMouseUp || event?.modifierFlags.contains(.control) == true
        if isSecondary || state == .needsPermission { showMenu() } else { openChat() }
    }

    private func showMenu() {
        let menu = NSMenu()
        if state == .needsPermission {
            menu.addItem(item("손쉬운 사용 권한 켜기", #selector(openPermissionSettings)))
            menu.addItem(.separator())
        }
        menu.addItem(item("Google Chat 열기", #selector(openChat)))
        let login = item("로그인 시 자동 실행", #selector(toggleLaunchAtLogin))
        login.state = SMAppService.mainApp.status == .enabled ? .on : .off
        menu.addItem(login)
        menu.addItem(.separator())
        menu.addItem(item("종료", #selector(quit)))

        // A permanently attached menu would swallow left clicks, so attach it only while it is open.
        statusItem.menu = menu
        statusItem.button?.performClick(nil)
        statusItem.menu = nil
    }

    private func item(_ title: String, _ action: Selector) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
        item.target = self
        return item
    }

    @objc private func openChat() {
        guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: targetBundleID) else {
            showAlert("Google Chat 앱을 찾을 수 없습니다", "Chrome에서 chat.google.com을 앱으로 다시 설치해 주세요.")
            return
        }
        // Also reopens the window when Google Chat is running with its window closed or minimized.
        NSWorkspace.shared.openApplication(at: url, configuration: NSWorkspace.OpenConfiguration()) { _, error in
            guard let message = error?.localizedDescription else { return }
            Task { @MainActor in self.showAlert("Google Chat을 열지 못했습니다", message) }
        }
    }

    @objc private func toggleLaunchAtLogin() {
        let service = SMAppService.mainApp
        do {
            if service.status == .enabled { try service.unregister() } else { try service.register() }
        } catch {
            showAlert("자동 실행 설정을 바꾸지 못했습니다", error.localizedDescription)
            return
        }
        if service.status == .requiresApproval { SMAppService.openSystemSettingsLoginItems() }
    }

    @objc private func quit() { NSApp.terminate(nil) }

    // MARK: - Permission

    private func requestPermission() {
        // The value of kAXTrustedCheckOptionPrompt, which Swift 6 rejects as a mutable global.
        _ = AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
    }

    @objc private func openPermissionSettings() {
        requestPermission()
        let pane = "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"
        if let url = URL(string: pane) { NSWorkspace.shared.open(url) }
    }

    private func showAlert(_ title: String, _ message: String) {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = message
        NSApp.activate(ignoringOtherApps: true)
        alert.runModal()
    }
}
