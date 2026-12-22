// MagicBridge for Mac - the icon: two screens joined by an arc. The same drawing as
// windows/App/Glyph.cs and shared/make-icons.swift.
import AppKit

enum Glyph {
    // Draws into a square of side `size`; y grows upwards here.
    static func draw(_ size: CGFloat, _ color: NSColor) {
        color.set()
        for x in [0.08, 0.58] {
            let screen = NSBezierPath(
                roundedRect: NSRect(
                    x: size * x,
                    y: size * 0.22,
                    width: size * 0.34,
                    height: size * 0.26,
                ),
                xRadius: size * 0.05,
                yRadius: size * 0.05,
            )
            screen.lineWidth = size * 0.085
            screen.stroke()
        }

        let arc = NSBezierPath()
        arc.lineWidth = size * 0.085
        arc.lineCapStyle = .round
        arc.move(to: NSPoint(x: size * 0.25, y: size * 0.56))
        arc.curve(
            to: NSPoint(x: size * 0.75, y: size * 0.56),
            controlPoint1: NSPoint(x: size * 0.35, y: size * 0.86),
            controlPoint2: NSPoint(x: size * 0.65, y: size * 0.86),
        )

        arc.stroke()
    }

    // For the menu bar: macOS colours a template image to match light and dark menu bars.
    static var menuBar: NSImage {
        let image = NSImage(size: NSSize(width: 20, height: 20), flipped: false) { _ in
            draw(20, .black)
            return true
        }

        image.isTemplate = true

        return image
    }
}
