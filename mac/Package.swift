// swift-tools-version: 6.0
// The Mac app's logic, its tests, and the test server the Windows tests talk to. The app
// itself is built by the Xcode project (project.yml), from App/ and the same logic files.
import PackageDescription

let package = Package(
    name: "MagicBridge",
    platforms: [.macOS(.v13)],
    targets: [
        .target(
            name: "MagicBridgeCore",
            swiftSettings: [.swiftLanguageMode(.v5)],
        ),
        .executableTarget(
            name: "TestServer",
            dependencies: ["MagicBridgeCore"],
            swiftSettings: [.swiftLanguageMode(.v5)],
        ),
        .testTarget(
            name: "MagicBridgeCoreTests",
            dependencies: ["MagicBridgeCore"],
            swiftSettings: [.swiftLanguageMode(.v5)],
        ),
    ],
)
