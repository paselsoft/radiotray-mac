#import "RTNowPlayingWindowController.h"
#import "RTStatusIcon.h"
#import "RTRadioView.h"
#import "RTRadioDial.h"

@interface RTNowPlayingWindowController () <NSWindowDelegate, RTRadioViewDelegate>
@property (nonatomic, strong) NSImageView *artworkView;
@property (nonatomic, strong) NSTextField *titleLabel;
@property (nonatomic, strong) NSTextField *artistLabel;
@property (nonatomic, strong) NSTextField *stationLabel;
@property (nonatomic, strong) NSButton *previousButton;
@property (nonatomic, strong) NSButton *playButton;
@property (nonatomic, strong) NSButton *nextButton;
@property (nonatomic, strong) NSButton *favoriteButton;
@property (nonatomic, strong) NSButton *followButton;
@property (nonatomic, strong) NSButton *lyricsButton;
@property (nonatomic, strong) NSSlider *volumeSlider;
@property (nonatomic, strong) NSTextField *volumeValue;
@property (nonatomic, strong) NSButton *floatingBox;
@property (nonatomic, strong) NSButton *atLaunchBox;
@property (nonatomic, strong) NSTextField *progressPos, *progressDur;   // barra della puntata: "12:28" … "1:46:04"
@property (nonatomic, strong) NSSlider *progressSlider;
@property (nonatomic) BOOL progressShown;
@property (nonatomic, strong) NSTextField *versionLabel;    // "RadioTray 1.38.0", in basso a destra
@property (nonatomic, strong) NSButton *updateButton;       // "Aggiorna a X.Y.Z", al posto della versione
@property (nonatomic, strong) NSView *band;                 // striscia del colore del mese, in alto
@property (nonatomic, strong) NSTextField *volumeIcon;
@property (nonatomic, strong, nullable) RTSkin *skin;      // nil = classica
@property (nonatomic) BOOL lastPlaying;
@property (nonatomic) BOOL titleHidden;                    // barra del titolo solo con il mouse in alto
@property (nonatomic, strong) NSView *titleBack;           // fondo della barra quando appare
@property (nonatomic, strong, nullable) NSTrackingArea *topArea;
@property (nonatomic, strong) NSMenuItem *hideTitleItem, *floatingItem, *atLaunchItem;
@property (nonatomic) NSInteger followState;
// la posizione si ricorda solo quando la finestra la sposti tu, non quando la sposta RadioTray o macOS
@property (nonatomic) BOOL settled;                        // preparazione finita: da qui gli spostamenti sono tuoi
@property (nonatomic) NSInteger quiet;                     // più di 0: spostamento fatto da RadioTray
@property (nonatomic) BOOL movedByUser, savePending;
@property (nonatomic, copy, nullable) NSString *radioStyle;   // nil = finestra normale
@property (nonatomic, strong, nullable) RTRadioView *radio;    // radio d'epoca: copre tutti gli altri comandi
@end

static NSColor *RTColor(NSString *hex);

@implementation RTNowPlayingWindowController

- (instancetype)initFloating:(BOOL)floating
{
    NSPanel *panel = [[NSPanel alloc] initWithContentRect:NSMakeRect(0, 0, 440, 170)
                                                styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskResizable |
                                                          NSWindowStyleMaskMiniaturizable | NSWindowStyleMaskUtilityWindow
                                                  backing:NSBackingStoreBuffered defer:YES];
    panel.title = @"In riproduzione";
    panel.releasedWhenClosed = NO;
    panel.hidesOnDeactivate = NO;   // resta visibile anche quando si usa un'altra app
    panel.becomesKeyOnlyIfNeeded = YES;
    panel.collectionBehavior = NSWindowCollectionBehaviorCanJoinAllSpaces;
    panel.contentMinSize = NSMakeSize(300, 112);   // la più piccola: titolo, comandi e volume
    if ((self = [super initWithWindow:panel])) {
        panel.delegate = self;
        _followState = -1;
        // "radio": chiara o scura come il Mac (macOS 10.14 e successivi; prima il tema scuro riguarda solo barra dei menu e Dock)
        [[NSDistributedNotificationCenter defaultCenter] addObserver:self selector:@selector(themeChanged:)
                                                                name:@"AppleInterfaceThemeChangedNotification" object:nil];
        NSNotificationCenter *center = [NSNotificationCenter defaultCenter];
        [center addObserver:self selector:@selector(screensChanged:) name:NSApplicationDidChangeScreenParametersNotification object:nil];
        [center addObserver:self selector:@selector(flushPosition) name:NSApplicationWillTerminateNotification object:nil];
        [panel registerForDraggedTypes:@[NSPasteboardTypeFileURL, NSPasteboardTypeURL, NSPasteboardTypeString]];
        [self buildContent];
        [self setFloating:floating];
        [self placeWindow];
    }
    return self;
}

static NSString *const kOriginKey = @"now-playing-origin";
static NSString *const kSizeKey = @"now-playing-size";

/// La dimensione scelta trascinando i bordi (quella predefinita la prima volta).
- (NSSize)savedContentSize
{
    NSString *saved = [[NSUserDefaults standardUserDefaults] stringForKey:[self sizeKey]];
    NSSize size = saved.length ? NSSizeFromString(saved) : NSZeroSize, least = [self leastSize];
    if (size.width < least.width || size.height < least.height) size = self.radioStyle ? NSMakeSize(600, 372) : NSMakeSize(440, 170);
    return size;
}

/// La radio d'epoca ha una sua dimensione, ricordata a parte.
- (NSString *)sizeKey { return self.radioStyle ? @"now-playing-radio-size" : kSizeKey; }
- (NSSize)leastSize { return self.radioStyle ? NSMakeSize(360, 140) : NSMakeSize(300, 112); }

- (void)windowDidResize:(NSNotification *)notification
{
    [self layoutContent];
}

- (void)windowDidEndLiveResize:(NSNotification *)notification
{
    NSSize size = [self.window contentRectForFrameRect:self.window.frame].size;
    [[NSUserDefaults standardUserDefaults] setObject:NSStringFromSize(size) forKey:[self sizeKey]];
    [[NSUserDefaults standardUserDefaults] setObject:NSStringFromPoint(self.window.frame.origin) forKey:kOriginKey];
}

/// Rimette la dimensione predefinita (tasto destro sulla finestra).
- (void)resetSize:(id)sender
{
    [[NSUserDefaults standardUserDefaults] removeObjectForKey:[self sizeKey]];
    [self resizeContent:[self savedContentSize]];
    [self layoutContent];
}

/// Cambia dimensione tenendo fermo l'angolo in basso a sinistra (certi macOS tengono fermo quello in alto).
- (void)resizeContent:(NSSize)size
{
    NSWindow *w = self.window;
    NSPoint origin = w.frame.origin;
    self.quiet++;
    [w setContentSize:size];
    [w setFrameOrigin:origin];
    self.quiet--;
}

/// Copertina quadrata a sinistra, alta quanto la finestra (al massimo metà della larghezza); a destra i testi in alto e
/// i comandi in basso. Rimpicciolendo spariscono, nell'ordine, le caselle in basso, la stazione, l'artista e la copertina.
- (void)layoutContent
{
    NSView *content = self.window.contentView;
    CGFloat W = NSWidth(content.bounds), H = NSHeight(content.bounds);
    if (W < 10 || H < 10) return;
    if (self.radioStyle) {
        self.radio.frame = content.bounds;
        [self updateTopArea];
        return;
    }
    CGFloat m = 14;
    CGFloat side = MIN(H - 2 * m, (W - 3 * m) / 2);
    BOOL picture = side >= 64 && W - side - 3 * m >= 220;
    self.artworkView.hidden = !picture;
    if (picture) self.artworkView.frame = NSMakeRect(m, m, side, side);
    CGFloat x = picture ? m + side + m : m;
    CGFloat w = MAX(120, W - x - m);

    // dal basso: caselle, volume, pulsanti
    BOOL boxes = H >= 150;
    self.floatingBox.hidden = self.atLaunchBox.hidden = !boxes;
    CGFloat y = 6;
    if (boxes) {
        self.floatingBox.frame = NSMakeRect(x, y, NSWidth(self.floatingBox.frame), 18);
        CGFloat bx = NSMaxX(self.floatingBox.frame) + 12;
        CGFloat launchW = self.atLaunchBox.fittingSize.width + 4;
        self.atLaunchBox.frame = NSMakeRect(bx, y, MAX(40, MIN(launchW, x + w - bx)), 18);
        // a destra la versione, o il pulsante per aggiornare, se c'è posto
        BOOL wantsUpdate = self.updateButton.title.length > 0;
        NSView *right = wantsUpdate ? self.updateButton : self.versionLabel;
        CGFloat rw = wantsUpdate ? self.updateButton.fittingSize.width + 8 : self.versionLabel.fittingSize.width + 2;
        BOOL fits = x + w - rw >= NSMaxX(self.atLaunchBox.frame) + 8;
        self.versionLabel.hidden = wantsUpdate || !fits || self.versionLabel.stringValue.length == 0;
        self.updateButton.hidden = !wantsUpdate || !fits;
        if (fits) right.frame = wantsUpdate ? NSMakeRect(x + w - rw, y - 1, rw, 20) : NSMakeRect(x + w - rw, y + 1, rw, 16);
        y += 22;
    } else {
        y = 8;
        self.versionLabel.hidden = self.updateButton.hidden = YES;
    }
    self.volumeIcon.frame = NSMakeRect(x, y + 2, 30, 16);
    self.volumeSlider.frame = NSMakeRect(x + 22, y, w - 70, 20);
    self.volumeValue.frame = NSMakeRect(x + w - 42, y + 2, 42, 16);
    y += 24;
    NSMutableArray<NSButton *> *buttons = [@[self.previousButton, self.playButton, self.nextButton, self.favoriteButton] mutableCopy];
    if (!self.followButton.hidden) [buttons addObject:self.followButton];
    CGFloat step = MIN(76, (w + 12) / buttons.count);
    CGFloat bx = x - 6;
    for (NSButton *b in buttons) {
        b.frame = NSMakeRect(bx, y, step + 2, 32);
        bx += step;
    }
    CGFloat buttonsTop = y + 32;

    // dall'alto: titolo, artista, stazione (con "Testo") finché c'è posto
    CGFloat top = H - 18;
    BOOL big = H >= 230 && w >= 300;
    self.titleLabel.font = [NSFont boldSystemFontOfSize:big ? 19 : 15];
    CGFloat titleH = big ? 24 : 20;
    self.titleLabel.frame = NSMakeRect(x, top - titleH, w, titleH);
    CGFloat ty = top - titleH;
    BOOL artist = ty - 20 >= buttonsTop + 2;
    self.artistLabel.hidden = !artist;
    if (artist) { self.artistLabel.frame = NSMakeRect(x, ty - 20, w, 18); ty -= 20; }
    BOOL station = ty - 20 >= buttonsTop + 2;
    // durante una puntata, al posto della riga della stazione: tempo trascorso, barra, durata
    BOOL progress = station && self.progressShown;
    BOOL bar = progress && self.progressDur.stringValue.length > 0;
    self.stationLabel.hidden = self.lyricsButton.hidden = !station || progress;
    self.progressPos.hidden = !progress;
    self.progressSlider.hidden = self.progressDur.hidden = !bar;
    if (progress) {
        self.progressPos.frame = NSMakeRect(x, ty - 20, 56, 16);
        if (bar) {
            self.progressSlider.frame = NSMakeRect(x + 58, ty - 22, MAX(40, w - 58 - 64), 20);
            self.progressDur.frame = NSMakeRect(x + w - 60, ty - 20, 60, 16);
        }
    } else if (station) {
        self.stationLabel.frame = NSMakeRect(x, ty - 20, w - 56, 16);
        self.lyricsButton.frame = NSMakeRect(x + w - 52, ty - 21, 52, 18);
    }
    [self updateTopArea];
}

/// Senza la barra del titolo: la zona in alto che la fa apparire segue la dimensione della finestra.
- (void)updateTopArea
{
    NSWindow *w = self.window;
    NSView *content = w.contentView;
    if (self.topArea) [content removeTrackingArea:self.topArea];
    self.topArea = nil;
    if (!self.titleHidden) return;
    CGFloat bar = MAX(NSHeight(w.frame) - NSHeight(w.contentLayoutRect), 16);
    self.titleBack.frame = NSMakeRect(0, NSHeight(content.bounds) - bar, NSWidth(content.bounds), bar);
    self.topArea = [[NSTrackingArea alloc] initWithRect:NSMakeRect(0, NSHeight(content.bounds) - bar - 14, NSWidth(content.bounds), bar + 14)
                                                options:NSTrackingMouseEnteredAndExited | NSTrackingActiveAlways
                                                  owner:self userInfo:nil];
    [content addTrackingArea:self.topArea];
}

/// Dove l'hai lasciata l'ultima volta; la prima volta al centro, sul lato destro dello schermo.
- (void)placeWindow
{
    NSWindow *w = self.window;
    NSString *saved = [[NSUserDefaults standardUserDefaults] stringForKey:kOriginKey];
    if (saved.length) {
        NSPoint origin = NSPointFromString(saved);
        NSRect frame = (NSRect){ origin, w.frame.size };
        for (NSScreen *screen in [NSScreen screens]) {
            // solo se è ancora su uno schermo collegato (almeno in parte)
            if (NSIntersectsRect(NSInsetRect(screen.visibleFrame, 40, 40), frame)) {
                [w setFrameOrigin:origin];
                return;
            }
        }
    }
    NSRect screen = (NSScreen.mainScreen ?: NSScreen.screens.firstObject).visibleFrame;
    [w setFrameOrigin:NSMakePoint(NSMaxX(screen) - NSWidth(w.frame) - 20, NSMidY(screen) - NSHeight(w.frame) / 2)];
}

- (void)windowDidMove:(NSNotification *)notification
{
    if (!self.settled || self.quiet > 0) return;
    self.movedByUser = YES;
    // tra un attimo: se si stacca uno schermo macOS sposta le finestre da solo, e quel punto non va ricordato
    self.savePending = YES;
    [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(flushPosition) object:nil];
    [self performSelector:@selector(flushPosition) withObject:nil afterDelay:0.5];
}

- (void)flushPosition
{
    if (!self.savePending) return;
    self.savePending = NO;
    [[NSUserDefaults standardUserDefaults] setObject:NSStringFromPoint(self.window.frame.origin) forKey:kOriginKey];
}

- (void)restorePosition
{
    self.quiet++;
    [self placeWindow];
    [self keepOnScreen];
    self.quiet--;
    if (self.settled) return;
    self.settled = YES;
    // all'accesso il Dock può comparire dopo RadioTray: si ricontrolla, se intanto non l'hai spostata
    for (NSNumber *delay in @[@3, @10, @25]) [self performSelector:@selector(restoreUnlessMoved) withObject:nil afterDelay:delay.doubleValue];
}

- (void)restoreUnlessMoved { if (!self.movedByUser) [self restorePosition]; }

/// Schermo collegato o staccato, risoluzione o Dock cambiati: la finestra torna al suo posto.
- (void)screensChanged:(NSNotification *)notification
{
    if (!self.settled) return;
    [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(flushPosition) object:nil];
    self.savePending = NO;
    [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(restorePosition) object:nil];
    [self performSelector:@selector(restorePosition) withObject:nil afterDelay:1];
}

- (NSTextField *)label:(NSFont *)font frame:(NSRect)frame color:(NSColor *)color
{
    NSTextField *l = [NSTextField labelWithString:@""];
    l.font = font;
    l.textColor = color;
    l.frame = frame;
    l.lineBreakMode = NSLineBreakByTruncatingTail;
    l.allowsDefaultTighteningForTruncation = YES;
    [self.window.contentView addSubview:l];
    return l;
}

- (NSButton *)button:(NSString *)title action:(SEL)action frame:(NSRect)frame tip:(NSString *)tip
{
    NSButton *b = [NSButton buttonWithTitle:title target:self action:action];
    b.bezelStyle = NSBezelStyleRounded;
    b.frame = frame;
    b.toolTip = tip;
    b.font = [NSFont systemFontOfSize:15];
    [self.window.contentView addSubview:b];
    return b;
}

- (void)buildContent
{
    NSView *content = self.window.contentView;
    self.artworkView = [[NSImageView alloc] initWithFrame:NSMakeRect(14, 14, 142, 142)];
    self.artworkView.imageScaling = NSImageScaleProportionallyUpOrDown;
    self.artworkView.imageFrameStyle = NSImageFrameNone;
    self.artworkView.wantsLayer = YES;
    self.artworkView.layer.cornerRadius = 6;
    self.artworkView.layer.masksToBounds = YES;
    [content addSubview:self.artworkView];

    CGFloat x = 170, w = 256;
    self.titleLabel = [self label:[NSFont boldSystemFontOfSize:15] frame:NSMakeRect(x, 132, w, 20) color:[NSColor labelColor]];
    self.artistLabel = [self label:[NSFont systemFontOfSize:13] frame:NSMakeRect(x, 112, w, 18) color:[NSColor labelColor]];
    self.stationLabel = [self label:[NSFont systemFontOfSize:11] frame:NSMakeRect(x, 92, w - 56, 16) color:[NSColor secondaryLabelColor]];
    self.lyricsButton = [NSButton buttonWithTitle:@"Testo" target:self action:@selector(lyrics:)];
    self.lyricsButton.bezelStyle = NSBezelStyleRecessed;
    self.lyricsButton.controlSize = NSControlSizeSmall;
    self.lyricsButton.font = [NSFont systemFontOfSize:[NSFont smallSystemFontSize]];
    self.lyricsButton.frame = NSMakeRect(x + w - 52, 91, 52, 18);
    self.lyricsButton.toolTip = @"Testo della canzone in ascolto";
    [content addSubview:self.lyricsButton];

    NSFont *digits = [NSFont monospacedDigitSystemFontOfSize:11 weight:NSFontWeightRegular];
    self.progressPos = [self label:digits frame:NSMakeRect(x, 92, 56, 16) color:[NSColor secondaryLabelColor]];
    self.progressDur = [self label:digits frame:NSMakeRect(x + w - 60, 92, 60, 16) color:[NSColor secondaryLabelColor]];
    self.progressDur.alignment = NSTextAlignmentRight;
    self.progressSlider = [NSSlider sliderWithValue:0 minValue:0 maxValue:1 target:self action:@selector(progressChanged:)];
    self.progressSlider.controlSize = NSControlSizeSmall;
    self.progressSlider.continuous = NO;   // si salta quando si lascia il cursore
    self.progressSlider.toolTip = @"Trascina o fai clic per saltare a un punto della puntata";
    [content addSubview:self.progressSlider];
    self.progressPos.hidden = self.progressDur.hidden = self.progressSlider.hidden = YES;

    self.previousButton = [self button:@"◀︎" action:@selector(previous:) frame:NSMakeRect(x - 6, 52, 52, 32) tip:@"Stazione precedente"];
    self.playButton = [self button:@"▶︎" action:@selector(togglePlay:) frame:NSMakeRect(x + 44, 52, 60, 32) tip:@"Accendi / spegni"];
    self.nextButton = [self button:@"▶︎▶︎" action:@selector(next:) frame:NSMakeRect(x + 102, 52, 56, 32) tip:@"Stazione successiva"];
    self.favoriteButton = [self button:@"☆" action:@selector(favorite:) frame:NSMakeRect(x + 160, 52, 50, 32) tip:@"Aggiungi ai brani preferiti"];
    // 🔔 segui il programma in onda: si vede solo quando c'è un programma del palinsesto (premuto = seguito)
    self.followButton = [self button:@"🔔" action:@selector(follow:) frame:NSMakeRect(x + 208, 52, 50, 32) tip:@"Segui questo programma"];
    [self.followButton setButtonType:NSButtonTypePushOnPushOff];
    self.followButton.font = [NSFont systemFontOfSize:13];
    self.followButton.hidden = YES;

    NSTextField *vol = [self label:[NSFont systemFontOfSize:11] frame:NSMakeRect(x, 30, 30, 16) color:[NSColor secondaryLabelColor]];
    vol.stringValue = @"🔈";
    self.volumeIcon = vol;
    self.volumeSlider = [NSSlider sliderWithValue:80 minValue:0 maxValue:100 target:self action:@selector(volumeChanged:)];
    self.volumeSlider.controlSize = NSControlSizeSmall;
    self.volumeSlider.continuous = YES;
    self.volumeSlider.frame = NSMakeRect(x + 22, 28, w - 70, 20);
    [content addSubview:self.volumeSlider];
    self.volumeValue = [self label:[NSFont monospacedDigitSystemFontOfSize:11 weight:NSFontWeightRegular]
                             frame:NSMakeRect(x + w - 42, 30, 42, 16) color:[NSColor secondaryLabelColor]];
    self.volumeValue.alignment = NSTextAlignmentRight;

    self.floatingBox = [NSButton checkboxWithTitle:@"Sempre in primo piano" target:self action:@selector(floatingChanged:)];
    self.floatingBox.controlSize = NSControlSizeSmall;
    self.floatingBox.font = [NSFont systemFontOfSize:[NSFont smallSystemFontSize]];
    [self.floatingBox sizeToFit];
    self.floatingBox.frame = NSMakeRect(x, 6, self.floatingBox.frame.size.width + 4, 18);
    [content addSubview:self.floatingBox];

    self.atLaunchBox = [NSButton checkboxWithTitle:@"Apri all'avvio" target:self action:@selector(atLaunchChanged:)];
    self.atLaunchBox.controlSize = NSControlSizeSmall;
    self.atLaunchBox.font = [NSFont systemFontOfSize:[NSFont smallSystemFontSize]];
    self.atLaunchBox.toolTip = @"Apri questa finestra ogni volta che parte RadioTray";
    [self.atLaunchBox sizeToFit];
    CGFloat bx = NSMaxX(self.floatingBox.frame) + 12;
    self.atLaunchBox.frame = NSMakeRect(bx, 6, MAX(40, x + w - bx), 18);
    [content addSubview:self.atLaunchBox];

    self.versionLabel = [self label:[NSFont systemFontOfSize:10] frame:NSMakeRect(x + w - 90, 7, 90, 16) color:[NSColor tertiaryLabelColor]];
    self.versionLabel.alignment = NSTextAlignmentRight;
    self.updateButton = [NSButton buttonWithTitle:@"" target:self action:@selector(update:)];
    self.updateButton.bezelStyle = NSBezelStyleRounded;
    self.updateButton.controlSize = NSControlSizeSmall;
    self.updateButton.font = [NSFont boldSystemFontOfSize:[NSFont smallSystemFontSize]];
    self.updateButton.toolTip = @"Installa la nuova versione di RadioTray (si chiude e si riapre da sola)";
    self.updateButton.hidden = YES;
    [content addSubview:self.updateButton];

    self.band = [[NSView alloc] initWithFrame:NSMakeRect(0, NSHeight(content.bounds) - 4, NSWidth(content.bounds), 4)];
    self.band.autoresizingMask = NSViewWidthSizable | NSViewMinYMargin;
    self.band.wantsLayer = YES;
    self.band.hidden = YES;
    [content addSubview:self.band];

    // fondo della barra del titolo quando appare sopra il contenuto (modo "solo al passaggio del mouse")
    self.titleBack = [[NSView alloc] initWithFrame:NSMakeRect(0, NSHeight(content.bounds) - 22, NSWidth(content.bounds), 22)];
    self.titleBack.autoresizingMask = NSViewWidthSizable | NSViewMinYMargin;
    self.titleBack.wantsLayer = YES;
    self.titleBack.hidden = YES;
    [content addSubview:self.titleBack];

    [self layoutContent];

    // tasto destro sulla finestra
    NSMenu *menu = [[NSMenu alloc] initWithTitle:@"In riproduzione"];
    [menu addItemWithTitle:@"Apri il sito della stazione" action:@selector(openSite:) keyEquivalent:@""].target = self;
    [menu addItem:[NSMenuItem separatorItem]];
    self.hideTitleItem = [menu addItemWithTitle:@"Barra del titolo solo al passaggio del mouse" action:@selector(toggleHideTitle:) keyEquivalent:@""];
    self.hideTitleItem.target = self;
    self.floatingItem = [menu addItemWithTitle:@"Sempre in primo piano" action:@selector(toggleFloating:) keyEquivalent:@""];
    self.floatingItem.target = self;
    self.atLaunchItem = [menu addItemWithTitle:@"Apri all'avvio" action:@selector(toggleAtLaunch:) keyEquivalent:@""];
    self.atLaunchItem.target = self;
    [menu addItemWithTitle:@"Dimensione predefinita" action:@selector(resetSize:) keyEquivalent:@""].target = self;
    content.menu = menu;
}

- (void)toggleHideTitle:(id)sender
{
    [self.delegate nowPlayingHideTitleChanged:!self.titleHidden];
}

/// Senza la barra del titolo la finestra è più bassa; si sposta trascinandola da un punto qualsiasi e la barra
/// (titolo e pulsanti) appare sopra il contenuto quando il mouse va in alto.
- (void)setHidesTitleBar:(BOOL)hide
{
    self.titleHidden = hide;
    self.hideTitleItem.state = hide ? NSControlStateValueOn : NSControlStateValueOff;
    NSWindow *w = self.window;
    NSSize size = [self savedContentSize];
    self.quiet++;
    NSPoint origin = w.frame.origin;
    if (hide) w.styleMask |= NSWindowStyleMaskFullSizeContentView;
    else w.styleMask &= ~NSWindowStyleMaskFullSizeContentView;
    w.titlebarAppearsTransparent = hide || self.skin != nil || self.radioStyle != nil;
    w.movableByWindowBackground = hide;
    [w setFrameOrigin:origin];
    self.quiet--;
    [self resizeContent:size];   // l'angolo in basso resta dov'era
    NSView *content = w.contentView;
    [self layoutContent];
    NSPoint mouse = [w mouseLocationOutsideOfEventStream];
    [self showTitleBar:!hide || (self.topArea && NSPointInRect([content convertPoint:mouse fromView:nil], self.topArea.rect))];
}

- (void)showTitleBar:(BOOL)show
{
    NSWindow *w = self.window;
    for (NSNumber *kind in @[@(NSWindowCloseButton), @(NSWindowMiniaturizeButton), @(NSWindowZoomButton)]) {
        [w standardWindowButton:(NSWindowButton)kind.integerValue].hidden = !show;
    }
    w.titleVisibility = show ? NSWindowTitleVisible : NSWindowTitleHidden;
    self.titleBack.hidden = !show || !self.titleHidden;
    if (!self.titleBack.hidden) {
        self.titleBack.layer.backgroundColor = (self.radioStyle ? [self wood] : self.skin ? RTColor(self.skin.bar) : [NSColor windowBackgroundColor]).CGColor;
    }
}

- (void)mouseEntered:(NSEvent *)event
{
    if (self.titleHidden) [self showTitleBar:YES];
}

- (void)mouseExited:(NSEvent *)event
{
    if (self.titleHidden) [self showTitleBar:NO];
}

static NSColor *RTColor(NSString *hex)
{
    CGFloat r, g, b;
    [RTSkin components:hex red:&r green:&g blue:&b];
    return [NSColor colorWithSRGBRed:r green:g blue:b alpha:1];
}

/// Titolo di un pulsante o di una casella nel colore indicato (le caselle di 10.13 non hanno un colore del testo).
static void RTSetTitleColor(NSButton *button, NSColor *color)
{
    NSMutableDictionary *attrs = [NSMutableDictionary dictionary];
    attrs[NSFontAttributeName] = button.font;
    if (color) attrs[NSForegroundColorAttributeName] = color;
    NSMutableParagraphStyle *p = [NSMutableParagraphStyle new];
    p.alignment = button.alignment;
    attrs[NSParagraphStyleAttributeName] = p;
    button.attributedTitle = [[NSAttributedString alloc] initWithString:button.title attributes:attrs];
}

- (void)applySkin:(RTSkin *)skin
{
    self.skin = skin;
    NSWindow *w = self.window;
    BOOL on = skin != nil;
    // la barra del titolo prende il colore della finestra; dicembre è scuro: testo del titolo e controlli chiari
    w.titlebarAppearsTransparent = on || self.titleHidden;
    w.backgroundColor = on ? RTColor(skin.background) : [NSColor windowBackgroundColor];
    w.appearance = on && skin.dark ? [NSAppearance appearanceNamed:NSAppearanceNameVibrantDark]
                                   : (on ? [NSAppearance appearanceNamed:NSAppearanceNameAqua] : nil);
    w.title = on ? [NSString stringWithFormat:@"In riproduzione · %@", skin.name] : @"In riproduzione";
    self.band.hidden = !on;
    if (on) self.band.layer.backgroundColor = RTColor(skin.bar).CGColor;
    if (!self.titleBack.hidden) {
        self.titleBack.layer.backgroundColor = (on ? RTColor(skin.bar) : [NSColor windowBackgroundColor]).CGColor;
    }

    NSColor *text = on ? RTColor(skin.text) : [NSColor labelColor];
    NSColor *muted = on ? RTColor(skin.muted) : [NSColor secondaryLabelColor];
    self.titleLabel.textColor = text;
    self.artistLabel.textColor = text;
    self.stationLabel.textColor = muted;
    self.progressPos.textColor = muted;
    self.progressDur.textColor = muted;
    self.volumeValue.textColor = muted;
    self.volumeIcon.textColor = muted;
    RTSetTitleColor(self.floatingBox, on ? text : nil);
    RTSetTitleColor(self.atLaunchBox, on ? text : nil);
    self.versionLabel.textColor = on ? muted : [NSColor tertiaryLabelColor];
    // pulsante accendi/spegni nel colore del mese
    self.playButton.bezelColor = on ? RTColor(skin.accent) : nil;
    [self restylePlayButton];
}

/// Il tema scuro del Mac, senza dipendere da macOS 10.14.
- (BOOL)radioIsDark
{
    if ([self.radioStyle isEqualToString:@"radio"]) return [[[NSUserDefaults standardUserDefaults] stringForKey:@"AppleInterfaceStyle"] isEqualToString:@"Dark"];
    return [self.radioStyle isEqualToString:@"radio-dark"];
}

- (NSColor *)wood { return RTColor([RTRadioDial colorsDark:[self radioIsDark]][@"wood1"]); }

- (void)themeChanged:(NSNotification *)notification
{
    if ([self.radioStyle isEqualToString:@"radio"]) [self setRadioStyle:self.radioStyle];
}

- (void)setRadioStyle:(NSString *)style
{
    BOOL changed = (style != nil) != (_radioStyle != nil);
    _radioStyle = [style copy];
    NSWindow *w = self.window;
    NSView *content = w.contentView;
    if (style) {
        if (!self.radio) {
            self.radio = [[RTRadioView alloc] initWithFrame:content.bounds];
            self.radio.delegate = self;
            self.radio.menu = content.menu;
            [content addSubview:self.radio positioned:NSWindowBelow relativeTo:self.titleBack];
        }
        BOOL dark = [self radioIsDark];
        self.radio.dark = dark;
        w.titlebarAppearsTransparent = YES;
        w.backgroundColor = [self wood];
        w.appearance = [NSAppearance appearanceNamed:dark ? NSAppearanceNameVibrantDark : NSAppearanceNameAqua];
        w.title = @"In riproduzione";
        if (!self.titleBack.hidden) self.titleBack.layer.backgroundColor = [self wood].CGColor;
    }
    if (changed) {
        // i comandi normali spariscono tutti; tornando indietro layoutContent rimette solo quelli che servono
        for (NSView *v in content.subviews) {
            if (v != self.radio && v != self.titleBack && v != self.band) v.hidden = style != nil;
        }
        if (style) self.band.hidden = YES;
        else {
            self.followButton.hidden = self.followState < 0;
            [self applySkin:self.skin];   // via i colori della radio
        }
        self.radio.hidden = style == nil;
        w.contentMinSize = [self leastSize];
        [self resizeContent:[self savedContentSize]];
        [self keepOnScreen];
    }
    [self layoutContent];
    [self.radio reload];
}

/// Se esce dallo schermo, o finisce sotto il Dock, si sposta quanto basta (senza cambiare la posizione ricordata).
- (void)keepOnScreen
{
    NSWindow *w = self.window;
    NSRect screen = (w.screen ?: NSScreen.mainScreen).visibleFrame, f = w.frame;
    CGFloat most = 0;   // lo schermo su cui sta di più: prima di essere mostrata, la finestra non lo sa
    for (NSScreen *s in [NSScreen screens]) {
        NSRect common = NSIntersectionRect(s.frame, f);
        if (NSWidth(common) * NSHeight(common) > most) { most = NSWidth(common) * NSHeight(common); screen = s.visibleFrame; }
    }
    if (NSIsEmptyRect(screen) || NSContainsRect(screen, f)) return;
    f.origin.x = MAX(NSMinX(screen), MIN(NSMinX(f), NSMaxX(screen) - NSWidth(f)));
    f.origin.y = MAX(NSMinY(screen), MIN(NSMinY(f), NSMaxY(screen) - NSHeight(f)));
    self.quiet++;
    [w setFrameOrigin:f.origin];
    self.quiet--;
}

- (void)setStations:(NSArray<NSString *> *)names current:(NSUInteger)index
{
    self.radio.stations = names;
    self.radio.current = index;
    [self.radio reload];
}

- (void)setShowStart:(NSString *)start end:(NSString *)end at:(double)at
{
    if (self.progressShown) return;   // con una puntata la scala è quella del tempo
    self.radio.scaleStart = start;
    self.radio.scaleEnd = end;
    self.radio.scaleAt = at;
    self.radio.scaleSeconds = 0;
}

- (void)restylePlayButton
{
    RTSetTitleColor(self.playButton, self.skin ? RTColor(self.skin.accentText) : nil);
}

- (void)setFloating:(BOOL)floating
{
    self.window.level = floating ? NSFloatingWindowLevel : NSNormalWindowLevel;
    ((NSPanel *)self.window).floatingPanel = floating;
    self.floatingBox.state = floating ? NSControlStateValueOn : NSControlStateValueOff;
    self.floatingItem.state = self.floatingBox.state;
}

- (void)showWithoutActivating
{
    [self.window orderFrontRegardless];
}

- (void)updateTitle:(NSString *)title artist:(NSString *)artist station:(NSString *)station quality:(NSString *)quality
            artwork:(NSImage *)artwork playing:(BOOL)playing active:(BOOL)active favorite:(BOOL)favorite
        canFavorite:(BOOL)canFavorite hasPrevious:(BOOL)hasPrevious hasNext:(BOOL)hasNext volume:(NSInteger)volume
{
    self.titleLabel.stringValue = title ?: @"";
    self.titleLabel.toolTip = title;
    self.artistLabel.stringValue = artist ?: @"";
    self.artistLabel.toolTip = artist;
    NSMutableArray *bits = [NSMutableArray array];
    if (station.length) [bits addObject:station];
    if (quality.length) [bits addObject:quality];
    self.stationLabel.stringValue = [bits componentsJoinedByString:@" · "];
    self.artworkView.image = artwork ?: [self placeholder:playing];
    self.playButton.title = active ? @"❚❚" : @"▶︎";
    [self restylePlayButton];
    self.lastPlaying = playing;
    self.playButton.toolTip = active ? @"Spegni" : @"Accendi";
    self.previousButton.enabled = hasPrevious;
    self.nextButton.enabled = hasNext;
    self.favoriteButton.title = favorite ? @"★" : @"☆";
    if (self.skin && favorite) RTSetTitleColor(self.favoriteButton, RTColor(self.skin.star));
    self.favoriteButton.enabled = canFavorite && !favorite;
    self.lyricsButton.enabled = canFavorite;
    self.favoriteButton.toolTip = favorite ? @"Già nei brani preferiti" : @"Aggiungi ai brani preferiti (⌃⌥F)";
    if (self.volumeSlider.integerValue != volume) self.volumeSlider.integerValue = volume;
    self.volumeValue.stringValue = [NSString stringWithFormat:@"%ld%%", (long)volume];

    RTRadioView *r = self.radio;
    if (!r) return;
    r.title = title ?: @"";
    r.artist = artist ?: @"";
    r.station = self.stationLabel.stringValue;
    r.artwork = self.artworkView.image;
    r.active = active;
    r.favorite = favorite;
    r.canFavorite = r.canLyrics = canFavorite;
    r.hasPrevious = hasPrevious;
    r.hasNext = hasNext;
    r.volume = volume;
    [r reload];
}

- (void)setFollowState:(NSInteger)state
{
    _followState = state;
    self.radio.followState = state;
    self.radio.needsDisplay = YES;
    if (self.radioStyle) return;
    BOOL wasHidden = self.followButton.hidden;
    self.followButton.hidden = state < 0;
    if (wasHidden != self.followButton.hidden) [self layoutContent];
    self.followButton.state = state > 0 ? NSControlStateValueOn : NSControlStateValueOff;
    self.followButton.toolTip = state > 0 ? @"Programma seguito: ti avviso prima che inizi (clic: non seguire più)"
                                          : @"Segui questo programma: ti avviso prima che inizi";
}

/// Al posto della copertina: l'icona della radio in grigio su fondo chiaro.
- (NSImage *)placeholder:(BOOL)playing
{
    NSImage *radio = RTStatusIconImage(playing ? RTStatusIconOn : RTStatusIconOff);
    return [NSImage imageWithSize:NSMakeSize(142, 142) flipped:NO drawingHandler:^BOOL(NSRect rect) {
        [(self.skin ? RTColor(self.skin.cover) : [NSColor colorWithCalibratedWhite:0.5 alpha:0.12]) setFill];
        NSRectFill(rect);
        NSRect r = NSInsetRect(rect, 40, 40);
        [radio drawInRect:r fromRect:NSZeroRect operation:NSCompositingOperationSourceOver fraction:0.35];
        return YES;
    }];
}

#pragma mark - Azioni

- (void)previous:(id)sender { [self.delegate nowPlayingPrevious]; }
- (void)togglePlay:(id)sender { [self.delegate nowPlayingTogglePlay]; }
- (void)next:(id)sender { [self.delegate nowPlayingNext]; }
- (void)favorite:(id)sender { [self.delegate nowPlayingFavorite]; }
- (void)follow:(id)sender { [self.delegate nowPlayingFollow]; }
- (void)openSite:(id)sender { [self.delegate nowPlayingOpenSite]; }
- (void)lyrics:(id)sender { [self.delegate nowPlayingLyrics]; }
- (void)volumeChanged:(NSSlider *)sender
{
    self.volumeValue.stringValue = [NSString stringWithFormat:@"%ld%%", (long)sender.integerValue];   // subito, mentre si trascina
    [self.delegate nowPlayingVolumeChanged:sender.integerValue];
}

- (void)setOpensAtLaunch:(BOOL)atLaunch
{
    self.atLaunchBox.state = atLaunch ? NSControlStateValueOn : NSControlStateValueOff;
    self.atLaunchItem.state = self.atLaunchBox.state;
}

- (void)setVersion:(NSString *)version update:(NSString *)newVersion installing:(BOOL)installing
{
    NSString *label = version.length ? [@"RadioTray " stringByAppendingString:version] : @"";
    NSString *title = !newVersion.length ? @"" : installing ? @"Aggiornamento in corso…"
                                                           : [@"⬆︎ Aggiorna a " stringByAppendingString:newVersion];
    self.radio.version = version ?: @"";
    self.radio.updateTitle = title;
    self.radio.updateEnabled = !installing;
    if ([label isEqualToString:self.versionLabel.stringValue] && [title isEqualToString:self.updateButton.title]
        && self.updateButton.enabled == !installing) return;
    self.versionLabel.stringValue = label;
    self.updateButton.title = title;
    self.updateButton.enabled = !installing;
    [self layoutContent];
}

- (void)update:(id)sender { [self.delegate nowPlayingUpdate]; }

- (void)atLaunchChanged:(NSButton *)sender
{
    [self.delegate nowPlayingAtLaunchChanged:sender.state == NSControlStateValueOn];
}

- (void)floatingChanged:(NSButton *)sender
{
    BOOL floating = sender.state == NSControlStateValueOn;
    [self setFloating:floating];
    [self.delegate nowPlayingFloatingChanged:floating];
}

- (void)toggleFloating:(id)sender
{
    self.floatingBox.state = self.floatingBox.state == NSControlStateValueOn ? NSControlStateValueOff : NSControlStateValueOn;
    [self floatingChanged:self.floatingBox];
}

- (void)toggleAtLaunch:(id)sender
{
    [self setOpensAtLaunch:self.atLaunchBox.state != NSControlStateValueOn];
    [self atLaunchChanged:self.atLaunchBox];
}

#pragma mark - Radio d'epoca

- (void)radioPressed:(NSString *)key
{
    if ([key isEqualToString:@"prev"]) [self previous:nil];
    else if ([key isEqualToString:@"play"]) [self togglePlay:nil];
    else if ([key isEqualToString:@"next"]) [self next:nil];
    else if ([key isEqualToString:@"fav"]) [self favorite:nil];
    else if ([key isEqualToString:@"follow"]) [self follow:nil];
    else if ([key isEqualToString:@"lyrics"]) [self lyrics:nil];
    else if ([key isEqualToString:@"update"]) [self update:nil];
}

- (void)radioVolume:(NSInteger)volume { [self.delegate nowPlayingVolumeChanged:volume]; }
- (void)radioStation:(NSString *)name { [self.delegate nowPlayingChooseStation:name]; }
- (void)radioSeek:(NSTimeInterval)seconds { [self.delegate nowPlayingSeekTo:seconds]; }

- (void)windowWillClose:(NSNotification *)notification
{
    [self flushPosition];
    [self.delegate nowPlayingClosed];
}

#pragma mark - Trascina e ascolta (la finestra passa al suo delegato i messaggi del trascinamento)

- (NSDragOperation)draggingEntered:(id<NSDraggingInfo>)sender
{
    return NSDragOperationCopy;
}

- (BOOL)performDragOperation:(id<NSDraggingInfo>)sender
{
    return [self.delegate nowPlayingDropped:[sender draggingPasteboard]];
}

- (void)setProgress:(NSTimeInterval)position duration:(NSTimeInterval)duration
{
    BOOL shown = position >= 0;
    NSString *pos = shown ? [self clock:position] : @"";
    NSString *dur = shown && duration > 0 ? [self clock:duration] : @"";
    BOOL relayout = shown != self.progressShown || (dur.length > 0) != (self.progressDur.stringValue.length > 0);
    self.progressShown = shown;
    self.progressPos.stringValue = pos;
    self.progressDur.stringValue = dur;
    if (duration > 0) {
        self.progressSlider.maxValue = duration;
        self.progressSlider.doubleValue = MIN(MAX(0, position), duration);
    }
    if (relayout) [self layoutContent];
    if (shown) {
        self.radio.scaleStart = pos;
        self.radio.scaleEnd = dur;
        self.radio.scaleAt = duration > 0 ? MIN(1, MAX(0, position / duration)) : -1;
        self.radio.scaleSeconds = duration;
    }
}

- (NSString *)clock:(NSTimeInterval)seconds
{
    long long s = (long long)MAX(0, floor(seconds));
    return s >= 3600 ? [NSString stringWithFormat:@"%lld:%02lld:%02lld", s / 3600, s / 60 % 60, s % 60]
                     : [NSString stringWithFormat:@"%lld:%02lld", s / 60, s % 60];
}

- (void)progressChanged:(NSSlider *)sender
{
    [self.delegate nowPlayingSeekTo:sender.doubleValue];
}

- (void)setSeekMode:(BOOL)seek
{
    self.radio.seekMode = seek;
    self.previousButton.title = seek ? @"−30" : @"◀︎";
    self.nextButton.title = seek ? @"+30" : @"▶︎▶︎";
    self.previousButton.toolTip = seek ? @"Indietro di 30 secondi" : @"Stazione precedente";
    self.nextButton.toolTip = seek ? @"Avanti di 30 secondi" : @"Stazione successiva";
}

@end
