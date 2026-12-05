import Cocoa
import ApplicationServices

class App: NSObject, NSApplicationDelegate {
    var window: NSWindow!
    let text = NSTextView()
    let status = NSTextField(labelWithString: "Paste text, press Start, then click the destination within 5 seconds.")
    let speed = NSSlider(value: 10, minValue: 1, maxValue: 40, target: nil, action: nil)
    let allowKeys = NSButton(checkboxWithTitle: "Allow line breaks and tabs (Return can submit forms)", target: nil, action: nil)
    let mistakes = NSButton(checkboxWithTitle: "Occasional mistakes — erase and retype a word every 20–35 words", target: nil, action: nil)
    let sentenceSeconds = NSTextField(string: "45")
    var sentenceDuration: Double = 45
    var sentenceWaiting = false
    let startButton = NSButton(title: "Start typing", target: nil, action: nil)
    var timer: Timer?
    var countdown: Timer?
    var steps: [TypingStep] = []
    var resumeAt = Date.distantPast
    var index = 0
    var targetPID: pid_t = 0
    var monitor: Any?
    var localMonitor: Any?
    var permissionTimer: Timer?
    var permissionPromptShown = false
    let permissionStatus = NSTextField(labelWithString: "Checking Accessibility permission…")
    func applicationDidFinishLaunching(_ notification: Notification) {
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 640, height: 590), styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = "Silent Typer"
        window.center()
        let root = NSStackView()
        root.orientation = .vertical; root.alignment = .leading; root.spacing = 14
        root.translatesAutoresizingMaskIntoConstraints = false
        window.contentView!.addSubview(root)
        NSLayoutConstraint.activate([root.leadingAnchor.constraint(equalTo: window.contentView!.leadingAnchor, constant: 20), root.trailingAnchor.constraint(equalTo: window.contentView!.trailingAnchor, constant: -20), root.topAnchor.constraint(equalTo: window.contentView!.topAnchor, constant: 20), root.bottomAnchor.constraint(equalTo: window.contentView!.bottomAnchor, constant: -20)])
        let title = NSTextField(labelWithString: "Type text into another app")
        title.font = .boldSystemFont(ofSize: 22)
        root.addArrangedSubview(title)
        let scroll = NSScrollView(); scroll.hasVerticalScroller = true; scroll.borderType = .bezelBorder
        text.isRichText = false; text.font = .systemFont(ofSize: 15)
        text.isVerticallyResizable = true; text.isHorizontallyResizable = false
        text.autoresizingMask = [.width]; text.textContainer?.widthTracksTextView = true
        scroll.documentView = text
        root.addArrangedSubview(scroll)
        scroll.widthAnchor.constraint(equalTo: root.widthAnchor).isActive = true
        scroll.heightAnchor.constraint(greaterThanOrEqualToConstant: 180).isActive = true
        root.addArrangedSubview(NSTextField(labelWithString: "Typing speed: slow (1) → fast (40 characters/second)"))
        root.addArrangedSubview(speed); speed.widthAnchor.constraint(equalTo: root.widthAnchor).isActive = true
        let buttons = NSStackView(); buttons.spacing = 12
        startButton.target = self; startButton.action = #selector(start)
        buttons.addArrangedSubview(startButton)
        let stop = NSButton(title: "Stop (Escape)", target: self, action: #selector(stopTyping)); buttons.addArrangedSubview(stop)
        let permission = NSButton(title: "Accessibility settings", target: self, action: #selector(settings)); buttons.addArrangedSubview(permission)
        root.addArrangedSubview(permissionStatus)
        root.addArrangedSubview(mistakes)
        let pauseRow = NSStackView(); pauseRow.spacing = 8
        pauseRow.addArrangedSubview(NSTextField(labelWithString: "Pause after each sentence:"))
        sentenceSeconds.widthAnchor.constraint(equalToConstant: 65).isActive = true
        sentenceSeconds.stringValue = String(UserDefaults.standard.object(forKey: "sentenceSeconds") as? Int ?? 45)
        pauseRow.addArrangedSubview(sentenceSeconds)
        pauseRow.addArrangedSubview(NSTextField(labelWithString: "seconds (0 = off)"))
        root.addArrangedSubview(pauseRow)
        root.addArrangedSubview(allowKeys)
        root.addArrangedSubview(buttons)
        status.lineBreakMode = .byWordWrapping; status.maximumNumberOfLines = 3
        root.addArrangedSubview(status); status.widthAnchor.constraint(equalTo: root.widthAnchor).isActive = true
        monitor = NSEvent.addGlobalMonitorForEvents(matching: .keyDown) { [weak self] event in
            if event.keyCode == 53 { self?.stopTyping() }
        }
        localMonitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            if event.keyCode == 53 { self?.stopTyping(); return nil }
            if event.modifierFlags.contains(.control), !event.modifierFlags.contains(.command),
               let key = event.charactersIgnoringModifiers?.lowercased() {
                let actions: [String: Selector] = ["v": #selector(NSText.paste(_:)), "c": #selector(NSText.copy(_:)), "x": #selector(NSText.cut(_:)), "a": #selector(NSText.selectAll(_:)), "z": Selector(("undo:"))]
                if let action = actions[key], NSApp.sendAction(action, to: nil, from: self) { return nil }
            }
            return event
        }
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(stopTyping), name: NSWorkspace.willSleepNotification, object: nil)
        let menu = NSMenu(); let item = NSMenuItem(); menu.addItem(item)
        let submenu = NSMenu(); submenu.addItem(withTitle: "Quit Silent Typer", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"); item.submenu = submenu
        let editItem = NSMenuItem(title: "Edit", action: nil, keyEquivalent: "")
        let edit = NSMenu(title: "Edit")
        edit.addItem(withTitle: "Undo", action: Selector(("undo:")), keyEquivalent: "z")
        let redo = edit.addItem(withTitle: "Redo", action: Selector(("redo:")), keyEquivalent: "z"); redo.keyEquivalentModifierMask = [.command, .shift]
        edit.addItem(.separator())
        edit.addItem(withTitle: "Cut", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        editItem.submenu = edit; menu.addItem(editItem); NSApp.mainMenu = menu
        window.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true)
        refreshPermission()
        permissionTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.refreshPermission() }
    }
    func refreshPermission() {
        let granted = AXIsProcessTrusted() && CGPreflightPostEventAccess()
        permissionStatus.stringValue = granted ? "Accessibility: enabled" : "Accessibility: not granted to this build"
        permissionStatus.textColor = granted ? .systemGreen : .secondaryLabelColor
    }
    @objc func settings() {
        NSWorkspace.shared.activateFileViewerSelecting([Bundle.main.bundleURL])
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
    }
    @objc func start() {
        stopTyping()
        guard !text.string.isEmpty else { status.stringValue = "Paste some text first."; return }
        guard let duration = Int(sentenceSeconds.stringValue), (0...3600).contains(duration) else {
            status.stringValue = "Enter a sentence pause from 0 to 3600 seconds."; return
        }
        sentenceDuration = Double(duration)
        UserDefaults.standard.set(duration, forKey: "sentenceSeconds")
        guard AXIsProcessTrusted() && CGPreflightPostEventAccess() else {
            refreshPermission()
            if !permissionPromptShown {
                permissionPromptShown = true
                let options = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
                _ = AXIsProcessTrustedWithOptions(options)
            }
            status.stringValue = "If Silent Typer is already enabled, remove its old entry with −, then add this app with +. Quit and reopen afterward."
            return
        }
        steps = typingPlan(text.string.replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\r", with: "\n"), mistakes: mistakes.state == .on); index = 0
        resumeAt = .distantPast
        startButton.isEnabled = false
        var seconds = 5
        status.stringValue = "Click the destination text field. Starting in 5 seconds…"
        countdown = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] t in
            guard let self = self else { t.invalidate(); return }
            seconds -= 1
            if seconds > 0 { self.status.stringValue = "Click the destination text field. Starting in \(seconds) seconds…"; return }
            t.invalidate(); self.countdown = nil
            guard let target = NSWorkspace.shared.frontmostApplication, target.processIdentifier != ProcessInfo.processInfo.processIdentifier else {
                self.stopTyping(); self.status.stringValue = "Select another app and its text field during the countdown."; return
            }
            self.targetPID = target.processIdentifier
            self.status.stringValue = "Typing into \(target.localizedName ?? "selected app"). Escape stops typing."
            self.timer = Timer.scheduledTimer(withTimeInterval: 1 / self.speed.doubleValue, repeats: true) { [weak self] _ in self?.tick() }
        }
    }
    func tick() {
        guard AXIsProcessTrusted() && CGPreflightPostEventAccess(), NSWorkspace.shared.frontmostApplication?.processIdentifier == targetPID else {
            stopTyping(); status.stringValue = "Stopped because the destination app changed or permission was removed."; return
        }
        let flags = CGEventSource.flagsState(.hidSystemState)
        if !flags.intersection([.maskCommand, .maskControl, .maskAlternate, .maskShift]).isEmpty { return }
        guard Date() >= resumeAt else {
            if sentenceWaiting { status.stringValue = "Sentence pause: \(Int(ceil(resumeAt.timeIntervalSinceNow))) seconds remaining. Escape stops typing." }
            return
        }
        if sentenceWaiting { sentenceWaiting = false; status.stringValue = "Typing… Escape stops typing." }
        guard index < steps.count else { stopTyping(); status.stringValue = "Finished typing."; return }
        let c: Character
        var keyCode: CGKeyCode = 0
        var unicode = true
        switch steps[index] {
        case .sentencePause:
            sentenceWaiting = sentenceDuration > 0
            resumeAt = Date().addingTimeInterval(sentenceDuration); index += 1; return
        case .pause:
            resumeAt = Date().addingTimeInterval(0.35); index += 1; return
        case .backspace:
            c = "\0"; keyCode = 51; unicode = false
        case .character(let character):
            c = character
            if c == "\n" { keyCode = 36; unicode = false }
            if c == "\t" { keyCode = 48; unicode = false }
        }
        // Return and Tab require an explicit opt-in.
        if (c == "\n" || c == "\t") && allowKeys.state != .on {
            stopTyping(); status.stringValue = "Stopped at a line break or tab to avoid submitting a form. Enable line breaks and tabs if desired."; return
        }
        guard let down = CGEvent(keyboardEventSource: nil, virtualKey: keyCode, keyDown: true), let up = CGEvent(keyboardEventSource: nil, virtualKey: keyCode, keyDown: false) else {
            stopTyping(); status.stringValue = "macOS could not create keyboard input."; return
        }
        let units = Array(String(c).utf16)
        if unicode { units.withUnsafeBufferPointer { buffer in
            down.keyboardSetUnicodeString(stringLength: buffer.count, unicodeString: buffer.baseAddress!)
            up.keyboardSetUnicodeString(stringLength: buffer.count, unicodeString: buffer.baseAddress!)
        }
        }
        down.flags = []; up.flags = []
        down.post(tap: .cghidEventTap); up.post(tap: .cghidEventTap)
        index += 1
    }
    @objc func stopTyping() {
        timer?.invalidate(); timer = nil; countdown?.invalidate(); countdown = nil
        sentenceWaiting = false
        startButton.isEnabled = true; status.stringValue = "Stopped. Paste text and press Start when ready."
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
}
let app = NSApplication.shared
let delegate = App()
app.delegate = delegate
app.setActivationPolicy(.regular)
app.run()
