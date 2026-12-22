// MagicBridge for Mac - the icon: two screens joined by an arc. The same drawing as
// src/Glyph.cs and assets/make-icons.swift.
import AppKit

enum Glyph {
    // Draws into a square of side s; y grows upwards here.
    static func draw(_ s: CGFloat, _ c: NSColor) {
        c.set()
        for x in [0.08, 0.58] {
            let r = NSBezierPath(
                roundedRect: NSRect(x: s * x, y: s * 0.22, width: s * 0.34, height: s * 0.26),
                xRadius: s * 0.05,
                yRadius: s * 0.05)
            r.lineWidth = s * 0.085
            r.stroke()
        }
        let a = NSBezierPath()
        a.lineWidth = s * 0.085
        a.lineCapStyle = .round
        a.move(to: NSPoint(x: s * 0.25, y: s * 0.56))
        a.curve(
            to: NSPoint(x: s * 0.75, y: s * 0.56),
            controlPoint1: NSPoint(x: s * 0.35, y: s * 0.86),
            controlPoint2: NSPoint(x: s * 0.65, y: s * 0.86))
        a.stroke()
    }

    // For the menu bar: macOS colours a template image to match light and dark menu bars.
    static var menuBar: NSImage {
        let i = NSImage(size: NSSize(width: 20, height: 20), flipped: false) { _ in
            draw(20, .black)
            return true
        }
        i.isTemplate = true
        return i
    }
}
