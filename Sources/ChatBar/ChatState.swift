/// What the menu bar icon shows.
enum ChatState {
    case needsPermission, offline, read, unread
}

/// One attempt to read Google Chat's Dock badge.
enum BadgeReading {
    /// The Dock answered. `nil` means it shows no badge.
    case label(String?)
    /// The Dock did not answer, or Google Chat has no Dock item yet.
    case unavailable
}

func nextState(previous: ChatState, trusted: Bool, running: Bool, reading: BadgeReading) -> ChatState {
    guard trusted else { return .needsPermission }
    guard running else { return .offline }
    switch reading {
    case .label(let label):
        return (label ?? "").isEmpty ? .read : .unread
    case .unavailable:
        return previous == .needsPermission ? .offline : previous
    }
}
