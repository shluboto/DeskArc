// Draws the app icons into shared/. Swift runs top-level code only from a main.swift:
//   cp shared/make-icons.swift /tmp/main.swift
//   xcrun swiftc -o /tmp/icons /tmp/main.swift mac/App/Glyph.swift && /tmp/icons
import AppKit

let folder = URL(fileURLWithPath: "shared")

// One icon of side `size` as PNG. A tile (macOS) leaves a wider margin than a Windows icon.
func png(_ size: Int, tile: Bool) -> Data {
    let bitmap = NSBitmapImageRep(
        bitmapDataPlanes: nil,
        pixelsWide: size,
        pixelsHigh: size,
        bitsPerSample: 8,
        samplesPerPixel: 4,
        hasAlpha: true,
        isPlanar: false,
        colorSpaceName: .deviceRGB,
        bytesPerRow: 0,
        bitsPerPixel: 0,
    )!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
    let side = CGFloat(size)
    let inset = tile ? side * 0.1 : side * 0.06
    let box = NSRect(x: inset, y: inset, width: side - 2 * inset, height: side - 2 * inset)
    let gradient = NSGradient(
        starting: NSColor(red: 0.16, green: 0.45, blue: 0.95, alpha: 1),
        ending: NSColor(red: 0.38, green: 0.22, blue: 0.80, alpha: 1),
    )!
    let background = NSBezierPath(
        roundedRect: box,
        xRadius: box.width * 0.225,
        yRadius: box.width * 0.225,
    )
    gradient.draw(in: background, angle: -60)
    NSGraphicsContext.current?.cgContext.translateBy(
        x: box.minX + box.width * 0.14,
        y: box.minY + box.width * 0.12,
    )
    Glyph.draw(box.width * 0.72, .white)
    NSGraphicsContext.restoreGraphicsState()

    return bitmap.representation(using: .png, properties: [:])!
}

func littleEndian(_ value: Int, _ count: Int) -> Data {
    Data((0..<count).map { index in UInt8(value >> (8 * index) & 255) })
}

func bigEndian(_ value: Int) -> Data {
    Data((0..<4).map { index in UInt8(value >> (24 - 8 * index) & 255) })
}

// Windows: an .ico header, one directory entry per size, then the PNGs.
let sizes = [16, 32, 48, 256]
let images = sizes.map { size in png(size, tile: false) }
var ico = littleEndian(0, 2) + littleEndian(1, 2) + littleEndian(sizes.count, 2)
var offset = 6 + 16 * sizes.count
for (size, image) in zip(sizes, images) {
    ico += littleEndian(size & 255, 1)
        + littleEndian(size & 255, 1)
        + littleEndian(0, 2)
        + littleEndian(1, 2)
        + littleEndian(32, 2)
        + littleEndian(image.count, 4)
        + littleEndian(offset, 4)
    offset += image.count
}

for image in images {
    ico += image
}

try ico.write(to: folder.appendingPathComponent("MagicBridge.ico"))

// macOS: an .icns of typed PNG chunks.
var body = Data()
let types = [
    ("icp4", 16), ("icp5", 32), ("ic07", 128), ("ic08", 256), ("ic09", 512), ("ic10", 1024),
]
for (type, size) in types {
    let image = png(size, tile: true)
    body += Data(type.utf8) + bigEndian(image.count + 8) + image
}

let icns = Data("icns".utf8) + bigEndian(body.count + 8) + body
try icns.write(to: folder.appendingPathComponent("MagicBridge.icns"))

print("icons written")
