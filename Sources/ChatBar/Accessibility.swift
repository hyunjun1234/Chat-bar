import ApplicationServices

extension AXUIElement {
    func value(_ attribute: String) -> CFTypeRef? {
        // A hung app must not freeze Chat Bar for the default 6 seconds.
        AXUIElementSetMessagingTimeout(self, 0.5)
        var value: CFTypeRef?
        return AXUIElementCopyAttributeValue(self, attribute as CFString, &value) == .success ? value : nil
    }

    func elements(_ attribute: String) -> [AXUIElement] {
        value(attribute) as? [AXUIElement] ?? []
    }

    func element(_ attribute: String) -> AXUIElement? {
        guard let value = value(attribute), CFGetTypeID(value) == AXUIElementGetTypeID() else { return nil }
        return (value as! AXUIElement)
    }
}
