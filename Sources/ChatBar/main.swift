import AppKit

// A menu bar accessory app with no Dock icon.
// NSApplication does not retain its delegate, so this constant keeps it alive.
let appDelegate = MainActor.assumeIsolated { AppDelegate() }
let application = NSApplication.shared
application.delegate = appDelegate
application.setActivationPolicy(.accessory)
application.run()
