// Draws the Snowfall app icon (1024x1024 PNG): swift tools/make_icon.swift out.png
import Cocoa

let size = 1024
let cs = CGColorSpaceCreateDeviceRGB()
let ctx = CGContext(data: nil, width: size, height: size, bitsPerComponent: 8, bytesPerRow: 0,
                    space: cs, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!

// squircle-ish background with night-sky gradient
let rect = CGRect(x: 100, y: 100, width: 824, height: 824)
let bg = CGPath(roundedRect: rect, cornerWidth: 184, cornerHeight: 184, transform: nil)
ctx.saveGState()
ctx.setShadow(offset: CGSize(width: 0, height: -14), blur: 28, color: CGColor(gray: 0, alpha: 0.35))
ctx.addPath(bg); ctx.setFillColor(CGColor(red: 0.1, green: 0.2, blue: 0.4, alpha: 1)); ctx.fillPath()
ctx.restoreGState()
ctx.saveGState()
ctx.addPath(bg); ctx.clip()
let grad = CGGradient(colorsSpace: cs, colors: [
    CGColor(red: 0.04, green: 0.10, blue: 0.28, alpha: 1),
    CGColor(red: 0.18, green: 0.45, blue: 0.80, alpha: 1)] as CFArray, locations: [0, 1])!
ctx.drawLinearGradient(grad, start: CGPoint(x: 512, y: 924), end: CGPoint(x: 512, y: 100), options: [])

// snowdrift at the bottom
let drift = CGMutablePath()
drift.move(to: CGPoint(x: 100, y: 100))
drift.addLine(to: CGPoint(x: 100, y: 230))
drift.addCurve(to: CGPoint(x: 520, y: 215), control1: CGPoint(x: 230, y: 300), control2: CGPoint(x: 380, y: 170))
drift.addCurve(to: CGPoint(x: 924, y: 250), control1: CGPoint(x: 680, y: 260), control2: CGPoint(x: 820, y: 320))
drift.addLine(to: CGPoint(x: 924, y: 100))
drift.closeSubpath()
ctx.addPath(drift); ctx.setFillColor(CGColor(red: 0.96, green: 0.98, blue: 1, alpha: 1)); ctx.fillPath()

// small flakes
ctx.setFillColor(CGColor(gray: 1, alpha: 0.85))
for (x, y, r) in [(230.0, 760.0, 11.0), (800.0, 800.0, 14.0), (170.0, 520.0, 8.0), (850.0, 560.0, 10.0),
                  (330.0, 850.0, 8.0), (700.0, 700.0, 7.0)] {
    ctx.fillEllipse(in: CGRect(x: x - r, y: y - r, width: 2 * r, height: 2 * r))
}

// big snowflake
func snowflake(_ ctx: CGContext, c: CGPoint, R: CGFloat, w: CGFloat) {
    ctx.setLineCap(.round); ctx.setLineWidth(w)
    for k in 0..<6 {
        let a = CGFloat(k) * .pi / 3 + .pi / 2
        let dir = CGPoint(x: cos(a), y: sin(a))
        ctx.move(to: c); ctx.addLine(to: CGPoint(x: c.x + dir.x * R, y: c.y + dir.y * R))
        for (t, l) in [(0.45, 0.30), (0.72, 0.22)] as [(CGFloat, CGFloat)] {
            let p = CGPoint(x: c.x + dir.x * R * t, y: c.y + dir.y * R * t)
            for s in [-1.0, 1.0] {
                let b = a + CGFloat(s) * .pi / 3
                ctx.move(to: p)
                ctx.addLine(to: CGPoint(x: p.x + cos(b) * R * l, y: p.y + sin(b) * R * l))
            }
        }
    }
    ctx.strokePath()
}
ctx.setShadow(offset: CGSize(width: 0, height: -6), blur: 14, color: CGColor(red: 0, green: 0.1, blue: 0.3, alpha: 0.5))
ctx.setStrokeColor(CGColor(gray: 1, alpha: 1))
snowflake(ctx, c: CGPoint(x: 512, y: 560), R: 290, w: 38)
ctx.restoreGState()

let rep = NSBitmapImageRep(cgImage: ctx.makeImage()!)
try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))
