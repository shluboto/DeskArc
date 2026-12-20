// Draws the app icon: swift assets/make-icons.swift   (writes MagicBridge.icns and MagicBridge.ico next to this file)
import AppKit
let dir = URL(fileURLWithPath: CommandLine.arguments[0]).deletingLastPathComponent()
func png(_ n: Int) -> Data {
    let r = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: n, pixelsHigh: n, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: r)
    let s = CGFloat(n), box = NSRect(x: s * 0.06, y: s * 0.06, width: s * 0.88, height: s * 0.88)
    NSGradient(starting: NSColor(red: 0.16, green: 0.45, blue: 0.95, alpha: 1), ending: NSColor(red: 0.38, green: 0.22, blue: 0.80, alpha: 1))!.draw(in: NSBezierPath(roundedRect: box, xRadius: s * 0.2, yRadius: s * 0.2), angle: -60)
    let t = NSAttributedString(string: "MB", attributes: [.font: NSFont.systemFont(ofSize: s * 0.38, weight: .bold), .foregroundColor: NSColor.white])
    t.draw(at: NSPoint(x: (s - t.size().width) / 2, y: (s - t.size().height) / 2))
    NSGraphicsContext.restoreGraphicsState()
    return r.representation(using: .png, properties: [:])!
}
func le(_ v: Int, _ n: Int) -> Data { Data((0..<n).map { UInt8(v >> (8 * $0) & 255) }) }
func be(_ v: Int) -> Data { Data((0..<4).map { UInt8(v >> (24 - 8 * $0) & 255) }) }
let sizes = [16, 32, 48, 256], images = sizes.map(png)
var ico = le(0, 2) + le(1, 2) + le(sizes.count, 2), at = 6 + 16 * sizes.count
for (n, d) in zip(sizes, images) { ico += le(n & 255, 1) + le(n & 255, 1) + le(0, 2) + le(1, 2) + le(32, 2) + le(d.count, 4) + le(at, 4); at += d.count }
images.forEach { ico += $0 }
try ico.write(to: dir.appendingPathComponent("MagicBridge.ico"))
var body = Data()
for (type, n) in [("icp4", 16), ("icp5", 32), ("ic07", 128), ("ic08", 256), ("ic09", 512), ("ic10", 1024)] { let d = png(n); body += Data(type.utf8) + be(d.count + 8) + d }
try (Data("icns".utf8) + be(body.count + 8) + body).write(to: dir.appendingPathComponent("MagicBridge.icns"))
