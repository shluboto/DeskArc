// Draws the app icons into assets/:   xcrun swiftc -o /tmp/icons assets/make-icons.swift mac/Glyph.swift && /tmp/icons
import AppKit
let dir = URL(fileURLWithPath: "assets")
func png(_ n: Int, tile: Bool) -> Data {
    let r = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: n, pixelsHigh: n, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: r)
    let s = CGFloat(n), inset = tile ? s * 0.1 : s * 0.06, box = NSRect(x: inset, y: inset, width: s - 2 * inset, height: s - 2 * inset)
    NSGradient(starting: NSColor(red: 0.16, green: 0.45, blue: 0.95, alpha: 1), ending: NSColor(red: 0.38, green: 0.22, blue: 0.80, alpha: 1))!
        .draw(in: NSBezierPath(roundedRect: box, xRadius: box.width * 0.225, yRadius: box.width * 0.225), angle: -60)
    NSGraphicsContext.current?.cgContext.translateBy(x: box.minX + box.width * 0.14, y: box.minY + box.width * 0.12); Glyph.draw(box.width * 0.72, .white)
    NSGraphicsContext.restoreGraphicsState()
    return r.representation(using: .png, properties: [:])!
}
func le(_ v: Int, _ n: Int) -> Data { Data((0..<n).map { UInt8(v >> (8 * $0) & 255) }) }
func be(_ v: Int) -> Data { Data((0..<4).map { UInt8(v >> (24 - 8 * $0) & 255) }) }
let sizes = [16, 32, 48, 256], images = sizes.map { png($0, tile: false) }
var ico = le(0, 2) + le(1, 2) + le(sizes.count, 2), at = 6 + 16 * sizes.count
for (n, d) in zip(sizes, images) { ico += le(n & 255, 1) + le(n & 255, 1) + le(0, 2) + le(1, 2) + le(32, 2) + le(d.count, 4) + le(at, 4); at += d.count }
images.forEach { ico += $0 }
try! ico.write(to: dir.appendingPathComponent("MagicBridge.ico"))
var body = Data()
for (type, n) in [("icp4", 16), ("icp5", 32), ("ic07", 128), ("ic08", 256), ("ic09", 512), ("ic10", 1024)] { let d = png(n, tile: true); body += Data(type.utf8) + be(d.count + 8) + d }
try! (Data("icns".utf8) + be(body.count + 8) + body).write(to: dir.appendingPathComponent("MagicBridge.icns"))
print("icons written")
