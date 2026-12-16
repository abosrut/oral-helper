import SwiftUI
import AppKit
import Carbon

class Overlay:NSPanel {
    override var canBecomeKey:Bool {false}
    override var canBecomeMain:Bool {false}
}
@MainActor final class Delegate:NSObject, NSApplicationDelegate {
    let state = State()
    var window:NSWindow!
    var panel:Overlay!
    var hotKey:EventHotKeyRef?
    func applicationDidFinishLaunching(_ notification:Notification) {
        let main = NSMenu()
        let appMenu = NSMenu()
        appMenu.addItem(withTitle:"Завершить",action:#selector(NSApplication.terminate(_:)),keyEquivalent:"q")
        let item = main.addItem(withTitle:"Помощник",action:nil,keyEquivalent:"");item.submenu = appMenu
        let edit = NSMenu(title:"Правка")
        for (title,action,key) in [("Отменить","undo:","z"),("Вырезать","cut:","x"),("Копировать","copy:","c"),("Вставить","paste:","v"),("Выбрать всё","selectAll:","a")] {
            edit.addItem(withTitle:title,action:Selector(action),keyEquivalent:key)
        }
        main.addItem(withTitle:"Правка",action:nil,keyEquivalent:"").submenu = edit
        NSApp.mainMenu = main
        window = NSWindow(contentRect:.zero,styleMask:[.titled,.closable,.miniaturizable],backing:.buffered,defer:false)
        window.isReleasedWhenClosed = false
        window.title = "Устный помощник"
        window.contentView = NSHostingView(rootView: Home(s:state))
        window.center()
        window.isRestorable = false
        window.makeKeyAndOrderFront(nil)
        panel = Overlay(contentRect:NSRect(x:0,y:0,width:540,height:209),styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        panel.isFloatingPanel = true
        panel.level = .statusBar
        panel.collectionBehavior = [.canJoinAllSpaces,.fullScreenAuxiliary,.stationary,.ignoresCycle]
        panel.isMovableByWindowBackground = true
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.contentView = NSHostingView(rootView: Card(s:state))
        if let frame = NSScreen.main?.visibleFrame {
            panel.setFrameOrigin(NSPoint(x:frame.midX-panel.frame.width/2,y:frame.midY-panel.frame.height/2+frame.height*0.09))
        }
        state.showPanel = { [weak self] in self?.panel.orderFrontRegardless() }
        state.hidePanel = { [weak self] in self?.panel.orderOut(nil) }
        var spec = EventTypeSpec(eventClass:OSType(kEventClassKeyboard),eventKind:UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(),{ _,_,_ in
            DispatchQueue.main.async { (NSApp.delegate as? Delegate)?.state.last() }
            return noErr
        },1,&spec,nil,nil)
        state.shortcut = RegisterEventHotKey(UInt32(kVK_ANSI_J),UInt32(cmdKey | optionKey),EventHotKeyID(signature:0x4F52414C,id:1),GetApplicationEventTarget(),0,&hotKey) == noErr
        NSApp.activate(ignoringOtherApps:true)
    }
    func applicationShouldHandleReopen(_ sender:NSApplication,hasVisibleWindows flag:Bool)->Bool {window.makeKeyAndOrderFront(nil);return true}
    func applicationWillTerminate(_ notification:Notification){state.shutdown()}
}
let application = NSApplication.shared
let delegate = MainActor.assumeIsolated { Delegate() }
application.setActivationPolicy(.regular)
application.delegate = delegate
application.run()
