#import <AppKit/AppKit.h>
#import <UserNotifications/UserNotifications.h>

int STReduceMotion(void) {
    return NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceMotion;
}

int STIncreasedContrast(void) {
    return NSWorkspace.sharedWorkspace.accessibilityDisplayShouldIncreaseContrast;
}
void STRequestNotifications(void) {
    if (!NSBundle.mainBundle.bundleIdentifier) return;
    [UNUserNotificationCenter.currentNotificationCenter requestAuthorizationWithOptions:UNAuthorizationOptionAlert
        completionHandler:^(BOOL granted, NSError *error) {}];
}
void STNotify(void) {
    if (!NSBundle.mainBundle.bundleIdentifier) return;
    UNMutableNotificationContent *content = [UNMutableNotificationContent new];
    content.title = @"SilentTyper";
    content.body = @"Typing finished";
    UNNotificationRequest *request = [UNNotificationRequest requestWithIdentifier:@"typing-complete"
        content:content trigger:nil];
    [UNUserNotificationCenter.currentNotificationCenter addNotificationRequest:request withCompletionHandler:nil];
}

// AppKit owns the menu and panel. Only action numbers cross into the session engine.
typedef void (*ActionHandler)(int);
static ActionHandler performAction;
static NSStatusItem *status;
static NSTextField *summary;
static NSButton *primary, *stop;
static NSMenuItem *detail, *toggle, *cancel, *settings;
static int previousState = -1;

@interface STPanel : NSPanel
@end
@implementation STPanel
- (BOOL)canBecomeKeyWindow { return NO; }
- (BOOL)canBecomeMainWindow { return NO; }
- (void)runAction:(id)sender {
    if (!performAction) return;
    int command = (int)[sender tag];
    // Keep an action bound to the state in which the user chose it.
    if (command == 1) command = 10 + previousState;
    performAction(command);
}
@end
static STPanel *panel;

static NSMenuItem *add(NSString *name, NSInteger tag) {
    NSMenuItem *item = [status.menu addItemWithTitle:name action:@selector(runAction:) keyEquivalent:@""];
    item.target = panel;
    item.tag = tag;
    return item;
}
static NSButton *button(NSString *title, NSInteger tag, CGFloat x) {
    NSButton *b = [NSButton buttonWithTitle:title target:panel action:@selector(runAction:)];
    b.frame = NSMakeRect(x, 9, 100, 30);
    b.bezelStyle = NSBezelStyleRounded;
    b.font = [NSFont systemFontOfSize:13 weight:NSFontWeightMedium];
    b.contentTintColor = tag == 2 ? NSColor.systemRedColor : NSColor.systemMintColor;
    b.tag = tag;
    [panel.contentView addSubview:b];
    return b;
}

void STCreate(ActionHandler handler) {
    performAction = handler;
    panel = [[STPanel alloc] initWithContentRect:NSMakeRect(0,0,336,80)
        styleMask:NSWindowStyleMaskNonactivatingPanel | NSWindowStyleMaskTitled |
                  NSWindowStyleMaskFullSizeContentView backing:NSBackingStoreBuffered defer:NO];
    panel.titleVisibility = NSWindowTitleHidden;
    panel.titlebarAppearsTransparent = YES;
    panel.backgroundColor = [NSColor colorWithWhite:0.075 alpha:1];
    panel.hasShadow = YES;
    panel.hidesOnDeactivate = NO;
    panel.level = NSFloatingWindowLevel;
    panel.movableByWindowBackground = YES;
    panel.collectionBehavior = NSWindowCollectionBehaviorCanJoinAllSpaces | NSWindowCollectionBehaviorFullScreenAuxiliary;
    panel.appearance = [NSAppearance appearanceNamed:NSAppearanceNameDarkAqua];
    [panel center];
    [panel setFrameAutosaveName:@"SilentTyperSessionControls"];
    summary = [NSTextField labelWithString:@""];
    summary.frame = NSMakeRect(16,44,304,22);
    summary.lineBreakMode = NSLineBreakByTruncatingTail;
    summary.font = [NSFont monospacedDigitSystemFontOfSize:13 weight:NSFontWeightMedium];
    summary.textColor = NSColor.labelColor;
    [panel.contentView addSubview:summary];
    primary = button(@"Pause", 1, 118);
    stop = button(@"Stop", 2, 224);
    status = [NSStatusBar.systemStatusBar statusItemWithLength:NSSquareStatusItemLength];
    status.menu = [NSMenu new];
    status.menu.autoenablesItems = NO;
    add(@"Show SilentTyper", 0);
    detail = add(@"", 0);
    detail.enabled = NO;
    toggle = add(@"Start", 1);
    cancel = add(@"Stop", 2);
    settings = add(@"Settings…", 3);
    [status.menu addItem:NSMenuItem.separatorItem];
    add(@"Quit SilentTyper", 4);
}

int STUpdate(int state, const char *message, int floating, int enabled) {
    NSString *text = [NSString stringWithUTF8String:message];
    if (previousState != state) {
        NSArray *icons = @[@"keyboard", @"timer", @"keyboard.fill", @"pause.circle", @"hourglass"];
        NSImage *image = [NSImage imageWithSystemSymbolName:icons[state] accessibilityDescription:@"SilentTyper"];
        image.template = YES;
        status.button.image = image;
        previousState = state;
        NSAccessibilityPostNotificationWithUserInfo(NSApp, NSAccessibilityAnnouncementRequestedNotification,
            @{NSAccessibilityAnnouncementKey: text, NSAccessibilityPriorityKey: @(NSAccessibilityPriorityMedium)});
    }
    status.button.toolTip = text;
    detail.title = text;
    detail.hidden = state == 0;
    settings.hidden = state != 0;
    toggle.title = (@[@"Start", @"Cancel countdown", @"Pause", @"Resume", @"Preparing…"])[state];
    toggle.enabled = enabled && state != 4;
    cancel.hidden = state < 2;
    primary.title = toggle.title;
    primary.enabled = toggle.enabled;
    primary.hidden = state == 1 || state == 4;
    stop.title = state == 1 ? @"Cancel" : @"Stop";
    summary.stringValue = text;
    if (floating && state != 0) {
        if (!panel.visible) [panel orderFrontRegardless];
        return (int)panel.windowNumber;
    }
    if (panel.visible) [panel orderOut:nil];
    return 0;
}
int STMenuWindow(void) { return (int)status.button.window.windowNumber; }
int STNonActivating(void) { return !panel.canBecomeKeyWindow && !panel.canBecomeMainWindow &&
    (panel.styleMask & NSWindowStyleMaskNonactivatingPanel) != 0; }
void STClose(void) {
    performAction = NULL;
    [NSStatusBar.systemStatusBar removeStatusItem:status];
    [panel orderOut:nil];
    status = nil;
    panel = nil;
    previousState = -1;
}
