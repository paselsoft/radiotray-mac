// Disegna la finestra In riproduzione in vari stati (un PNG per ognuno) e prova i clic sulla radio d'epoca.
//   window_images <cartella>
#import <Cocoa/Cocoa.h>
#import "../src/RTNowPlayingWindowController.h"
#import "../src/RTRadioView.h"
#import "../src/RTFavoritesWindowController.h"
#import "../src/RTFavoriteTracks.h"

static int failures = 0;
#define EXPECT(got, want) do { NSString *g = (got) ?: @"(nil)", *w = (want); if (![g isEqualToString:w]) { failures++; \
    printf("ERRORE riga %d: \"%s\" invece di \"%s\"\n", __LINE__, g.UTF8String, w.UTF8String); } } while (0)

@interface RTNowPlayingWindowController (Prove)
- (void)windowDidResize:(NSNotification *)notification;
@end

@interface Recorder : NSObject <RTNowPlayingDelegate>
@property (nonatomic, copy, nullable) NSString *last;
@end
@implementation Recorder
- (void)nowPlayingPrevious { self.last = @"prev"; }
- (void)nowPlayingTogglePlay { self.last = @"play"; }
- (void)nowPlayingNext { self.last = @"next"; }
- (void)nowPlayingFavorite { self.last = @"fav"; }
- (void)nowPlayingFollow { self.last = @"follow"; }
- (void)nowPlayingOpenSite { self.last = @"site"; }
- (void)nowPlayingLyrics { self.last = @"lyrics"; }
- (void)nowPlayingVolumeChanged:(NSInteger)volume { self.last = [NSString stringWithFormat:@"volume %ld", (long)volume]; }
- (void)nowPlayingFloatingChanged:(BOOL)floating { self.last = @"floating"; }
- (void)nowPlayingAtLaunchChanged:(BOOL)atLaunch { self.last = @"launch"; }
- (void)nowPlayingClosed {}
- (void)nowPlayingHideTitleChanged:(BOOL)hide {}
- (BOOL)nowPlayingDropped:(NSPasteboard *)pasteboard { return NO; }
- (void)nowPlayingUpdate { self.last = @"update"; }
- (void)nowPlayingSeekTo:(NSTimeInterval)seconds { self.last = [NSString stringWithFormat:@"seek %.0f", seconds]; }
- (void)nowPlayingChooseStation:(NSString *)name { self.last = [@"station " stringByAppendingString:name]; }
@end

static NSString *folder;

static void save(RTNowPlayingWindowController *c, NSSize size, NSString *name)
{
    [c.window setContentSize:size];
    [c windowDidResize:[NSNotification notificationWithName:NSWindowDidResizeNotification object:c.window]];
    NSView *v = c.window.contentView;
    NSBitmapImageRep *rep = [[NSBitmapImageRep alloc] initWithBitmapDataPlanes:NULL pixelsWide:(NSInteger)size.width * 2 pixelsHigh:(NSInteger)size.height * 2
                                                                 bitsPerSample:8 samplesPerPixel:4 hasAlpha:YES isPlanar:NO
                                                                colorSpaceName:NSCalibratedRGBColorSpace bytesPerRow:0 bitsPerPixel:0];
    rep.size = size;
    [v cacheDisplayInRect:v.bounds toBitmapImageRep:rep];
    [[rep representationUsingType:NSBitmapImageFileTypePNG properties:@{}] writeToFile:[folder stringByAppendingPathComponent:[name stringByAppendingString:@".png"]] atomically:YES];
}

static RTRadioView *radioIn(RTNowPlayingWindowController *c)
{
    for (NSView *v in c.window.contentView.subviews) if ([v isKindOfClass:[RTRadioView class]]) return (RTRadioView *)v;
    return nil;
}

static NSEvent *mouse(RTRadioView *v, NSEventType type, NSPoint p)
{
    return [NSEvent mouseEventWithType:type location:[v convertPoint:p toView:nil] modifierFlags:0 timestamp:0 windowNumber:v.window.windowNumber
                               context:nil eventNumber:0 clickCount:1 pressure:1];
}

static void drag(RTRadioView *v, NSPoint a, NSPoint b)
{
    [v mouseDown:mouse(v, NSEventTypeLeftMouseDown, a)];
    if (!NSEqualPoints(a, b)) [v mouseDragged:mouse(v, NSEventTypeLeftMouseDragged, b)];
    [v mouseUp:mouse(v, NSEventTypeLeftMouseUp, b)];
}

static NSString *click(Recorder *r, RTRadioView *v, NSString *control)
{
    r.last = nil;
    NSPoint p = [v pointFor:control];
    if (NSEqualPoints(p, NSZeroPoint)) return @"(comando assente)";
    drag(v, p, p);
    return r.last ?: @"(niente)";
}

int main(int argc, const char *argv[])
{
    @autoreleasepool {
        folder = argc > 1 ? [NSString stringWithUTF8String:argv[1]] : @".";
        [NSApplication sharedApplication];
        for (NSString *key in @[@"now-playing-size", @"now-playing-radio-size", @"now-playing-origin"]) [[NSUserDefaults standardUserDefaults] removeObjectForKey:key];

        NSImage *cover = [NSImage imageWithSize:NSMakeSize(300, 300) flipped:NO drawingHandler:^BOOL(NSRect rect) {
            [[[NSGradient alloc] initWithStartingColor:[NSColor colorWithSRGBRed:0.09 green:0.2 blue:0.31 alpha:1]
                                           endingColor:[NSColor colorWithSRGBRed:0.88 green:0.57 blue:0.3 alpha:1]] drawInRect:rect angle:-45];
            [[NSColor colorWithSRGBRed:0.96 green:0.85 blue:0.63 alpha:1] setFill];
            [[NSBezierPath bezierPathWithOvalInRect:NSMakeRect(130, 170, 100, 100)] fill];   // in alto a destra: si vede se è capovolta
            return YES;
        }];
        NSArray<NSString *> *stations = @[@"RTL 102.5", @"RDS 100% Grandi Successi", @"Radio Deejay", @"Radio 105", @"Virgin Radio", @"R101", @"Radio Monte Carlo",
                                          @"Radio Kiss Kiss", @"Radio Capital", @"Radio m2o", @"Radio 24", @"Radiofreccia", @"Radio Subasio"];
        Recorder *rec = [Recorder new];
        RTNowPlayingWindowController *c = [[RTNowPlayingWindowController alloc] initFloating:NO];
        c.delegate = rec;
        void (^song)(void) = ^{
            [c setSeekMode:NO];
            [c setProgress:-1 duration:0];
            [c setStations:stations current:6];
            [c setShowStart:@"22:00" end:@"24:00" at:0.56];
            [c updateTitle:@"Love’s Holiday" artist:@"Earth, Wind & Fire" station:@"Radio Monte Carlo · Monte Carlo Nights Story" quality:@"MP3 · 128 kbps"
                   artwork:cover playing:YES active:YES favorite:NO canFavorite:YES hasPrevious:YES hasNext:YES volume:80];
            [c setFollowState:-1];
            [c setVersion:@"1.44.0" update:nil installing:NO];
        };

        song();
        save(c, NSMakeSize(440, 170), @"0-classica-prima");

        [c setRadioStyle:@"radio-light"];
        song();
        NSSize start = [c.window contentRectForFrameRect:c.window.frame].size;
        EXPECT(NSStringFromSize(start), NSStringFromSize(NSMakeSize(600, 372)));
        save(c, NSMakeSize(600, 372), @"1-chiara");
        [c setRadioStyle:@"radio-dark"];
        save(c, NSMakeSize(600, 372), @"2-scura");
        save(c, NSMakeSize(440, 170), @"3-compatta-scura");
        [c setRadioStyle:@"radio-light"];
        save(c, NSMakeSize(440, 170), @"4-compatta-chiara");
        save(c, NSMakeSize(900, 480), @"5-grande");

        // clic nella forma grande
        [c.window setContentSize:NSMakeSize(600, 372)];
        RTRadioView *v = radioIn(c);
        EXPECT(click(rec, v, @"prev"), @"prev");
        EXPECT(click(rec, v, @"play"), @"play");
        EXPECT(click(rec, v, @"next"), @"next");
        EXPECT(click(rec, v, @"fav"), @"fav");
        EXPECT(click(rec, v, @"lyrics"), @"lyrics");
        EXPECT(click(rec, v, @"follow"), @"(niente)");             // nessun programma da seguire
        EXPECT(click(rec, v, @"station:Radio Kiss Kiss"), @"station Radio Kiss Kiss");
        song();
        EXPECT(click(rec, v, @"station:Radio Monte Carlo"), @"(niente)");   // è già quella in ascolto
        EXPECT(click(rec, v, @"scale:0.5"), @"(niente)");          // nel programma in onda non ci si sposta
        rec.last = nil;
        NSPoint k = [v pointFor:@"volume"];
        drag(v, k, NSMakePoint(k.x, k.y + 50));                    // in giù: più piano
        EXPECT(rec.last, @"volume 50");
        rec.last = nil;
        k = [v pointFor:@"stations"];
        drag(v, k, NSMakePoint(k.x + 30, k.y));                    // due scatti avanti
        EXPECT(rec.last, @"station Radio Capital");
        // premuto e lasciato fuori dal tasto: niente
        rec.last = nil;
        drag(v, [v pointFor:@"play"], NSMakePoint(5, 5));
        EXPECT(rec.last ?: @"(niente)", @"(niente)");

        // forma compatta
        song();
        [c.window setContentSize:NSMakeSize(440, 170)];
        EXPECT(click(rec, v, @"play"), @"play");
        EXPECT(click(rec, v, @"station:R101"), @"station R101");
        EXPECT(click(rec, v, @"lyrics"), @"(comando assente)");

        // programma da seguire e versione nuova
        song();
        [c updateTitle:@"Tutto Esaurito" artist:@"con Marco Galli, Pierluigi Pardo e Giovanni Capuano · 07:00–10:00 · mancano 55 min" station:@"Radio 105 · FM 96.1" quality:nil
               artwork:cover playing:YES active:YES favorite:NO canFavorite:NO hasPrevious:YES hasNext:YES volume:35];
        [c setStations:stations current:3];
        [c setFollowState:1];
        [c setVersion:@"1.44.0" update:@"1.45.0" installing:NO];
        save(c, NSMakeSize(600, 372), @"6-programma-e-aggiornamento");
        EXPECT(click(rec, v, @"follow"), @"follow");

        // puntata: scala del tempo
        [c setSeekMode:YES];
        [c setProgress:748 duration:6364];
        [c updateTitle:@"#801: Il tuo errore preferito, una puntata dal titolo molto lungo che non ci sta" artist:@"EasyApple" station:@"12:28 di 1:46:04" quality:nil
               artwork:nil playing:YES active:YES favorite:NO canFavorite:NO hasPrevious:YES hasNext:YES volume:80];
        [c setFollowState:-1];
        save(c, NSMakeSize(600, 372), @"7-puntata");
        EXPECT(click(rec, v, @"scale:0.5"), @"seek 3182");
        save(c, NSMakeSize(440, 170), @"8-puntata-compatta");
        EXPECT(click(rec, v, @"scale:0.25"), @"seek 1591");

        // radio spenta, molte stazioni
        song();
        NSMutableArray *many = [NSMutableArray array];
        for (int i = 1; i <= 40; i++) [many addObject:[NSString stringWithFormat:@"Stazione %d", i]];
        [c setStations:many current:20];
        [c updateTitle:@"Radio spenta" artist:nil station:@"Stazione 21" quality:nil artwork:nil playing:NO active:NO favorite:NO canFavorite:NO
           hasPrevious:YES hasNext:YES volume:0];
        [c setShowStart:@"" end:@"" at:-1];
        save(c, NSMakeSize(600, 372), @"9-spenta-molte-stazioni");

        // nomi lunghi vicini: se ne mostrano meno, ma interi
        song();
        NSArray *rmc = @[@"Radio Kiss Kiss", @"Radio Capital", @"Radio m2o", @"Radio 24", @"Radiofreccia", @"Radio Subasio", @"RMC Nights", @"RMC Romantic",
                         @"RMC R&B", @"RMC Love Songs", @"RMC Hits", @"Radio Italia Solo Musica", @"RMC New Classics", @"RMC Duets"];
        [c setStations:rmc current:8];
        save(c, NSMakeSize(600, 372), @"10-nomi-lunghi");
        [c setRadioStyle:@"radio-dark"];
        save(c, NSMakeSize(600, 372), @"11-nomi-lunghi-scura");

        // "Radio m2o" accanto alla lancetta di Radio 24 e una riga piccola troppo lunga
        [c setStations:@[@"RTL 102.5", @"Virgin Radio", @"R101", @"Radio Monte Carlo", @"Radio Kiss Kiss", @"Radio Capital", @"Radio m2o", @"Radio 24", @"Radiofreccia",
                         @"Radio Subasio", @"RMC Nights", @"RMC Romantic", @"RMC R&B", @"RMC Love Songs", @"RMC Hits"] current:7];
        [c updateTitle:@"Leoni per Agnelli" artist:@"con Manuel Agnelli · 19:10–20:00 · mancano 26 min"
               station:@"Radio 24 · FM 103.5 · A seguire alle 20:00: GR · Giornale Radio" quality:@"AAC · 48 kbps"
               artwork:cover playing:YES active:YES favorite:NO canFavorite:NO hasPrevious:YES hasNext:YES volume:80];
        save(c, NSMakeSize(600, 372), @"12-lancetta-e-riga-piccola");

        // ritorno alla finestra normale: identica a prima
        [c setRadioStyle:nil];
        song();
        EXPECT(NSStringFromSize([c.window contentRectForFrameRect:c.window.frame].size), NSStringFromSize(NSMakeSize(440, 170)));
        save(c, NSMakeSize(440, 170), @"0-classica-dopo");
        NSData *before = [NSData dataWithContentsOfFile:[folder stringByAppendingPathComponent:@"0-classica-prima.png"]];
        NSData *after = [NSData dataWithContentsOfFile:[folder stringByAppendingPathComponent:@"0-classica-dopo.png"]];
        EXPECT([before isEqualToData:after] ? @"identica" : @"diversa", @"identica");
        // Brani preferiti: dopo una sincronizzazione l'elenco è un oggetto nuovo, e la finestra deve mostrare quello
        RTFavoriteTracks *old = [RTFavoriteTracks new], *synced = [RTFavoriteTracks new];
        [old addTitle:@"Uno" artist:@"A" station:@"" date:[NSDate date] alreadyPresent:NULL];
        for (NSString *t in @[@"Uno", @"Due", @"Tre"]) [synced addTitle:t artist:@"A" station:@"" date:[NSDate date] alreadyPresent:NULL];
        RTFavoritesWindowController *f = [[RTFavoritesWindowController alloc] initWithTracks:old path:[folder stringByAppendingPathComponent:@"brani.json"]];
        NSString *(^count)(void) = ^{ return [NSString stringWithFormat:@"%lu", (unsigned long)[[f valueForKey:@"shown"] count]]; };
        EXPECT(count(), @"1");
        [f reloadWithTracks:synced];
        EXPECT(count(), @"3");

        // la posizione: si ricorda dove la metti tu, non dove la sposta RadioTray
        NSUserDefaults *defaults = [NSUserDefaults standardUserDefaults];
        NSString *key = @"now-playing-origin";
        NSRect area = NSScreen.mainScreen.visibleFrame;
        void (^wait)(NSTimeInterval) = ^(NSTimeInterval s) { [[NSRunLoop currentRunLoop] runUntilDate:[NSDate dateWithTimeIntervalSinceNow:s]]; };
        NSString *mine = NSStringFromPoint(NSMakePoint(NSMinX(area) + 50, NSMinY(area) + 60));
        RTNowPlayingWindowController *(^launch)(NSString *) = ^(NSString *origin) {   // come all'avvio dell'app
            [defaults setObject:origin forKey:key];
            RTNowPlayingWindowController *n = [[RTNowPlayingWindowController alloc] initFloating:NO];
            [n setRadioStyle:@"radio-dark"];
            [n setHidesTitleBar:YES];
            [n restorePosition];
            return n;
        };
        RTNowPlayingWindowController *p = launch(mine);
        EXPECT(NSStringFromPoint(p.window.frame.origin), mine);
        wait(0.8);
        EXPECT([defaults stringForKey:key], mine);
        NSString *moved = NSStringFromPoint(NSMakePoint(NSMinX(area) + 90, NSMinY(area) + 100));
        [p.window setFrameOrigin:NSPointFromString(moved)];
        wait(0.8);
        EXPECT([defaults stringForKey:key], moved);
        [p setRadioStyle:nil];            // cambiare aspetto o barra del titolo non la sposta
        [p setHidesTitleBar:NO];
        [p setRadioStyle:@"radio-light"];
        wait(0.8);
        EXPECT(NSStringFromPoint(p.window.frame.origin), moved);
        EXPECT([defaults stringForKey:key], moved);
        // spostata da macOS perché cambiano gli schermi: torna al suo posto
        [p.window setFrameOrigin:NSPointFromString(mine)];
        [[NSNotificationCenter defaultCenter] postNotificationName:NSApplicationDidChangeScreenParametersNotification object:nil];
        wait(1.4);
        EXPECT(NSStringFromPoint(p.window.frame.origin), moved);
        EXPECT([defaults stringForKey:key], moved);
        // spostata e subito chiusa l'app: si ricorda lo stesso
        [p.window setFrameOrigin:NSPointFromString(mine)];
        [[NSNotificationCenter defaultCenter] postNotificationName:NSApplicationWillTerminateNotification object:nil];
        EXPECT([defaults stringForKey:key], mine);
        // ricordata sotto il Dock: si vede intera, e il punto ricordato resta quello
        NSString *low = NSStringFromPoint(NSMakePoint(NSMinX(area) + 50, NSMinY(area) - 40));
        p = launch(low);
        EXPECT(NSStringFromPoint(p.window.frame.origin), NSStringFromPoint(NSMakePoint(NSMinX(area) + 50, NSMinY(area))));
        wait(0.8);
        EXPECT([defaults stringForKey:key], low);
        [defaults removeObjectForKey:key];

        printf(failures ? "%d errori\n" : "finestra: tutto bene\n", failures);
    }
    return failures ? 1 : 0;
}
