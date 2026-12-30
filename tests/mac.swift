// Reads and drives the windows of the app, for the macOS tests.
import AppKit

let args = CommandLine.arguments
func send(_ type: CGEventType, _ p: CGPoint, _ button: CGMouseButton) {
    let e = CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: p, mouseButton: button)!
    e.flags = [] // or else it keeps the control key of an earlier click
    e.post(tap: .cghidEventTap)
    usleep(60_000)
}
switch args[1] {
case "screen": // width, height, and the height that the camera takes
    let s = NSScreen.screens[0]
    print(Int(s.frame.width), Int(s.frame.height), Int(s.safeAreaInsets.top))
case "screens":
    for s in NSScreen.screens { print(s.frame) }
case "windows": // of this app, or of the one given: x y width height, from the top left corner
    for w in CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as! [[String: Any]] where w["kCGWindowOwnerName"] as? String == (args.count > 2 ? args[2] : "TaskbarStats") {
        let b = CGRect(dictionaryRepresentation: w["kCGWindowBounds"] as! CFDictionary)!
        if b.width > 50 && w["kCGWindowAlpha"] as! Double > 0 { print(Int(b.minX), Int(b.minY), Int(b.width), Int(b.height)) }
    }
case "front": // the app that has the focus
    print(NSWorkspace.shared.frontmostApplication?.localizedName ?? "none")
case "controlclick":
    let p = CGPoint(x: Double(args[2])!, y: Double(args[3])!)
    for type in [CGEventType.leftMouseDown, .leftMouseUp] {
        let e = CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: p, mouseButton: .left)!
        e.flags = .maskControl
        e.post(tap: .cghidEventTap)
        usleep(60_000)
    }
case "click", "rightclick":
    let p = CGPoint(x: Double(args[2])!, y: Double(args[3])!), right = args[1] == "rightclick"
    send(.mouseMoved, p, .left)
    send(right ? .rightMouseDown : .leftMouseDown, p, right ? .right : .left)
    send(right ? .rightMouseUp : .leftMouseUp, p, right ? .right : .left)
case "move":
    send(.mouseMoved, CGPoint(x: Double(args[2])!, y: Double(args[3])!), .left)
case "down": // the arrow, enough times for the end of a panel
    for i in 0..<30 {
        CGEvent(keyboardEventSource: nil, virtualKey: 125, keyDown: i % 2 == 0)!.post(tap: .cghidEventTap)
        usleep(30_000)
    }
case "escape", "fullscreen": // the second is control + command + F
    for down in [true, false] {
        let e = CGEvent(keyboardEventSource: nil, virtualKey: args[1] == "escape" ? 53 : 3, keyDown: down)!
        if args[1] == "fullscreen" { e.flags = [.maskControl, .maskCommand] }
        e.post(tap: .cghidEventTap)
        usleep(60_000)
    }
case "top": // brings the mouse to the top of the screen, slowly, which calls the menu bar in full screen
    for y in stride(from: 60.0, through: 0, by: -3) { send(.mouseMoved, CGPoint(x: Double(args[2])!, y: y), .left) }
default: exit(2)
}
