#import <AppKit/AppKit.h>

typedef void (*RefreshProfile)(void *);
typedef int (*OpenEditor)(void);
typedef void (*Quit)(void);

@interface Ren4Menu : NSObject <NSMenuDelegate, NSApplicationDelegate>
@property RefreshProfile refresh;
@property OpenEditor open;
@property Quit quit;
@property(strong) NSMenuItem *profile;
@end

@implementation Ren4Menu
- (void)menuNeedsUpdate:(NSMenu *)menu {
    self.refresh((__bridge void *)self.profile);
}

- (void)openEditor:(id)sender {
    if (!self.open()) {
        NSAlert *alert = [NSAlert new];
        alert.messageText = @"No se pudo abrir el editor de reN4.";
        alert.informativeText = @"Vuelve a intentarlo en unos segundos.";
        [alert runModal];
    }
}

- (BOOL)applicationShouldHandleReopen:(NSApplication *)app hasVisibleWindows:(BOOL)visible {
    [self openEditor:nil];
    return NO;
}

- (void)quitService:(id)sender {
    self.quit();
}
@end

void ren4_set_profile(void *item, const char *title) {
    ((__bridge NSMenuItem *)item).title = [NSString stringWithUTF8String:title];
}

void ren4_run_menu(RefreshProfile refresh, OpenEditor open, Quit quit) {
    @autoreleasepool {
        NSApplication *app = NSApplication.sharedApplication;
        [app setActivationPolicy:NSApplicationActivationPolicyAccessory];
        __attribute__((objc_precise_lifetime)) Ren4Menu *controller = [Ren4Menu new];
        controller.refresh = refresh;
        controller.open = open;
        controller.quit = quit;
        app.delegate = controller;

        NSStatusBar *bar = NSStatusBar.systemStatusBar;
        NSStatusItem *item = [bar statusItemWithLength:NSVariableStatusItemLength];
        item.button.image = [NSImage imageWithSystemSymbolName:@"rectangle.grid.3x2" accessibilityDescription:@"reN4"];
        if (!item.button.image) item.button.title = @"reN4";
        item.button.toolTip = @"reN4";
        NSMenu *menu = [NSMenu new];
        menu.delegate = controller;
        controller.profile = [menu addItemWithTitle:@"reN4" action:NULL keyEquivalent:@""];
        [menu addItem:NSMenuItem.separatorItem];
        [menu addItemWithTitle:@"Abrir editor" action:@selector(openEditor:) keyEquivalent:@""].target = controller;
        [menu addItem:NSMenuItem.separatorItem];
        [menu addItemWithTitle:@"Salir de reN4" action:@selector(quitService:) keyEquivalent:@"q"].target = controller;
        item.menu = menu;

        [app run];
        [bar removeStatusItem:item];
        app.delegate = nil;
    }
}

// The host can finish on any thread, even before AppKit enters its event loop.
void ren4_stop_menu(void) {
    dispatch_async(dispatch_get_main_queue(), ^{
        [NSApp stop:nil];
        [NSApp postEvent:[NSEvent otherEventWithType:NSEventTypeApplicationDefined
            location:NSZeroPoint modifierFlags:0 timestamp:0 windowNumber:0 context:nil
            subtype:0 data1:0 data2:0] atStart:YES];
    });
}
