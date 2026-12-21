// Draws reN4's app icon (a 2x5 key grid over four knobs). Usage: swift make-icon.swift <output.iconset>
import AppKit

let output = URL(fileURLWithPath: CommandLine.arguments[1])
try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)

func draw(_ pixels: Int) -> Data {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8,
        samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let s = CGFloat(pixels) / 1024
    func box(_ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ r: CGFloat, _ color: NSColor) {
        color.setFill()
        NSBezierPath(roundedRect: NSRect(x: x * s, y: y * s, width: w * s, height: h * s), xRadius: r * s, yRadius: r * s).fill()
    }
    box(100, 100, 824, 824, 186, NSColor(red: 0.09, green: 0.10, blue: 0.13, alpha: 1))
    let accent = NSColor(red: 0.20, green: 0.78, blue: 0.62, alpha: 1)
    let key = NSColor(white: 0.86, alpha: 1)
    for row in 0..<2 {
        for column in 0..<5 {
            box(176 + CGFloat(column) * 138, row == 0 ? 636 : 498, 120, 120, 28, row == 0 && column == 0 ? accent : key)
        }
    }
    box(176, 380, 672, 72, 24, NSColor(white: 0.32, alpha: 1))
    for knob in 0..<4 {
        box(188 + CGFloat(knob) * 176, 214, 120, 120, 60, key)
    }
    NSGraphicsContext.current?.flushGraphics()
    return rep.representation(using: .png, properties: [:])!
}

for size in [16, 32, 128, 256, 512] {
    try draw(size).write(to: output.appendingPathComponent("icon_\(size)x\(size).png"))
    try draw(size * 2).write(to: output.appendingPathComponent("icon_\(size)x\(size)@2x.png"))
}
