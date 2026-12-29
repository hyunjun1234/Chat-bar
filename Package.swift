// swift-tools-version:5.10
import PackageDescription

let package = Package(
    name: "ChatBar",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "ChatBar", path: "Sources/ChatBar")
    ]
)
