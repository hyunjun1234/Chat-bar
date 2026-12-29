import Carbon.HIToolbox

/// Runs an action for one key combination while enabled. macOS reports only that combination,
/// so no other key is seen and no permission is needed. Lives as long as the app.
@MainActor
final class HotKey {
    private let keyCode: UInt32
    private let modifiers: UInt32
    private let action: () -> Void
    private var registration: EventHotKeyRef?

    init(keyCode: Int, modifiers: Int, action: @escaping () -> Void) {
        self.keyCode = UInt32(keyCode)
        self.modifiers = UInt32(modifiers)
        self.action = action

        // Act on release: if the key were still down when the next app comes forward,
        // its key repeat would reach that app.
        var released = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyReleased))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, context in
            guard let context else { return OSStatus(eventNotHandledErr) }
            MainActor.assumeIsolated {
                Unmanaged<HotKey>.fromOpaque(context).takeUnretainedValue().action()
            }
            return noErr
        }, 1, &released, Unmanaged.passUnretained(self).toOpaque(), nil)
    }

    var isEnabled: Bool {
        get { registration != nil }
        set {
            guard newValue != isEnabled else { return }
            if let registration {
                UnregisterEventHotKey(registration)
                self.registration = nil
            } else {
                let id = EventHotKeyID(signature: OSType(0x4348_4254), id: 1)  // "CHBT"
                RegisterEventHotKey(keyCode, modifiers, id, GetApplicationEventTarget(), 0, &registration)
            }
        }
    }
}
