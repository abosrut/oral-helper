import AppKit
for n in [16,32,128,256,512] {
    for scale in [1,2] {
        let size = n*scale
        let rep = NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:size,pixelsHigh:size,bitsPerSample:8,samplesPerPixel:4,hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:0,bitsPerPixel:0)!
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep:rep)
        let ctx = NSGraphicsContext.current!.cgContext
        ctx.scaleBy(x:CGFloat(size)/1024,y:CGFloat(size)/1024)
        let shape = NSBezierPath(roundedRect:NSRect(x:80,y:80,width:864,height:864),xRadius:198,yRadius:198)
        NSGradient(starting:NSColor(srgbRed:0.028,green:0.19,blue:0.26,alpha:1),ending:NSColor(srgbRed:0.08,green:0.65,blue:0.57,alpha:1))!.draw(in:shape,angle:62)
        let bubble = NSBezierPath(roundedRect:NSRect(x:188,y:300,width:648,height:480),xRadius:180,yRadius:180)
        NSColor.white.setFill();bubble.fill()
        let tail=NSBezierPath()
        tail.move(to:NSPoint(x:340,y:365));tail.line(to:NSPoint(x:306,y:193));tail.line(to:NSPoint(x:540,y:333));tail.close();tail.fill()
        for (i,h) in [94,196,313,156,244,120,70].enumerated() {
            let x = 287 + i*68
            NSColor(srgbRed:0.025,green:0.40,blue:0.41,alpha:1).setFill()
            NSBezierPath(roundedRect:NSRect(x:x,y:540-h/2,width:42,height:h),xRadius:21,yRadius:21).fill()
        }
        let path = "work/Helper.iconset/icon_\(n)x\(n)" + (scale==2 ? "@2x" : "") + ".png"
        try rep.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:path))
    }
}
