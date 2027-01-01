#import "RTAppDelegate.h"
#import "RTBookmarks.h"
#import "RTFileWatcher.h"
#import "RTMediaKeys.h"
#import "RTNotifier.h"
#import "RTPlayer.h"
#import "RTSearchWindowController.h"
#import "RTStationEditorController.h"
#import "RTStationCheckWindowController.h"
#import "RTLoginItem.h"
#import "RTFavoriteTracks.h"
#import "RTFavoritesWindowController.h"
#import "RTHotKeys.h"
#import "RTUpdateChecker.h"
#import "RTArtwork.h"
#import "RTAlarm.h"
#import "RTBackup.h"
#import "RTAudioWatcher.h"
#import "RTNetworkWatcher.h"
#import "RTRadioBrowser.h"
#import "RTPlaylistParser.h"
#import "RTHttpsUpgrade.h"
#import "RTAudioOutputs.h"
#import "RTScrobbler.h"
#import "RTOnAir.h"
#import "RTLyricsWindowController.h"
#import "RTProgramsWindowController.h"
#import "RTArtistWatcher.h"
#import "RTStats.h"
#import "RTStatsWindowController.h"
#import "RTShows.h"
#import "RTShowsWindowController.h"
#import "RTNowPlayingWindowController.h"
#import "RTStationLogo.h"
#import "RTSettings.h"
#import "RTStatusIcon.h"
#import "RTTableCell.h"
#import "RTStreamResolver.h"
#import "RTTrackInfo.h"
#import "RTRemote.h"
#import "RTRemoteController.h"
#import "RTSkin.h"
#import "RTRadioDial.h"
#import "RTBookmarksSync.h"
#import "RTPodcasts.h"
#import "RTPodcastLibrary.h"
#import "RTSeriesLibrary.h"

static const NSUInteger RTMenuLineLength = 48;
static const NSInteger RTMaxSleepMinutes = 24 * 60;

/// Sottomenu "Riascolta" di un programma: le puntate si scaricano quando si apre.
@interface RTEpisodesMenu : NSMenu <NSMenuDelegate>
@property (nonatomic, copy) NSDictionary *show;
@property (nonatomic) BOOL filled;
@property (nonatomic, strong) NSMenuItem *loadingItem;
@property (nonatomic, copy) void (^willOpen)(RTEpisodesMenu *menu);
@property (nonatomic, copy, nullable) NSString *raiPath;   // programma Rai: puntate da RaiPlay Sound
@end

@implementation RTEpisodesMenu
- (void)menuWillOpen:(NSMenu *)menu
{
    if (self.willOpen) self.willOpen(self);
}
@end

@interface RTAppDelegate () <NSMenuDelegate, RTPlayerDelegate, RTMediaKeysDelegate, RTSearchWindowDelegate, RTStationEditorDelegate, RTStationCheckDelegate, RTFavoritesWindowDelegate, RTNowPlayingDelegate, RTAudioWatcherDelegate, RTNetworkWatcherDelegate, RTOnAirDelegate, RTProgramsDelegate, RTArtistWatcherDelegate, RTShowsDelegate, RTRemoteDataSource, NSWindowDelegate>
@property (nonatomic, strong) NSStatusItem *statusItem;
@property (nonatomic, strong) NSMenu *menu;
@property (nonatomic, strong) NSMenuItem *trackItem;
@property (nonatomic, strong) NSMenuItem *actionItem;
@property (nonatomic, strong) NSMenuItem *volumeItem;
@property (nonatomic, strong) NSMenuItem *previousItem;
@property (nonatomic, strong) NSMenuItem *nextItem;
@property (nonatomic, strong) NSMenuItem *sleepItem;
@property (nonatomic, strong) NSMenuItem *addStationItem;
@property (nonatomic, strong) NSSlider *volumeSlider;
@property (nonatomic, strong) NSTextField *volumeValue;
@property (nonatomic, strong) NSMutableArray<NSMenuItem *> *stationItems;
@property (nonatomic, strong) NSCache<NSString *, NSImage *> *menuLogoCache;     // loghi 16×16 per il menu
@property (nonatomic, strong) NSMutableArray<RTStation *> *logoQueue;            // loghi da cercare, uno alla volta
@property (nonatomic) BOOL logoQueueRunning;

@property (nonatomic, strong) RTSettings *settings;
@property (nonatomic, strong) RTBookmarks *bookmarks;
@property (nonatomic, strong) RTPlayer *player;
@property (nonatomic, strong) RTStreamResolver *resolver;
@property (nonatomic, strong) RTFileWatcher *bookmarksWatcher;
@property (nonatomic, strong) RTMediaKeys *mediaKeys;
@property (nonatomic, strong, nullable) RTSearchWindowController *searchWindow;
@property (nonatomic, strong, nullable) RTStationEditorController *stationEditor;
@property (nonatomic, strong, nullable) RTStationCheckWindowController *stationCheck;
@property (nonatomic, strong) RTFavoriteTracks *favorites;
@property (nonatomic, strong, nullable) RTFavoritesWindowController *favoritesWindow;
@property (nonatomic, strong) RTFavoriteTracks *history;          // brani ascoltati di recente
@property (nonatomic, strong) NSMenuItem *historyItem;
@property (nonatomic, strong) RTHotKeys *hotKeys;
@property (nonatomic, copy) NSArray<NSString *> *hotKeyFailures;
@property (nonatomic, copy, nullable) NSString *availableUpdate;   // versione più recente trovata su GitHub
@property (nonatomic, strong, nullable) NSURL *availableUpdateURL;
@property (nonatomic, copy, nullable) NSDictionary<NSString *, id> *availableRelease;   // con "dmg" e "sha256" se si installa dall'app
@property (nonatomic) BOOL installingUpdate;
@property (nonatomic) BOOL launchUpdateCheckDone;   // il primo controllo dopo l'avvio si fa sempre (per il pulsante della finestra)
@property (nonatomic, copy, nullable) void (^exportNameUpdater)(void);   // pannello "Esporta come playlist" aperto
@property (nonatomic, strong, nullable) id scrollMonitor;
@property (nonatomic) CGFloat scrollAccumulator;
@property (nonatomic, strong, nullable) NSImage *trackArtwork;     // copertina del brano in ascolto
@property (nonatomic, strong) NSTimer *ticker;                     // ogni 30 s: sveglia e tempo di ascolto
@property (nonatomic, strong, nullable) NSDate *lastTick;
@property (nonatomic, strong, nullable) NSTimer *fadeTimer;        // volume crescente della sveglia
@property (nonatomic, strong) NSMenuItem *alarmItem;
@property (nonatomic, strong, nullable) NSImage *trackArtworkFull;  // copertina grande, per la finestra
@property (nonatomic, strong) NSMenuItem *qualityItem;
@property (nonatomic, strong) NSMenuItem *ignoreTitlesItem;
@property (nonatomic, strong) NSMenuItem *outputItem;
@property (nonatomic, strong) NSMenuItem *scheduleItem;
@property (nonatomic, strong) NSMenuItem *followItem;      // "☆ Segui questo programma"
@property (nonatomic, strong) NSMenuItem *replayItem;      // "⟲ Riascolta le ultime puntate" del programma in onda
@property (nonatomic, strong, nullable) RTStation *episodeStation;   // puntata in ascolto (Riascolta), non una stazione
@property (nonatomic, copy, nullable) NSDictionary *episodeInfo;      // la puntata in ascolto (titolo, url, durata)
@property (nonatomic, strong, nullable) NSTimer *episodeTimer;        // ogni secondo: tempo della puntata e posizione salvata
@property (nonatomic, strong, nullable) NSDate *lastPositionSave;
@property (nonatomic, copy, nullable) NSString *onAirProgramPath;     // Rai: pagina RaiPlay Sound del programma in onda
@property (nonatomic, strong) NSMenuItem *seekBackItem, *seekForwardItem;
// podcast del sito dei podcast: elenco (ogni ora dal sito) e stato condiviso con il sito (posizioni, ascoltate, coda)
@property (nonatomic, strong) RTPodcastState *podcastState;
@property (nonatomic, copy, nullable) NSArray<NSDictionary *> *podcastShows;
@property (nonatomic, strong, nullable) NSDate *podcastsLoadedAt;
@property (nonatomic) BOOL podcastsLoading;
@property (nonatomic) long long podcastsAddedAt;   // i podcast aggiunti dal sito (Scopri) com'erano all'ultimo caricamento
@property (nonatomic, strong) NSMenu *podcastsMenu;
@property (nonatomic, strong) NSMenuItem *podcastQueueItem, *podcastDoneItem, *podcastLinkItem;
// serie TV del sito delle serie: catalogo, episodi delle serie seguite, stato condiviso (seguite, viste)
@property (nonatomic, strong) RTSeriesState *seriesState;
@property (nonatomic, copy, nullable) NSDictionary<NSString *, NSDictionary *> *seriesTitles;
@property (nonatomic, strong, nullable) NSDate *seriesCatalogAt, *seriesCheckedAt;
@property (nonatomic, strong) NSMutableDictionary<NSString *, NSArray *> *seriesEpisodes;
@property (nonatomic) BOOL seriesLoading;
@property (nonatomic, strong) NSMenu *seriesMenu;
@property (nonatomic, strong) NSMutableDictionary<NSString *, NSDictionary *> *episodesCache;   // podcast → {at, list}
@property (nonatomic, strong) NSMenuItem *todayItem;       // "Palinsesto di oggi"
@property (nonatomic, strong) NSMenuItem *followedItem;    // "Programmi seguiti"
@property (nonatomic, strong) NSMenu *alertMenu;           // Preferenze ▸ Avviso dei programmi seguiti
@property (nonatomic, strong) NSMenuItem *siteItem;         // "Apri il sito di …"
@property (nonatomic, strong) NSMenuItem *fmItem;           // "FM 90.3 (anche …) · Roma (città)"
@property (nonatomic, strong) NSMenu *fmMenu;               // Preferenze ▸ Frequenze FM
@property (nonatomic, strong) NSMutableDictionary<NSString *, id> *homepages;   // indirizzo → sito trovato (NSNull = nessuno)
@property (nonatomic, strong, nullable) NSData *schedulesData;   // palinsesti già pronti (scaricati o dell'app)
@property (nonatomic, strong, nullable) NSDate *nextSchedulesCheck;
@property (nonatomic, strong) NSMenuItem *syncItem;         // Preferenze ▸ Sincronizza le stazioni
@property (nonatomic) BOOL syncing;
@property (nonatomic, strong) NSDate *nextSync;
@property (nonatomic, copy) NSString *syncToken;            // letta dal portachiavi una volta sola
@property (nonatomic, strong) NSMutableSet<NSString *> *showAlerts;   // avvisi già dati (chiave + ora di inizio)
@property (nonatomic, strong) NSMenuItem *nowPlayingItem;
@property (nonatomic, strong) RTRemoteController *remote;
@property (nonatomic) NSInteger skinMonth;                         // mese della skin applicata alla finestra          // telecomando dal telefono
@property (nonatomic, strong, nullable) NSMenuItem *remoteItem;
@property (nonatomic, copy, nullable) NSString *remoteMenuAddress;  // indirizzo per cui è fatto il sottomenu
@property (nonatomic, strong, nullable) RTNowPlayingWindowController *nowPlayingWindow;
@property (nonatomic, copy, nullable) NSString *dialGroup;            // gruppo delle stazioni sulla scala della radio d'epoca
@property (nonatomic, strong) RTAudioWatcher *audioWatcher;
@property (nonatomic, strong) RTNetworkWatcher *networkWatcher;
@property (nonatomic, strong, nullable) RTLyricsWindowController *lyricsWindow;
@property (nonatomic, strong, nullable) RTProgramsWindowController *programsWindow;
@property (nonatomic, strong, nullable) NSDate *programStopAt;       // un programma con durata spegne la radio a quest'ora
@property (nonatomic, copy, nullable) NSString *programStopStation;
@property (nonatomic, strong) RTArtistWatcher *artistWatcher;     // "Avvisami quando passa…"
@property (nonatomic, strong, nullable) RTStatsWindowController *statsWindow;
@property (nonatomic, strong, nullable) RTShowsWindowController *showsWindow;
@property (nonatomic, copy, nullable) NSDictionary *currentShow;          // programma del palinsesto personale in onda
@property (nonatomic, strong, nullable) NSImage *showImage;
@property (nonatomic, strong, nullable) NSImage *showImageThumb;
@property (nonatomic, strong) NSMenuItem *watchItem;
@property (nonatomic, strong) RTOnAir *onAir;                        // titoli dai siti delle radio
@property (nonatomic, copy, nullable) NSString *onAirProgram;        // programma in onda (Rai, parlato)
@property (nonatomic, copy, nullable) NSString *onAirNext;           // programma successivo dal servizio (Rai)
@property (nonatomic, strong, nullable) NSDate *onAirNextStart;
@property (nonatomic, copy, nullable) NSString *nextShowText;        // "A seguire alle 20:00: …"
@property (nonatomic, copy, nullable) NSString *onAirProgramCover;   // indirizzo della sua immagine
@property (nonatomic, strong, nullable) NSImage *programImage;
@property (nonatomic, strong, nullable) NSImage *programImageThumb;
@property (nonatomic, strong, nullable) NSTimer *fadeOutTimer;     // spegnimento graduale del timer
@property (nonatomic) BOOL pausedByLock;
@property (nonatomic, strong, nullable) NSImage *stationLogo;       // logo della stazione corrente
@property (nonatomic, strong, nullable) NSImage *stationLogoThumb;
@property (nonatomic, copy, nullable) NSString *stationCoverURL;     // copertina indicata dalla radio (RDS)
@property (nonatomic, copy, nullable) NSString *stationCoverTitle;   // per quale titolo
@property (nonatomic) BOOL pausedByHeadphones;

// stazione scelta (anche se spenta). currentGroup nil = indirizzo aperto con "Apri URL…"
@property (nonatomic, copy, nullable) NSString *currentGroup;
@property (nonatomic, copy, nullable) NSString *currentStation;
@property (nonatomic, strong, nullable) RTStation *adhocStation;
@property (nonatomic, copy, nullable) NSArray<NSString *> *pendingOpenFiles;   // doppio clic su un .pls prima dell'avvio
@property (nonatomic) BOOL launched;
@property (nonatomic) BOOL adhocNamed;   // il nome viene dal server (icy-name), non dall'indirizzo
@property (nonatomic, strong) RTTrackInfo *track;
@property (nonatomic) BOOL playingNotified;
@property (nonatomic) BOOL userStopped;

@property (nonatomic, strong, nullable) NSTimer *sleepTimer;
@end

@implementation RTAppDelegate

#pragma mark - Avvio

- (void)applicationDidFinishLaunching:(NSNotification *)notification
{
    self.settings = [RTSettings shared];
    [self installMainMenu];
    if (self.settings.dockIcon) [NSApp setActivationPolicy:NSApplicationActivationPolicyRegular];
    self.stationItems = [NSMutableArray array];
    self.menuLogoCache = [NSCache new];
    self.logoQueue = [NSMutableArray array];
    self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
    self.resolver = [RTStreamResolver new];
    self.player = [RTPlayer new];
    self.player.delegate = self;
    self.player.volume = self.settings.volume;
    self.player.outputDeviceUID = [self availableOutputUID];
    [RTNotifier shared];

    [self installDefaultBookmarksIfNeeded];
    NSString *error = nil;
    self.bookmarks = [RTBookmarks bookmarksWithContentsOfFile:self.settings.bookmarksPath error:&error];
    if (!self.bookmarks) {
        self.bookmarks = [RTBookmarks new];
        [self showAlert:@"Impossibile caricare le stazioni" text:error];
    }

    // ultima stazione ascoltata (se esiste ancora)
    NSString *g = self.settings.lastGroup, *s = self.settings.lastStation;
    if (g && s && [self.bookmarks stationNamed:s inGroup:g]) {
        self.currentGroup = g;
        self.currentStation = s;
    }

    self.statusItem = [[NSStatusBar systemStatusBar] statusItemWithLength:NSSquareStatusItemLength];
    self.menu = [NSMenu new];
    self.menu.delegate = self;
    self.menu.autoenablesItems = NO;
    self.statusItem.menu = self.menu;
    [self buildMenu];
    // trascina e ascolta anche sull'icona nella barra dei menu (la finestra passa il trascinamento al delegato)
    [self.statusItem.button.window registerForDraggedTypes:@[NSPasteboardTypeFileURL, NSPasteboardTypeURL, NSPasteboardTypeString]];
    self.statusItem.button.window.delegate = self;

    // ricarica automatica quando il file delle stazioni viene salvato
    __weak typeof(self) weakSelf = self;
    self.bookmarksWatcher = [[RTFileWatcher alloc] initWithPath:self.settings.bookmarksPath changeHandler:^{
        [weakSelf reloadBookmarksInteractive:NO];
        [weakSelf.stationEditor reloadFromDisk];
        [weakSelf stationsChangedHere];
    }];
    [self.bookmarksWatcher start];

    self.mediaKeys = [RTMediaKeys new];
    self.mediaKeys.delegate = self;
    [self.mediaKeys start];

    NSString *favoritesError = nil;
    self.favorites = [RTFavoriteTracks tracksWithContentsOfFile:[self favoritesPath] error:&favoritesError];
    if (!self.favorites) {
        // file illeggibile: si riparte con un elenco vuoto (il file viene riscritto al primo brano aggiunto)
        NSLog(@"RadioTray: %@", favoritesError);
        self.favorites = [RTFavoriteTracks new];
    }

    self.history = [RTFavoriteTracks tracksWithContentsOfFile:[self historyPath] error:NULL] ?: [RTFavoriteTracks new];

    // pulsante "★ Preferito" nelle notifiche dei brani
    __weak typeof(self) weakSelf2 = self;
    [RTNotifier shared].favoriteHandler = ^(NSDictionary<NSString *, NSString *> *track) {
        [weakSelf2 addFavoriteTitle:track[@"title"] ?: @"" artist:track[@"artist"] ?: @"" station:track[@"station"] ?: @""];
    };

    self.hotKeys = [RTHotKeys new];
    self.hotKeyFailures = @[];
    [self applyHotKeys];
    [self installScrollWheelVolume];
    __weak typeof(self) weakSelfForUpdate = self;
    [RTNotifier shared].updateHandler = ^{ [weakSelfForUpdate offerUpdate]; };
    [self checkForUpdatesManually:NO];
    [self loadPodcasts];
    if ([[NSProcessInfo processInfo].arguments containsObject:@"--aggiornato"]) {
        NSString *version = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"CFBundleShortVersionString"] ?: @"";
        [[RTNotifier shared] notifyTitle:@"RadioTray è stato aggiornato"
                                 message:[NSString stringWithFormat:@"Ora hai la versione %@.", version]];
    }

    // ogni 30 secondi: radiosveglia e tempo di ascolto delle stazioni
    self.lastTick = [NSDate date];
    self.ticker = [NSTimer scheduledTimerWithTimeInterval:30 target:self selector:@selector(tick:) userInfo:nil repeats:YES];
    self.ticker.tolerance = 5;
    [self tick:nil];

    self.audioWatcher = [RTAudioWatcher new];
    self.audioWatcher.delegate = self;
    [self.audioWatcher start];
    self.onAir = [RTOnAir new];
    self.onAir.delegate = self;
    self.artistWatcher = [RTArtistWatcher new];
    self.artistWatcher.delegate = self;
    self.artistWatcher.artists = self.settings.watchArtists;
    if (self.settings.watchArtists.count) [self.artistWatcher start];
    __weak typeof(self) weakSelfForListen = self;
    [RTNotifier shared].listenHandler = ^(NSDictionary<NSString *, NSString *> *info) {
        if (info[@"group"] && info[@"station"]) [weakSelfForListen playStationNamed:info[@"station"] inGroup:info[@"group"]];
    };
    self.networkWatcher = [RTNetworkWatcher new];
    self.networkWatcher.delegate = self;
    [self.networkWatcher start];
    if (self.settings.nowPlayingVisible || self.settings.nowPlayingAtLaunch) [self showNowPlaying:NO];
    self.remote = [RTRemoteController new];
    self.remote.dataSource = self;
    self.remote.token = self.settings.remoteToken;
    if (self.settings.remoteControl) {
        NSString *problem = [self.remote start];
        if (problem) NSLog(@"RadioTray: telecomando non avviato: %@", problem);
    }

    // se l'app è stata spostata, l'avvio al login deve puntare al nuovo percorso
    [RTLoginItem refreshAppPath:[NSBundle mainBundle].bundlePath];

    // al risveglio dallo stop la connessione è quasi sempre morta: si ricollega
    [[NSWorkspace sharedWorkspace].notificationCenter addObserver:self selector:@selector(systemDidWake:)
                                                             name:NSWorkspaceDidWakeNotification object:nil];
    [self refresh];
    self.launched = YES;
    if (self.pendingOpenFiles) {
        NSArray *files = self.pendingOpenFiles;
        self.pendingOpenFiles = nil;
        [self playPlaylistFile:files.firstObject];
    }
}

#pragma mark - Trascina e ascolta

/// Doppio clic (o "Apri con") su un file .pls / .m3u: arriva anche prima della fine dell'avvio.
- (void)application:(NSApplication *)sender openFiles:(NSArray<NSString *> *)filenames
{
    if (!self.launched) self.pendingOpenFiles = filenames;
    else [self playPlaylistFile:filenames.firstObject];
    [sender replyToOpenOrPrint:NSApplicationDelegateReplySuccess];
}

/// La prima stazione del file parte subito, come "Apri URL…"; dal menu poi "Aggiungi alle stazioni".
- (BOOL)playPlaylistFile:(NSString *)path
{
    if (!path) return NO;
    if (![RTPlaylistParser isPlaylistFileName:path]) {
        [self showAlert:@"Trascina e ascolta" text:@"Si possono trascinare un link a una radio o un file .pls / .m3u."];
        return NO;
    }
    NSString *problem = nil;
    NSData *data = [NSData dataWithContentsOfFile:path];
    NSArray *stations = data ? [RTPlaylistParser stationsFromPlaylistData:data fileName:path.lastPathComponent problem:&problem] : nil;
    if (!stations.count) {
        [self showAlert:[NSString stringWithFormat:@"Impossibile ascoltare «%@»", path.lastPathComponent]
                   text:problem ?: @"Il file non si può leggere."];
        return NO;
    }
    NSDictionary *first = stations.firstObject;
    RTStation *station = [RTStation new];
    station.name = first[@"name"];
    station.url = first[@"url"];
    station.mirrors = first[@"mirrors"] ?: @[];
    self.adhocNamed = YES;   // il nome è quello della playlist
    [self playStation:station group:nil];
    return YES;
}

- (BOOL)playLink:(NSString *)link
{
    NSURL *url = [NSURL URLWithString:link];
    if (!url.host.length) return NO;
    self.settings.lastOpenedURL = link;
    self.adhocNamed = NO;   // il nome arriverà dal server (icy-name), intanto l'indirizzo
    RTStation *station = [RTStation new];
    station.name = url.host;
    station.url = link;
    [self playStation:station group:nil];
    return YES;
}

/// File o link trascinato (sulla finestra In riproduzione o sull'icona nella barra dei menu).
- (BOOL)playFromPasteboard:(NSPasteboard *)pasteboard
{
    NSArray<NSURL *> *files = [pasteboard readObjectsForClasses:@[[NSURL class]] options:@{ NSPasteboardURLReadingFileURLsOnlyKey: @YES }];
    if (files.count) return [self playPlaylistFile:files.firstObject.path];
    NSArray<NSURL *> *urls = [pasteboard readObjectsForClasses:@[[NSURL class]] options:nil];
    NSString *link = [RTPlaylistParser linkFromText:urls.firstObject.absoluteString]
                     ?: [RTPlaylistParser linkFromText:[pasteboard stringForType:NSPasteboardTypeString]];
    if (link) return [self playLink:link];
    [self showAlert:@"Trascina e ascolta" text:@"Nel testo trascinato non c'è un indirizzo web."];
    return NO;
}

- (BOOL)nowPlayingDropped:(NSPasteboard *)pasteboard
{
    return [self playFromPasteboard:pasteboard];
}

// trascinamento sull'icona: questi messaggi arrivano dalla finestra del pulsante nella barra dei menu
- (NSDragOperation)draggingEntered:(id<NSDraggingInfo>)sender
{
    return NSDragOperationCopy;
}

- (BOOL)performDragOperation:(id<NSDraggingInfo>)sender
{
    return [self playFromPasteboard:[sender draggingPasteboard]];
}

- (void)applicationWillTerminate:(NSNotification *)notification
{
    [self.player stop];
    [[NSUserDefaults standardUserDefaults] synchronize];
}

/// Un'app della barra dei menu non mostra un menu principale, ma serve lo stesso perché nei campi
/// di testo (ricerca, Apri URL…) funzionino ⌘X ⌘C ⌘V ⌘A ⌘Z e perché ⌘W chiuda le finestre.
- (void)installMainMenu
{
    NSMenu *main = [NSMenu new];
    NSMenuItem *appItem = [main addItemWithTitle:@"RadioTray" action:NULL keyEquivalent:@""];
    NSMenu *appMenu = [[NSMenu alloc] initWithTitle:@"RadioTray"];
    NSMenuItem *about = [appMenu addItemWithTitle:@"Informazioni su RadioTray" action:@selector(about:) keyEquivalent:@""];
    about.target = self;
    [appMenu addItem:[NSMenuItem separatorItem]];
    [appMenu addItemWithTitle:@"Nascondi RadioTray" action:@selector(hide:) keyEquivalent:@"h"];
    [appMenu addItem:[NSMenuItem separatorItem]];
    [appMenu addItemWithTitle:@"Esci da RadioTray" action:@selector(terminate:) keyEquivalent:@"q"];
    appItem.submenu = appMenu;

    NSMenuItem *editItem = [main addItemWithTitle:@"Composizione" action:NULL keyEquivalent:@""];
    NSMenu *edit = [[NSMenu alloc] initWithTitle:@"Composizione"];
    [edit addItemWithTitle:@"Annulla" action:@selector(undo:) keyEquivalent:@"z"];
    NSMenuItem *redo = [edit addItemWithTitle:@"Ripeti" action:@selector(redo:) keyEquivalent:@"z"];
    redo.keyEquivalentModifierMask = NSEventModifierFlagCommand | NSEventModifierFlagShift;
    [edit addItem:[NSMenuItem separatorItem]];
    [edit addItemWithTitle:@"Taglia" action:@selector(cut:) keyEquivalent:@"x"];
    [edit addItemWithTitle:@"Copia" action:@selector(copy:) keyEquivalent:@"c"];
    [edit addItemWithTitle:@"Incolla" action:@selector(paste:) keyEquivalent:@"v"];
    [edit addItemWithTitle:@"Seleziona tutto" action:@selector(selectAll:) keyEquivalent:@"a"];
    editItem.submenu = edit;

    NSMenuItem *windowItem = [main addItemWithTitle:@"Finestra" action:NULL keyEquivalent:@""];
    NSMenu *window = [[NSMenu alloc] initWithTitle:@"Finestra"];
    [window addItemWithTitle:@"Chiudi" action:@selector(performClose:) keyEquivalent:@"w"];
    [window addItemWithTitle:@"Contrai" action:@selector(performMiniaturize:) keyEquivalent:@"m"];
    windowItem.submenu = window;

    NSApp.mainMenu = main;
}

- (void)installDefaultBookmarksIfNeeded
{
    NSString *path = self.settings.bookmarksPath;
    if ([[NSFileManager defaultManager] fileExistsAtPath:path]) return;
    NSString *bundled = [[NSBundle mainBundle] pathForResource:@"bookmarks" ofType:@"json"];
    if (bundled) {
        [[NSFileManager defaultManager] copyItemAtPath:bundled toPath:path error:NULL];
    } else {
        [@"[]\n" writeToFile:path atomically:YES encoding:NSUTF8StringEncoding error:NULL];
    }
}

- (void)systemDidWake:(NSNotification *)note
{
    if (self.player.state == RTPlayerStateStopped) return;
    // si lascia alla rete qualche secondo per tornare su
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(4 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
        if (self.player.state != RTPlayerStateStopped) [self.player reconnectNow];
    });
}

#pragma mark - Menu

- (NSMenuItem *)addItem:(NSString *)title action:(SEL)action to:(NSMenu *)menu
{
    NSMenuItem *item = [[NSMenuItem alloc] initWithTitle:title action:action keyEquivalent:@""];
    item.target = self;
    [menu addItem:item];
    return item;
}

- (NSMenuItem *)stationItem:(RTStation *)station group:(RTGroup *)group
{
    NSMenuItem *item = [[NSMenuItem alloc] initWithTitle:station.name action:@selector(stationChosen:) keyEquivalent:@""];
    item.target = self;
    item.representedObject = @[group.name, station.name];
    item.toolTip = station.url;
    if (self.settings.menuLogos) item.image = [self menuLogoForStation:station];
    [self.stationItems addObject:item];
    return item;
}

#pragma mark - Loghi nel menu

- (NSString *)menuLogoKey:(RTStation *)station
{
    return [NSString stringWithFormat:@"%@\n%@", station.url, station.image ?: @""];
}

/// Logo piccolo della stazione se è già in cache; altrimenti lo si cerca in sottofondo.
- (nullable NSImage *)menuLogoForStation:(RTStation *)station
{
    NSString *key = [self menuLogoKey:station];
    NSImage *cached = [self.menuLogoCache objectForKey:key];
    if (cached) return cached;
    NSData *data = [[RTStationLogo shared] cachedLogoForStationURL:station.url image:station.image];
    NSImage *image = data ? [[NSImage alloc] initWithData:data] : nil;
    if (image && image.size.width >= 8) {
        NSImage *small = [RTTableCell thumbnail:image side:16];
        [self.menuLogoCache setObject:small forKey:key];
        return small;
    }
    if (!station.image.length && [[RTStationLogo shared] knownMissingForStationURL:station.url]) return nil;
    [self queueLogoSearch:station];
    return nil;
}

- (void)queueLogoSearch:(RTStation *)station
{
    for (RTStation *s in self.logoQueue) if ([s.url isEqualToString:station.url]) return;
    [self.logoQueue addObject:station];
    if (!self.logoQueueRunning) [self searchNextLogo];
}

- (void)searchNextLogo
{
    RTStation *station = self.logoQueue.firstObject;
    if (!station) {
        self.logoQueueRunning = NO;
        return;
    }
    self.logoQueueRunning = YES;
    __weak typeof(self) weakSelf = self;
    [[RTStationLogo shared] logoForStation:station.name url:station.url image:station.image completion:^(NSData *data) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf) return;
        [strongSelf.logoQueue removeObject:station];
        NSImage *image = data ? [[NSImage alloc] initWithData:data] : nil;
        if (image && image.size.width >= 8 && strongSelf.settings.menuLogos) {
            NSImage *small = [RTTableCell thumbnail:image side:16];
            [strongSelf.menuLogoCache setObject:small forKey:[strongSelf menuLogoKey:station]];
            for (NSMenuItem *item in strongSelf.stationItems) {
                if ([item.toolTip isEqualToString:station.url]) item.image = small;
            }
        }
        // una pausa tra una ricerca e l'altra: l'archivio è gratuito
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.3 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
            [weakSelf searchNextLogo];
        });
    }];
}

- (void)toggleMenuLogos:(id)sender
{
    self.settings.menuLogos = !self.settings.menuLogos;
    if (!self.settings.menuLogos) [self.logoQueue removeAllObjects];
    [self buildMenu];
    [self refresh];
}

- (void)addRootStationsTo:(NSMenu *)menu
{
    RTGroup *root = [self.bookmarks groupNamed:RTRootGroupName];
    for (RTStation *s in root.stations) [menu addItem:[self stationItem:s group:root]];
}

- (NSMenuItem *)buildVolumeItem
{
    NSView *view = [[NSView alloc] initWithFrame:NSMakeRect(0, 0, 250, 26)];

    NSTextField *label = [NSTextField labelWithString:@"Volume"];
    label.font = [NSFont menuFontOfSize:0];
    label.frame = NSMakeRect(20, 4, 56, 18);
    [view addSubview:label];

    NSSlider *slider = [NSSlider sliderWithValue:self.player.volume minValue:0 maxValue:100
                                          target:self action:@selector(volumeChanged:)];
    slider.continuous = YES;
    slider.controlSize = NSControlSizeSmall;
    slider.frame = NSMakeRect(76, 3, 124, 20);
    [view addSubview:slider];
    self.volumeSlider = slider;

    NSTextField *value = [NSTextField labelWithString:@""];
    value.font = [NSFont monospacedDigitSystemFontOfSize:[NSFont smallSystemFontSize] weight:NSFontWeightRegular];
    value.alignment = NSTextAlignmentRight;
    value.frame = NSMakeRect(202, 5, 38, 16);
    [view addSubview:value];
    self.volumeValue = value;

    NSMenuItem *item = [[NSMenuItem alloc] initWithTitle:@"Volume" action:NULL keyEquivalent:@""];
    item.view = view;
    return item;
}

- (void)buildMenu
{
    [self.menu removeAllItems];
    [self.stationItems removeAllObjects];

    if (self.availableUpdate) {
        BOOL install = [self canInstallUpdate];
        NSString *title = self.installingUpdate ? [NSString stringWithFormat:@"⬆︎ Aggiornamento a RadioTray %@ in corso…", self.availableUpdate]
                        : [NSString stringWithFormat:install ? @"⬆︎ Installa RadioTray %@…" : @"⬆︎ Scarica RadioTray %@…", self.availableUpdate];
        NSMenuItem *update = [self addItem:title action:self.installingUpdate ? nil : install ? @selector(installUpdate:) : @selector(openUpdatePage:)
                                        to:self.menu];
        update.toolTip = @"È disponibile una versione più recente";
        [self.menu addItem:[NSMenuItem separatorItem]];
    }
    self.trackItem = [self addItem:@"Fermo" action:@selector(copyTrack:) to:self.menu];
    self.followItem = [self addItem:@"☆ Segui questo programma" action:@selector(toggleFollowCurrentShow:) to:self.menu];
    self.followItem.indentationLevel = 1;
    self.followItem.hidden = YES;
    self.replayItem = [self addItem:@"⟲ Riascolta le ultime puntate" action:NULL to:self.menu];
    self.replayItem.indentationLevel = 1;
    self.replayItem.hidden = YES;
    self.actionItem = [self addItem:@"Accendi" action:@selector(togglePlay:) to:self.menu];
    self.seekBackItem = [self addItem:@"⏪ Indietro di 30 secondi" action:@selector(seekBack:) to:self.menu];
    self.seekForwardItem = [self addItem:@"⏩ Avanti di 30 secondi" action:@selector(seekForward:) to:self.menu];
    self.seekBackItem.hidden = self.seekForwardItem.hidden = YES;
    self.podcastQueueItem = [self addItem:@"+ Aggiungi alla coda" action:@selector(togglePodcastQueue:) to:self.menu];
    self.podcastDoneItem = [self addItem:@"✓ Segna come ascoltata" action:@selector(markPodcastDone:) to:self.menu];
    self.podcastLinkItem = [self addItem:@"Pagina della puntata" action:@selector(openPodcastEpisodePage:) to:self.menu];
    self.podcastQueueItem.hidden = self.podcastDoneItem.hidden = self.podcastLinkItem.hidden = YES;
    self.volumeItem = [self buildVolumeItem];
    [self.menu addItem:self.volumeItem];
    self.qualityItem = [[NSMenuItem alloc] initWithTitle:@"" action:NULL keyEquivalent:@""];
    self.qualityItem.enabled = NO;
    self.qualityItem.indentationLevel = 1;
    [self.menu addItem:self.qualityItem];
    self.fmItem = [[NSMenuItem alloc] initWithTitle:@"" action:NULL keyEquivalent:@""];
    self.fmItem.enabled = NO;
    self.fmItem.indentationLevel = 1;
    self.fmItem.hidden = YES;
    [self.menu addItem:self.fmItem];
    self.ignoreTitlesItem = [self addItem:@"Ignora i titoli di questa stazione" action:@selector(toggleIgnoreTitles:) to:self.menu];
    self.ignoreTitlesItem.indentationLevel = 1;
    self.ignoreTitlesItem.toolTip = @"Per le radio che mandano titoli sbagliati o vecchi: al loro posto si vede il logo";
    self.scheduleItem = [self addItem:@"Palinsesto…" action:@selector(openSchedule:) to:self.menu];
    self.scheduleItem.indentationLevel = 1;
    self.scheduleItem.toolTip = @"Apre nel browser la pagina ufficiale del palinsesto della radio";
    self.siteItem = [self addItem:@"Apri il sito della stazione" action:@selector(openStationSite:) to:self.menu];
    self.siteItem.indentationLevel = 1;
    self.siteItem.toolTip = @"Il sito della radio: quello salvato nella stazione, oppure lo cerca RadioTray (e lo ricorda)";
    self.outputItem = [self addItem:@"Uscita audio" action:NULL to:self.menu];
    self.outputItem.indentationLevel = 1;
    self.outputItem.submenu = [[NSMenu alloc] initWithTitle:@"Uscita audio"];
    [self.menu addItem:[NSMenuItem separatorItem]];

    // le stazioni più ascoltate, sempre a portata di mano
    NSArray<NSArray<NSString *> *> *top = [self mostPlayedStations:5];
    if (top.count) {
        NSMenuItem *header = [self addItem:@"Più ascoltate" action:NULL to:self.menu];
        header.enabled = NO;
        for (NSArray<NSString *> *key in top) {
            RTGroup *g = [self.bookmarks groupNamed:key[0]];
            RTStation *st = [self.bookmarks stationNamed:key[1] inGroup:key[0]];
            NSMenuItem *item = [self stationItem:st group:g];
            item.indentationLevel = 1;
            double hours = [self.settings.listeningSeconds[[self listeningKeyForGroup:key[0] station:key[1]]] doubleValue] / 3600.0;
            item.toolTip = [NSString stringWithFormat:@"%@ · ascoltata per %@", g.isRoot ? @"senza gruppo" : g.name,
                            hours >= 1 ? [NSString stringWithFormat:@"%.0f ore", hours]
                                       : [NSString stringWithFormat:@"%.0f minuti", hours * 60]];
            [self.menu addItem:item];
        }
        [self.menu addItem:[NSMenuItem separatorItem]];
    }

    BOOL rootBottom = self.settings.rootGroupAtBottom;
    if (!rootBottom) [self addRootStationsTo:self.menu];
    for (RTGroup *group in self.bookmarks.groups) {
        if (group.isRoot) continue;
        NSMenuItem *groupItem = [[NSMenuItem alloc] initWithTitle:group.name action:NULL keyEquivalent:@""];
        NSMenu *sub = [[NSMenu alloc] initWithTitle:group.name];
        sub.autoenablesItems = NO;
        for (RTStation *s in group.stations) [sub addItem:[self stationItem:s group:group]];
        if (group.stations.count == 0) {
            NSMenuItem *empty = [self addItem:@"(nessuna stazione)" action:NULL to:sub];
            empty.enabled = NO;
        }
        groupItem.submenu = sub;
        [self.menu addItem:groupItem];
    }
    if (rootBottom) [self addRootStationsTo:self.menu];
    if (self.bookmarks.stationCount == 0) {
        NSMenuItem *none = [self addItem:@"Nessuna stazione: usa Cerca stazioni… o Preferenze ▸ Modifica stazioni…" action:NULL to:self.menu];
        none.enabled = NO;
    }
    [self.menu addItem:[NSMenuItem separatorItem]];

    self.previousItem = [self addItem:@"Stazione precedente" action:@selector(previousStation:) to:self.menu];
    self.nextItem = [self addItem:@"Stazione successiva" action:@selector(nextStation:) to:self.menu];
    [self addItem:@"Cerca stazioni…" action:@selector(searchStations:) to:self.menu];
    [self addItem:@"Brani preferiti…" action:@selector(openFavorites:) to:self.menu];
    NSMenuItem *podcasts = [self addItem:@"🎧 Podcast" action:NULL to:self.menu];
    self.podcastsMenu = [[NSMenu alloc] initWithTitle:@"Podcast"];
    self.podcastsMenu.autoenablesItems = NO;
    self.podcastsMenu.delegate = self;
    podcasts.submenu = self.podcastsMenu;
    NSMenuItem *series = [self addItem:@"📺 Serie TV" action:NULL to:self.menu];
    self.seriesMenu = [[NSMenu alloc] initWithTitle:@"Serie TV"];
    self.seriesMenu.autoenablesItems = NO;
    self.seriesMenu.delegate = self;
    series.submenu = self.seriesMenu;
    [self addItem:@"Statistiche…" action:@selector(openStats:) to:self.menu];
    self.watchItem = [self addItem:@"Avvisami quando passa…" action:@selector(configureWatch:) to:self.menu];
    self.watchItem.toolTip = @"Scrivi i tuoi artisti preferiti: quando uno passa su un'altra delle tue stazioni arriva un avviso";
    self.nowPlayingItem = [self addItem:@"Finestra In riproduzione" action:@selector(toggleNowPlaying:) to:self.menu];
    self.remoteItem = [[NSMenuItem alloc] initWithTitle:@"Telecomando dal telefono" action:NULL keyEquivalent:@""];
    self.remoteItem.hidden = YES;
    self.remoteMenuAddress = nil;
    [self.menu addItem:self.remoteItem];
    self.historyItem = [[NSMenuItem alloc] initWithTitle:@"Ascoltati di recente" action:NULL keyEquivalent:@""];
    [self.menu addItem:self.historyItem];
    [self addItem:@"Apri URL…" action:@selector(openURL:) to:self.menu];
    self.addStationItem = [self addItem:@"Aggiungi alle stazioni…" action:@selector(addCurrentStation:) to:self.menu];
    self.sleepItem = [self addItem:@"Timer di spegnimento…" action:@selector(sleepTimerChosen:) to:self.menu];
    self.alarmItem = [self addItem:@"Radiosveglia…" action:@selector(configureAlarm:) to:self.menu];
    self.todayItem = [self addItem:@"Palinsesto di oggi" action:NULL to:self.menu];
    self.todayItem.submenu = [[NSMenu alloc] initWithTitle:@"Palinsesto di oggi"];
    self.todayItem.submenu.autoenablesItems = NO;
    self.followedItem = [self addItem:@"Programmi seguiti" action:NULL to:self.menu];
    self.followedItem.submenu = [[NSMenu alloc] initWithTitle:@"Programmi seguiti"];
    self.followedItem.submenu.autoenablesItems = NO;
    [self addItem:@"Palinsesti di tutte le radio (sito)" action:@selector(openSchedulesSite:) to:self.menu].toolTip =
        @"Cosa va in onda adesso su tutte le radio, il palinsesto del giorno e le frequenze FM, nel browser";
    [self addItem:@"Palinsesto personale…" action:@selector(openShows:) to:self.menu].toolTip =
        @"I programmi che segui, con orari e foto: si vedono al posto del logo quando vanno in onda";
    [self addItem:@"Programmi…" action:@selector(openPrograms:) to:self.menu].toolTip =
        @"Altre accensioni programmate: per esempio il giornale radio alle 18:00 per 30 minuti";
    [self.menu addItem:[NSMenuItem separatorItem]];

    NSMenuItem *prefs = [[NSMenuItem alloc] initWithTitle:@"Preferenze" action:NULL keyEquivalent:@""];
    NSMenu *prefsMenu = [[NSMenu alloc] initWithTitle:@"Preferenze"];
    prefsMenu.autoenablesItems = NO;
    [self addItem:@"Modifica stazioni…" action:@selector(openStationEditor:) to:prefsMenu];
    [self addItem:@"Verifica le stazioni…" action:@selector(openStationCheck:) to:prefsMenu];
    [self addItem:@"Modifica il file JSON in TextEdit…" action:@selector(editBookmarks:) to:prefsMenu];
    [self addItem:@"Mostra il file delle stazioni nel Finder" action:@selector(revealBookmarks:) to:prefsMenu];
    [self addItem:@"Ricarica stazioni" action:@selector(reloadBookmarks:) to:prefsMenu];
    [self addItem:@"Aggiungi le radio italiane consigliate" action:@selector(addItalianStations:) to:prefsMenu];
    [prefsMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Notifiche" action:@selector(toggleNotifications:) to:prefsMenu].tag = 1;
    [self addItem:@"Notifiche dettagliate (connessione, arresto)" action:@selector(toggleVerbose:) to:prefsMenu].tag = 2;
    [self addItem:@"Separa titolo e artista" action:@selector(toggleSplit:) to:prefsMenu].tag = 3;
    [self addItem:@"Stazioni senza gruppo in fondo al menu" action:@selector(toggleRootBottom:) to:prefsMenu].tag = 4;
    [prefsMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Avvia RadioTray al login" action:@selector(toggleLoginItem:) to:prefsMenu].tag = 5;
    [self addItem:@"Scorciatoie da tastiera (⌃⌥)" action:@selector(toggleHotKeys:) to:prefsMenu].tag = 6;
    NSMenuItem *keysInfo = [[NSMenuItem alloc] initWithTitle:@"Elenco delle scorciatoie" action:NULL keyEquivalent:@""];
    NSMenu *keysMenu = [[NSMenu alloc] initWithTitle:@"Scorciatoie"];
    keysMenu.autoenablesItems = NO;
    for (NSString *d in [RTHotKeys descriptions]) {
        NSMenuItem *k = [keysMenu addItemWithTitle:d action:NULL keyEquivalent:@""];
        k.enabled = NO;
        k.tag = 1;
    }
    NSMenuItem *wheel = [keysMenu addItemWithTitle:@"Rotella sull'icona   Volume" action:NULL keyEquivalent:@""];
    wheel.enabled = NO;
    keysInfo.submenu = keysMenu;
    keysInfo.tag = 7;
    [prefsMenu addItem:keysInfo];
    NSMenuItem *fmPrefs = [[NSMenuItem alloc] initWithTitle:@"Frequenze FM" action:NULL keyEquivalent:@""];
    fmPrefs.toolTip = @"Accanto alla stazione, la frequenza su cui la ascolti anche con una radio normale nella tua zona";
    self.fmMenu = [[NSMenu alloc] initWithTitle:@"Frequenze FM"];
    self.fmMenu.autoenablesItems = NO;
    [self addItem:@"Non mostrarle" action:@selector(fmPlaceChosen:) to:self.fmMenu].representedObject = @"";
    [self.fmMenu addItem:[NSMenuItem separatorItem]];
    for (NSArray *p in @[@[@"RM-città", @"Roma (città)"], @[@"RM", @"Provincia di Roma"], @[@"SI-città", @"Siena (città)"], @[@"SI", @"Provincia di Siena"]])
        [self addItem:p[1] action:@selector(fmPlaceChosen:) to:self.fmMenu].representedObject = p[0];
    fmPrefs.submenu = self.fmMenu;
    [prefsMenu addItem:fmPrefs];
    NSMenuItem *alertItem = [[NSMenuItem alloc] initWithTitle:@"Avviso dei programmi seguiti" action:NULL keyEquivalent:@""];
    self.alertMenu = [[NSMenu alloc] initWithTitle:@"Avviso"];
    self.alertMenu.autoenablesItems = NO;
    for (NSNumber *m in @[@0, @5, @10, @15]) {
        NSMenuItem *it = [self addItem:m.integerValue == 0 ? @"All'inizio" : [NSString stringWithFormat:@"%@ minuti prima", m]
                                action:@selector(showAlertMinutesChosen:) to:self.alertMenu];
        it.representedObject = m;
    }
    alertItem.submenu = self.alertMenu;
    [prefsMenu addItem:alertItem];
    [self addItem:@"Controlla gli aggiornamenti automaticamente" action:@selector(toggleUpdateCheck:) to:prefsMenu].tag = 8;
    [self addItem:@"Installa gli aggiornamenti dall'app" action:@selector(toggleInstallUpdates:) to:prefsMenu].tag = 28;
    [prefsMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Titolo del brano nella barra dei menu" action:@selector(toggleTitleInBar:) to:prefsMenu].tag = 9;
    [self addItem:@"Copertine degli album" action:@selector(toggleArtwork:) to:prefsMenu].tag = 10;
    [self addItem:@"Loghi delle stazioni nel menu" action:@selector(toggleMenuLogos:) to:prefsMenu].tag = 18;
    [self addItem:@"Apri la finestra In riproduzione all'avvio" action:@selector(toggleNowPlayingAtLaunch:) to:prefsMenu].tag = 19;
    NSMenuItem *dock = [self addItem:@"Icona nel Dock" action:@selector(toggleDockIcon:) to:prefsMenu];
    dock.tag = 24;
    dock.toolTip = @"Clic sull'icona: finestra In riproduzione. Clic destro sull'icona: comandi e \"Mantieni nel Dock\"";
    NSMenuItem *https = [self addItem:@"Usa https quando la radio lo offre" action:@selector(togglePreferHTTPS:) to:prefsMenu];
    https.tag = 21;
    https.toolTip = @"Connessione cifrata: si prova da soli la versione https di ogni stazione http e la si usa se funziona";
    NSMenuItem *volumes = [self addItem:@"Ricorda il volume di ogni stazione" action:@selector(toggleStationVolumes:) to:prefsMenu];
    volumes.tag = 22;
    volumes.toolTip = @"Le radio non hanno tutte lo stesso volume: quello che scegli per una stazione torna ogni volta che la ascolti";
    NSMenuItem *listenBrainz = [self addItem:@"ListenBrainz…" action:@selector(configureListenBrainz:) to:prefsMenu];
    listenBrainz.tag = 23;
    listenBrainz.toolTip = @"Registra i brani ascoltati nel tuo profilo ListenBrainz (storico e statistiche)";
    NSMenuItem *report = [self addItem:@"Segnala gli ascolti all'archivio Radio Browser" action:@selector(toggleReportListening:) to:prefsMenu];
    report.tag = 20;
    report.toolTip = @"Come chiede l'archivio: aiuta a ordinare le stazioni per popolarità. Si manda solo l'indirizzo della stazione, una volta al giorno.";
    [self addItem:@"Azzera le stazioni più ascoltate" action:@selector(resetListening:) to:prefsMenu];
    self.syncItem = [[NSMenuItem alloc] initWithTitle:@"Sincronizza le stazioni" action:NULL keyEquivalent:@""];
    self.syncItem.submenu = [[NSMenu alloc] initWithTitle:@"Sincronizza"];
    self.syncItem.submenu.autoenablesItems = NO;
    self.syncItem.toolTip = @"Stesso elenco di stazioni su tutti i computer (Mac e Windows), attraverso GitHub";
    [prefsMenu addItem:self.syncItem];
    [self refreshSyncMenu];
    NSMenuItem *skinItem = [[NSMenuItem alloc] initWithTitle:@"Aspetto della finestra In riproduzione" action:NULL keyEquivalent:@""];
    NSMenu *skinMenu = [[NSMenu alloc] initWithTitle:@"Aspetto"];
    skinMenu.autoenablesItems = NO;
    [self addItem:@"Skin del mese (automatica)" action:@selector(skinChosen:) to:skinMenu].representedObject = @"auto";
    [self addItem:@"Classica (colori di macOS)" action:@selector(skinChosen:) to:skinMenu].representedObject = @"classic";
    [skinMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Radio d'epoca (chiara o scura come il Mac)" action:@selector(skinChosen:) to:skinMenu].representedObject = @"radio";
    [self addItem:@"Radio d'epoca chiara" action:@selector(skinChosen:) to:skinMenu].representedObject = @"radio-light";
    [self addItem:@"Radio d'epoca scura" action:@selector(skinChosen:) to:skinMenu].representedObject = @"radio-dark";
    [skinMenu addItem:[NSMenuItem separatorItem]];
    for (RTSkin *k in [RTSkin allSkins]) {
        NSMenuItem *m = [self addItem:[NSString stringWithFormat:@"Sempre %@ (%@)", k.name, k.theme] action:@selector(skinChosen:) to:skinMenu];
        m.representedObject = [NSString stringWithFormat:@"%ld", (long)k.month];
    }
    [skinMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Barra del titolo solo al passaggio del mouse" action:@selector(toggleHideTitle:) to:skinMenu].tag = 27;
    skinItem.submenu = skinMenu;
    skinItem.tag = 26;
    [prefsMenu addItem:skinItem];
    NSMenuItem *remote = [self addItem:@"Telecomando dal telefono" action:@selector(toggleRemote:) to:prefsMenu];
    remote.tag = 25;
    remote.toolTip = @"Una pagina web da aprire sull'iPhone (Safari) nella rete di casa: brano, comandi, volume e stazioni";

    [prefsMenu addItem:[NSMenuItem separatorItem]];
    NSMenuItem *pauseItem = [[NSMenuItem alloc] initWithTitle:@"Pausa automatica" action:NULL keyEquivalent:@""];
    NSMenu *pauseMenu = [[NSMenu alloc] initWithTitle:@"Pausa automatica"];
    pauseMenu.autoenablesItems = NO;
    [self addItem:@"Quando blocchi lo schermo" action:@selector(togglePauseOnLock:) to:pauseMenu].tag = 11;
    [self addItem:@"Quando stacchi le cuffie" action:@selector(togglePauseOnHeadphones:) to:pauseMenu].tag = 12;
    [pauseMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Riprendi quando torni (sblocco, cuffie)" action:@selector(toggleResume:) to:pauseMenu].tag = 13;
    pauseItem.submenu = pauseMenu;
    pauseItem.tag = 15;
    [prefsMenu addItem:pauseItem];

    NSMenuItem *backupItem = [[NSMenuItem alloc] initWithTitle:@"Backup" action:NULL keyEquivalent:@""];
    NSMenu *backupMenu = [[NSMenu alloc] initWithTitle:@"Backup"];
    backupMenu.autoenablesItems = NO;
    [self addItem:@"Esporta un backup…" action:@selector(exportBackup:) to:backupMenu];
    [self addItem:@"Importa un backup…" action:@selector(importBackup:) to:backupMenu];
    [backupMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Esporta stazioni come playlist (.m3u, .pls)…" action:@selector(exportPlaylist:) to:backupMenu];
    [backupMenu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Backup automatico su iCloud Drive (ogni giorno)" action:@selector(toggleICloudBackup:) to:backupMenu].tag = 14;
    [self addItem:@"Mostra i backup su iCloud Drive" action:@selector(revealICloudBackups:) to:backupMenu].tag = 16;
    backupItem.submenu = backupMenu;
    backupItem.tag = 17;
    [prefsMenu addItem:backupItem];
    [self addItem:@"Controlla gli aggiornamenti ora" action:@selector(checkUpdatesNow:) to:prefsMenu];
    prefs.submenu = prefsMenu;
    [self.menu addItem:prefs];

    [self addItem:@"Informazioni su RadioTray" action:@selector(about:) to:self.menu];
    NSMenuItem *quit = [self addItem:@"Esci da RadioTray" action:@selector(quit:) to:self.menu];
    quit.keyEquivalent = @"q";
}

- (void)menuWillOpen:(NSMenu *)menu
{
    if (menu == self.seriesMenu) {
        if (!self.seriesTitles || -[self.seriesCheckedAt timeIntervalSinceNow] > 1800) [self loadSeriesNotifying:NO];
        [self fillSeriesMenu];
        return;
    }
    if (menu == self.podcastsMenu) {
        if (!self.podcastShows || -[self.podcastsLoadedAt timeIntervalSinceNow] > 3600) [self loadPodcasts];
        [self fillPodcastsMenu];
        return;
    }
    [self buildOutputMenu];
    [self refreshSyncMenu];
    [self refresh];
}

#pragma mark - Uscita audio

/// L'uscita scelta, se è ancora collegata; altrimenti nil (quella di sistema).
- (NSString *)availableOutputUID
{
    NSString *uid = self.settings.outputDeviceUID;
    if (!uid) return nil;
    for (RTAudioOutput *o in [RTAudioOutputs outputs]) if ([o.uid isEqualToString:uid]) return uid;
    return nil;
}

- (void)buildOutputMenu
{
    NSMenu *menu = self.outputItem.submenu;
    [menu removeAllItems];
    NSArray<RTAudioOutput *> *outputs = [RTAudioOutputs outputs];
    NSString *chosen = [self availableOutputUID];
    NSString *systemUID = [RTAudioOutputs defaultOutputUID];
    NSString *systemName = nil;
    for (RTAudioOutput *o in outputs) if ([o.uid isEqualToString:systemUID]) systemName = o.name;
    NSMenuItem *system = [self addItem:systemName ? [NSString stringWithFormat:@"Come il Mac (%@)", systemName] : @"Come il Mac"
                                action:@selector(outputChosen:) to:menu];
    system.toolTip = @"L'uscita scelta in Preferenze di Sistema ▸ Suono";
    system.state = chosen ? NSControlStateValueOff : NSControlStateValueOn;
    [menu addItem:[NSMenuItem separatorItem]];
    for (RTAudioOutput *o in outputs) {
        NSMenuItem *item = [self addItem:o.name action:@selector(outputChosen:) to:menu];
        item.representedObject = o.uid;
        item.state = [o.uid isEqualToString:chosen] ? NSControlStateValueOn : NSControlStateValueOff;
    }
    NSString *chosenName = nil;
    for (RTAudioOutput *o in outputs) if ([o.uid isEqualToString:chosen]) chosenName = o.name;
    self.outputItem.title = chosenName ? [NSString stringWithFormat:@"Uscita audio: %@", RTTruncate(chosenName, 28)] : @"Uscita audio";
}

- (void)outputChosen:(NSMenuItem *)sender
{
    NSString *uid = sender.representedObject;
    self.settings.outputDeviceUID = uid;
    self.player.outputDeviceUID = uid;
    NSLog(@"RadioTray: uscita audio %@", uid ? sender.title : @"di sistema");
    [self buildOutputMenu];
    [self refresh];
}

#pragma mark - Volume di ogni stazione

- (void)rememberStationVolume
{
    NSString *key = [self currentStationKey];
    if (!self.settings.stationVolumes || !key || self.fadeTimer || self.fadeOutTimer) return;
    NSMutableDictionary *d = [self.settings.volumeForStation mutableCopy];
    d[key] = @(self.player.volume);
    self.settings.volumeForStation = d;
}

/// Volume ricordato per la stazione appena scelta (non durante il volume crescente della sveglia).
- (void)applyStationVolume
{
    NSString *key = [self currentStationKey];
    if (!self.settings.stationVolumes || !key || self.fadeTimer) return;
    NSNumber *v = self.settings.volumeForStation[key];
    if (![v isKindOfClass:[NSNumber class]]) return;
    NSInteger volume = MAX(0, MIN(100, v.integerValue));
    if (volume == self.player.volume) return;
    self.player.volume = volume;
    self.settings.volume = volume;
}

- (NSString *)currentStationLabel
{
    return self.currentStation ? [NSString stringWithFormat:@"«%@»", RTTruncate(self.currentStation, 36)] : nil;
}

/// La stazione scelta: dai preferiti, oppure quella aperta con "Apri URL…".
- (RTStation *)currentStationObject
{
    if (!self.currentStation) return nil;
    if (!self.currentGroup) return self.adhocStation;
    return [self.bookmarks stationNamed:self.currentStation inGroup:self.currentGroup];
}

/// Stazioni del gruppo corrente e posizione di quella scelta (NSNotFound se non c'è).
- (NSArray<RTStation *> *)currentGroupStations:(NSUInteger *)index
{
    *index = NSNotFound;
    if (!self.currentGroup || !self.currentStation) return @[];
    NSArray<RTStation *> *stations = [self.bookmarks groupNamed:self.currentGroup].stations ?: @[];
    for (NSUInteger i = 0; i < stations.count; i++) {
        if ([stations[i].name isEqualToString:self.currentStation]) {
            *index = i;
            break;
        }
    }
    return stations;
}

- (void)refresh
{
    [self updateNowPlayingVersion];
    RTPlayerState state = self.player.state;
    BOOL active = state != RTPlayerStateStopped;

    // icona e suggerimento
    RTStatusIconStyle style = state == RTPlayerStatePlaying ? RTStatusIconOn
                            : (active ? RTStatusIconConnecting : RTStatusIconOff);
    self.statusItem.button.image = RTStatusIconImage(style);
    [self updateMenuBarTitle];
    NSMutableString *tip = [NSMutableString stringWithString:@"RadioTray"];
    if (active && self.currentStation) [tip appendFormat:@"\n%@", self.currentStation];
    if (active && !self.track.isEmpty) [tip appendFormat:@"\n%@", self.track.clipboardText];
    self.statusItem.button.toolTip = tip;

    // riga di stato
    NSString *line1 = nil, *line2 = nil, *line3 = nil;
    switch (state) {
        case RTPlayerStateStopped:    line1 = @"Fermo"; break;
        case RTPlayerStateConnecting: line1 = @"Connessione in corso…"; break;
        case RTPlayerStateBuffering:  line1 = @"Caricamento…"; break;
        case RTPlayerStatePlaying:
            if (self.track.isEmpty && self.currentShow) {
                line1 = self.currentShow[@"name"];
                line2 = [self.currentShow[@"host"] length] ? [@"con " stringByAppendingString:self.currentShow[@"host"]] : @"in onda adesso";
                NSString *times = [RTShows describeTimesForShow:self.currentShow date:[NSDate date] calendar:[NSCalendar currentCalendar]];
                line3 = times && self.nextShowText ? [NSString stringWithFormat:@"%@\n%@", times, self.nextShowText] : (times ?: self.nextShowText);
            } else if (self.track.isEmpty) {
                line1 = self.onAirProgram ?: @"In riproduzione";
                if (self.onAirProgram) {
                    line2 = @"in onda adesso";
                    line3 = self.nextShowText;
                }
            } else if (self.track.title.length) {
                line1 = self.track.title;
                if ([self currentTrackIsFavorite]) line1 = [@"★ " stringByAppendingString:line1];
                line2 = self.track.artist.length ? self.track.artist : nil;
            } else {
                line1 = self.track.artist;
            }
            break;
    }
    NSMutableAttributedString *status = [[NSMutableAttributedString alloc]
        initWithString:RTTruncate(line1, RTMenuLineLength)
            attributes:@{ NSFontAttributeName: [NSFont boldSystemFontOfSize:[NSFont systemFontSize]] }];
    if (line2) {
        [status appendAttributedString:[[NSAttributedString alloc]
            initWithString:[@"\n" stringByAppendingString:RTTruncate(line2, RTMenuLineLength)]
                attributes:@{ NSFontAttributeName: [NSFont menuFontOfSize:0] }]];
    }
    if (line2 && line3) {
        for (NSString *part in [line3 componentsSeparatedByString:@"\n"]) {   // orario e "A seguire" su due righe
            [status appendAttributedString:[[NSAttributedString alloc]
                initWithString:[@"\n" stringByAppendingString:RTTruncate(part, RTMenuLineLength + 8)]
                    attributes:@{ NSFontAttributeName: [NSFont menuFontOfSize:[NSFont smallSystemFontSize]],
                                  NSForegroundColorAttributeName: [NSColor secondaryLabelColor] }]];
        }
    }
    self.trackItem.attributedTitle = status;
    self.trackItem.image = state == RTPlayerStatePlaying
        ? (self.trackArtwork ?: self.showImageThumb ?: (self.currentShow ? nil : self.programImageThumb) ?: self.stationLogoThumb) : nil;
    self.trackItem.enabled = state == RTPlayerStatePlaying && !self.track.isEmpty;
    self.trackItem.toolTip = nil;
    if (self.trackItem.enabled) {
        // sottomenu del brano: preferiti e appunti
        NSMenu *sub = [[NSMenu alloc] initWithTitle:@"Brano"];
        sub.autoenablesItems = NO;
        BOOL favorite = [self currentTrackIsFavorite];
        NSMenuItem *add = [self addItem:favorite ? @"★ Già nei brani preferiti" : @"★ Aggiungi ai brani preferiti"
                                 action:@selector(addCurrentTrackToFavorites:) to:sub];
        add.enabled = !favorite;
        [self addItem:@"Copia titolo e artista" action:@selector(copyTrack:) to:sub];
        NSMenuItem *lyrics = [self addItem:@"Testo della canzone…" action:@selector(showLyrics:) to:sub];
        lyrics.enabled = self.track.title.length && self.track.artist.length;
        NSMenuItem *share = [self addItem:@"Condividi" action:NULL to:sub];
        share.submenu = [self shareMenu];
        if (self.track.artist.length) {
            BOOL watched = [RTArtistWatcher artistIn:self.track.artist matching:self.settings.watchArtists] != nil;
            NSMenuItem *watch = [self addItem:[NSString stringWithFormat:@"Avvisami quando passa %@", RTTruncate(self.track.artist, 30)]
                                       action:@selector(toggleWatchCurrentArtist:) to:sub];
            watch.state = watched ? NSControlStateValueOn : NSControlStateValueOff;
            watch.toolTip = @"Arriva un avviso quando questo artista passa su un'altra delle tue stazioni";
        }
        if (self.track.title.length && self.track.artist.length) {
            NSMenuItem *swap = [self addItem:@"Titolo e artista al contrario per questa stazione"
                                      action:@selector(toggleSwapForStation:) to:sub];
            swap.state = [self currentStationIsSwapped] ? NSControlStateValueOn : NSControlStateValueOff;
            swap.toolTip = @"Per le radio che scrivono \"Titolo - Artista\" invece di \"Artista - Titolo\"";
        }
        [sub addItem:[NSMenuItem separatorItem]];
        [self addItem:@"Brani preferiti…" action:@selector(openFavorites:) to:sub];
        self.trackItem.submenu = sub;
    } else {
        self.trackItem.submenu = nil;
    }

    // accendi/spegni
    NSString *label = [self currentStationLabel];
    BOOL episode = self.episodeStation && active;
    self.seekBackItem.hidden = self.seekForwardItem.hidden = !episode;
    NSString *podcastId = self.episodeStation ? self.episodeInfo[@"id"] : nil;
    self.podcastQueueItem.hidden = self.podcastDoneItem.hidden = !podcastId;
    self.podcastLinkItem.hidden = !podcastId || !self.episodeInfo[@"link"];
    if (podcastId) self.podcastQueueItem.title = [self.podcastState inQueue:podcastId] ? @"✓ In coda (clic: togli)" : @"+ Aggiungi alla coda";
    if (episode) {
        // puntata: pausa vera e ripresa dallo stesso punto
        self.actionItem.title = self.player.paused ? [NSString stringWithFormat:@"▶︎ Riprendi %@ da %@", label ?: @"", [RTPodcasts clock:self.player.position]]
                                                   : [NSString stringWithFormat:@"⏸ Pausa %@ (%@)", label ?: @"", [self episodeClock]];
        self.actionItem.enabled = YES;
    } else if (active) {
        self.actionItem.title = label ? [NSString stringWithFormat:@"Spegni %@", label] : @"Spegni";
        self.actionItem.enabled = YES;
    } else {
        self.actionItem.title = label ? [NSString stringWithFormat:@"Accendi %@", label] : @"Accendi";
        self.actionItem.enabled = [self currentStationObject] != nil;
    }

    // volume
    self.volumeSlider.integerValue = self.player.volume;
    self.volumeValue.stringValue = [NSString stringWithFormat:@"%ld%%", (long)self.player.volume];

    // spunta sulla stazione corrente
    for (NSMenuItem *item in self.stationItems) {
        NSArray *key = item.representedObject;
        BOOL current = active && self.currentGroup && [key[0] isEqualToString:self.currentGroup] &&
                       [key[1] isEqualToString:self.currentStation ?: @""];
        item.state = current ? NSControlStateValueOn : NSControlStateValueOff;
    }

    // precedente / successiva nel gruppo
    NSUInteger index;
    NSArray<RTStation *> *stations = [self currentGroupStations:&index];
    BOOL found = index != NSNotFound;
    self.previousItem.enabled = found && index > 0;
    self.nextItem.enabled = found && index + 1 < stations.count;
    self.previousItem.title = self.previousItem.enabled
        ? [NSString stringWithFormat:@"Stazione precedente: %@", RTTruncate(stations[index - 1].name, 32)] : @"Stazione precedente";
    self.nextItem.title = self.nextItem.enabled
        ? [NSString stringWithFormat:@"Stazione successiva: %@", RTTruncate(stations[index + 1].name, 32)] : @"Stazione successiva";

    // stazione aperta con "Apri URL…": si può aggiungere ai preferiti
    BOOL adhoc = !self.currentGroup && self.adhocStation && self.currentStation && !self.episodeStation;
    self.addStationItem.hidden = !adhoc;
    if (adhoc) {
        self.addStationItem.title = [NSString stringWithFormat:@"Aggiungi %@ alle stazioni…", [self currentStationLabel]];
    }

    [self refreshFollowItems];

    RTStation *chosen = [self currentStationObject];
    NSURL *schedule = chosen ? [RTOnAir scheduleURLForStationURL:chosen.url name:chosen.name] : nil;
    self.scheduleItem.hidden = schedule == nil;
    if (schedule) self.scheduleItem.title = [NSString stringWithFormat:@"Palinsesto di %@…", [self currentStationLabel]];

    NSUInteger watching = self.settings.watchArtists.count;
    self.watchItem.title = watching ? [NSString stringWithFormat:@"Avvisami quando passa… (%lu %@)", (unsigned long)watching,
                                       watching == 1 ? @"artista" : @"artisti"] : @"Avvisami quando passa…";
    self.watchItem.state = watching ? NSControlStateValueOn : NSControlStateValueOff;

    // timer di spegnimento
    if (self.fadeOutTimer) {
        self.sleepItem.title = @"Spegnimento graduale in corso (clic per annullare)";
        self.sleepItem.state = NSControlStateValueOn;
    } else if (self.sleepTimer) {
        NSInteger minutes = (NSInteger)ceil(self.sleepTimer.fireDate.timeIntervalSinceNow / 60.0);
        self.sleepItem.title = [NSString stringWithFormat:@"Timer di spegnimento: %ld min (clic per annullare)", (long)MAX(1, minutes)];
        self.sleepItem.state = NSControlStateValueOn;
    } else {
        self.sleepItem.title = @"Timer di spegnimento…";
        self.sleepItem.state = NSControlStateValueOff;
    }

    // preferenze
    NSMenu *prefs = [self.menu itemWithTitle:@"Preferenze"].submenu;
    [prefs itemWithTag:1].state = self.settings.notifications ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:2].state = self.settings.verboseNotifications ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:2].enabled = self.settings.notifications;
    [prefs itemWithTag:3].state = self.settings.splitTitle ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:4].state = self.settings.rootGroupAtBottom ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:5].state = [RTLoginItem isEnabled] ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:6].state = self.settings.hotKeys ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:6].toolTip = self.hotKeyFailures.count
        ? [NSString stringWithFormat:@"Già usate da un'altra app:\n%@", [self.hotKeyFailures componentsJoinedByString:@"\n"]] : nil;
    [prefs itemWithTag:8].state = self.settings.checkForUpdates ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:28].state = self.settings.installUpdates ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:9].state = self.settings.titleInMenuBar ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:10].state = self.settings.artwork ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:18].state = self.settings.menuLogos ? NSControlStateValueOn : NSControlStateValueOff;
    RTScrobbler *scrobbler = [RTScrobbler shared];
    [prefs itemWithTag:23].title = scrobbler.linked ? [NSString stringWithFormat:@"ListenBrainz: %@…", scrobbler.userName] : @"ListenBrainz…";
    [prefs itemWithTag:23].state = scrobbler.linked ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:24].state = self.settings.dockIcon ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:21].state = self.settings.preferHTTPS ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:22].state = self.settings.stationVolumes ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:20].state = self.settings.reportListening ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:19].state = self.settings.nowPlayingAtLaunch ? NSControlStateValueOn : NSControlStateValueOff;
    [prefs itemWithTag:25].state = self.remote.running ? NSControlStateValueOn : NSControlStateValueOff;
    NSString *skin = self.settings.nowPlayingSkin;
    [[prefs itemWithTag:26].submenu itemWithTag:27].state = self.settings.nowPlayingHideTitle ? NSControlStateValueOn : NSControlStateValueOff;
    for (NSMenuItem *m in [prefs itemWithTag:26].submenu.itemArray) {
        if (!m.representedObject) continue;
        m.state = [m.representedObject isEqual:skin] ? NSControlStateValueOn : NSControlStateValueOff;
        if ([m.representedObject isEqual:@"auto"]) {
            RTSkin *now = [RTSkin skinForSetting:@"auto" date:[NSDate date] calendar:[NSCalendar currentCalendar]];
            m.title = [NSString stringWithFormat:@"Skin del mese (automatica: ora %@)", now.name];
        }
    }
    [self updateRemoteMenu];

    // radiosveglia
    if (self.settings.alarmEnabled && self.settings.alarmStation) {
        self.alarmItem.title = [NSString stringWithFormat:@"Radiosveglia: %@ %@…", [RTAlarm describeMinutes:self.settings.alarmMinutes],
                                [RTAlarm describeDays:self.settings.alarmDays]];
        self.alarmItem.state = NSControlStateValueOn;
        self.alarmItem.toolTip = [NSString stringWithFormat:@"Stazione: %@", self.settings.alarmStation];
    } else {
        self.alarmItem.title = @"Radiosveglia…";
        self.alarmItem.state = NSControlStateValueOff;
        self.alarmItem.toolTip = nil;
    }

    NSMenu *pauseMenu = [prefs itemWithTag:15].submenu;
    [pauseMenu itemWithTag:11].state = self.settings.pauseOnLock ? NSControlStateValueOn : NSControlStateValueOff;
    [pauseMenu itemWithTag:12].state = self.settings.pauseOnHeadphones ? NSControlStateValueOn : NSControlStateValueOff;
    [pauseMenu itemWithTag:13].state = self.settings.resumeAfterPause ? NSControlStateValueOn : NSControlStateValueOff;
    NSMenu *backupMenu = [prefs itemWithTag:17].submenu;
    BOOL hasICloud = [RTBackup iCloudFolder] != nil;
    [backupMenu itemWithTag:14].state = self.settings.iCloudBackup && hasICloud ? NSControlStateValueOn : NSControlStateValueOff;
    [backupMenu itemWithTag:14].enabled = hasICloud;
    [backupMenu itemWithTag:14].toolTip = hasICloud ? @"Copia in iCloud Drive ▸ RadioTray; si tengono gli ultimi 10 giorni"
                                                    : @"iCloud Drive non è attivo su questo Mac";
    [backupMenu itemWithTag:16].enabled = hasICloud;

    // qualità dello stream, sotto il volume
    NSString *quality = [self qualityText];
    self.qualityItem.hidden = !(state == RTPlayerStatePlaying && quality);
    NSString *fmLine = [self fmTextWithOthers:YES];
    self.fmItem.hidden = !fmLine;
    if (fmLine) {
        self.fmItem.attributedTitle = [[NSAttributedString alloc] initWithString:fmLine attributes:@{
            NSFontAttributeName: [NSFont menuFontOfSize:[NSFont smallSystemFontSize]],
            NSForegroundColorAttributeName: [NSColor secondaryLabelColor] }];
    }
    for (NSMenuItem *it in self.fmMenu.itemArray)
        it.state = [it.representedObject isEqual:self.settings.fmPlace ?: @""] ? NSControlStateValueOn : NSControlStateValueOff;
    if (quality) {
        self.qualityItem.attributedTitle = [[NSAttributedString alloc] initWithString:quality attributes:@{
            NSFontAttributeName: [NSFont menuFontOfSize:[NSFont smallSystemFontSize]],
            NSForegroundColorAttributeName: [NSColor secondaryLabelColor] }];
    }
    self.nowPlayingItem.state = self.nowPlayingWindow.window.isVisible ? NSControlStateValueOn : NSControlStateValueOff;
    // durante una puntata (podcast o riascolta) le voci delle stazioni non servono
    self.ignoreTitlesItem.hidden = state != RTPlayerStatePlaying || ![self currentStationKey] || self.episodeStation != nil;
    RTStation *siteStation = [self currentStationObject];
    self.siteItem.hidden = !siteStation.url.length || self.episodeStation != nil;
    if (siteStation) self.siteItem.title = [NSString stringWithFormat:@"Apri il sito di %@", RTTruncate(siteStation.name ?: @"", 32)];
    self.ignoreTitlesItem.state = [self currentStationIgnoresTitles] ? NSControlStateValueOn : NSControlStateValueOff;
    [self updateNowPlaying];

    [self rebuildHistoryMenu];

    // "In riproduzione" di sistema (tasti multimediali)
    [self.mediaKeys updateWithStation:self.currentStation title:self.track.title artist:self.track.artist
                              playing:state == RTPlayerStatePlaying];
}

#pragma mark - Riproduzione

- (void)playStationNamed:(NSString *)name inGroup:(NSString *)groupName
{
    RTStation *station = [self.bookmarks stationNamed:name inGroup:groupName];
    if (!station) {
        [[RTNotifier shared] notifyTitle:@"Errore" message:@"La stazione non è più nell'elenco"];
        return;
    }
    self.settings.lastGroup = groupName;
    self.settings.lastStation = name;
    [self playStation:station group:groupName];
}

/// group nil = indirizzo aperto con "Apri URL…" (non diventa l'ultima stazione ascoltata).
- (void)playStation:(RTStation *)station group:(NSString *)groupName
{
    NSString *name = station.name;
    self.currentGroup = groupName;
    self.currentStation = name;
    if (!groupName) self.adhocStation = station;
    if (station != self.episodeStation) { self.episodeStation = nil; self.episodeInfo = nil; self.player.startPosition = 0; }
    self.onAirProgramPath = nil;
    self.player.finite = self.episodeStation != nil;
    [[RTScrobbler shared] stop];   // il brano della stazione di prima finisce qui
    [self.onAir stop];
    [self setProgram:nil cover:nil];
    self.currentShow = nil;
    self.showImage = nil;
    self.showImageThumb = nil;
    self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
    self.trackArtwork = nil;       // la copertina del brano della stazione precedente non vale più
    self.trackArtworkFull = nil;
    [self loadStationLogo:station];
    self.playingNotified = NO;
    self.userStopped = NO;
    [self applyStationVolume];
    [self updateCurrentShow];
    self.player.outputDeviceUID = [self availableOutputUID];   // la cassa scelta potrebbe essere stata scollegata

    [self.player markConnecting];
    self.player.readsTitles = !self.episodeStation && ![self currentStationIgnoresTitles];   // niente seconda connessione se i titoli sono ignorati
    [self notifyVerbose:@"Connessione in corso…" message:name];
    [self refresh];

    __weak typeof(self) weakSelf = self;
    [self.resolver resolve:station.url direct:station.direct completion:^(NSArray<NSString *> *streams, NSString *error) {
        typeof(self) self_ = weakSelf;
        if (!self_ || self_.userStopped) return;
        NSLog(@"RadioTray: %@ → %@", station.url, self_.resolver.lastDecision ?: @"?");
        // server di riserva salvati con la stazione: si provano dopo quelli della playlist
        NSMutableArray<NSString *> *all = [NSMutableArray arrayWithArray:streams ?: @[]];
        for (NSString *m in station.mirrors) if (![all containsObject:m]) [all addObject:m];
        if (all.count && !streams) NSLog(@"RadioTray: indirizzo principale non valido (%@), provo i server di riserva", error);
        streams = all.count ? all : nil;
        if (!streams) {
            [self_.player stop];
            [[RTNotifier shared] notifyTitle:@"Errore" message:[NSString stringWithFormat:@"%@: %@", name, error]];
            [self_ refresh];
            return;
        }
        if (self_.settings.preferHTTPS) {
            RTHttpsUpgrade *https = [RTHttpsUpgrade shared];
            NSArray *upgraded = [https upgradedURLs:streams];
            if (![upgraded isEqualToArray:streams]) NSLog(@"RadioTray: uso https dove la radio lo offre");
            [https probeURLs:streams];   // per la prossima volta
            streams = upgraded;
        }
        self_.player.streamContentTypes = self_.resolver.streamContentTypes;
        [self_.player playStreams:streams];
        // radio che pubblicano i titoli solo sul loro sito
        NSString *source = [RTOnAir sourceForURLs:[@[station.url] arrayByAddingObjectsFromArray:streams]];
        if (source && ![self_ currentStationIgnoresTitles]) {
            NSLog(@"RadioTray: titoli dal sito della radio (%@)", source);
            [self_.onAir startWithSource:source];
        }
    }];
}

#pragma mark - Titoli dai siti delle radio

- (void)openSchedule:(id)sender
{
    RTStation *station = [self currentStationObject];
    NSURL *url = station ? [RTOnAir scheduleURLForStationURL:station.url name:station.name] : nil;
    if (url) [[NSWorkspace sharedWorkspace] openURL:url];
}

- (void)onAirSong:(NSString *)title artist:(NSString *)artist cover:(NSString *)cover
{
    if (self.player.state == RTPlayerStateStopped) return;
    [self setProgram:nil cover:nil];
    NSString *raw = [NSString stringWithFormat:@"%@ - %@", artist, title];
    if (cover) [self player:self.player didReceiveCoverURL:cover forStreamTitle:raw];
    [self player:self.player didReceiveStreamTitle:raw];
}

/// Programma in onda dal sito della radio e la sua immagine (scaricata e messa in cache).
- (void)setProgram:(NSString *)program cover:(NSString *)cover
{
    self.onAirProgram = program;
    if (!program) {
        self.onAirNext = nil;
        self.onAirNextStart = nil;
    }
    if (!program) cover = nil;
    if ([cover isEqualToString:self.onAirProgramCover ?: @""] || (!cover && !self.onAirProgramCover)) return;
    self.onAirProgramCover = cover;
    self.programImage = nil;
    self.programImageThumb = nil;
    if (!cover) return;
    __weak typeof(self) weakSelf = self;
    [[RTArtwork shared] imageAtURL:cover completion:^(NSData *data) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf || !data || ![cover isEqualToString:strongSelf.onAirProgramCover ?: @""]) return;
        NSImage *image = [[NSImage alloc] initWithData:data];
        if (image.size.width < 8) return;
        strongSelf.programImage = image;
        strongSelf.programImageThumb = [strongSelf menuThumbnail:image];
        [strongSelf refresh];
    }];
}

- (void)onAirNextProgram:(NSString *)program start:(NSDate *)start
{
    self.onAirNext = program;
    self.onAirNextStart = start;
}

- (void)onAirProgram:(NSString *)program cover:(NSString *)cover
{
    if (self.player.state == RTPlayerStateStopped) return;
    if (program && !self.track.isEmpty) {
        // finito il brano, va in onda un programma
        [[RTScrobbler shared] stop];
        self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
        self.trackArtwork = nil;
        self.trackArtworkFull = nil;
    }
    if (([program isEqualToString:self.onAirProgram ?: @""] || (!program && !self.onAirProgram))
        && ([cover isEqualToString:self.onAirProgramCover ?: @""] || (!cover && !self.onAirProgramCover))) {
        [self updateCurrentShow];   // il successivo potrebbe essere cambiato
        return;
    }
    NSString *next = self.onAirNext;
    NSDate *nextStart = self.onAirNextStart;
    [self setProgram:program cover:cover];
    self.onAirNext = program ? next : nil;
    self.onAirNextStart = program ? nextStart : nil;
    [self updateCurrentShow];
    [self refresh];
}

- (void)startCurrentStation
{
    RTStation *station = [self currentStationObject];
    if (!station) return;
    if (self.currentGroup) {
        [self playStationNamed:station.name inGroup:self.currentGroup];
    } else {
        [self playStation:station group:nil];
    }
}

- (void)stopPlayback
{
    [[RTScrobbler shared] stop];
    [self.onAir stop];
    [self setProgram:nil cover:nil];
    self.userStopped = YES;
    [self.resolver cancel];
    [self.player stop];
    self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
    [self notifyVerbose:@"Fermo" message:self.currentStation];
    [self refresh];
}

- (void)notifyVerbose:(NSString *)title message:(NSString *)message
{
    if (self.settings.notifications && self.settings.verboseNotifications) {
        [[RTNotifier shared] notifyTitle:title message:message];
    }
}

- (BOOL)stationWantsNotifications
{
    RTStation *s = [self currentStationObject];
    return s ? s.notifications : YES;
}

#pragma mark - RTPlayerDelegate

- (void)player:(RTPlayer *)player didChangeState:(RTPlayerState)state
{
    if (state == RTPlayerStatePlaying && !self.playingNotified) {
        self.playingNotified = YES;
        RTStation *playing = [self currentStationObject];
        if (self.settings.reportListening && playing.url.length) [RTRadioBrowser reportListeningToURL:playing.url];
        if (self.settings.notifications) {
            // per un indirizzo aperto a mano si aspetta un attimo il nome vero mandato dal server
            BOOL waitForName = !self.currentGroup && !self.adhocNamed;
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)((waitForName ? 1.5 : 0) * NSEC_PER_SEC)),
                           dispatch_get_main_queue(), ^{
                if (self.player.state == RTPlayerStatePlaying) {
                    [[RTNotifier shared] notifyTitle:self.currentStation ?: @"RadioTray" message:@"RadioTray"];
                }
            });
        }
    } else if (state == RTPlayerStateBuffering) {
        [self notifyVerbose:@"Caricamento…" message:self.currentStation];
    }
    [self refresh];
}

- (void)player:(RTPlayer *)player didReceiveStreamTitle:(NSString *)title
{
    RTTrackInfo *info = [RTTrackInfo infoWithStreamTitle:title split:self.settings.splitTitle];
    BOOL stationSwapped = [self currentStationIsSwapped];
    if (stationSwapped) info = info.swapped;   // stazione che scrive "Titolo - Artista"
    if ([info isFillerForStation:self.currentStation] || [self currentStationIgnoresTitles]) {
        // jingle o pubblicità (la radio manda solo il proprio nome), oppure stazione con titoli
        // sbagliati che l'utente ha scelto di ignorare: si mostra il logo
        if (!self.track.isEmpty) {
            [[RTScrobbler shared] stop];   // il brano è finito
            self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
            self.trackArtwork = nil;
            self.trackArtworkFull = nil;
            [self refresh];
        }
        return;
    }
    if (info.isEmpty || [info isEqualToInfo:self.track]) return;
    self.track = info;
    self.trackArtwork = nil;
    self.trackArtworkFull = nil;
    NSString *station = self.currentStation ?: @"";
    [self recordHistory:info replacing:nil station:station];
    BOOL notify = self.settings.notifications && [self stationWantsNotifications];
    if (!self.settings.artwork || !info.title.length || !info.artist.length) {
        if (notify) [self notifyTrack:info station:station image:nil];
        [self refresh];
        return;
    }
    // si aspetta la copertina al massimo 2 secondi (3 se si riprova con titolo e artista scambiati),
    // poi la notifica parte comunque, con il brano come lo si conosce in quel momento
    __block BOOL notified = NO;
    __weak typeof(self) weakSelf = self;
    void (^deliver)(NSImage *) = ^(NSImage *image) {
        typeof(self) strongSelf = weakSelf;
        if (notified || !notify || !strongSelf) return;
        // nel frattempo è cambiato brano: la notifica del nuovo brano ci pensa da sé
        if (![strongSelf.track isEqualToInfo:info] && ![strongSelf.track isEqualToInfo:info.swapped]) return;
        notified = YES;
        [strongSelf notifyTrack:strongSelf.track station:station image:image];
    };
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(3 * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{ deliver(nil); });
    void (^show)(NSImage *) = ^(NSImage *image) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf) return;
        strongSelf.trackArtwork = [strongSelf menuThumbnail:image];
        strongSelf.trackArtworkFull = image;
        [strongSelf refresh];
    };
    // copertina ufficiale mandata dalla radio (RDS): ha la precedenza sul catalogo Apple
    NSString *officialCover = [self.stationCoverTitle isEqualToString:title] ? self.stationCoverURL : nil;
    if (officialCover) {
        NSMutableURLRequest *req = [NSMutableURLRequest requestWithURL:[NSURL URLWithString:officialCover]];
        req.timeoutInterval = 10;
        [[[NSURLSession sharedSession] dataTaskWithRequest:req completionHandler:^(NSData *d, NSURLResponse *r, NSError *e) {
            NSImage *image = d.length > 100 ? [[NSImage alloc] initWithData:d] : nil;
            dispatch_async(dispatch_get_main_queue(), ^{
                typeof(self) strongSelf = weakSelf;
                if (!strongSelf || ![strongSelf.track isEqualToInfo:info]) return;
                if (image) {
                    show(image);
                    deliver(image);
                    return;
                }
                // la copertina della radio non si scarica: si prova il catalogo Apple
                [[RTArtwork shared] artworkForTitle:info.title artist:info.artist completion:^(NSData *data) {
                    if (![weakSelf.track isEqualToInfo:info]) return;
                    NSImage *fallback = data ? [[NSImage alloc] initWithData:data] : nil;
                    if (fallback) show(fallback);
                    deliver(fallback);
                }];
            });
        }] resume];
        [self refresh];
        return;
    }
    [[RTArtwork shared] artworkForTitle:info.title artist:info.artist completion:^(NSData *data) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf || ![strongSelf.track isEqualToInfo:info]) return;   // nel frattempo è cambiato brano
        NSImage *image = data ? [[NSImage alloc] initWithData:data] : nil;
        if (image) {
            show(image);
            deliver(image);
            return;
        }
        // nessuna copertina: forse la stazione scrive "Titolo - Artista" (o non più: per esempio le web radio Mediaset
        // dalla 1.29); si riprova al contrario e, se si trova, si corregge la scelta per questa stazione
        RTTrackInfo *reversed = info.swapped;
        [[RTArtwork shared] artworkForTitle:reversed.title artist:reversed.artist completion:^(NSData *data2) {
            typeof(self) s2 = weakSelf;
            if (!s2 || ![s2.track isEqualToInfo:info]) return;
            NSImage *image2 = data2 ? [[NSImage alloc] initWithData:data2] : nil;
            if (image2) {
                // trovata al contrario: si corregge il brano e si ricorda per questa stazione
                NSLog(@"RadioTray: «%@» %@", station, stationSwapped ? @"non scrive più titolo e artista al contrario" : @"scrive titolo e artista al contrario");
                [s2 setCurrentStationSwapped:!stationSwapped];
                s2.track = reversed;
                [s2 recordHistory:reversed replacing:info station:station];
                show(image2);
            }
            deliver(image2);
        }];
    }];
    [self refresh];
}

/// Chiave della stazione corrente (come per il tempo di ascolto; per un indirizzo aperto a mano, l'indirizzo).
- (NSString *)currentStationKey
{
    if (self.currentGroup && self.currentStation) return [self listeningKeyForGroup:self.currentGroup station:self.currentStation];
    if (self.adhocStation.url) return [@"url\n" stringByAppendingString:self.adhocStation.url];
    return nil;
}

- (BOOL)currentStationIgnoresTitles
{
    NSString *key = [self currentStationKey];
    return key && [self.settings.ignoredTitleStations containsObject:key];
}

- (void)toggleIgnoreTitles:(id)sender
{
    NSString *key = [self currentStationKey];
    if (!key) return;
    NSMutableArray *list = [self.settings.ignoredTitleStations mutableCopy];
    BOOL ignore = ![list containsObject:key];
    [list removeObject:key];
    if (ignore) [list addObject:key];
    self.settings.ignoredTitleStations = list;
    self.player.readsTitles = !ignore;
    if (ignore) {
        self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
        self.trackArtwork = nil;
        self.trackArtworkFull = nil;
    }
    // altrimenti il titolo ricompare al prossimo aggiornamento della radio
    [self refresh];
}

- (BOOL)currentStationIsSwapped
{
    NSString *key = [self currentStationKey];
    return key && [self.settings.swappedStations containsObject:key];
}

- (void)setCurrentStationSwapped:(BOOL)swapped
{
    NSString *key = [self currentStationKey];
    if (!key) return;
    NSMutableArray *list = [self.settings.swappedStations mutableCopy];
    [list removeObject:key];
    if (swapped) [list addObject:key];
    self.settings.swappedStations = list;
}

/// Mette il brano nella cronologia; replacing: versione sbagliata da togliere (se era l'ultima).
- (void)recordHistory:(RTTrackInfo *)info replacing:(RTTrackInfo *)wrong station:(NSString *)station
{
    if (wrong) [[RTScrobbler shared] correctCurrentTitle:info.title ?: @"" artist:info.artist ?: @""];
    else [[RTScrobbler shared] trackStarted:info.title ?: @"" artist:info.artist ?: @"" station:station];
    [self countArtist:info.artist replacing:wrong.artist];
    if (wrong) {
        RTFavoriteTrack *old = [self.history trackWithTitle:wrong.title artist:wrong.artist];
        if (old && old == self.history.tracks.lastObject) [self.history removeTracks:@[old]];
    }
    if ([self.history recordTitle:info.title artist:info.artist station:station date:[NSDate date] limit:50] || wrong) {
        [[self.history dataRepresentation] writeToFile:[self historyPath] atomically:YES];
    }
}

/// Dal sottomenu del brano: la stazione scrive (o non scrive più) titolo e artista al contrario.
- (void)toggleSwapForStation:(id)sender
{
    BOOL swapped = ![self currentStationIsSwapped];
    [self setCurrentStationSwapped:swapped];
    RTTrackInfo *wrong = self.track;
    self.track = self.track.swapped;
    self.trackArtwork = nil;
    self.trackArtworkFull = nil;
    [self recordHistory:self.track replacing:wrong station:self.currentStation ?: @""];
    [self refresh];
    if (!self.settings.artwork || !self.track.title.length || !self.track.artist.length) return;
    RTTrackInfo *info = self.track;
    __weak typeof(self) weakSelf = self;
    [[RTArtwork shared] artworkForTitle:info.title artist:info.artist completion:^(NSData *data) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf || ![strongSelf.track isEqualToInfo:info] || !data) return;
        NSImage *image = [[NSImage alloc] initWithData:data];
        strongSelf.trackArtwork = [strongSelf menuThumbnail:image];
        strongSelf.trackArtworkFull = image;
        [strongSelf refresh];
    }];
}

- (void)notifyTrack:(RTTrackInfo *)info station:(NSString *)station image:(NSImage *)image
{
    NSDictionary *trackInfo = @{ @"title": info.title, @"artist": info.artist, @"station": station };
    BOOL favorite = [self.favorites trackWithTitle:info.title.length ? info.title : info.artist
                                            artist:info.title.length ? info.artist : @""] != nil;
    NSString *t = info.title.length ? info.title : info.artist;
    NSString *message = info.title.length && info.artist.length ? info.artist : station;
    // già tra i preferiti: una ★ nel titolo e niente pulsante
    [[RTNotifier shared] notifyTrackTitle:favorite ? [@"★ " stringByAppendingString:t] : t message:message
                                    track:trackInfo image:image withButton:!favorite];
}

/// Copertina piccola con gli angoli arrotondati, per il menu.
- (NSImage *)menuThumbnail:(NSImage *)image
{
    NSSize size = NSMakeSize(40, 40);
    return [NSImage imageWithSize:size flipped:NO drawingHandler:^BOOL(NSRect rect) {
        [[NSBezierPath bezierPathWithRoundedRect:rect xRadius:4 yRadius:4] addClip];
        [image drawInRect:rect fromRect:NSZeroRect operation:NSCompositingOperationSourceOver fraction:1.0];
        return YES;
    }];
}

/// Logo della stazione: quello scelto nell'editor (campo "image") o quello dell'archivio.
- (void)loadStationLogo:(RTStation *)station
{
    self.stationLogo = nil;
    self.stationLogoThumb = nil;
    if (!station) return;
    NSString *url = station.url;
    __weak typeof(self) weakSelf = self;
    [[RTStationLogo shared] logoForStation:station.name url:url image:station.image completion:^(NSData *data) {
        typeof(self) strongSelf = weakSelf;
        RTStation *current = [strongSelf currentStationObject];
        if (!strongSelf || !data || ![current.url isEqualToString:url]) return;   // nel frattempo è cambiata stazione
        NSImage *image = [[NSImage alloc] initWithData:data];
        if (!image || image.size.width < 8) return;
        strongSelf.stationLogo = image;
        strongSelf.stationLogoThumb = [strongSelf menuThumbnail:image];
        [strongSelf refresh];
    }];
}

- (void)player:(RTPlayer *)player didReceiveCoverURL:(NSString *)coverURL forStreamTitle:(NSString *)title
{
    self.stationCoverURL = coverURL;
    self.stationCoverTitle = title;
}

- (void)player:(RTPlayer *)player didUpdateStreamFormat:(NSString *)format bitrate:(NSInteger)kbps
{
    [self refresh];
}

- (void)player:(RTPlayer *)player didReceiveStationName:(NSString *)name
{
    if (self.currentGroup || !self.adhocStation || self.adhocNamed) return;
    self.adhocNamed = YES;
    self.adhocStation.name = name;
    self.currentStation = name;
    [self refresh];
}

- (void)player:(RTPlayer *)player willReconnect:(NSUInteger)attempt error:(NSString *)error
{
    if (attempt == 1 && self.settings.notifications) {
        [[RTNotifier shared] notifyTitle:@"Connessione persa"
                                 message:[NSString stringWithFormat:@"%@: nuovo tentativo in corso…", self.currentStation ?: @"RadioTray"]];
    }
    self.playingNotified = YES;   // alla ripresa non si ripete la notifica della stazione
    [self refresh];
}

- (void)playerDidFinish:(RTPlayer *)player
{
    if (self.episodeStation && self.episodeInfo[@"id"]) { [self podcastEpisodeFinished]; return; }
    if (self.episodeInfo[@"url"]) [self setPosition:0 duration:0 forEpisode:self.episodeInfo[@"url"]];
    self.player.startPosition = 0;
    [[RTNotifier shared] notifyTitle:@"Puntata finita" message:self.currentStation ?: @""];
    self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
    [self refresh];
}

- (void)player:(RTPlayer *)player didFailWithError:(NSString *)error
{
    // gli errori si mostrano sempre, anche con le notifiche spente (come Radiotray-NG)
    NSString *msg = self.currentStation ? [NSString stringWithFormat:@"%@: %@", self.currentStation, error] : error;
    [[RTNotifier shared] notifyTitle:@"Errore" message:msg];
    self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
    [self refresh];
}

#pragma mark - RTMediaKeysDelegate

- (void)mediaKeysTogglePlay { [self togglePlay:nil]; }
- (void)mediaKeysPlay { if (self.player.state == RTPlayerStateStopped) [self startCurrentStation]; }
- (void)mediaKeysPause { if (self.player.state != RTPlayerStateStopped) [self stopPlayback]; }
- (void)mediaKeysNext { [self nextStation:nil]; }
- (void)mediaKeysPrevious { [self previousStation:nil]; }

#pragma mark - Azioni del menu

- (void)stationChosen:(NSMenuItem *)sender
{
    NSArray *key = sender.representedObject;
    [self playStationNamed:key[1] inGroup:key[0]];
}

- (void)togglePlay:(id)sender
{
    if (self.episodeStation && self.player.state != RTPlayerStateStopped) {
        [self.player setPaused:!self.player.paused];
        [self saveEpisodePosition:YES];
        [self refresh];
        return;
    }
    if (self.player.state != RTPlayerStateStopped) {
        [self stopPlayback];
    } else {
        [self startCurrentStation];
    }
}

- (void)stepStation:(NSInteger)delta
{
    NSUInteger index;
    NSArray<RTStation *> *stations = [self currentGroupStations:&index];
    if (index == NSNotFound) return;
    NSInteger target = (NSInteger)index + delta;
    if (target < 0 || target >= (NSInteger)stations.count) return;
    [self playStationNamed:stations[(NSUInteger)target].name inGroup:self.currentGroup];
}

- (void)previousStation:(id)sender { [self stepStation:-1]; }
- (void)nextStation:(id)sender { [self stepStation:+1]; }

- (void)volumeChanged:(NSSlider *)sender
{
    self.player.volume = sender.integerValue;
    self.settings.volume = self.player.volume;
    [self rememberStationVolume];
    self.volumeValue.stringValue = [NSString stringWithFormat:@"%ld%%", (long)self.player.volume];
}

/// Con la sincronizzazione attiva, un brano preferito aggiunto o tolto arriva presto anche sul sito e sugli altri computer.
- (void)favoritesChanged
{
    if (self.settings.syncEnabled && [self.nextSync timeIntervalSinceNow] > 30) self.nextSync = [NSDate dateWithTimeIntervalSinceNow:30];
}

- (NSString *)favoritesPath
{
    return [[self.settings supportDirectory] stringByAppendingPathComponent:@"brani-preferiti.json"];
}

- (BOOL)currentTrackIsFavorite
{
    if (self.track.isEmpty) return NO;
    NSString *title = self.track.title.length ? self.track.title : self.track.artist;
    NSString *artist = self.track.title.length ? self.track.artist : @"";
    return [self.favorites trackWithTitle:title artist:artist] != nil;
}

- (void)addCurrentTrackToFavorites:(id)sender
{
    if (self.track.isEmpty) return;
    [self addFavoriteTitle:self.track.title artist:self.track.artist station:self.currentStation ?: @""];
}

/// Aggiunge un brano ai preferiti (dal menu, dalla cronologia, dalla notifica o da ⌃⌥F).
- (void)addFavoriteTitle:(NSString *)title artist:(NSString *)artist station:(NSString *)station
{
    if (title.length == 0 && artist.length == 0) return;
    BOOL already = NO;
    RTFavoriteTrack *t = [self.favorites addTitle:title artist:artist station:station date:[NSDate date] alreadyPresent:&already];
    if (already) {
        if (self.settings.notifications) [[RTNotifier shared] notifyTitle:@"★ Già nei brani preferiti" message:t.displayText];
    } else {
        NSError *error = nil;
        if (![[self.favorites dataRepresentation] writeToFile:[self favoritesPath] options:NSDataWritingAtomic error:&error]) {
            [self.favorites removeTracks:@[t]];
            [self showAlert:@"Brano non salvato" text:error.localizedDescription];
            return;
        }
        [self favoritesChanged];
        if (self.settings.notifications) {
            [[RTNotifier shared] notifyTitle:@"★ Aggiunto ai brani preferiti" message:t.displayText];
        }
    }
    [self.favoritesWindow reloadWithTracks:self.favorites];
    [self refresh];
}

- (void)openFavorites:(id)sender
{
    if (!self.favoritesWindow) {
        self.favoritesWindow = [[RTFavoritesWindowController alloc] initWithTracks:self.favorites path:[self favoritesPath]];
        self.favoritesWindow.delegate = self;
    } else {
        [self.favoritesWindow reloadWithTracks:self.favorites];
    }
    [self.favoritesWindow showAndFocus];
}

#pragma mark - Ascoltati di recente

- (NSString *)historyPath
{
    return [[self.settings supportDirectory] stringByAppendingPathComponent:@"ascoltati-di-recente.json"];
}

- (void)rebuildHistoryMenu
{
    NSMenu *sub = [[NSMenu alloc] initWithTitle:@"Ascoltati di recente"];
    sub.autoenablesItems = NO;
    NSArray<RTFavoriteTrack *> *recent = self.history.tracks;
    if (recent.count == 0) {
        [self addItem:@"Nessun brano ancora" action:NULL to:sub].enabled = NO;
    } else {
        NSMenuItem *hint = [self addItem:@"Clic su un brano per aggiungerlo ai preferiti" action:NULL to:sub];
        hint.enabled = NO;
        NSDateFormatter *df = [NSDateFormatter new];
        df.dateFormat = @"HH:mm";
        NSUInteger shown = 0;
        for (RTFavoriteTrack *t in recent.reverseObjectEnumerator) {   // prima i più recenti
            if (shown++ >= 20) break;
            BOOL favorite = [self.favorites trackWithTitle:t.title artist:t.artist] != nil;
            NSString *title = [NSString stringWithFormat:@"%@%@", favorite ? @"★ " : @"", RTTruncate(t.displayText, 60)];
            NSMenuItem *item = [self addItem:title action:@selector(historyTrackChosen:) to:sub];
            item.representedObject = t;
            item.toolTip = [NSString stringWithFormat:@"%@, %@", t.station, [df stringFromDate:t.added]];
            item.enabled = !favorite;
        }
        [sub addItem:[NSMenuItem separatorItem]];
        [self addItem:@"Cancella la cronologia" action:@selector(clearHistory:) to:sub];
    }
    self.historyItem.submenu = sub;
}

- (void)historyTrackChosen:(NSMenuItem *)sender
{
    RTFavoriteTrack *t = sender.representedObject;
    if (t) [self addFavoriteTitle:t.title artist:t.artist station:t.station];
}

- (void)clearHistory:(id)sender
{
    [self.history removeAllTracks];
    [[NSFileManager defaultManager] removeItemAtPath:[self historyPath] error:NULL];
    [self refresh];
}

#pragma mark - Scorciatoie e rotella

- (void)applyHotKeys
{
    [self.hotKeys unregister];
    self.hotKeyFailures = @[];
    if (!self.settings.hotKeys) return;
    __weak typeof(self) weakSelf = self;
    self.hotKeyFailures = [self.hotKeys registerWithHandler:^(RTHotKey key) {
        [weakSelf hotKeyPressed:key];
    }];
    if (self.hotKeyFailures.count) {
        NSLog(@"RadioTray: scorciatoie già usate da un'altra app: %@", self.hotKeyFailures);
    }
}

- (void)hotKeyPressed:(RTHotKey)key
{
    switch (key) {
        case RTHotKeyTogglePlay:      [self togglePlay:nil]; break;
        case RTHotKeyNextStation:     [self nextStation:nil]; break;
        case RTHotKeyPreviousStation: [self previousStation:nil]; break;
        case RTHotKeyVolumeUp:        [self changeVolumeBy:+5 notify:YES]; break;
        case RTHotKeyVolumeDown:      [self changeVolumeBy:-5 notify:YES]; break;
        case RTHotKeyFavorite:
            if (self.player.state == RTPlayerStatePlaying && !self.track.isEmpty) {
                [self addCurrentTrackToFavorites:nil];
            } else {
                NSBeep();
            }
            break;
    }
}

- (void)changeVolumeBy:(NSInteger)delta notify:(BOOL)notify
{
    NSInteger before = self.player.volume;
    self.player.volume = before + delta;
    self.settings.volume = self.player.volume;
    [self rememberStationVolume];
    if (notify && self.player.volume != before) {
        [[RTNotifier shared] notifyTitle:[NSString stringWithFormat:@"Volume %ld%%", (long)self.player.volume] message:nil];
    }
    [self refresh];
}

- (void)toggleHotKeys:(id)sender
{
    self.settings.hotKeys = !self.settings.hotKeys;
    [self applyHotKeys];
    if (self.settings.hotKeys && self.hotKeyFailures.count) {
        [self showAlert:@"Alcune scorciatoie non sono disponibili"
                   text:[NSString stringWithFormat:@"Sono già usate da un'altra app:\n\n%@",
                         [self.hotKeyFailures componentsJoinedByString:@"\n"]]];
    }
    [self refresh];
}

/// Rotella del mouse (o due dita sul trackpad) sopra l'icona nella barra dei menu: volume.
- (void)installScrollWheelVolume
{
    __weak typeof(self) weakSelf = self;
    self.scrollMonitor = [NSEvent addLocalMonitorForEventsMatchingMask:NSEventMaskScrollWheel handler:^NSEvent *(NSEvent *event) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf || event.window != strongSelf.statusItem.button.window) return event;
        CGFloat dy = event.scrollingDeltaY != 0 ? event.scrollingDeltaY : event.scrollingDeltaX;
        if (event.isDirectionInvertedFromDevice) dy = -dy;   // "scorrimento naturale": su = più volume
        if (event.hasPreciseScrollingDeltas) {
            // trackpad: si accumula, 1% ogni 4 punti
            strongSelf.scrollAccumulator += dy;
            NSInteger steps = (NSInteger)(strongSelf.scrollAccumulator / 4.0);
            if (steps != 0) {
                strongSelf.scrollAccumulator -= steps * 4.0;
                [strongSelf changeVolumeBy:steps notify:NO];
            }
        } else if (dy != 0) {
            [strongSelf changeVolumeBy:dy > 0 ? 2 : -2 notify:NO];   // rotella: 2% per scatto
        }
        strongSelf.statusItem.button.toolTip = [NSString stringWithFormat:@"Volume %ld%%", (long)strongSelf.player.volume];
        return nil;
    }];
}

#pragma mark - Aggiornamenti

- (void)checkForUpdatesManually:(BOOL)manual
{
    // all'avvio si controlla sempre (il pulsante "Aggiorna" della finestra In riproduzione), ma le notifiche
    // restano al massimo una al giorno
    BOOL quiet = NO;
    if (!manual) {
        if (!self.settings.checkForUpdates) return;
        NSDate *last = self.settings.lastUpdateCheck;
        BOOL recent = last && -last.timeIntervalSinceNow < 24 * 60 * 60;
        if (recent && self.launchUpdateCheckDone) return;
        quiet = recent;
    }
    self.launchUpdateCheckDone = YES;
    NSString *current = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"CFBundleShortVersionString"] ?: @"0";
    if (self.installingUpdate) return;
    [RTUpdateChecker checkWithCurrentVersion:current completion:^(NSString *newVersion, NSURL *pageURL, NSDictionary *release, NSString *error) {
        if (!error) self.settings.lastUpdateCheck = [NSDate date];
        if (newVersion) {
            BOOL isNew = ![newVersion isEqualToString:self.availableUpdate ?: @""];
            self.availableUpdate = newVersion;
            self.availableUpdateURL = pageURL;
            self.availableRelease = release;
            [self buildMenu];
            [self refresh];
            if ([self canInstallUpdate]) {
                if (manual) [self offerUpdate];
                else if (isNew && !quiet) [[RTNotifier shared] notifyUpdateTitle:[NSString stringWithFormat:@"È disponibile RadioTray %@", newVersion]
                                                               message:[NSString stringWithFormat:@"Stai usando la %@. Installa: RadioTray si riapre da solo.", current]];
            } else if ((isNew && !quiet) || manual) {
                [[RTNotifier shared] notifyTitle:[NSString stringWithFormat:@"È disponibile RadioTray %@", newVersion]
                                         message:[NSString stringWithFormat:@"Stai usando la %@. Clic per scaricarla.", current]
                                         openURL:pageURL];
            }
        } else if (manual) {
            if (error) {
                [self showAlert:@"Controllo non riuscito" text:error];
            } else {
                [[RTNotifier shared] notifyTitle:@"RadioTray è aggiornato"
                                         message:[NSString stringWithFormat:@"La %@ è la versione più recente.", current]];
            }
        }
    }];
}

- (void)checkUpdatesNow:(id)sender { [self checkForUpdatesManually:YES]; }

- (void)toggleUpdateCheck:(id)sender
{
    self.settings.checkForUpdates = !self.settings.checkForUpdates;
    if (self.settings.checkForUpdates) [self checkForUpdatesManually:NO];
    [self refresh];
}

- (void)toggleInstallUpdates:(id)sender
{
    self.settings.installUpdates = !self.settings.installUpdates;
    [self buildMenu];
    [self refresh];
}

- (BOOL)canInstallUpdate
{
    return self.settings.installUpdates && self.availableRelease[@"dmg"] && self.availableRelease[@"sha256"];
}

- (void)installUpdate:(id)sender { [self offerUpdate]; }

/// Chiede se installare la nuova versione; mai senza un clic.
- (void)offerUpdate
{
    if (self.installingUpdate || ![self canInstallUpdate]) return;
    NSString *current = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"CFBundleShortVersionString"] ?: @"0";
    NSAlert *alert = [NSAlert new];
    alert.messageText = [NSString stringWithFormat:@"È disponibile RadioTray %@", self.availableUpdate];
    alert.informativeText = [NSString stringWithFormat:@"Stai usando la %@. RadioTray scarica la nuova versione, si chiude e si riapre da solo; "
                             "stazioni e impostazioni restano.", current];
    [alert addButtonWithTitle:@"Installa ora"];
    [alert addButtonWithTitle:@"Più tardi"];
    [NSApp activateIgnoringOtherApps:YES];
    if ([alert runModal] != NSAlertFirstButtonReturn) return;

    self.installingUpdate = YES;
    [self buildMenu];
    [self refresh];
    [[RTNotifier shared] notifyTitle:@"Aggiornamento di RadioTray"
                             message:[NSString stringWithFormat:@"Scaricamento della versione %@…", self.availableUpdate]];
    NSURL *page = self.availableUpdateURL;
    [RTUpdateChecker installRelease:self.availableRelease replacingBundleAt:[NSBundle mainBundle].bundlePath completion:^(NSString *error) {
        if (!error) {
            [NSApp terminate:nil];   // lo script aspetta la chiusura, sostituisce l'app e la riapre
            return;
        }
        NSLog(@"RadioTray: aggiornamento non riuscito: %@", error);
        self.installingUpdate = NO;
        [self buildMenu];
        [self refresh];
        [self showAlert:@"Aggiornamento non riuscito"
                   text:[NSString stringWithFormat:@"%@.\n\nRadioTray resta alla versione di prima. Ora si apre la pagina "
                         "da cui scaricarla a mano.", error]];
        if (page) [[NSWorkspace sharedWorkspace] openURL:page];
    }];
}

- (void)openUpdatePage:(id)sender
{
    if (self.availableUpdateURL) [[NSWorkspace sharedWorkspace] openURL:self.availableUpdateURL];
}

- (void)favoritesWindowDidChangeTracks
{
    [self favoritesChanged];
    [self refresh];
}

- (void)copyTrack:(id)sender
{
    if (self.track.isEmpty) return;
    NSPasteboard *pb = [NSPasteboard generalPasteboard];
    [pb clearContents];
    [pb setString:self.track.clipboardText forType:NSPasteboardTypeString];
}

/// Finestra con un campo di testo; restituisce il testo inserito o nil se annullata.
- (NSString *)askText:(NSString *)title info:(NSString *)info value:(NSString *)value width:(CGFloat)width
{
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *alert = [NSAlert new];
    alert.messageText = title;
    alert.informativeText = info;
    [alert addButtonWithTitle:@"OK"];
    [alert addButtonWithTitle:@"Annulla"];
    NSTextField *field = [[NSTextField alloc] initWithFrame:NSMakeRect(0, 0, width, 24)];
    field.stringValue = value ?: @"";
    alert.accessoryView = field;
    alert.window.initialFirstResponder = field;
    if ([alert runModal] != NSAlertFirstButtonReturn) return nil;
    return [field.stringValue stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
}

- (void)openURL:(id)sender
{
    // proposta: l'URL negli appunti, se c'è, altrimenti l'ultimo aperto
    NSString *proposal = self.settings.lastOpenedURL;
    NSString *clip = [[NSPasteboard generalPasteboard] stringForType:NSPasteboardTypeString];
    clip = [clip stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    if ([clip.lowercaseString hasPrefix:@"http://"] || [clip.lowercaseString hasPrefix:@"https://"]) proposal = clip;

    NSString *text = [self askText:@"Apri URL"
                              info:@"Indirizzo di uno stream o di una playlist (PLS, M3U, ASX, XSPF):"
                             value:proposal width:380];
    if (!text.length) return;
    NSURL *url = [NSURL URLWithString:text];
    NSString *scheme = url.scheme.lowercaseString;
    if (!url || !url.host.length || !([scheme isEqualToString:@"http"] || [scheme isEqualToString:@"https"])) {
        [self showAlert:@"Indirizzo non valido" text:@"Serve un indirizzo che inizi con http:// o https://"];
        return;
    }
    self.settings.lastOpenedURL = text;
    self.adhocNamed = NO;
    RTStation *station = [RTStation new];
    station.name = url.host;
    station.url = text;
    [self playStation:station group:nil];
}

- (void)searchStations:(id)sender
{
    if (!self.searchWindow) {
        self.searchWindow = [RTSearchWindowController new];
        self.searchWindow.delegate = self;
    }
    [self.searchWindow showAndFocus];
}

- (void)searchWindowPlayStation:(NSString *)name url:(NSString *)url
{
    RTStation *station = [RTStation new];
    station.name = name;
    station.url = url;
    self.adhocNamed = YES;   // il nome dell'archivio è già quello giusto
    [self playStation:station group:nil];
}

- (void)searchWindowAddStation:(NSString *)name url:(NSString *)url tags:(NSString *)tags country:(NSString *)country
                      homepage:(NSString *)homepage
{
    NSMutableArray *groups = [NSMutableArray array];
    for (RTGroup *g in self.bookmarks.groups) if (!g.isRoot) [groups addObject:g.name];
    [self askToAddStationNamed:name url:url
                        group:[RTRadioBrowser suggestedGroupForName:name tags:tags country:country groups:groups]
                     homepage:homepage];
}

- (void)addCurrentStation:(id)sender
{
    RTStation *station = self.adhocStation;
    if (self.currentGroup || !station || self.episodeStation) return;
    [self askToAddStationNamed:station.name url:station.url];
}

- (void)askToAddStationNamed:(NSString *)stationName url:(NSString *)stationURL
{
    [self askToAddStationNamed:stationName url:stationURL group:nil homepage:nil];
}

/// suggestedGroup: il gruppo proposto (da Cerca stazioni), altrimenti l'ultimo usato. homepage: il sito, se si conosce.
- (void)askToAddStationNamed:(NSString *)stationName url:(NSString *)stationURL group:(NSString *)suggestedGroup
                    homepage:(NSString *)homepage
{
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *alert = [NSAlert new];
    alert.messageText = @"Aggiungi alle stazioni";
    alert.informativeText = stationURL;
    [alert addButtonWithTitle:@"Aggiungi"];
    [alert addButtonWithTitle:@"Annulla"];

    NSView *view = [[NSView alloc] initWithFrame:NSMakeRect(0, 0, 340, 58)];
    NSTextField *nameLabel = [NSTextField labelWithString:@"Nome:"];
    nameLabel.frame = NSMakeRect(0, 36, 60, 18);
    nameLabel.alignment = NSTextAlignmentRight;
    [view addSubview:nameLabel];
    NSTextField *nameField = [[NSTextField alloc] initWithFrame:NSMakeRect(66, 33, 274, 24)];
    nameField.stringValue = stationName;
    [view addSubview:nameField];

    NSTextField *groupLabel = [NSTextField labelWithString:@"Gruppo:"];
    groupLabel.frame = NSMakeRect(0, 5, 60, 18);
    groupLabel.alignment = NSTextAlignmentRight;
    [view addSubview:groupLabel];
    // si può scegliere un gruppo esistente o scriverne uno nuovo
    NSString *noGroup = @"(nessun gruppo)";
    NSComboBox *groupBox = [[NSComboBox alloc] initWithFrame:NSMakeRect(66, 0, 274, 26)];
    for (RTGroup *g in self.bookmarks.groups) {
        if (!g.isRoot) [groupBox addItemWithObjectValue:g.name];
    }
    [groupBox addItemWithObjectValue:noGroup];
    groupBox.completes = YES;
    groupBox.stringValue = suggestedGroup.length ? suggestedGroup : self.settings.lastGroup.length && ![self.settings.lastGroup isEqualToString:RTRootGroupName]
                         ? self.settings.lastGroup : (self.bookmarks.groups.firstObject.isRoot ? noGroup : self.bookmarks.groups.firstObject.name ?: noGroup);
    [view addSubview:groupBox];

    alert.accessoryView = view;
    alert.window.initialFirstResponder = nameField;
    if ([alert runModal] != NSAlertFirstButtonReturn) return;

    NSString *name = [nameField.stringValue stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    NSString *group = [groupBox.stringValue stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    if (group.length == 0 || [group isEqualToString:noGroup]) group = RTRootGroupName;
    if (name.length == 0) {
        [self showAlert:@"Stazione non aggiunta" text:@"Serve un nome per la stazione."];
        return;
    }

    NSString *path = self.settings.bookmarksPath;
    NSData *data = [NSData dataWithContentsOfFile:path] ?: [@"[]" dataUsingEncoding:NSUTF8StringEncoding];
    NSString *error = nil;
    NSData *updated = [RTBookmarks dataByAddingStation:name url:stationURL toGroup:group inData:data error:&error];
    if (!updated) {
        [self showAlert:@"Stazione non aggiunta" text:error];
        return;
    }
    NSError *writeError = nil;
    if (![updated writeToFile:path options:NSDataWritingAtomic error:&writeError]) {
        [self showAlert:@"Stazione non aggiunta" text:writeError.localizedDescription];
        return;
    }
    if (homepage.length) [self saveHomepage:homepage forStation:name group:group reload:NO];
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:path error:NULL];
    [self.bookmarksWatcher rememberCurrentContents];
    if (b) {
        self.bookmarks = b;
        [self buildMenu];
    }
    // se è quella in ascolto, da ora è una stazione come le altre (spunta nel menu, ultima stazione ascoltata)
    if (!self.currentGroup && [self.adhocStation.url isEqualToString:stationURL]) {
        self.currentGroup = group;
        self.currentStation = name;
        self.adhocStation = nil;
        self.settings.lastGroup = group;
        self.settings.lastStation = name;
    }
    if (self.settings.notifications) {
        NSString *where = [group isEqualToString:RTRootGroupName] ? @"senza gruppo" : [NSString stringWithFormat:@"nel gruppo «%@»", group];
        [[RTNotifier shared] notifyTitle:@"Stazione aggiunta" message:[NSString stringWithFormat:@"%@, %@", name, where]];
    }
    [self refresh];
}

#pragma mark - Titolo nella barra, copertine

- (void)updateMenuBarTitle
{
    NSStatusBarButton *button = self.statusItem.button;
    BOOL show = self.settings.titleInMenuBar && self.player.state == RTPlayerStatePlaying && !self.track.isEmpty;
    if (show) {
        NSString *text = self.track.artist.length && self.track.title.length
            ? [NSString stringWithFormat:@"%@ – %@", self.track.artist, self.track.title]
            : (self.track.title.length ? self.track.title : self.track.artist);
        button.title = [@" " stringByAppendingString:RTTruncate(text, 40)];
        button.imagePosition = NSImageLeft;
        self.statusItem.length = NSVariableStatusItemLength;
    } else {
        button.title = @"";
        button.imagePosition = NSImageOnly;
        self.statusItem.length = NSSquareStatusItemLength;
    }
}

- (void)toggleTitleInBar:(id)sender
{
    self.settings.titleInMenuBar = !self.settings.titleInMenuBar;
    [self refresh];
}

- (void)toggleArtwork:(id)sender
{
    self.settings.artwork = !self.settings.artwork;
    if (!self.settings.artwork) self.trackArtwork = nil;
    [self refresh];
}

#pragma mark - Tempo di ascolto e stazioni più ascoltate

- (NSString *)listeningKeyForGroup:(NSString *)group station:(NSString *)station
{
    return [NSString stringWithFormat:@"%@\n%@", group, station];
}

/// Fino a n stazioni (ancora tra i preferiti) ascoltate almeno 10 minuti, dalla più ascoltata: [gruppo, nome].
- (NSArray<NSArray<NSString *> *> *)mostPlayedStations:(NSUInteger)n
{
    NSDictionary<NSString *, NSNumber *> *seconds = self.settings.listeningSeconds;
    NSArray *keys = [seconds keysSortedByValueUsingComparator:^NSComparisonResult(NSNumber *a, NSNumber *b) { return [b compare:a]; }];
    NSMutableArray *out = [NSMutableArray array];
    for (NSString *key in keys) {
        if (out.count >= n) break;
        if (seconds[key].doubleValue < 600) break;
        NSArray *parts = [key componentsSeparatedByString:@"\n"];
        if (parts.count != 2 || ![self.bookmarks stationNamed:parts[1] inGroup:parts[0]]) continue;
        [out addObject:parts];
    }
    return out;
}

- (void)tick:(NSTimer *)timer
{
    [self updateNowPlaying];   // "mancano N min" del programma in onda
    NSDate *now = [NSDate date];
    NSTimeInterval elapsed = self.lastTick ? [now timeIntervalSinceDate:self.lastTick] : 0;
    self.lastTick = now;

    // tempo di ascolto (solo stazioni dei preferiti; salti lunghi = Mac in stop, non contano)
    if (self.player.state == RTPlayerStatePlaying && self.currentGroup && self.currentStation && elapsed > 0 && elapsed < 120) {
        NSMutableDictionary *seconds = [self.settings.listeningSeconds mutableCopy];
        NSString *key = [self listeningKeyForGroup:self.currentGroup station:self.currentStation];
        NSArray *before = [self mostPlayedStations:5];
        seconds[key] = @([seconds[key] doubleValue] + elapsed);
        self.settings.listeningSeconds = seconds;
        if (![[self mostPlayedStations:5] isEqualToArray:before]) [self buildMenu];
    }

    // backup giornaliero su iCloud Drive
    if (self.settings.iCloudBackup && [RTBackup iCloudFolder] &&
        (!self.settings.lastBackup || -self.settings.lastBackup.timeIntervalSinceNow > 24 * 60 * 60)) {
        NSString *problem = [RTBackup writeBackup:[RTBackup dataForContents:[self currentBackupContents]]
                                         toFolder:[RTBackup iCloudFolder] keep:10 date:now];
        if (problem) NSLog(@"RadioTray: backup su iCloud Drive non riuscito: %@", problem);
        else self.settings.lastBackup = now;
    }

    // la skin del mese cambia da sola il primo del mese
    NSInteger month = [[NSCalendar currentCalendar] component:NSCalendarUnitMonth fromDate:now];
    if (self.nowPlayingWindow && month != self.skinMonth) [self applyNowPlayingSkin];

    [self checkPrograms:now];
    [self updateCurrentShow];
    [self checkFollowedShows:now];

    // palinsesti aggiornati da GitHub: un minuto dopo l'avvio, poi una volta al giorno
    if (!self.nextSchedulesCheck) self.nextSchedulesCheck = [NSDate dateWithTimeIntervalSinceNow:60];
    else if ([now compare:self.nextSchedulesCheck] != NSOrderedAscending) [self refreshSchedules];

    // serie TV: i nuovi episodi delle serie seguite, ogni mezz'ora
    if (!self.seriesCheckedAt || -[self.seriesCheckedAt timeIntervalSinceNow] > 1800) [self loadSeriesNotifying:YES];

    // sincronizzazione delle stazioni: poco dopo l'avvio, poi ogni 5 minuti
    if (self.settings.syncEnabled && (!self.nextSync || [now compare:self.nextSync] != NSOrderedAscending)) [self syncStations:NO];

    // radiosveglia
    if (self.settings.alarmEnabled && self.settings.alarmStation &&
        [RTAlarm shouldFireAt:now minutes:self.settings.alarmMinutes days:self.settings.alarmDays
                    lastFired:self.settings.alarmLastFired calendar:[NSCalendar currentCalendar]]) {
        self.settings.alarmLastFired = now;
        [self fireAlarm];
    }
}

- (void)openSchedulesSite:(id)sender
{
    [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:@"https://paselsoft.github.io/radiotray-mac/"]];
}

#pragma mark - Frequenze FM

/// Frequenza FM della stazione in ascolto nel luogo scelto in Preferenze ("FM 90.3 · Roma (città)"), oppure nil.
- (NSString *)fmTextWithOthers:(BOOL)withOthers
{
    NSString *place = self.settings.fmPlace;
    NSString *url = [self currentStationObject].url;
    if (!place.length || !url) return nil;
    BOOL other = NO;
    NSString *text = [RTShows describeFm:[RTShows fmForURL:url schedules:[self builtInSchedules] place:place other:&other] withOthers:withOthers];
    if (!text || !withOthers) return text;
    NSDictionary *names = @{ @"RM-città": @"Roma (città)", @"RM": @"Provincia di Roma", @"SI-città": @"Siena (città)", @"SI": @"Provincia di Siena" };
    NSString *suffix = other ? ([place hasSuffix:@"-città"] ? @" (provincia)" : @" (città)") : @"";
    return [NSString stringWithFormat:@"%@ · %@%@", text, names[place] ?: place, suffix];
}

- (void)fmPlaceChosen:(NSMenuItem *)sender
{
    NSString *place = sender.representedObject;
    self.settings.fmPlace = place.length ? place : nil;
    [self refresh];
}

#pragma mark - Sito della stazione

/// Il sito della stazione in ascolto: quello salvato, altrimenti lo si cerca (Radio Browser, poi icy-url) e lo si
/// salva nella stazione; se non si trova, una ricerca sul web.
- (void)openStationSite:(id)sender
{
    RTStation *station = [self currentStationObject];
    if (!station.url.length) return;
    if (station.homepage) { [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:station.homepage]]; return; }
    NSString *name = station.name ?: @"", *group = self.currentGroup, *url = station.url;
    if (!self.homepages) self.homepages = [NSMutableDictionary dictionary];
    id known = self.homepages[url];
    if (known) {
        NSString *site = [known isKindOfClass:[NSString class]] ? known : [RTRadioBrowser homepageSearchURLForStation:name];
        [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:site]];
        return;
    }
    [RTRadioBrowser findHomepageForURL:url completion:^(NSString *site) {
        self.homepages[url] = site ?: (id)[NSNull null];
        NSLog(@"RadioTray: sito di %@: %@", name, site ?: @"non trovato, ricerca sul web");
        if (site && group) [self saveHomepage:site forStation:name group:group reload:YES];
        [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:site ?: [RTRadioBrowser homepageSearchURLForStation:name]]];
    }];
}

/// Salva il sito nella stazione (campo "homepage"): così si sincronizza e la prossima volta si apre subito.
- (void)saveHomepage:(NSString *)site forStation:(NSString *)name group:(NSString *)group reload:(BOOL)reload
{
    NSString *path = self.settings.bookmarksPath;
    NSData *data = [NSData dataWithContentsOfFile:path];
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:NSJSONReadingMutableContainers error:NULL] : nil;
    if (![root isKindOfClass:[NSMutableArray class]]) return;
    BOOL changed = NO;
    for (id g in root) {
        if (![g isKindOfClass:[NSMutableDictionary class]] || ![g[@"group"] isEqual:group]) continue;
        for (id st in [g[@"stations"] isKindOfClass:[NSArray class]] ? g[@"stations"] : @[]) {
            if ([st isKindOfClass:[NSMutableDictionary class]] && [st[@"name"] isEqual:name]) {
                st[@"homepage"] = site;
                changed = YES;
            }
        }
    }
    if (!changed) return;
    NSData *out = [NSJSONSerialization dataWithJSONObject:root options:NSJSONWritingPrettyPrinted | NSJSONWritingSortedKeys error:NULL];
    if (![out writeToFile:path atomically:YES]) return;
    if (!reload) return;
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:path error:NULL];
    [self.bookmarksWatcher rememberCurrentContents];
    if (b) self.bookmarks = b;
    [self.stationEditor reloadFromDisk];
    [self stationsChangedHere];   // va anche sugli altri computer
}

#pragma mark - Sincronizzazione delle stazioni

- (NSString *)syncBasePath
{
    return [[self.settings.bookmarksPath stringByDeletingLastPathComponent] stringByAppendingPathComponent:@"bookmarks-sincronizzato.json"];
}

/// Preferenze ▸ Sincronizza le stazioni (ricostruito a ogni apertura del menu).
- (void)refreshSyncMenu
{
    NSMenu *m = self.syncItem.submenu;
    if (!m) return;
    [m removeAllItems];
    if (!self.settings.syncEnabled) {
        self.syncItem.title = @"Sincronizza le stazioni";
        [self addItem:@"Attiva con GitHub…" action:@selector(setUpSync:) to:m];
        [m addItemWithTitle:@"Stesso elenco su tutti i computer (Mac e Windows)" action:NULL keyEquivalent:@""].enabled = NO;
        return;
    }
    self.syncItem.title = @"Sincronizza le stazioni ✓";
    NSMenuItem *now = [self addItem:self.syncing ? @"Sincronizzazione in corso…" : @"Sincronizza adesso" action:@selector(syncNow:) to:m];
    now.enabled = !self.syncing;
    NSString *info = nil;
    if (self.settings.syncError) {
        info = [@"Non riuscita: " stringByAppendingString:self.settings.syncError];
    } else if (self.settings.syncLast) {
        NSDateFormatter *f = [NSDateFormatter new];
        f.dateFormat = [[NSCalendar currentCalendar] isDateInToday:self.settings.syncLast] ? @"'Ultima: oggi alle' H:mm" : @"'Ultima:' d/M 'alle' H:mm";
        info = [f stringFromDate:self.settings.syncLast];
    }
    if (info) [m addItemWithTitle:info action:NULL keyEquivalent:@""].enabled = NO;
    if (self.settings.syncGistURL) [self addItem:@"Apri l'elenco su GitHub" action:@selector(openSyncGist:) to:m];
    [m addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Cambia la chiave di GitHub…" action:@selector(setUpSync:) to:m];
    [self addItem:@"Disattiva su questo Mac" action:@selector(disableSync:) to:m];
}

- (void)openSyncGist:(id)sender
{
    NSURL *url = self.settings.syncGistURL ? [NSURL URLWithString:self.settings.syncGistURL] : nil;
    if (url) [[NSWorkspace sharedWorkspace] openURL:url];
}

- (void)syncNow:(id)sender { [self syncStations:YES]; }

- (void)setUpSync:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *intro = [NSAlert new];
    intro.messageText = @"Sincronizza le stazioni";
    intro.informativeText = @"Con la sincronizzazione tutti i computer con RadioTray (Mac e Windows) hanno lo stesso elenco di stazioni: "
        "quando ne aggiungi, modifichi o elimini una, gli altri la ricevono entro pochi minuti.\n\n"
        "L'elenco si salva in un Gist segreto sul tuo account GitHub. Serve una chiave di GitHub con il solo permesso \"gist\" "
        "(la stessa per tutti i computer).\n\n"
        "Per crearla: scegli la scadenza (anche \"No expiration\"), premi \"Generate token\" e copia la chiave che compare.";
    [intro addButtonWithTitle:@"Crea la chiave su GitHub"];
    [intro addButtonWithTitle:@"Ho già la chiave"];
    [intro addButtonWithTitle:@"Annulla"];
    NSModalResponse choice = [intro runModal];
    if (choice == NSAlertThirdButtonReturn) return;
    if (choice == NSAlertFirstButtonReturn) [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:RTSyncNewTokenURL]];

    NSAlert *ask = [NSAlert new];
    ask.messageText = @"Incolla la chiave di GitHub";
    ask.informativeText = @"Comincia con ghp_ oppure github_pat_. Resta su questo Mac, nel portachiavi.";
    NSTextField *field = [[NSTextField alloc] initWithFrame:NSMakeRect(0, 0, 360, 24)];
    field.placeholderString = @"ghp_…";
    ask.accessoryView = field;
    [ask addButtonWithTitle:@"Attiva"];
    [ask addButtonWithTitle:@"Annulla"];
    [ask.window setInitialFirstResponder:field];
    [NSApp activateIgnoringOtherApps:YES];
    if ([ask runModal] != NSAlertFirstButtonReturn) return;
    NSString *token = [field.stringValue stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    if (token.length < 20 || [token rangeOfString:@" "].location != NSNotFound) {
        [self showAlert:@"Sincronizza le stazioni" text:@"Questa non sembra una chiave di GitHub."];
        return;
    }
    if (![RTBookmarksSync saveToken:token]) {
        [self showAlert:@"Sincronizza le stazioni" text:@"Impossibile salvare la chiave nel portachiavi."];
        return;
    }
    self.syncToken = token;
    self.settings.syncEnabled = YES;
    self.settings.syncError = nil;
    [self syncStations:YES];
}

- (void)disableSync:(id)sender
{
    [RTBookmarksSync saveToken:nil];
    self.syncToken = nil;
    self.settings.syncEnabled = NO;
    self.settings.syncGistId = nil;
    self.settings.syncError = nil;
    [[NSFileManager defaultManager] removeItemAtPath:[self syncBasePath] error:NULL];
    [[NSFileManager defaultManager] removeItemAtPath:[[[self syncBasePath] stringByDeletingLastPathComponent]
                                                     stringByAppendingPathComponent:@"brani-sincronizzati.json"] error:NULL];
    [[RTNotifier shared] notifyTitle:@"Sincronizzazione disattivata"
                             message:@"Le stazioni di questo Mac restano come sono; l'elenco su GitHub non si tocca."];
}

/// Il file delle stazioni è cambiato su questo Mac (editor, Aggiungi, Importa…): si manda subito su GitHub.
- (void)stationsChangedHere
{
    if (!self.settings.syncEnabled || self.syncing) return;
    if (![RTBookmarksSync localChangedAt:self.settings.bookmarksPath basePath:[self syncBasePath]]) return;
    self.nextSync = [NSDate dateWithTimeIntervalSinceNow:3];
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(3 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
        if ([[NSDate date] compare:self.nextSync] != NSOrderedAscending) [self syncStations:NO];
    });
}

- (void)syncStations:(BOOL)manual
{
    self.nextSync = [NSDate dateWithTimeIntervalSinceNow:5 * 60];
    if (self.syncing || !self.settings.syncEnabled) return;
    NSString *token = self.syncToken ?: [RTBookmarksSync token];
    if (!token) {
        self.settings.syncError = @"la chiave di GitHub va inserita di nuovo";
        return;
    }
    self.syncToken = token;
    self.syncing = YES;
    [RTBookmarksSync syncWithToken:token gistId:self.settings.syncGistId bookmarksPath:self.settings.bookmarksPath
                          basePath:[self syncBasePath] favoritesPath:[self favoritesPath] completion:^(NSDictionary *result, NSString *error) {
        self.syncing = NO;
        if (!result) {
            BOOL newError = ![error isEqualToString:self.settings.syncError ?: @""];
            self.settings.syncError = error;
            NSLog(@"RadioTray: sincronizzazione delle stazioni non riuscita: %@", error);
            if (manual || newError) [[RTNotifier shared] notifyTitle:@"Sincronizzazione delle stazioni non riuscita" message:error];
            return;
        }
        self.settings.syncGistId = result[@"gistId"];
        if (result[@"gistURL"]) self.settings.syncGistURL = result[@"gistURL"];
        self.settings.syncLast = [NSDate date];
        self.settings.syncError = nil;
        if ([result[@"podcastJSON"] isKindOfClass:[NSData class]]) {
            // posizioni, ascoltate e coda dei podcast arrivate dal sito o dagli altri computer
            RTPodcastState *merged = [RTPodcastState merge:self.podcastState with:[RTPodcastState stateFromData:result[@"podcastJSON"]]];
            if (![merged isSameAs:self.podcastState]) { self.podcastState = merged; [self savePodcastState:NO]; }
            if (self.podcastShows && self.podcastState.addedAt != self.podcastsAddedAt) [self loadPodcasts];   // podcast aggiunto o tolto dal sito
        }
        if ([result[@"seriesJSON"] isKindOfClass:[NSData class]]) {
            // serie seguite ed episodi visti arrivati dal sito delle serie TV o dagli altri computer
            RTSeriesState *merged = [RTSeriesState merge:self.seriesState with:[RTSeriesState stateFromData:result[@"seriesJSON"]]];
            BOOL newFollow = NO;
            for (NSString *tid in [merged followed]) if (!self.seriesEpisodes[tid]) newFollow = YES;
            if (![merged isSameAs:self.seriesState]) { self.seriesState = merged; [self saveSeriesState:NO]; }
            if (newFollow && self.seriesTitles) [self loadSeriesNotifying:YES];
        }
        NSString *tracksChanges = result[@"tracksChanges"];
        if (tracksChanges) {
            // brani preferiti arrivati dal sito o dagli altri computer
            RTFavoriteTracks *f = [RTFavoriteTracks tracksWithContentsOfFile:[self favoritesPath] error:NULL];
            if (f) self.favorites = f;
            [self.favoritesWindow reloadWithTracks:self.favorites];
            [self refresh];
            NSLog(@"RadioTray: brani preferiti sincronizzati: %@", tracksChanges);
            if (manual && !result[@"changes"]) [[RTNotifier shared] notifyTitle:@"Brani preferiti sincronizzati"
                                                                         message:[tracksChanges stringByAppendingString:@" (dal sito o dagli altri computer)"]];
        }
        NSString *changes = result[@"changes"];
        if (changes) {
            // ricarica senza la notifica "Stazioni ricaricate"
            RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:self.settings.bookmarksPath error:NULL];
            [self.bookmarksWatcher rememberCurrentContents];
            if (b) {
                self.bookmarks = b;
                [self buildMenu];
                [self refresh];
            }
            [self.stationEditor reloadFromDisk];
            if (manual || self.settings.notifications)
                [[RTNotifier shared] notifyTitle:@"Stazioni sincronizzate" message:[changes stringByAppendingString:@" (dagli altri computer)"]];
        } else if (manual) {
            NSString *msg = [result[@"created"] boolValue] ? @"Elenco salvato su GitHub: ora attiva la sincronizzazione sugli altri computer con la stessa chiave."
                          : [result[@"uploaded"] boolValue] ? @"Modifiche inviate a GitHub." : @"Nessuna novità: l'elenco è già uguale.";
            [[RTNotifier shared] notifyTitle:@"Stazioni sincronizzate" message:msg];
        }
    }];
}

- (void)resetListening:(id)sender
{
    self.settings.listeningSeconds = @{};
    [self buildMenu];
    [self refresh];
}

#pragma mark - Skin della finestra In riproduzione

- (void)applyNowPlayingSkin
{
    NSDate *now = [NSDate date];
    self.skinMonth = [[NSCalendar currentCalendar] component:NSCalendarUnitMonth fromDate:now];
    [self.nowPlayingWindow applySkin:[RTSkin skinForSetting:self.settings.nowPlayingSkin date:now calendar:[NSCalendar currentCalendar]]];
    [self.nowPlayingWindow setRadioStyle:[RTRadioDial styleForSetting:self.settings.nowPlayingSkin]];
    [self updateNowPlayingVersion];
    [self updateNowPlaying];
}

- (void)skinChosen:(NSMenuItem *)sender
{
    self.settings.nowPlayingSkin = sender.representedObject ?: @"auto";
    if (self.nowPlayingWindow) [self applyNowPlayingSkin];
    [self refresh];
}

#pragma mark - Telecomando dal telefono

- (void)toggleRemote:(id)sender
{
    if (self.remote.running) {
        [self.remote stop];
        self.settings.remoteControl = NO;
    } else {
        self.remote.token = self.settings.remoteToken;
        NSString *problem = [self.remote start];
        if (problem) {
            [self showAlert:@"Telecomando non avviato" text:problem];
            return;
        }
        self.settings.remoteControl = YES;
        [[RTNotifier shared] notifyTitle:@"Telecomando dal telefono attivo"
                                 message:@"Nel menu di RadioTray trovi l'indirizzo e il codice QR da inquadrare con l'iPhone"];
    }
    [self refresh];
}

/// Voce del menu con indirizzo, codice QR e comandi (visibile solo con il telecomando attivo).
- (void)updateRemoteMenu
{
    if (!self.remoteItem) return;
    self.remoteItem.hidden = !self.remote.running;
    if (!self.remote.running) return;
    NSString *address = [self.remote address];
    if ([address isEqualToString:self.remoteMenuAddress ?: @""]) return;   // già pronto
    self.remoteMenuAddress = address;
    NSString *ip = [self.remote ipAddress];

    NSMenu *menu = [[NSMenu alloc] initWithTitle:@"Telecomando"];
    menu.autoenablesItems = NO;
    NSMenuItem *intro = [menu addItemWithTitle:@"Inquadra il codice con la fotocamera dell'iPhone," action:NULL keyEquivalent:@""];
    intro.enabled = NO;
    NSMenuItem *intro2 = [menu addItemWithTitle:@"poi in Safari: Condividi ▸ Aggiungi alla schermata Home" action:NULL keyEquivalent:@""];
    intro2.enabled = NO;
    NSImage *qr = [self.remote QRCodeForString:address side:200];
    if (qr) {
        NSImageView *view = [NSImageView imageViewWithImage:qr];
        view.frame = NSMakeRect(0, 0, 240, 212);
        view.imageScaling = NSImageScaleNone;
        NSMenuItem *qrItem = [[NSMenuItem alloc] initWithTitle:@"" action:NULL keyEquivalent:@""];
        qrItem.view = view;
        [menu addItem:qrItem];
    }
    NSMenuItem *addressItem = [menu addItemWithTitle:address action:NULL keyEquivalent:@""];
    addressItem.enabled = NO;
    NSMenuItem *copy = [self addItem:@"Copia l'indirizzo" action:@selector(copyRemoteAddress:) to:menu];
    copy.representedObject = address;
    if (ip) {
        NSMenuItem *copyIP = [self addItem:@"Copia l'indirizzo con il numero IP" action:@selector(copyRemoteAddress:) to:menu];
        copyIP.representedObject = ip;
        copyIP.toolTip = [NSString stringWithFormat:@"%@\nSe il telefono non trova il nome .local del Mac", ip];
    }
    [self addItem:@"Apri la pagina su questo Mac" action:@selector(openRemotePage:) to:menu];
    [menu addItem:[NSMenuItem separatorItem]];
    NSMenuItem *renew = [self addItem:@"Nuovo codice di sicurezza…" action:@selector(renewRemoteToken:) to:menu];
    renew.toolTip = @"Cambia l'indirizzo: i telefoni che usavano quello vecchio non comandano più la radio";
    [self addItem:@"Spegni il telecomando" action:@selector(toggleRemote:) to:menu];
    self.remoteItem.submenu = menu;
}

- (void)copyRemoteAddress:(NSMenuItem *)sender
{
    NSPasteboard *pb = [NSPasteboard generalPasteboard];
    [pb clearContents];
    [pb setString:sender.representedObject ?: [self.remote address] forType:NSPasteboardTypeString];
}

- (void)openRemotePage:(id)sender
{
    NSURL *url = [NSURL URLWithString:[RTRemote addressForHost:@"localhost" token:self.remote.token]];
    if (url) [[NSWorkspace sharedWorkspace] openURL:url];
}

- (void)renewRemoteToken:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *alert = [NSAlert new];
    alert.messageText = @"Nuovo codice di sicurezza?";
    alert.informativeText = @"L'indirizzo del telecomando cambia: sul telefono va riaperto (o riaggiunto alla schermata Home) "
                            @"con il nuovo codice QR. Chi aveva quello vecchio non comanda più la radio.";
    [alert addButtonWithTitle:@"Cambia codice"];
    [alert addButtonWithTitle:@"Annulla"];
    if ([alert runModal] != NSAlertFirstButtonReturn) return;
    self.settings.remoteToken = [RTRemote generateToken];
    self.remote.token = self.settings.remoteToken;
    self.remoteMenuAddress = nil;
    [self refresh];
}

- (NSDictionary *)remoteState
{
    RTPlayerState state = self.player.state;
    BOOL playing = state == RTPlayerStatePlaying;
    BOOL showTrack = playing && !self.track.isEmpty;
    NSString *station = self.currentStation ?: (self.adhocStation.name ?: @"");
    NSString *title = showTrack ? (self.track.title.length ? self.track.title : self.track.artist) : @"";
    NSString *artist = showTrack && self.track.title.length ? self.track.artist : @"";
    if (playing && !showTrack && self.currentShow) {   // programma del palinsesto in onda
        title = self.currentShow[@"name"] ?: @"";
        artist = [self.currentShow[@"host"] length] ? [@"con " stringByAppendingString:self.currentShow[@"host"]] : @"in onda adesso";
    }
    BOOL hasCover = [self remoteCoverImage] != nil;
    // cambia quando cambia l'immagine da mostrare: la pagina allora la ricarica
    NSString *coverKey = [NSString stringWithFormat:@"%lx", (unsigned long)[NSString stringWithFormat:@"%@|%@|%@|%d|%d|%d", title, artist, station,
                          self.trackArtworkFull != nil, self.stationLogo != nil, state != RTPlayerStateStopped].hash];
    return @{ @"playing": @(playing),
              @"connecting": @(state != RTPlayerStateStopped && !playing),
              @"station": station,
              @"stationName": self.currentStation ?: @"",
              @"group": self.currentGroup ?: @"",
              @"title": title,
              @"artist": artist,
              @"quality": (playing ? [self qualityText] : nil) ?: @"",
              @"volume": @(self.player.volume),
              @"favorite": @(showTrack && [self currentTrackIsFavorite]),
              @"canFavorite": @(showTrack),
              @"hasCover": @(hasCover),
              @"cover": coverKey };
}

- (NSDictionary *)remoteStations
{
    return [RTRemote stationsJSONForBookmarks:self.bookmarks mostPlayed:[self mostPlayedStations:5]
                                 currentGroup:self.currentGroup currentStation:self.currentStation];
}

- (NSDictionary *)remoteRecent
{
    return [RTRemote recentJSONForHistory:self.history favorites:self.favorites limit:20];
}

- (void)remoteCommand:(NSDictionary<NSString *, NSString *> *)command
{
    NSString *action = command[@"action"];
    if ([action isEqualToString:@"toggle"]) {
        [self togglePlay:nil];
    } else if ([action isEqualToString:@"next"]) {
        [self stepStation:+1];
    } else if ([action isEqualToString:@"prev"]) {
        [self stepStation:-1];
    } else if ([action isEqualToString:@"favorite"]) {
        [self addCurrentTrackToFavorites:nil];
    } else if ([action isEqualToString:@"volume"]) {
        self.player.volume = command[@"value"].integerValue;
        self.settings.volume = self.player.volume;
        [self rememberStationVolume];
        [self refresh];
    } else if ([action isEqualToString:@"play"]) {
        if ([self.bookmarks stationNamed:command[@"station"] inGroup:command[@"group"]]) {
            [self playStationNamed:command[@"station"] inGroup:command[@"group"]];
        }
    } else if ([action isEqualToString:@"favorite-recent"]) {
        [self addFavoriteTitle:command[@"title"] artist:command[@"artist"] station:command[@"station"]];
    }
}

- (NSImage *)remoteCoverImage
{
    if (self.player.state == RTPlayerStateStopped) return self.stationLogo;
    return self.trackArtworkFull ?: self.stationLogo;
}

- (NSImage *)remoteLogoForGroup:(NSString *)group station:(NSString *)station
{
    RTStation *s = [self.bookmarks stationNamed:station inGroup:group];
    if (!s) return nil;
    NSData *data = [[RTStationLogo shared] cachedLogoForStationURL:s.url image:s.image];
    return data ? [[NSImage alloc] initWithData:data] : nil;
}

#pragma mark - Qualità dello stream

- (NSString *)qualityText
{
    NSString *format = self.player.streamFormat;
    NSInteger kbps = self.player.streamBitrate;
    if (!format && kbps <= 0) return nil;
    if (format && kbps > 0) return [NSString stringWithFormat:@"%@ · %ld kbps", format, (long)kbps];
    return format ?: [NSString stringWithFormat:@"%ld kbps", (long)kbps];
}

#pragma mark - Finestra "In riproduzione"

- (void)showNowPlaying:(BOOL)activate
{
    if (!self.nowPlayingWindow) {
        self.nowPlayingWindow = [[RTNowPlayingWindowController alloc] initFloating:self.settings.nowPlayingFloating];
        self.nowPlayingWindow.delegate = self;
        [self applyNowPlayingSkin];
        [self.nowPlayingWindow setHidesTitleBar:self.settings.nowPlayingHideTitle];
        [self.nowPlayingWindow restorePosition];
    }
    [self.nowPlayingWindow setOpensAtLaunch:self.settings.nowPlayingAtLaunch];
    [self updateNowPlayingVersion];
    self.settings.nowPlayingVisible = YES;
    [self updateNowPlaying];
    if (activate) {
        [NSApp activateIgnoringOtherApps:YES];
        [self.nowPlayingWindow showWindow:nil];
    } else {
        [self.nowPlayingWindow showWithoutActivating];
    }
    [self refresh];
}

- (void)toggleNowPlaying:(id)sender
{
    if (self.nowPlayingWindow.window.isVisible) {
        [self.nowPlayingWindow close];   // windowWillClose → nowPlayingClosed
    } else {
        [self showNowPlaying:YES];
    }
}

- (void)updateNowPlaying
{
    if (!self.nowPlayingWindow.window.isVisible && !self.settings.nowPlayingVisible) return;
    [self.nowPlayingWindow setSeekMode:self.episodeStation != nil];
    [self updateDialStations];
    if (self.episodeStation && self.episodeInfo) {
        BOOL on = self.player.state != RTPlayerStateStopped;
        NSTimeInterval duration = self.player.duration > 0 ? self.player.duration : [self.episodeInfo[@"duration"] doubleValue];
        [self.nowPlayingWindow setProgress:self.player.position duration:duration];
        [self.nowPlayingWindow updateTitle:self.player.paused ? [@"In pausa · " stringByAppendingString:self.episodeInfo[@"title"] ?: @""] : (self.episodeInfo[@"title"] ?: @"")
                                    artist:self.currentStation station:[self episodeClock]
                                   quality:nil artwork:self.stationLogo playing:on && !self.player.paused active:on && !self.player.paused
                                  favorite:NO canFavorite:NO hasPrevious:on hasNext:on volume:self.player.volume];
        [self.nowPlayingWindow setFollowState:-1];
        return;
    }
    [self.nowPlayingWindow setProgress:-1 duration:0];
    NSArray<NSNumber *> *slot = self.player.state == RTPlayerStatePlaying && self.currentShow
        ? [RTShows currentSlotForShow:self.currentShow date:[NSDate date] calendar:[NSCalendar currentCalendar]] : nil;
    if (slot) {
        NSInteger a = slot[0].integerValue, b = slot[1].integerValue, length = (b - a + 1440) % 1440 ?: 1440;
        NSString *(^time)(NSInteger) = ^(NSInteger m) { return [NSString stringWithFormat:@"%ld:%02ld", (long)(m == 1440 ? 24 : m / 60 % 24), (long)(m % 60)]; };
        [self.nowPlayingWindow setShowStart:time(a) end:time(b) at:1 - slot[2].doubleValue / length];
    } else {
        [self.nowPlayingWindow setShowStart:@"" end:@"" at:-1];
    }
    RTPlayerState state = self.player.state;
    BOOL active = state != RTPlayerStateStopped, playing = state == RTPlayerStatePlaying;
    NSString *title, *artist = nil;
    if (playing && !self.track.isEmpty) {
        title = self.track.title.length ? self.track.title : self.track.artist;
        artist = self.track.title.length ? self.track.artist : nil;
    } else if (playing && self.currentShow) {
        title = self.currentShow[@"name"];
        artist = [self.currentShow[@"host"] length] ? [@"con " stringByAppendingString:self.currentShow[@"host"]] : @"in onda adesso";
        NSString *times = [RTShows describeTimesForShow:self.currentShow date:[NSDate date] calendar:[NSCalendar currentCalendar]];
        if (times) artist = [NSString stringWithFormat:@"%@ · %@", artist, times];
    } else if (playing) {
        title = self.onAirProgram ?: @"In riproduzione";
        if (self.onAirProgram) artist = @"in onda adesso";
    } else if (active) {
        title = @"Connessione in corso…";
    } else {
        title = self.currentStation ? @"Radio spenta" : @"Scegli una stazione dal menu";
    }
    NSUInteger index;
    NSArray *stations = [self currentGroupStations:&index];
    NSString *stationLine = self.currentStation;
    NSString *fm = [self fmTextWithOthers:NO];
    if (fm && stationLine) stationLine = [NSString stringWithFormat:@"%@ · %@", stationLine, fm];
    if (playing && self.track.isEmpty && (self.currentShow || self.onAirProgram) && self.nextShowText && stationLine)
        stationLine = [NSString stringWithFormat:@"%@ · %@", stationLine, self.nextShowText];
    else if (playing && !self.track.isEmpty && self.currentShow[@"name"] && stationLine)   // durante una canzone: il programma in onda
        stationLine = [NSString stringWithFormat:@"%@ · %@", stationLine, self.currentShow[@"name"]];
    [self.nowPlayingWindow updateTitle:title artist:artist station:stationLine
                               quality:playing ? [self qualityText] : nil
                               artwork:(playing ? (self.trackArtworkFull ?: self.showImage ?: (self.currentShow ? nil : self.programImage)) : nil) ?: self.stationLogo playing:playing active:active
                              favorite:playing && [self currentTrackIsFavorite]
                           canFavorite:playing && !self.track.isEmpty
                           hasPrevious:index != NSNotFound && index > 0
                               hasNext:index != NSNotFound && index + 1 < stations.count
                                volume:self.player.volume];
    BOOL showOnAir = playing && self.track.isEmpty && self.currentShow;
    [self.nowPlayingWindow setFollowState:showOnAir ? ([self isFollowing:self.currentShow] ? 1 : 0) : -1];
}

/// Le stazioni sulla scala della radio d'epoca: quelle del gruppo in ascolto, o del primo gruppo se non c'è.
- (void)updateDialStations
{
    RTGroup *group = self.currentGroup ? [self.bookmarks groupNamed:self.currentGroup] : nil;
    for (RTGroup *g in self.bookmarks.groups) {
        if (group.stations.count) break;
        group = g;
    }
    self.dialGroup = group.name;
    NSArray<NSString *> *names = [group.stations valueForKey:@"name"] ?: @[];
    NSUInteger index = self.currentStation && [group.name isEqualToString:self.currentGroup ?: @""] ? [names indexOfObject:self.currentStation] : NSNotFound;
    [self.nowPlayingWindow setStations:names current:index];
}

- (void)nowPlayingChooseStation:(NSString *)name
{
    if (self.dialGroup) [self playStationNamed:name inGroup:self.dialGroup];
}

- (void)nowPlayingPrevious { if (self.episodeStation) [self seekBack:nil]; else [self previousStation:nil]; }
- (void)nowPlayingNext { if (self.episodeStation) [self seekForward:nil]; else [self nextStation:nil]; }
- (void)nowPlayingTogglePlay { [self togglePlay:nil]; }
- (void)nowPlayingFavorite { [self addCurrentTrackToFavorites:nil]; }
- (void)nowPlayingFollow { [self toggleFollowCurrentShow:nil]; }
- (void)nowPlayingOpenSite { [self openStationSite:nil]; }
- (void)nowPlayingLyrics { [self showLyrics:nil]; }

- (void)nowPlayingSeekTo:(NSTimeInterval)seconds
{
    if (!self.episodeStation) return;
    [self.player seekTo:seconds];
    [self saveEpisodePosition:YES];
    [self refresh];
}

- (void)nowPlayingUpdate
{
    if ([self canInstallUpdate]) [self offerUpdate];
    else [self openUpdatePage:nil];
}

/// Numero di versione e pulsante "Aggiorna" nella finestra In riproduzione.
- (void)updateNowPlayingVersion
{
    if (!self.nowPlayingWindow) return;
    NSString *current = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"CFBundleShortVersionString"] ?: @"";
    [self.nowPlayingWindow setVersion:current update:self.availableUpdate installing:self.installingUpdate];
}

#pragma mark - Testo della canzone

- (void)setTrack:(RTTrackInfo *)track
{
    _track = track;
    [self.lyricsWindow trackChangedTitle:track.title artist:track.artist];
}

- (void)showLyrics:(id)sender
{
    if (!self.track.title.length || !self.track.artist.length) return;
    if (!self.lyricsWindow) self.lyricsWindow = [RTLyricsWindowController new];
    self.lyricsWindow.anchorWindow = self.nowPlayingWindow.window;
    [self.lyricsWindow showTitle:self.track.title artist:self.track.artist];
}

- (void)nowPlayingVolumeChanged:(NSInteger)volume
{
    self.player.volume = volume;
    self.settings.volume = self.player.volume;
    [self rememberStationVolume];
    [self refresh];
}

- (void)nowPlayingHideTitleChanged:(BOOL)hide
{
    self.settings.nowPlayingHideTitle = hide;
    [self.nowPlayingWindow setHidesTitleBar:hide];
    [self refresh];
}

- (void)toggleHideTitle:(id)sender
{
    [self nowPlayingHideTitleChanged:!self.settings.nowPlayingHideTitle];
}

- (void)nowPlayingFloatingChanged:(BOOL)floating
{
    self.settings.nowPlayingFloating = floating;
}

- (void)nowPlayingAtLaunchChanged:(BOOL)atLaunch
{
    self.settings.nowPlayingAtLaunch = atLaunch;
    [self refresh];
}

#pragma mark - ListenBrainz

- (void)configureListenBrainz:(id)sender
{
    RTScrobbler *scrobbler = [RTScrobbler shared];
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *alert = [NSAlert new];
    alert.messageText = @"ListenBrainz";
    if (scrobbler.linked) {
        alert.informativeText = [NSString stringWithFormat:
            @"Collegato come «%@». I brani ascoltati per almeno un minuto finiscono nel tuo profilo ListenBrainz.", scrobbler.userName];
        [alert addButtonWithTitle:@"OK"];
        [alert addButtonWithTitle:@"Apri il profilo"];
        [alert addButtonWithTitle:@"Scollega"];
        NSModalResponse r = [alert runModal];
        if (r == NSAlertSecondButtonReturn) {
            NSString *path = [scrobbler.userName stringByAddingPercentEncodingWithAllowedCharacters:[NSCharacterSet URLPathAllowedCharacterSet]];
            [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:[NSString stringWithFormat:@"https://listenbrainz.org/user/%@/", path]]];
        } else if (r == NSAlertThirdButtonReturn) {
            [scrobbler unlink];
            [self refresh];
        }
        return;
    }
    alert.informativeText = @"Registra nel tuo profilo ListenBrainz i brani che ascolti (titolo e artista, dopo almeno un minuto). "
                            @"Incolla qui il tuo «User token»: su listenbrainz.org apri Settings, copia il token e incollalo.";
    NSTextField *field = [[NSTextField alloc] initWithFrame:NSMakeRect(0, 0, 360, 24)];
    field.placeholderString = @"User token (per esempio 1a2b3c4d-…)";
    alert.accessoryView = field;
    alert.window.initialFirstResponder = field;
    [alert addButtonWithTitle:@"Collega"];
    [alert addButtonWithTitle:@"Annulla"];
    [alert addButtonWithTitle:@"Apri le impostazioni di ListenBrainz"];
    NSModalResponse r = [alert runModal];
    if (r == NSAlertThirdButtonReturn) {
        [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:@"https://listenbrainz.org/settings/"]];
        return;
    }
    if (r != NSAlertFirstButtonReturn) return;
    [scrobbler linkWithToken:field.stringValue completion:^(NSString *userName, NSString *error) {
        if (error) {
            [self showAlert:@"ListenBrainz non collegato" text:error];
        } else {
            [[RTNotifier shared] notifyTitle:@"ListenBrainz collegato"
                                     message:[NSString stringWithFormat:@"I brani ascoltati andranno nel profilo di %@", userName]];
            // il brano in ascolto adesso conta già
            if (!self.track.isEmpty) [scrobbler trackStarted:self.track.title ?: @"" artist:self.track.artist ?: @"" station:self.currentStation];
        }
        [self refresh];
    }];
}

#pragma mark - Icona nel Dock

- (void)toggleDockIcon:(id)sender
{
    self.settings.dockIcon = !self.settings.dockIcon;
    [NSApp setActivationPolicy:self.settings.dockIcon ? NSApplicationActivationPolicyRegular : NSApplicationActivationPolicyAccessory];
    if (!self.settings.dockIcon) {
        // senza icona nel Dock l'app torna "di sfondo": le finestre aperte restano davanti
        dispatch_async(dispatch_get_main_queue(), ^{ [NSApp activateIgnoringOtherApps:YES]; });
    }
    [self refresh];
}

/// Clic sull'icona nel Dock (o RadioTray riaperto dal Finder): si mostra la finestra In riproduzione.
- (BOOL)applicationShouldHandleReopen:(NSApplication *)sender hasVisibleWindows:(BOOL)flag
{
    [self showNowPlaying:YES];
    return NO;
}

/// Clic destro sull'icona nel Dock.
- (NSMenu *)applicationDockMenu:(NSApplication *)sender
{
    NSMenu *menu = [[NSMenu alloc] initWithTitle:@"RadioTray"];
    BOOL active = self.player.state != RTPlayerStateStopped;
    if (active && !self.track.isEmpty) {
        NSMenuItem *now = [menu addItemWithTitle:RTTruncate(self.track.clipboardText, RTMenuLineLength) action:NULL keyEquivalent:@""];
        now.enabled = NO;
    }
    NSString *station = self.currentStation;
    NSString *action = active ? @"Spegni" : (station ? [NSString stringWithFormat:@"Accendi %@", RTTruncate(station, 32)] : @"Accendi");
    [self addItem:action action:@selector(togglePlay:) to:menu];
    [self addItem:@"Stazione precedente" action:@selector(previousStation:) to:menu];
    [self addItem:@"Stazione successiva" action:@selector(nextStation:) to:menu];
    // le stazioni più ascoltate, per accenderle con un clic
    NSArray *top = [self mostPlayedStations:5];
    if (top.count) {
        [menu addItem:[NSMenuItem separatorItem]];
        for (NSArray *key in top) {
            NSMenuItem *item = [self addItem:key[1] action:@selector(stationChosen:) to:menu];
            item.representedObject = key;
            item.state = active && [key[0] isEqualToString:self.currentGroup ?: @""] && [key[1] isEqualToString:station ?: @""]
                       ? NSControlStateValueOn : NSControlStateValueOff;
        }
    }
    [menu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Finestra In riproduzione" action:@selector(toggleNowPlaying:) to:menu];
    return menu;
}

#pragma mark - Avvisami quando passa…

- (void)saveWatchArtists:(NSArray<NSString *> *)artists
{
    self.settings.watchArtists = artists;
    self.artistWatcher.artists = artists;
    if (artists.count) [self.artistWatcher start];
    else [self.artistWatcher stop];
    [self refresh];
}

- (void)configureWatch:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *alert = [NSAlert new];
    alert.messageText = @"Avvisami quando passa…";
    alert.informativeText = @"Un artista (o un titolo) per riga. RadioTray controlla a giro, in sottofondo, i titoli delle tue "
                            @"stazioni e ti avvisa quando ne passa uno, con il pulsante \"Ascolta\" per andarci subito.\n\n"
                            @"Funziona con le radio che mandano i titoli (non con Rai e alcune radio HLS). Usa un po' di rete: "
                            @"di ogni stazione si leggono solo pochi secondi.";
    NSScrollView *scroll = [[NSScrollView alloc] initWithFrame:NSMakeRect(0, 0, 340, 140)];
    scroll.hasVerticalScroller = YES;
    scroll.borderType = NSBezelBorder;
    NSTextView *text = [[NSTextView alloc] initWithFrame:scroll.bounds];
    text.font = [NSFont systemFontOfSize:13];
    text.string = [self.settings.watchArtists componentsJoinedByString:@"\n"];
    text.richText = NO;
    text.automaticQuoteSubstitutionEnabled = NO;
    scroll.documentView = text;
    alert.accessoryView = scroll;
    alert.window.initialFirstResponder = text;
    [alert addButtonWithTitle:@"Salva"];
    [alert addButtonWithTitle:@"Annulla"];
    if ([alert runModal] != NSAlertFirstButtonReturn) return;
    NSMutableArray *list = [NSMutableArray array];
    for (NSString *line in [text.string componentsSeparatedByCharactersInSet:[NSCharacterSet newlineCharacterSet]]) {
        NSString *t = [line stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]];
        if (t.length >= 2 && ![RTArtistWatcher artistIn:t matching:list]) [list addObject:t];
    }
    [self saveWatchArtists:list];
}

- (void)toggleWatchCurrentArtist:(id)sender
{
    NSString *artist = self.track.artist;
    if (!artist.length) return;
    NSMutableArray *list = [self.settings.watchArtists mutableCopy];
    NSString *existing = [RTArtistWatcher artistIn:artist matching:list];
    if (existing) [list removeObject:existing];
    else [list addObject:artist];
    [self saveWatchArtists:list];
    if (!existing) {
        [[RTNotifier shared] notifyTitle:@"Avvisami quando passa…"
                                 message:[NSString stringWithFormat:@"Ti avviso quando %@ passa su un'altra delle tue stazioni", artist]];
    }
}

- (NSArray<NSArray<NSString *> *> *)stationsToWatch:(RTArtistWatcher *)watcher
{
    NSMutableArray *out = [NSMutableArray array];
    BOOL playing = self.player.state != RTPlayerStateStopped;
    for (RTGroup *g in self.bookmarks.groups) {
        for (RTStation *st in g.stations) {
            if (playing && [g.name isEqualToString:self.currentGroup ?: @""] && [st.name isEqualToString:self.currentStation ?: @""]) continue;
            [out addObject:@[g.name, st.name, st.url]];
        }
    }
    return out;
}

- (void)artistWatcher:(RTArtistWatcher *)watcher found:(NSString *)artist title:(NSString *)title station:(NSArray<NSString *> *)station
{
    if (self.player.state != RTPlayerStateStopped && [station[0] isEqualToString:self.currentGroup ?: @""] &&
        [station[1] isEqualToString:self.currentStation ?: @""]) return;   // la stai già ascoltando
    RTTrackInfo *info = [RTTrackInfo infoWithStreamTitle:title split:YES];
    NSString *song = info.isEmpty ? title : info.clipboardText;
    NSLog(@"RadioTray: %@ su %@ (%@)", artist, station[1], song);
    [[RTNotifier shared] notifyListenTitle:[NSString stringWithFormat:@"🎵 %@ su %@", artist, station[1]]
                                   message:song info:@{ @"group": station[0], @"station": station[1] }];
}

#pragma mark - Statistiche

- (void)countArtist:(NSString *)artist replacing:(NSString *)wrong
{
    NSMutableDictionary *plays = [self.settings.artistPlays mutableCopy];
    NSMutableDictionary *names = [self.settings.artistNames mutableCopy];
    if (wrong.length) {
        // titolo e artista erano scambiati: si toglie il conteggio sbagliato
        NSString *wrongName = names[[RTStats artistKey:wrong]];
        if (wrongName && [plays[wrongName] integerValue] > 0) {
            NSInteger n = [plays[wrongName] integerValue] - 1;
            if (n > 0) plays[wrongName] = @(n);
            else [plays removeObjectForKey:wrongName];
        }
    }
    if (artist.length) {
        NSString *key = [RTStats artistKey:artist];
        NSString *name = names[key] ?: artist;
        names[key] = name;
        plays[name] = @([plays[name] integerValue] + 1);
    }
    self.settings.artistPlays = plays;
    self.settings.artistNames = names;
    if (!self.settings.statsSince) self.settings.statsSince = [NSDate date];
}

- (void)openStats:(id)sender
{
    if (!self.statsWindow) {
        self.statsWindow = [RTStatsWindowController new];
        __weak typeof(self) weakSelf = self;
        self.statsWindow.resetHandler = ^{
            typeof(self) strongSelf = weakSelf;
            strongSelf.settings.listeningSeconds = @{};
            strongSelf.settings.artistPlays = @{};
            strongSelf.settings.artistNames = @{};
            strongSelf.settings.statsSince = [NSDate date];
            [strongSelf buildMenu];
            [strongSelf refresh];
            [strongSelf openStats:nil];
        };
    }
    [self.statsWindow showListening:self.settings.listeningSeconds artists:self.settings.artistPlays
                          favorites:self.favorites.tracks.count since:self.settings.statsSince];
}

#pragma mark - Condividi il brano

- (NSArray *)shareItems
{
    NSString *song = self.track.clipboardText ?: @"";
    NSString *text = self.currentStation ? [NSString stringWithFormat:@"Sto ascoltando %@ su %@ 📻", song, self.currentStation]
                                         : [NSString stringWithFormat:@"Sto ascoltando %@ 📻", song];
    NSString *query = [song stringByAddingPercentEncodingWithAllowedCharacters:[NSCharacterSet URLQueryAllowedCharacterSet]];
    NSURL *url = [NSURL URLWithString:[@"https://www.youtube.com/results?search_query=" stringByAppendingString:query ?: @""]];
    return url ? @[text, url] : @[text];
}

- (NSMenu *)shareMenu
{
    NSMenu *menu = [[NSMenu alloc] initWithTitle:@"Condividi"];
    for (NSSharingService *service in [NSSharingService sharingServicesForItems:[self shareItems]]) {
        NSMenuItem *item = [self addItem:service.title action:@selector(shareWithService:) to:menu];
        item.image = service.image;
        item.representedObject = service;
    }
    if (menu.numberOfItems == 0) {
        NSMenuItem *none = [self addItem:@"Nessun servizio di condivisione" action:NULL to:menu];
        none.enabled = NO;
    }
    return menu;
}

- (void)shareWithService:(NSMenuItem *)sender
{
    NSSharingService *service = sender.representedObject;
    if (![service isKindOfClass:[NSSharingService class]]) return;
    [NSApp activateIgnoringOtherApps:YES];
    [service performWithItems:[self shareItems]];
}

- (void)togglePreferHTTPS:(id)sender
{
    self.settings.preferHTTPS = !self.settings.preferHTTPS;
    [self refresh];
}

- (void)toggleStationVolumes:(id)sender
{
    self.settings.stationVolumes = !self.settings.stationVolumes;
    if (self.settings.stationVolumes) [self rememberStationVolume];   // si parte dal volume attuale
    [self refresh];
}

- (void)toggleReportListening:(id)sender
{
    self.settings.reportListening = !self.settings.reportListening;
    [self refresh];
}

- (void)toggleNowPlayingAtLaunch:(id)sender
{
    self.settings.nowPlayingAtLaunch = !self.settings.nowPlayingAtLaunch;
    [self.nowPlayingWindow setOpensAtLaunch:self.settings.nowPlayingAtLaunch];
    [self refresh];
}

- (void)nowPlayingClosed
{
    self.settings.nowPlayingVisible = NO;
    dispatch_async(dispatch_get_main_queue(), ^{ [self refresh]; });
}

#pragma mark - Pausa automatica

- (void)pauseForReason:(NSString *)reason
{
    if (self.player.state == RTPlayerStateStopped) return;
    [self stopPlayback];
    if (self.settings.notifications) [[RTNotifier shared] notifyTitle:@"Radio in pausa" message:reason];
}

#pragma mark - Cambio di rete

- (void)networkWatcherDidChangeNetwork:(RTNetworkWatcher *)watcher
{
    // la connessione allo stream era sulla rete di prima: si ricollega subito invece di aspettare che cada
    if (self.player.state == RTPlayerStateStopped || self.userStopped) return;
    [self.player reconnectNow];
}

- (void)audioWatcherScreenLocked
{
    if (!self.settings.pauseOnLock || self.player.state == RTPlayerStateStopped) return;
    self.pausedByLock = YES;
    [self stopPlayback];
}

- (void)audioWatcherScreenUnlocked
{
    if (!self.pausedByLock) return;
    self.pausedByLock = NO;
    if (self.settings.resumeAfterPause && self.player.state == RTPlayerStateStopped) {
        // si lascia alla rete un attimo per tornare su
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(1 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
            if (self.player.state == RTPlayerStateStopped) [self startCurrentStation];
        });
    }
}

- (void)audioWatcherHeadphonesRemoved
{
    if (!self.settings.pauseOnHeadphones || self.player.state == RTPlayerStateStopped) return;
    self.pausedByHeadphones = YES;
    [self pauseForReason:@"Cuffie staccate: l'audio non esce dagli altoparlanti"];
}

- (void)audioWatcherHeadphonesConnected
{
    if (!self.pausedByHeadphones) return;
    self.pausedByHeadphones = NO;
    if (self.settings.resumeAfterPause && self.player.state == RTPlayerStateStopped) [self startCurrentStation];
}

- (void)togglePauseOnLock:(id)sender { self.settings.pauseOnLock = !self.settings.pauseOnLock; [self refresh]; }
- (void)togglePauseOnHeadphones:(id)sender { self.settings.pauseOnHeadphones = !self.settings.pauseOnHeadphones; [self refresh]; }
- (void)toggleResume:(id)sender { self.settings.resumeAfterPause = !self.settings.resumeAfterPause; [self refresh]; }

#pragma mark - Backup

- (RTBackupContents *)currentBackupContents
{
    RTBackupContents *c = [RTBackupContents new];
    c.bookmarks = [NSData dataWithContentsOfFile:self.settings.bookmarksPath];
    c.favorites = [self.favorites dataRepresentation];
    c.history = [self.history dataRepresentation];
    NSString *domain = [NSBundle mainBundle].bundleIdentifier ?: @"io.github.paselsoft.radiotray-mac";
    c.settings = [RTBackup exportableSettings:[[NSUserDefaults standardUserDefaults] persistentDomainForName:domain] ?: @{}];
    c.appVersion = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"CFBundleShortVersionString"];
    c.created = [NSDate date];
    return c;
}

/// Una stazione, un gruppo o tutte le stazioni in una playlist .m3u o .pls (per VLC, per un collega…).
- (void)exportPlaylist:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    NSView *view = [[NSView alloc] initWithFrame:NSMakeRect(0, 0, 420, 64)];
    NSTextField *whatLabel = [NSTextField labelWithString:@"Esporta:"];
    whatLabel.frame = NSMakeRect(0, 38, 80, 18);
    whatLabel.alignment = NSTextAlignmentRight;
    [view addSubview:whatLabel];
    NSPopUpButton *what = [[NSPopUpButton alloc] initWithFrame:NSMakeRect(86, 32, 330, 26) pullsDown:NO];
    RTStation *current = [self currentStationObject];
    if (current) {
        [what addItemWithTitle:[NSString stringWithFormat:@"Solo la stazione in ascolto: %@", current.name]];
        what.lastItem.representedObject = @[@{ @"name": current.name, @"url": current.url }];
        what.lastItem.toolTip = current.name;
    }
    NSMutableArray *all = [NSMutableArray array];
    for (RTGroup *g in self.bookmarks.groups) for (RTStation *s in g.stations) [all addObject:@{ @"name": s.name, @"url": s.url }];
    [what addItemWithTitle:@"Tutte le stazioni"];
    what.lastItem.representedObject = all;
    what.lastItem.toolTip = @"Stazioni di RadioTray";
    for (RTGroup *g in self.bookmarks.groups) {
        if (g.stations.count == 0) continue;
        NSString *name = g.isRoot ? @"Senza gruppo" : g.name;
        NSMutableArray *list = [NSMutableArray array];
        for (RTStation *s in g.stations) [list addObject:@{ @"name": s.name, @"url": s.url }];
        [what addItemWithTitle:[NSString stringWithFormat:@"Gruppo: %@", name]];
        what.lastItem.representedObject = list;
        what.lastItem.toolTip = name;
    }
    [view addSubview:what];
    NSTextField *formatLabel = [NSTextField labelWithString:@"Formato:"];
    formatLabel.frame = NSMakeRect(0, 6, 80, 18);
    formatLabel.alignment = NSTextAlignmentRight;
    [view addSubview:formatLabel];
    NSPopUpButton *format = [[NSPopUpButton alloc] initWithFrame:NSMakeRect(86, 0, 330, 26) pullsDown:NO];
    [format addItemsWithTitles:@[@"M3U (VLC, iTunes, la maggior parte dei lettori)", @"PLS (Winamp, lettori di radio)"]];
    [view addSubview:format];

    NSSavePanel *panel = [NSSavePanel savePanel];
    panel.message = @"Le stazioni in una playlist da aprire con un altro lettore o da mandare a qualcuno";
    panel.accessoryView = view;
    panel.allowedFileTypes = @[@"m3u", @"pls"];
    panel.allowsOtherFileTypes = NO;
    NSString *(^fileName)(void) = ^NSString *{
        NSString *base = [what.selectedItem.toolTip stringByReplacingOccurrencesOfString:@"/" withString:@"-"];
        return [base stringByAppendingPathExtension:format.indexOfSelectedItem == 1 ? @"pls" : @"m3u"];
    };
    panel.nameFieldStringValue = fileName();
    // cambiando scelta si aggiorna il nome proposto (e l'estensione)
    __weak NSSavePanel *weakPanel = panel;
    self.exportNameUpdater = ^{ weakPanel.nameFieldStringValue = fileName(); };
    what.target = self;
    what.action = @selector(exportChoiceChanged:);
    format.target = self;
    format.action = @selector(exportChoiceChanged:);
    NSModalResponse response = [panel runModal];
    self.exportNameUpdater = nil;
    if (response != NSModalResponseOK || !panel.URL) return;

    NSArray *stations = what.selectedItem.representedObject;
    if (stations.count == 0) return;
    BOOL pls = [panel.URL.pathExtension.lowercaseString isEqualToString:@"pls"];
    NSString *text = pls ? [RTPlaylistParser plsForStations:stations] : [RTPlaylistParser m3uForStations:stations];
    NSError *error = nil;
    if (![text writeToURL:panel.URL atomically:YES encoding:NSUTF8StringEncoding error:&error]) {
        [self showAlert:@"Playlist non salvata" text:error.localizedDescription];
        return;
    }
    [[RTNotifier shared] notifyTitle:@"Playlist salvata"
                             message:[NSString stringWithFormat:@"%lu %@ in %@", (unsigned long)stations.count,
                                      stations.count == 1 ? @"stazione" : @"stazioni", panel.URL.lastPathComponent]];
}

- (void)exportChoiceChanged:(id)sender
{
    if (self.exportNameUpdater) self.exportNameUpdater();
}

- (void)exportBackup:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    NSSavePanel *panel = [NSSavePanel savePanel];
    NSDateFormatter *df = [NSDateFormatter new];
    df.dateFormat = @"yyyy-MM-dd";
    panel.nameFieldStringValue = [NSString stringWithFormat:@"RadioTray backup %@.json", [df stringFromDate:[NSDate date]]];
    panel.message = @"Stazioni, brani preferiti, ascoltati di recente e impostazioni in un solo file";
    if ([panel runModal] != NSModalResponseOK || !panel.URL) return;
    NSError *error = nil;
    if (![[RTBackup dataForContents:[self currentBackupContents]] writeToURL:panel.URL options:NSDataWritingAtomic error:&error]) {
        [self showAlert:@"Backup non riuscito" text:error.localizedDescription];
        return;
    }
    if (self.settings.notifications) [[RTNotifier shared] notifyTitle:@"Backup salvato" message:panel.URL.lastPathComponent];
}

- (void)importBackup:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    NSOpenPanel *panel = [NSOpenPanel openPanel];
    panel.allowsMultipleSelection = NO;
    panel.canChooseDirectories = NO;
    panel.message = @"Scegli un backup di RadioTray (.json)";
    NSString *folder = [RTBackup iCloudFolder];
    if (folder && [[NSFileManager defaultManager] fileExistsAtPath:folder]) panel.directoryURL = [NSURL fileURLWithPath:folder];
    if ([panel runModal] != NSModalResponseOK || !panel.URL) return;

    NSString *error = nil;
    RTBackupContents *c = [RTBackup contentsFromData:[NSData dataWithContentsOfURL:panel.URL] ?: [NSData data] error:&error];
    if (!c) {
        [self showAlert:@"Backup non importato" text:error];
        return;
    }
    RTBookmarks *bm = c.bookmarks ? [RTBookmarks bookmarksWithData:c.bookmarks error:NULL] : nil;
    RTFavoriteTracks *fav = c.favorites ? [RTFavoriteTracks tracksWithData:c.favorites error:NULL] : nil;
    NSDateFormatter *df = [NSDateFormatter new];
    df.locale = [NSLocale localeWithLocaleIdentifier:@"it_IT"];
    df.dateStyle = NSDateFormatterLongStyle;
    df.timeStyle = NSDateFormatterShortStyle;

    NSAlert *alert = [NSAlert new];
    alert.messageText = @"Importa il backup";
    alert.informativeText = [NSString stringWithFormat:
        @"Backup del %@: %lu stazioni, %lu brani preferiti.\n\n"
        @"«Unisci» aggiunge stazioni e preferiti che mancano e lascia il resto com'è.\n"
        @"«Sostituisci tutto» rimette stazioni, preferiti, cronologia e impostazioni come nel backup "
        @"(prima viene salvata una copia dello stato attuale).",
        c.created ? [df stringFromDate:c.created] : @"data sconosciuta",
        (unsigned long)bm.stationCount, (unsigned long)fav.tracks.count];
    [alert addButtonWithTitle:@"Unisci"];
    [alert addButtonWithTitle:@"Sostituisci tutto"];
    [alert addButtonWithTitle:@"Annulla"];
    NSModalResponse choice = [alert runModal];
    if (choice == NSAlertThirdButtonReturn) return;

    NSString *path = self.settings.bookmarksPath;
    if (choice == NSAlertFirstButtonReturn) {
        // unione
        NSUInteger addedStations = 0, addedTracks = 0;
        if (bm) {
            NSData *current = [NSData dataWithContentsOfFile:path] ?: [@"[]" dataUsingEncoding:NSUTF8StringEncoding];
            NSData *merged = [RTBookmarks dataByMergingStations:bm intoData:current added:&addedStations error:&error];
            if (!merged) {
                [self showAlert:@"Stazioni non unite" text:error];
                return;
            }
            if (addedStations) [merged writeToFile:path atomically:YES];
        }
        for (RTFavoriteTrack *t in fav.tracks) {
            BOOL already = NO;
            [self.favorites addTitle:t.title artist:t.artist station:t.station date:t.added alreadyPresent:&already];
            if (!already) addedTracks++;
        }
        if (addedTracks) [[self.favorites dataRepresentation] writeToFile:[self favoritesPath] atomically:YES];
        [self reloadAfterImport];
        [self showAlert:@"Backup importato"
                   text:[NSString stringWithFormat:@"Aggiunte %lu stazioni e %lu brani preferiti.",
                         (unsigned long)addedStations, (unsigned long)addedTracks]];
        return;
    }

    // sostituzione: prima una copia dello stato attuale
    NSString *safety = [[self.settings supportDirectory] stringByAppendingPathComponent:@"backup-prima-dell-importazione.json"];
    [[RTBackup dataForContents:[self currentBackupContents]] writeToFile:safety atomically:YES];
    if (c.bookmarks && bm) [c.bookmarks writeToFile:path atomically:YES];
    if (c.favorites) [c.favorites writeToFile:[self favoritesPath] atomically:YES];
    if (c.history) [c.history writeToFile:[self historyPath] atomically:YES];
    NSUserDefaults *d = [NSUserDefaults standardUserDefaults];
    for (NSString *key in c.settings) [d setObject:c.settings[key] forKey:key];
    self.favorites = [RTFavoriteTracks tracksWithContentsOfFile:[self favoritesPath] error:NULL] ?: [RTFavoriteTracks new];
    self.history = [RTFavoriteTracks tracksWithContentsOfFile:[self historyPath] error:NULL] ?: [RTFavoriteTracks new];
    [self.favoritesWindow close];
    self.favoritesWindow = nil;   // si riapre con i brani nuovi
    self.player.volume = self.settings.volume;
    [self applyHotKeys];
    [self reloadAfterImport];
    [self showAlert:@"Backup importato"
               text:[NSString stringWithFormat:@"Tutto è stato ripristinato. Lo stato precedente è salvato in\n%@", safety]];
}

- (void)reloadAfterImport
{
    [self.bookmarksWatcher rememberCurrentContents];
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:self.settings.bookmarksPath error:NULL];
    if (b) self.bookmarks = b;
    [self.stationEditor reloadFromDisk];
    [self.favoritesWindow reloadWithTracks:self.favorites];
    [self buildMenu];
    [self refresh];
}

- (void)toggleICloudBackup:(id)sender
{
    self.settings.iCloudBackup = !self.settings.iCloudBackup;
    if (self.settings.iCloudBackup) {
        self.settings.lastBackup = nil;   // il primo backup subito
        [self tick:nil];
    }
    [self refresh];
}

- (void)revealICloudBackups:(id)sender
{
    NSString *folder = [RTBackup iCloudFolder];
    if (!folder) return;
    [[NSFileManager defaultManager] createDirectoryAtPath:folder withIntermediateDirectories:YES attributes:nil error:NULL];
    NSString *file = [folder stringByAppendingPathComponent:@"RadioTray-backup.json"];
    if ([[NSFileManager defaultManager] fileExistsAtPath:file]) {
        [[NSWorkspace sharedWorkspace] activateFileViewerSelectingURLs:@[[NSURL fileURLWithPath:file]]];
    } else {
        [[NSWorkspace sharedWorkspace] openURL:[NSURL fileURLWithPath:folder]];
    }
}

#pragma mark - Radiosveglia

- (void)fireAlarm
{
    NSString *group = self.settings.alarmGroup, *name = self.settings.alarmStation;
    if (!group || !name || ![self.bookmarks stationNamed:name inGroup:group]) {
        [[RTNotifier shared] notifyTitle:@"Radiosveglia" message:@"La stazione scelta non è più nell'elenco"];
        return;
    }
    NSLog(@"RadioTray: radiosveglia, %@", name);
    [self.fadeTimer invalidate];
    self.fadeTimer = nil;
    NSInteger target = self.settings.volume;
    if (self.settings.alarmFadeIn && target > 5) {
        // da 5% al volume abituale in 2 minuti (40 passi da 3 secondi)
        self.player.volume = 5;
        __block NSInteger steps = 0;
        __block NSInteger lastSet = 5;
        __weak typeof(self) weakSelf = self;
        self.fadeTimer = [NSTimer scheduledTimerWithTimeInterval:3 repeats:YES block:^(NSTimer *t) {
            typeof(self) strongSelf = weakSelf;
            // ci si ferma se la radio è stata spenta o se il volume è stato cambiato a mano
            if (!strongSelf || strongSelf.player.volume != lastSet) {
                [t invalidate];
                return;
            }
            if (strongSelf.player.state == RTPlayerStateStopped) {
                strongSelf.player.volume = strongSelf.settings.volume;   // si torna al volume abituale
                [t invalidate];
                return;
            }
            steps++;
            lastSet = steps >= 40 ? target : 5 + (target - 5) * steps / 40;
            strongSelf.player.volume = lastSet;
            [strongSelf refresh];
            if (steps >= 40) [t invalidate];
        }];
    }
    [self playStationNamed:name inGroup:group];
    [[RTNotifier shared] notifyTitle:@"⏰ Radiosveglia" message:[NSString stringWithFormat:@"Buongiorno! %@", name]];
}

#pragma mark - Programmi

#pragma mark - Palinsesto personale

- (void)openShows:(id)sender
{
    if (!self.showsWindow) {
        self.showsWindow = [RTShowsWindowController new];
        self.showsWindow.delegate = self;
    }
    [self.showsWindow showShows:self.settings.shows];
}

- (RTBookmarks *)showsBookmarks
{
    return self.bookmarks;
}

- (NSString *)showsImageFolder
{
    return [[self.settings.bookmarksPath stringByDeletingLastPathComponent] stringByAppendingPathComponent:@"programmi"];
}

- (void)showsDidChange:(NSArray<NSDictionary *> *)shows
{
    self.settings.shows = shows;
    self.currentShow = nil;   // la foto potrebbe essere cambiata
    [self updateCurrentShow];
}

/// Il programma del palinsesto personale in onda adesso sulla stazione scelta (con la sua foto).
- (void)updateCurrentShow
{
    NSDate *now = [NSDate date];
    NSCalendar *cal = [NSCalendar currentCalendar];
    NSMutableArray *personal = [NSMutableArray array];
    if (self.currentGroup && self.currentStation) {
        for (NSDictionary *s in self.settings.shows)
            if ([s[@"group"] isEqual:self.currentGroup] && [s[@"station"] isEqual:self.currentStation]) [personal addObject:s];
    }
    // radio che non mandano né titoli né programma (Radio 24): il palinsesto già pronto, dall'indirizzo
    NSData *schedules = [self builtInSchedules];
    NSString *url = self.currentGroup && self.currentStation
        ? [self.bookmarks stationNamed:self.currentStation inGroup:self.currentGroup].url : self.adhocStation.url;
    NSArray *builtIn = url ? [RTShows builtInShowsForURL:url schedules:schedules] : nil;
    NSDictionary *show = [RTShows showOnAir:personal date:now calendar:cal];
    if (!show && builtIn.count) show = [RTShows showOnAir:builtIn date:now calendar:cal];

    // a seguire: il primo che inizia, dal palinsesto personale e da quello già pronto; per la Rai dal servizio
    NSDictionary *next = [RTShows nextShow:personal date:now calendar:cal];
    NSDictionary *builtInNext = builtIn.count ? [RTShows nextShow:builtIn date:now calendar:cal] : nil;
    if (builtInNext && (!next || [builtInNext[@"start"] compare:next[@"start"]] == NSOrderedAscending)) next = builtInNext;
    NSString *nextText = nil;
    if (next) nextText = [RTShows describeNext:next[@"show"][@"name"] ?: @"" start:next[@"start"] now:now calendar:cal];
    else if (self.onAirNext && [self.onAirNextStart compare:now] == NSOrderedDescending)
        nextText = [RTShows describeNext:self.onAirNext start:self.onAirNextStart now:now calendar:cal];
    if (![nextText isEqualToString:self.nextShowText ?: @""] && (nextText || self.nextShowText)) {
        self.nextShowText = nextText;
        if ((show == nil && self.currentShow == nil) || [show isEqualToDictionary:self.currentShow ?: @{}]) [self refresh];
    }

    if ((show == nil && self.currentShow == nil) || [show isEqualToDictionary:self.currentShow ?: @{}]) return;
    self.currentShow = show;
    NSString *path = show[@"image"];
    NSImage *image = path.length ? [[NSImage alloc] initWithContentsOfFile:path] : nil;
    self.showImage = image.size.width >= 8 ? image : nil;
    self.showImageThumb = self.showImage ? [self menuThumbnail:self.showImage] : nil;
    if (!self.showImage && [show[@"builtIn"] boolValue]) {
        // palinsesto già pronto: la foto indicata nel palinsesto ("cover"), altrimenti la copertina del podcast del programma
        __weak typeof(self) weakSelf = self;
        RTArtworkCompletion done = ^(NSData *data) {
            typeof(self) strongSelf = weakSelf;
            if (!strongSelf || !data || ![show isEqualToDictionary:strongSelf.currentShow ?: @{}]) return;
            NSImage *cover = [[NSImage alloc] initWithData:data];
            if (cover.size.width < 8) return;
            strongSelf.showImage = cover;
            strongSelf.showImageThumb = [strongSelf menuThumbnail:cover];
            [strongSelf refresh];
        };
        NSString *preset = [show[@"cover"] isKindOfClass:[NSString class]] && [show[@"cover"] hasPrefix:@"http"] ? show[@"cover"] : nil;
        if (preset) [[RTArtwork shared] imageAtURL:preset completion:done];
        else [[RTArtwork shared] artworkForShow:show completion:done];
    }
    [self refresh];
}

#pragma mark - Programmi seguiti

- (NSString *)schedulesCachePath
{
    return [[self.settings.bookmarksPath stringByDeletingLastPathComponent] stringByAppendingPathComponent:@"palinsesti.json"];
}

/// I palinsesti già pronti: l'ultima copia scaricata da GitHub, altrimenti quelli dentro l'app.
- (NSData *)builtInSchedules
{
    if (!self.schedulesData) {
        // quelli dell'app uniti all'ultima copia scaricata da GitHub (radio per radio, il più aggiornato)
        self.schedulesData = [RTShows mergeSchedules:[self bundledSchedules]
                                          downloaded:[NSData dataWithContentsOfFile:[self schedulesCachePath]]] ?: [NSData data];
    }
    return self.schedulesData;
}

- (NSData *)bundledSchedules
{
    NSString *path = [[NSBundle mainBundle] pathForResource:@"palinsesti" ofType:@"json"];
    return path ? [NSData dataWithContentsOfFile:path] : nil;
}

/// Scarica da GitHub i palinsesti aggiornati (poco dopo l'avvio, poi una volta al giorno): un palinsesto cambiato
/// arriva senza una nuova versione. Se GitHub non risponde restano quelli che ci sono.
- (void)refreshSchedules
{
    self.nextSchedulesCheck = [NSDate dateWithTimeIntervalSinceNow:24 * 3600];
    NSMutableURLRequest *req = [NSMutableURLRequest requestWithURL:[NSURL URLWithString:@"https://raw.githubusercontent.com/paselsoft/radiotray-mac/main/resources/palinsesti.json"]
                                                       cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:20];
    [req setValue:@"RadioTray-Mac (https://github.com/paselsoft/radiotray-mac)" forHTTPHeaderField:@"User-Agent"];
    __weak typeof(self) weakSelf = self;
    [[[NSURLSession sharedSession] dataTaskWithRequest:req completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
        NSInteger code = [response isKindOfClass:[NSHTTPURLResponse class]] ? ((NSHTTPURLResponse *)response).statusCode : 0;
        dispatch_async(dispatch_get_main_queue(), ^{
            typeof(self) strongSelf = weakSelf;
            if (!strongSelf) return;
            if (code != 200 || ![RTShows allBuiltInShows:data].count) {
                NSLog(@"RadioTray: palinsesti non aggiornati da GitHub (HTTP %ld, %@)", (long)code, error.localizedDescription ?: @"");
                return;
            }
            if ([data isEqualToData:[NSData dataWithContentsOfFile:[strongSelf schedulesCachePath]] ?: [NSData data]]) return;
            [data writeToFile:[strongSelf schedulesCachePath] atomically:YES];
            strongSelf.schedulesData = [RTShows mergeSchedules:[strongSelf bundledSchedules] downloaded:data];
            NSLog(@"RadioTray: palinsesti aggiornati da GitHub");
            strongSelf.currentShow = nil;   // si ricalcola con i dati nuovi
            [strongSelf updateCurrentShow];
        });
    }] resume];
}

/// I programmi della stazione scelta: palinsesto personale e già pronto.
- (NSArray<NSDictionary *> *)currentStationShows
{
    NSMutableArray *list = [NSMutableArray array];
    if (self.currentGroup && self.currentStation) {
        for (NSDictionary *s in self.settings.shows)
            if ([s[@"group"] isEqual:self.currentGroup] && [s[@"station"] isEqual:self.currentStation]) [list addObject:s];
    }
    NSString *url = [self currentStationObject].url;
    NSArray *builtIn = url ? [RTShows builtInShowsForURL:url schedules:[self builtInSchedules]] : nil;
    if (builtIn) [list addObjectsFromArray:builtIn];
    return list;
}

- (BOOL)isFollowing:(NSDictionary *)show
{
    return [self.settings.followedShows containsObject:[RTShows followKeyForShow:show]];
}

- (void)toggleFollow:(NSDictionary *)show
{
    NSString *key = [RTShows followKeyForShow:show];
    NSMutableArray *list = [self.settings.followedShows mutableCopy];
    BOOL on = ![list containsObject:key];
    if (on) [list addObject:key]; else [list removeObject:key];
    self.settings.followedShows = list;
    NSInteger lead = self.settings.showAlertMinutes;
    [[RTNotifier shared] notifyTitle:on ? @"★ Programma seguito" : @"Programma non più seguito"
                             message:on ? [NSString stringWithFormat:@"%@: ti avviso %@", show[@"name"],
                                           lead == 0 ? @"quando inizia" : [NSString stringWithFormat:@"%ld minuti prima", (long)lead]]
                                        : show[@"name"]];
    [self refresh];
}

- (void)toggleFollowCurrentShow:(id)sender
{
    if (self.currentShow) [self toggleFollow:self.currentShow];
}

- (void)todayShowChosen:(NSMenuItem *)sender
{
    if ([sender.representedObject isKindOfClass:[NSDictionary class]]) [self toggleFollow:sender.representedObject];
}

- (void)unfollowChosen:(NSMenuItem *)sender
{
    NSMutableArray *list = [self.settings.followedShows mutableCopy];
    [list removeObject:sender.representedObject];
    self.settings.followedShows = list;
    [self refresh];
}

- (void)showAlertMinutesChosen:(NSMenuItem *)sender
{
    self.settings.showAlertMinutes = [sender.representedObject integerValue];
    [self refresh];
}

#pragma mark - Riascolta l'ultima puntata

/// Sottomenu con le ultime puntate del podcast del programma (palinsesto già pronto con l'editore su Apple Podcasts,
/// per ora Radio 24); nil se il programma non ha un podcast. Le puntate si scaricano quando si apre.
- (RTEpisodesMenu *)episodesMenuForShow:(NSDictionary *)show
{
    return [self episodesMenuForShow:show raiPath:nil];
}

- (RTEpisodesMenu *)episodesMenuForShow:(NSDictionary *)show raiPath:(NSString *)raiPath
{
    if (!raiPath && ![RTArtwork podcastNameForShow:show]) return nil;
    RTEpisodesMenu *menu = [[RTEpisodesMenu alloc] initWithTitle:@"Riascolta"];
    menu.autoenablesItems = NO;
    menu.show = show;
    menu.raiPath = raiPath;
    menu.delegate = menu;
    menu.loadingItem = [self addItem:@"Ultime puntate: caricamento…" action:NULL to:menu];
    menu.loadingItem.enabled = NO;
    __weak typeof(self) weakSelf = self;
    menu.willOpen = ^(RTEpisodesMenu *m) { [weakSelf fillEpisodesMenu:m]; };
    return menu;
}

- (void)fillEpisodesMenu:(RTEpisodesMenu *)menu
{
    if (menu.filled) return;
    menu.filled = YES;
    if (menu.raiPath) {
        // programma Rai: le puntate dalla sua pagina di RaiPlay Sound
        NSString *key = [@"rai|" stringByAppendingString:menu.raiPath];
        if (!self.episodesCache) self.episodesCache = [NSMutableDictionary dictionary];
        NSDictionary *hit = self.episodesCache[key];
        if (hit && -[hit[@"at"] timeIntervalSinceNow] < 3 * 3600) { [self showEpisodes:hit[@"list"] problem:nil inMenu:menu]; return; }
        __weak typeof(self) weakSelf = self;
        NSURL *url = [NSURL URLWithString:[@"https://www.raiplaysound.it" stringByAppendingString:menu.raiPath]];
        [[[NSURLSession sharedSession] dataTaskWithURL:url completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
            NSArray *list = [RTPodcasts episodesFromRaiProgramJSON:data max:RTMaxEpisodes];
            dispatch_async(dispatch_get_main_queue(), ^{
                typeof(self) strongSelf = weakSelf;
                if (!strongSelf) return;
                if (list) strongSelf.episodesCache[key] = @{ @"at": [NSDate date], @"list": list };
                [strongSelf showEpisodes:list problem:data ? @"elenco non leggibile" : @"RaiPlay Sound non risponde" inMenu:menu];
            });
        }] resume];
        return;
    }
    NSDictionary *show = menu.show;
    NSString *name = [RTArtwork podcastNameForShow:show], *publisher = show[@"publisher"] ?: @"";
    NSString *key = [NSString stringWithFormat:@"%@|%@", [RTArtwork normalized:publisher], [RTArtwork normalized:name]];
    if (!self.episodesCache) self.episodesCache = [NSMutableDictionary dictionary];
    NSDictionary *hit = self.episodesCache[key];
    if (hit && -[hit[@"at"] timeIntervalSinceNow] < 3 * 3600) {
        [self showEpisodes:hit[@"list"] problem:nil inMenu:menu];
        return;
    }
    NSURLComponents *search = [NSURLComponents componentsWithString:@"https://itunes.apple.com/search"];
    search.queryItems = @[[NSURLQueryItem queryItemWithName:@"term" value:name],
                          [NSURLQueryItem queryItemWithName:@"media" value:@"podcast"],
                          [NSURLQueryItem queryItemWithName:@"entity" value:@"podcast"],
                          [NSURLQueryItem queryItemWithName:@"country" value:@"it"],
                          [NSURLQueryItem queryItemWithName:@"limit" value:@"15"]];
    __weak typeof(self) weakSelf = self;
    void (^done)(NSArray *, NSString *) = ^(NSArray *list, NSString *problem) {
        dispatch_async(dispatch_get_main_queue(), ^{
            typeof(self) strongSelf = weakSelf;
            if (!strongSelf) return;
            if (list) strongSelf.episodesCache[key] = @{ @"at": [NSDate date], @"list": list };
            [strongSelf showEpisodes:list problem:problem inMenu:menu];
        });
    };
    NSURLSession *session = [NSURLSession sharedSession];
    [[session dataTaskWithURL:search.URL completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
        NSString *feed = [RTPodcasts feedURLFromJSON:data name:name publisher:publisher];
        if (!feed) { done(nil, data ? @"podcast non trovato" : @"Apple Podcasts non risponde"); return; }
        NSURLRequest *req = [NSURLRequest requestWithURL:[NSURL URLWithString:feed] cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:30];
        [[session dataTaskWithRequest:req completionHandler:^(NSData *xml, NSURLResponse *r, NSError *e) {
            NSInteger code = [r isKindOfClass:[NSHTTPURLResponse class]] ? ((NSHTTPURLResponse *)r).statusCode : 0;
            NSArray *list = code < 400 ? [RTPodcasts episodesFromRSS:xml max:RTMaxEpisodes] : nil;
            if (list) { done(list, nil); return; }
            NSLog(@"RadioTray: puntate di «%@» non lette da %@: HTTP %ld, %lu byte, %@", name, feed, (long)code,
                  (unsigned long)xml.length, e.localizedDescription ?: @"-");
            // il motivo nel menu, per capire se è lo scaricamento o la lettura
            NSString *why = e ? [@"feed non scaricato: " stringByAppendingString:e.localizedDescription]
                          : code >= 400 ? [NSString stringWithFormat:@"feed non scaricato (HTTP %ld)", (long)code]
                          : [NSString stringWithFormat:@"elenco non leggibile (%lu byte)", (unsigned long)xml.length];
            // ripiego: l'elenco preparato dal sito dei palinsesti (GitHub, certificato riconosciuto anche da macOS 10.13)
            [[session dataTaskWithURL:[NSURL URLWithString:RTSiteEpisodesURL] completionHandler:^(NSData *site, NSURLResponse *r2, NSError *e2) {
                NSArray *fromSite = [RTPodcasts episodesFromSiteJSON:site radio:show[@"station"] ?: @"" show:show[@"name"] ?: @""];
                done(fromSite, fromSite ? nil : why);
            }] resume];
        }] resume];
    }] resume];
}

- (void)showEpisodes:(NSArray<NSDictionary *> *)list problem:(NSString *)problem inMenu:(RTEpisodesMenu *)menu
{
    NSInteger at = [menu indexOfItem:menu.loadingItem];
    if (at < 0) return;
    if (!list.count) {
        menu.filled = list != nil;   // dopo un errore si riprova alla prossima apertura
        menu.loadingItem.title = [@"Ultime puntate: " stringByAppendingString:problem ?: @"nessuna"];
        return;
    }
    [menu removeItem:menu.loadingItem];
    for (NSDictionary *episode in list) {
        NSTimeInterval resume = [self savedPositionForEpisode:episode[@"url"]];
        NSString *label = [@"⟲ " stringByAppendingString:RTTruncate([RTPodcasts labelForEpisode:episode timeZone:[NSTimeZone localTimeZone]], 70)];
        if (resume > 0) label = [label stringByAppendingFormat:@"  (riprendi da %@)", [RTPodcasts clock:resume]];
        NSMenuItem *it = [[NSMenuItem alloc] initWithTitle:label action:@selector(episodeChosen:) keyEquivalent:@""];
        it.target = self;
        it.representedObject = @{ @"show": menu.show, @"episode": episode };
        it.toolTip = @"Ascolta questa puntata";
        [menu insertItem:it atIndex:at++];
    }
}

#pragma mark - Puntate: pausa, ±30 secondi, riprendi da dove eri

static NSString *const kEpisodePositionsKey = @"episode-positions";

- (NSTimeInterval)savedPositionForEpisode:(NSString *)url
{
    NSDictionary *d = [[NSUserDefaults standardUserDefaults] dictionaryForKey:kEpisodePositionsKey];
    return [d[url] isKindOfClass:[NSNumber class]] ? [d[url] doubleValue] : 0;
}

/// Prima dei 30 secondi o negli ultimi 30 la puntata si dimentica; si tengono le ultime 200.
- (void)setPosition:(NSTimeInterval)seconds duration:(NSTimeInterval)duration forEpisode:(NSString *)url
{
    NSUserDefaults *ud = [NSUserDefaults standardUserDefaults];
    NSMutableDictionary *d = [[ud dictionaryForKey:kEpisodePositionsKey] mutableCopy] ?: [NSMutableDictionary dictionary];
    NSMutableDictionary *at = [[ud dictionaryForKey:[kEpisodePositionsKey stringByAppendingString:@"-at"]] mutableCopy] ?: [NSMutableDictionary dictionary];
    [d removeObjectForKey:url];
    [at removeObjectForKey:url];
    if (seconds >= 30 && !(duration > 0 && seconds > duration - 30)) {
        d[url] = @(round(seconds));
        at[url] = @([NSDate date].timeIntervalSince1970);
    }
    while (d.count > 200) {
        NSString *oldest = [at keysSortedByValueUsingSelector:@selector(compare:)].firstObject ?: d.allKeys.firstObject;
        [d removeObjectForKey:oldest];
        [at removeObjectForKey:oldest];
    }
    [ud setObject:d forKey:kEpisodePositionsKey];
    [ud setObject:at forKey:[kEpisodePositionsKey stringByAppendingString:@"-at"]];
}

- (void)saveEpisodePosition:(BOOL)force
{
    if (!self.episodeStation || !self.episodeInfo[@"url"]) return;
    if (!force && self.lastPositionSave && -[self.lastPositionSave timeIntervalSinceNow] < 10) return;
    self.lastPositionSave = [NSDate date];
    NSTimeInterval duration = self.player.duration > 0 ? self.player.duration : [self.episodeInfo[@"duration"] doubleValue];
    if (self.episodeInfo[@"id"]) {
        // podcast: la posizione va nello stato condiviso con il sito
        [self.podcastState setPosition:self.player.position duration:duration of:self.episodeInfo[@"id"] now:[RTPodcastState now]];
        [self savePodcastState:self.player.paused];   // in pausa: la posizione arriva presto anche sul sito
        return;
    }
    [self setPosition:self.player.position duration:duration forEpisode:self.episodeInfo[@"url"]];
}

/// "12:34 / 1:35:29" della puntata in ascolto.
- (NSString *)episodeClock
{
    NSTimeInterval duration = self.player.duration > 0 ? self.player.duration : [self.episodeInfo[@"duration"] doubleValue];
    NSString *pos = [RTPodcasts clock:self.player.position];
    return duration > 0 ? [NSString stringWithFormat:@"%@ / %@", pos, [RTPodcasts clock:duration]] : pos;
}

- (void)episodeTick:(NSTimer *)timer
{
    if (!self.episodeStation || self.player.state == RTPlayerStateStopped) {
        [self.episodeTimer invalidate];
        self.episodeTimer = nil;
        return;
    }
    if (!self.player.paused) [self saveEpisodePosition:NO];
    [self updateNowPlaying];
    self.actionItem.title = self.player.paused ? self.actionItem.title
                          : [NSString stringWithFormat:@"⏸ Pausa %@ (%@)", [self currentStationLabel] ?: @"", [self episodeClock]];
}

- (void)seekBack:(id)sender { [self.player seekBy:-30]; [self saveEpisodePosition:YES]; [self refresh]; }
- (void)seekForward:(id)sender { [self.player seekBy:+30]; [self saveEpisodePosition:YES]; [self refresh]; }

/// Ascolta una puntata: come un indirizzo aperto con "Apri URL…", ma si ferma quando finisce.
- (void)episodeChosen:(NSMenuItem *)sender
{
    NSDictionary *show = sender.representedObject[@"show"], *episode = sender.representedObject[@"episode"];
    if (!episode) return;
    RTStation *station = [RTStation new];
    NSDate *date = episode[@"date"];
    station.name = date ? [NSString stringWithFormat:@"%@ · %@", show[@"name"], [RTPodcasts shortDate:date timeZone:[NSTimeZone localTimeZone]]]
                        : show[@"name"];
    station.url = episode[@"url"];
    station.direct = ![episode[@"url"] containsString:@"relinker"];   // le puntate Rai passano dal relinker, come le dirette
    station.notifications = NO;
    station.image = episode[@"image"] ?: show[@"cover"];
    self.episodeStation = station;
    self.episodeInfo = episode;
    self.player.startPosition = [self savedPositionForEpisode:episode[@"url"]];
    [self.episodeTimer invalidate];
    self.episodeTimer = [NSTimer scheduledTimerWithTimeInterval:1 target:self selector:@selector(episodeTick:) userInfo:nil repeats:YES];
    self.adhocNamed = YES;
    NSLog(@"RadioTray: riascolto «%@»", episode[@"title"]);
    [self playStation:station group:nil];
}

#pragma mark - Serie TV (dal sito delle serie TV e da RaiPlay)

- (NSString *)seriesStatePath { return [RTBookmarksSync seriesStatePathFor:[self favoritesPath]]; }
- (NSString *)seriesKnownPath { return [[[self favoritesPath] stringByDeletingLastPathComponent] stringByAppendingPathComponent:@"serie-episodi-noti.json"]; }

- (RTSeriesState *)seriesState
{
    if (!_seriesState) _seriesState = [RTSeriesState stateFromData:[NSData dataWithContentsOfFile:[self seriesStatePath]]];
    return _seriesState;
}

- (NSMutableDictionary *)seriesEpisodes
{
    if (!_seriesEpisodes) _seriesEpisodes = [NSMutableDictionary dictionary];
    return _seriesEpisodes;
}

- (void)saveSeriesState:(BOOL)important
{
    [[self.seriesState dataRepresentation] writeToFile:[self seriesStatePath] atomically:YES];
    if (important && self.settings.syncEnabled) {
        [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(syncPodcastsSoon) object:nil];
        [self performSelector:@selector(syncPodcastsSoon) withObject:nil afterDelay:10];
    }
}

/// {"known": {episodio: quando comparso in ms (0 = c'era già)}, "checked": [serie], "notified": [episodi]}
- (NSMutableDictionary *)seriesKnown
{
    NSData *data = [NSData dataWithContentsOfFile:[self seriesKnownPath]];
    id d = data ? [NSJSONSerialization JSONObjectWithData:data options:NSJSONReadingMutableContainers error:NULL] : nil;
    NSMutableDictionary *k = [d isKindOfClass:[NSDictionary class]] ? d : [NSMutableDictionary dictionary];
    if (![k[@"known"] isKindOfClass:[NSMutableDictionary class]]) k[@"known"] = [NSMutableDictionary dictionary];
    for (NSString *key in @[@"checked", @"notified"]) if (![k[key] isKindOfClass:[NSMutableArray class]]) k[key] = [NSMutableArray array];
    return k;
}

- (BOOL)seriesEpisodeIsNew:(NSDictionary *)e known:(NSDictionary *)known
{
    double t = [known[e[@"id"]] doubleValue];
    return ![self.seriesState isSeen:e[@"id"]] && t > 0 && [NSDate date].timeIntervalSince1970 * 1000 - t < 30.0 * 86400000;
}

/// Catalogo (al massimo ogni 6 ore) ed episodi delle serie seguite da RaiPlay; con notify, una notifica per gli
/// episodi comparsi dopo il controllo precedente.
- (void)loadSeriesNotifying:(BOOL)notify
{
    if (self.seriesLoading) return;
    NSArray *followed = [self.seriesState followed];
    self.seriesCheckedAt = [NSDate date];
    if (!followed.count && self.seriesTitles) return;
    self.seriesLoading = YES;
    BOOL needCatalog = !self.seriesTitles || -[self.seriesCatalogAt timeIntervalSinceNow] > 6 * 3600;
    NSDictionary *titlesBefore = self.seriesTitles;
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_UTILITY, 0), ^{
        NSData *(^get)(NSString *, NSTimeInterval) = ^NSData *(NSString *url, NSTimeInterval timeout) {
            __block NSData *result = nil;
            dispatch_semaphore_t done = dispatch_semaphore_create(0);
            NSURLRequest *req = [NSURLRequest requestWithURL:[NSURL URLWithString:url] cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:timeout];
            [[[NSURLSession sharedSession] dataTaskWithRequest:req completionHandler:^(NSData *d, NSURLResponse *r, NSError *e) {
                if ([r isKindOfClass:[NSHTTPURLResponse class]] && ((NSHTTPURLResponse *)r).statusCode == 200) result = d;
                dispatch_semaphore_signal(done);
            }] resume];
            dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, (int64_t)((timeout + 5) * NSEC_PER_SEC)));
            return result;
        };
        NSDictionary *titles = needCatalog ? ([RTSeriesLibrary titlesFromCatalog:get(RTSeriesCatalogURL, 30)] ?: titlesBefore) : titlesBefore;
        NSMutableDictionary *episodes = [NSMutableDictionary dictionary];
        for (NSString *tid in followed) {
            NSDictionary *t = titles[tid];
            if (!t) continue;
            NSMutableArray *list = [NSMutableArray array];
            for (NSString *path in t[@"sets"]) {
                NSArray *eps = [RTSeriesLibrary episodesFromSet:get([RTRaiPlayURL stringByAppendingString:path], 20) titleId:tid];
                if (eps) [list addObjectsFromArray:eps];
            }
            if (list.count) episodes[tid] = list;
        }
        dispatch_async(dispatch_get_main_queue(), ^{
            self.seriesLoading = NO;
            if (titles && needCatalog) { self.seriesTitles = titles; self.seriesCatalogAt = [NSDate date]; }
            if (!titles) NSLog(@"RadioTray: catalogo delle serie TV non scaricato");
            NSMutableDictionary *data = [self seriesKnown];
            NSMutableDictionary *known = data[@"known"];
            NSMutableArray *checked = data[@"checked"], *notified = data[@"notified"];
            double now = [NSDate date].timeIntervalSince1970 * 1000;
            NSMutableArray *fresh = [NSMutableArray array];
            for (NSString *tid in episodes) {
                self.seriesEpisodes[tid] = episodes[tid];
                BOOL firstTime = ![checked containsObject:tid];
                for (NSDictionary *e in episodes[tid]) if (!known[e[@"id"]]) known[e[@"id"]] = @(firstTime ? 0 : now);
                if (firstTime) [checked addObject:tid];
                for (NSDictionary *e in episodes[tid])
                    if ([self seriesEpisodeIsNew:e known:known] && ![notified containsObject:e[@"id"]]) [fresh addObject:e];
            }
            for (NSDictionary *e in fresh) [notified addObject:e[@"id"]];
            if (notified.count > 500) [notified removeObjectsInRange:NSMakeRange(0, notified.count - 500)];
            [[NSJSONSerialization dataWithJSONObject:data options:0 error:NULL] writeToFile:[self seriesKnownPath] atomically:YES];
            [self fillSeriesMenu];
            if (!notify || !fresh.count) return;
            NSDictionary *first = fresh.firstObject;
            NSString *name = self.seriesTitles[first[@"titleId"]][@"title"] ?: @"Serie TV";
            if (fresh.count == 1) {
                [[RTNotifier shared] notifyTitle:[@"Nuovo episodio: " stringByAppendingString:name]
                                         message:[first[@"label"] stringByAppendingString:@" (clic: guardalo su RaiPlay)"]
                                         openURL:[NSURL URLWithString:first[@"url"]]];
            } else {
                NSMutableArray *labels = [NSMutableArray array];
                for (NSDictionary *e in [fresh subarrayWithRange:NSMakeRange(0, MIN(3, fresh.count))]) [labels addObject:e[@"label"]];
                [[RTNotifier shared] notifyTitle:[NSString stringWithFormat:@"%lu episodi nuovi delle serie che segui", (unsigned long)fresh.count]
                                         message:[labels componentsJoinedByString:@", "] openURL:[NSURL URLWithString:RTSeriesSiteURL]];
            }
        });
    });
}

/// 📺 Serie TV: nuovi episodi e un sottomenu per ogni serie seguita (si seguono sul sito delle serie TV).
- (void)fillSeriesMenu
{
    NSMenu *menu = self.seriesMenu;
    if (!menu) return;
    [menu removeAllItems];
    NSMutableArray *followed = [NSMutableArray array];
    for (NSString *tid in [self.seriesState followed]) if (self.seriesTitles[tid]) [followed addObject:tid];
    NSDictionary *known = [self seriesKnown][@"known"];
    if (!self.seriesTitles) {
        [self addItem:self.seriesLoading ? @"Caricamento…" : @"Catalogo non scaricato (riprova tra poco)" action:NULL to:menu].enabled = NO;
    } else if (!followed.count) {
        [self addItem:@"Non segui ancora niente: premi «+ Segui» sul sito" action:NULL to:menu].enabled = NO;
    } else {
        NSMutableArray *fresh = [NSMutableArray array];
        for (NSString *tid in followed) for (NSDictionary *e in self.seriesEpisodes[tid]) if ([self seriesEpisodeIsNew:e known:known]) [fresh addObject:e];
        if (fresh.count) {
            [self addItem:[NSString stringWithFormat:@"Nuovi episodi (%lu)", (unsigned long)fresh.count] action:NULL to:menu].enabled = NO;
            for (NSDictionary *e in [fresh subarrayWithRange:NSMakeRange(0, MIN(15, fresh.count))]) [menu addItem:[self seriesEpisodeItem:e withTitle:YES known:known]];
            [menu addItem:[NSMenuItem separatorItem]];
        }
        for (NSString *tid in followed) {
            NSDictionary *t = self.seriesTitles[tid];
            NSArray *eps = self.seriesEpisodes[tid] ?: @[];
            NSUInteger seen = 0;
            for (NSDictionary *e in eps) if ([self.seriesState isSeen:e[@"id"]]) seen++;
            NSString *title = eps.count ? [NSString stringWithFormat:@"%@   (visti %lu di %lu)", t[@"title"], (unsigned long)seen, (unsigned long)eps.count] : t[@"title"];
            NSMenuItem *it = [[NSMenuItem alloc] initWithTitle:title action:NULL keyEquivalent:@""];
            NSMenu *sub = [[NSMenu alloc] initWithTitle:t[@"title"]];
            sub.autoenablesItems = NO;
            NSDictionary *next = [RTSeriesLibrary nextIn:eps title:t state:self.seriesState];
            if (!eps.count) {
                [self addItem:self.seriesLoading ? @"Caricamento…" : @"Episodi non letti da RaiPlay" action:NULL to:sub].enabled = NO;
            } else if (!next) {
                [self addItem:@"✓ Hai visto tutto quello che c'è su RaiPlay" action:NULL to:sub].enabled = NO;
            } else {
                BOOL isSerie = [t[@"kind"] isEqualToString:@"serie"];
                [self addItem:isSerie ? @"Prossimo episodio" : @"Ultima puntata da vedere" action:NULL to:sub].enabled = NO;
                [sub addItem:[self seriesEpisodeItem:next withTitle:NO known:known]];
                NSMutableArray *around = [NSMutableArray array];
                for (NSDictionary *e in eps) if (!isSerie || [e[@"season"] isEqualToString:next[@"season"]]) [around addObject:e];
                if (around.count > 1) {
                    [sub addItem:[NSMenuItem separatorItem]];
                    for (NSDictionary *e in [around subarrayWithRange:NSMakeRange(0, MIN(isSerie ? 30 : 15, around.count))])
                        [sub addItem:[self seriesEpisodeItem:e withTitle:NO known:known]];
                }
            }
            [sub addItem:[NSMenuItem separatorItem]];
            NSMenuItem *page = [self addItem:@"Scheda sul sito delle serie TV" action:@selector(openSeriesLink:) to:sub];
            page.representedObject = [NSString stringWithFormat:@"%@#t=%@", RTSeriesSiteURL,
                                      [tid stringByAddingPercentEncodingWithAllowedCharacters:[NSCharacterSet URLFragmentAllowedCharacterSet]] ?: tid];
            it.submenu = sub;
            [menu addItem:it];
        }
    }
    [menu addItem:[NSMenuItem separatorItem]];
    NSMenuItem *site = [self addItem:@"Apri il sito delle serie TV" action:@selector(openSeriesLink:) to:menu];
    site.representedObject = RTSeriesSiteURL;
    site.toolTip = @"Catalogo delle serie italiane e dei programmi di RaiPlay: «+ Segui» per averli qui";
}

/// Un episodio: sottomenu con "Guarda su RaiPlay" e "Segna come visto".
- (NSMenuItem *)seriesEpisodeItem:(NSDictionary *)e withTitle:(BOOL)withTitle known:(NSDictionary *)known
{
    BOOL seen = [self.seriesState isSeen:e[@"id"]];
    NSString *mark = seen ? @"✓ " : [self seriesEpisodeIsNew:e known:known] ? @"● " : @"";
    NSString *name = withTitle && self.seriesTitles[e[@"titleId"]] ? [self.seriesTitles[e[@"titleId"]][@"title"] stringByAppendingString:@" · "] : @"";
    NSString *label = RTTruncate([NSString stringWithFormat:@"%@%@%@", mark, name, e[@"label"]], 80);
    if ([e[@"duration"] length]) label = [label stringByAppendingFormat:@"  (%@)", e[@"duration"]];
    NSMenuItem *it = [[NSMenuItem alloc] initWithTitle:label action:NULL keyEquivalent:@""];
    NSMenu *sub = [[NSMenu alloc] initWithTitle:label];
    sub.autoenablesItems = NO;
    NSMenuItem *watch = [self addItem:@"▶ Guarda su RaiPlay" action:@selector(openSeriesLink:) to:sub];
    watch.representedObject = e[@"url"];
    NSMenuItem *mark2 = [self addItem:seen ? @"↺ Segna da vedere" : @"✓ Segna come visto" action:@selector(toggleSeriesSeen:) to:sub];
    mark2.representedObject = e[@"id"];
    it.submenu = sub;
    return it;
}

- (void)openSeriesLink:(NSMenuItem *)sender
{
    NSURL *url = [sender.representedObject isKindOfClass:[NSString class]] ? [NSURL URLWithString:sender.representedObject] : nil;
    if (url) [[NSWorkspace sharedWorkspace] openURL:url];
}

- (void)toggleSeriesSeen:(NSMenuItem *)sender
{
    NSString *eid = sender.representedObject;
    if (![eid isKindOfClass:[NSString class]]) return;
    [self.seriesState setSeen:eid on:![self.seriesState isSeen:eid] now:[RTPodcastState now]];
    [self saveSeriesState:YES];
    [self fillSeriesMenu];
}

#pragma mark - Podcast (dal sito dei podcast)

- (NSString *)podcastStatePath { return [RTBookmarksSync podcastStatePathFor:[self favoritesPath]]; }

- (RTPodcastState *)podcastState
{
    if (!_podcastState) _podcastState = [RTPodcastState stateFromData:[NSData dataWithContentsOfFile:[self podcastStatePath]]];
    return _podcastState;
}

- (void)savePodcastState:(BOOL)important
{
    if (![[self.podcastState dataRepresentation] writeToFile:[self podcastStatePath] atomically:YES])
        NSLog(@"RadioTray: stato dei podcast non salvato");
    // coda e ascoltate arrivano presto sul sito; le posizioni con la sincronizzazione normale (ogni 5 minuti)
    // (il giro normale passa ogni 30 secondi: qui si sincronizza da sé dopo 10)
    if (important && self.settings.syncEnabled) {
        [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(syncPodcastsSoon) object:nil];
        [self performSelector:@selector(syncPodcastsSoon) withObject:nil afterDelay:10];
    }
}

- (void)syncPodcastsSoon
{
    if (self.syncing) { [self performSelector:@selector(syncPodcastsSoon) withObject:nil afterDelay:10]; return; }
    [self syncStations:NO];
}

/// Scarica l'elenco delle puntate dal sito (al massimo una volta ogni ora, o quando si apre il menu dopo un errore).
- (void)loadPodcasts
{
    if (self.podcastsLoading) return;
    self.podcastsLoading = YES;
    NSArray *added = [RTPodcastLibrary addedShowsIn:self.podcastState];
    long long addedAt = self.podcastState.addedAt;
    NSURLRequest *req = [NSURLRequest requestWithURL:[NSURL URLWithString:RTPodcastEpisodesURL]
                                         cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:30];
    [[[NSURLSession sharedSession] dataTaskWithRequest:req completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
        NSInteger status = [response isKindOfClass:[NSHTTPURLResponse class]] ? ((NSHTTPURLResponse *)response).statusCode : 0;
        NSMutableArray *shows = status == 200 ? [[RTPodcastLibrary showsFromData:data] mutableCopy] : nil;
        // si aspetta su un'altra coda: le risposte delle richieste qui sotto arrivano sulla coda di questa (che si bloccherebbe)
        dispatch_async(dispatch_get_global_queue(QOS_CLASS_UTILITY, 0), ^{
        // i podcast aggiunti dal sito con Scopri: puntate da Apple Podcasts o da Spreaker, come fa il sito
        if (shows && added.count) {
            dispatch_group_t group = dispatch_group_create();
            for (NSDictionary *a in added) {
                NSMutableDictionary *show = a[@"show"];
                NSURL *url = [NSURL URLWithString:[RTPodcastLibrary addedEpisodesURLForSource:a[@"source"] remoteId:a[@"remoteId"]]];
                if (!url) continue;
                dispatch_group_enter(group);
                [[[NSURLSession sharedSession] dataTaskWithRequest:[NSURLRequest requestWithURL:url cachePolicy:NSURLRequestReloadIgnoringLocalCacheData
                                                                                timeoutInterval:20]
                                                 completionHandler:^(NSData *d, NSURLResponse *r, NSError *e) {
                    NSArray *eps = [a[@"source"] isEqualToString:@"apple"] ? [RTPodcastLibrary episodesFromApple:d show:show]
                                                                           : [RTPodcastLibrary episodesFromSpreaker:d show:show];
                    if (eps) show[@"episodes"] = eps;
                    else NSLog(@"RadioTray: puntate di «%@» non scaricate", show[@"title"]);
                    dispatch_group_leave(group);
                }] resume];
            }
            dispatch_group_wait(group, dispatch_time(DISPATCH_TIME_NOW, (int64_t)(30 * NSEC_PER_SEC)));
            for (NSDictionary *a in added) [shows addObject:[a[@"show"] copy]];
        }
        dispatch_async(dispatch_get_main_queue(), ^{
            self.podcastsLoading = NO;
            if (!shows) {
                NSLog(@"RadioTray: elenco dei podcast non scaricato: %@", error.localizedDescription ?: [NSString stringWithFormat:@"HTTP %ld", (long)status]);
            } else {
                self.podcastShows = shows;
                self.podcastsLoadedAt = [NSDate date];
                self.podcastsAddedAt = addedAt;
            }
            [self fillPodcastsMenu];
        });
        });
    }] resume];
}

/// 🎧 Podcast: da ascoltare (la coda), nuove puntate, un sottomenu per podcast.
- (void)fillPodcastsMenu
{
    NSMenu *menu = self.podcastsMenu;
    [menu removeAllItems];
    NSDate *now = [NSDate date];
    NSTimeZone *zone = [NSTimeZone localTimeZone];
    if (!self.podcastShows) {
        [self addItem:self.podcastsLoading ? @"Caricamento…" : @"Elenco non scaricato (riprova tra poco)" action:NULL to:menu].enabled = NO;
        [self addItem:@"Apri il sito dei podcast" action:@selector(openPodcastsSite:) to:menu];
        return;
    }
    NSMutableArray *queue = [NSMutableArray array];
    for (NSString *qid in self.podcastState.queue) {
        NSDictionary *e = [RTPodcastLibrary episodeWithId:qid in:self.podcastShows];
        if (e) [queue addObject:e];
    }
    if (queue.count) {
        [self addItem:[NSString stringWithFormat:@"Da ascoltare (%lu)", (unsigned long)queue.count] action:NULL to:menu].enabled = NO;
        for (NSDictionary *e in queue) [menu addItem:[self podcastEpisodeItem:e withPodcast:YES now:now zone:zone]];
        [menu addItem:[NSMenuItem separatorItem]];
    }
    [self addItem:@"Nuove puntate" action:NULL to:menu].enabled = NO;
    for (NSDictionary *e in [RTPodcastLibrary latestIn:self.podcastShows state:self.podcastState max:12]) {
        if (![self.podcastState inQueue:e[@"id"]]) [menu addItem:[self podcastEpisodeItem:e withPodcast:YES now:now zone:zone]];
    }
    [menu addItem:[NSMenuItem separatorItem]];
    BOOL addedHeader = NO;
    for (NSDictionary *show in self.podcastShows) {
        NSArray *eps = show[@"episodes"];
        if (!eps.count) continue;
        if ([show[@"added"] boolValue] && !addedHeader) {
            addedHeader = YES;
            [menu addItem:[NSMenuItem separatorItem]];
            [self addItem:@"Aggiunti dal sito (Scopri)" action:NULL to:menu].enabled = NO;
        }
        NSUInteger fresh = 0;
        for (NSDictionary *e in eps) if ([RTPodcastLibrary isNew:e state:self.podcastState now:now]) fresh++;
        NSString *title = fresh ? [NSString stringWithFormat:@"%@  ● %lu", show[@"title"], (unsigned long)fresh] : show[@"title"];
        NSMenuItem *it = [[NSMenuItem alloc] initWithTitle:title action:NULL keyEquivalent:@""];
        NSMenu *sub = [[NSMenu alloc] initWithTitle:show[@"title"]];
        sub.autoenablesItems = NO;
        for (NSDictionary *e in [eps subarrayWithRange:NSMakeRange(0, MIN(15, eps.count))])
            [sub addItem:[self podcastEpisodeItem:e withPodcast:NO now:now zone:zone]];
        if (show[@"site"]) {
            [sub addItem:[NSMenuItem separatorItem]];
            NSMenuItem *site = [self addItem:@"Sito del podcast" action:@selector(openPodcastLink:) to:sub];
            site.representedObject = show[@"site"];
        }
        it.submenu = sub;
        [menu addItem:it];
    }
    [menu addItem:[NSMenuItem separatorItem]];
    [self addItem:@"Apri il sito dei podcast" action:@selector(openPodcastsSite:) to:menu].toolTip =
        @"Note delle puntate, traduzione, ricerca e nuovi podcast, nel browser";
}

- (NSMenuItem *)podcastEpisodeItem:(NSDictionary *)episode withPodcast:(BOOL)withPodcast now:(NSDate *)now zone:(NSTimeZone *)zone
{
    NSString *label = RTTruncate([RTPodcastLibrary labelFor:episode state:self.podcastState now:now withPodcast:withPodcast timeZone:zone], 90);
    NSMenuItem *it = [[NSMenuItem alloc] initWithTitle:label action:@selector(podcastEpisodeChosen:) keyEquivalent:@""];
    it.target = self;
    it.representedObject = episode;
    BOOL current = self.episodeStation && [self.episodeInfo[@"id"] isEqualToString:episode[@"id"]];
    it.state = current ? NSControlStateValueOn : NSControlStateValueOff;
    double duration = [episode[@"duration"] doubleValue];
    if (duration > 0) it.toolTip = [@"Durata " stringByAppendingString:[RTPodcasts clock:duration]];
    return it;
}

- (void)podcastEpisodeChosen:(NSMenuItem *)sender
{
    if ([sender.representedObject isKindOfClass:[NSDictionary class]]) [self playPodcastEpisode:sender.representedObject];
}

/// Ascolta una puntata di un podcast (da dove eri arrivato, anche sul sito).
- (void)playPodcastEpisode:(NSDictionary *)episode
{
    if (self.episodeStation) [self saveEpisodePosition:YES];
    RTStation *station = [RTStation new];
    NSDate *date = episode[@"date"];
    station.name = date ? [NSString stringWithFormat:@"%@ · %@", episode[@"podcast"], [RTPodcasts shortDate:date timeZone:[NSTimeZone localTimeZone]]]
                        : episode[@"podcast"];
    station.url = episode[@"url"];
    station.direct = YES;
    station.notifications = NO;
    station.image = episode[@"image"] ?: episode[@"podcastImage"];
    NSString *episodeId = episode[@"id"];
    if ([self.podcastState isDone:episodeId]) [self.podcastState markNotDone:episodeId];
    self.episodeStation = station;
    self.episodeInfo = episode;
    self.player.startPosition = [self.podcastState positionOf:episodeId];
    [self.episodeTimer invalidate];
    self.episodeTimer = [NSTimer scheduledTimerWithTimeInterval:1 target:self selector:@selector(episodeTick:) userInfo:nil repeats:YES];
    self.adhocNamed = YES;
    NSLog(@"RadioTray: podcast «%@» – «%@»", episode[@"podcast"], episode[@"title"]);
    [self playStation:station group:nil];
}

/// Fine della puntata: ascoltata; parte la successiva della coda, se c'è.
- (void)podcastEpisodeFinished
{
    NSString *episodeId = self.episodeInfo[@"id"];
    NSString *nextId = [self.podcastState nextInQueueAfter:episodeId];
    [self.podcastState markDone:episodeId now:[RTPodcastState now]];
    [self savePodcastState:YES];
    self.player.startPosition = 0;
    NSDictionary *next = nextId ? [RTPodcastLibrary episodeWithId:nextId in:self.podcastShows] : nil;
    if (!next) {
        [[RTNotifier shared] notifyTitle:@"Puntata finita" message:self.currentStation ?: @""];
        self.track = [RTTrackInfo infoWithTitle:nil artist:nil];
        [self refresh];
        return;
    }
    [[RTNotifier shared] notifyTitle:@"Prossima puntata della coda" message:[NSString stringWithFormat:@"%@ · %@", next[@"podcast"], next[@"title"]]];
    [self playPodcastEpisode:next];
}

- (void)togglePodcastQueue:(id)sender
{
    NSString *episodeId = self.episodeInfo[@"id"];
    if (!episodeId) return;
    [self.podcastState toggleQueue:episodeId now:[RTPodcastState now]];
    [self savePodcastState:YES];
    [self refresh];
}

- (void)markPodcastDone:(id)sender
{
    NSString *episodeId = self.episodeInfo[@"id"];
    if (!episodeId) return;
    [self.podcastState markDone:episodeId now:[RTPodcastState now]];
    [self savePodcastState:YES];
    [self refresh];
}

- (void)openPodcastEpisodePage:(id)sender
{
    NSString *link = self.episodeInfo[@"link"];
    if (link) [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:link]];
}

- (void)openPodcastLink:(NSMenuItem *)sender
{
    NSURL *url = [sender.representedObject isKindOfClass:[NSString class]] ? [NSURL URLWithString:sender.representedObject] : nil;
    if (url) [[NSWorkspace sharedWorkspace] openURL:url];
}

- (void)openPodcastsSite:(id)sender
{
    [[NSWorkspace sharedWorkspace] openURL:[NSURL URLWithString:RTPodcastSiteURL]];
}

/// Voce "Segui questo programma", "Palinsesto di oggi" e "Programmi seguiti".
- (void)refreshFollowItems
{
    BOOL showOnAir = self.player.state == RTPlayerStatePlaying && self.track.isEmpty && self.currentShow;
    self.followItem.hidden = !showOnAir;
    if (showOnAir) {
        BOOL followed = [self isFollowing:self.currentShow];
        self.followItem.title = followed ? @"★ Programma seguito (clic: non seguire più)" : @"☆ Segui questo programma";
        self.followItem.toolTip = followed ? nil : @"Ti avviso prima che inizi, anche quando ascolti altro";
    }
    NSDictionary *replayShow = showOnAir ? self.currentShow : nil;
    RTEpisodesMenu *shown = [self.replayItem.submenu isKindOfClass:[RTEpisodesMenu class]] ? (RTEpisodesMenu *)self.replayItem.submenu : nil;
    BOOL playing = self.player.state == RTPlayerStatePlaying && self.track.isEmpty && !self.episodeStation;
    NSString *raiPath = playing && !replayShow ? self.onAirProgramPath : nil;   // programma Rai in onda
    if (raiPath) {
        if (![shown.raiPath isEqualToString:raiPath])
            self.replayItem.submenu = [self episodesMenuForShow:@{ @"name": self.onAirProgram ?: @"Programma Rai" } raiPath:raiPath];
    } else if (!replayShow) self.replayItem.submenu = nil;
    else if (!shown.show || shown.raiPath || ![[RTShows followKeyForShow:shown.show] isEqualToString:[RTShows followKeyForShow:replayShow]])
        self.replayItem.submenu = [self episodesMenuForShow:replayShow];   // nil se il programma non ha un podcast
    self.replayItem.hidden = self.replayItem.submenu == nil;

    NSMenu *today = self.todayItem.submenu;
    [today removeAllItems];
    NSCalendar *cal = [NSCalendar currentCalendar];
    for (NSDictionary *entry in [RTShows todayShows:[self currentStationShows] date:[NSDate date] calendar:cal]) {
        NSInteger minute = [entry[@"minute"] integerValue];
        NSDictionary *show = entry[@"show"];
        BOOL followed = [self isFollowing:show];
        NSString *title = [NSString stringWithFormat:@"%ld:%02ld   %@%@", (long)(minute / 60), (long)(minute % 60),
                           followed ? @"★ " : @"", RTTruncate(show[@"name"] ?: @"", 50)];
        RTEpisodesMenu *episodes = [self episodesMenuForShow:show];
        if (episodes) {
            // con il podcast: un sottomenu con Segui e le ultime puntate
            NSMenuItem *it = [self addItem:title action:NULL to:today];
            NSMenuItem *follow = [[NSMenuItem alloc] initWithTitle:followed ? @"★ Programma seguito (clic: non seguire più)" : @"☆ Segui questo programma"
                                                            action:@selector(todayShowChosen:) keyEquivalent:@""];
            follow.target = self;
            follow.representedObject = show;
            [episodes insertItem:follow atIndex:0];
            [episodes insertItem:[NSMenuItem separatorItem] atIndex:1];
            it.submenu = episodes;
            continue;
        }
        NSMenuItem *it = [self addItem:title action:@selector(todayShowChosen:) to:today];
        it.representedObject = show;
        it.toolTip = followed ? @"Clic: non seguire più" : @"Clic: segui (avviso prima che inizi)";
    }
    self.todayItem.hidden = today.numberOfItems == 0;

    NSMenu *followedMenu = self.followedItem.submenu;
    [followedMenu removeAllItems];
    NSArray *keys = [self.settings.followedShows sortedArrayUsingComparator:^NSComparisonResult(NSString *a, NSString *b) {
        return [[RTShows followLabelForKey:a] localizedCaseInsensitiveCompare:[RTShows followLabelForKey:b]];
    }];
    NSArray *allShows = keys.count ? [RTShows allBuiltInShows:[self builtInSchedules]] : @[];
    for (NSString *key in keys) {
        NSDictionary *show = nil;
        for (NSDictionary *s in allShows) if ([[RTShows followKeyForShow:s] isEqualToString:key]) { show = s; break; }
        RTEpisodesMenu *episodes = show ? [self episodesMenuForShow:show] : nil;
        if (episodes) {
            NSMenuItem *it = [self addItem:[@"★ " stringByAppendingString:[RTShows followLabelForKey:key]] action:NULL to:followedMenu];
            NSMenuItem *unfollow = [[NSMenuItem alloc] initWithTitle:@"Non seguire più" action:@selector(unfollowChosen:) keyEquivalent:@""];
            unfollow.target = self;
            unfollow.representedObject = key;
            [episodes insertItem:unfollow atIndex:0];
            [episodes insertItem:[NSMenuItem separatorItem] atIndex:1];
            it.submenu = episodes;
            continue;
        }
        NSMenuItem *it = [self addItem:[@"★ " stringByAppendingString:[RTShows followLabelForKey:key]] action:@selector(unfollowChosen:) to:followedMenu];
        it.representedObject = key;
        it.toolTip = @"Clic: non seguire più";
    }
    if (keys.count == 0) [self addItem:@"Nessuno: segui un programma dal Palinsesto di oggi" action:NULL to:followedMenu].enabled = NO;
    self.followedItem.title = [NSString stringWithFormat:@"Programmi seguiti (%lu)", (unsigned long)keys.count];

    for (NSMenuItem *it in self.alertMenu.itemArray)
        it.state = [it.representedObject integerValue] == self.settings.showAlertMinutes ? NSControlStateValueOn : NSControlStateValueOff;
}

/// Avviso dei programmi seguiti, qualche minuto prima che inizino (non se stai già ascoltando quella radio).
- (void)checkFollowedShows:(NSDate *)now
{
    NSArray *followed = self.settings.followedShows;
    if (followed.count == 0) return;
    if (!self.showAlerts) self.showAlerts = [NSMutableSet set];
    NSMutableArray *all = [NSMutableArray arrayWithArray:self.settings.shows];
    [all addObjectsFromArray:[RTShows allBuiltInShows:[self builtInSchedules]]];
    NSArray *due = [RTShows dueAlerts:all followed:followed date:now leadMinutes:self.settings.showAlertMinutes calendar:[NSCalendar currentCalendar]];
    for (NSDictionary *alert in due) {
        NSDictionary *show = alert[@"show"];
        NSDate *start = alert[@"start"];
        NSString *alertKey = [NSString stringWithFormat:@"%@\n%.0f", [RTShows followKeyForShow:show], start.timeIntervalSince1970];
        if ([self.showAlerts containsObject:alertKey]) continue;
        [self.showAlerts addObject:alertKey];
        // la stazione da accendere: quella del palinsesto personale, o la prima dell'elenco con lo stream di quella radio
        NSString *group = nil, *station = nil;
        BOOL builtIn = [show[@"builtIn"] boolValue];
        if (builtIn) {
            for (RTGroup *g in self.bookmarks.groups) {
                for (RTStation *s in g.stations) {
                    NSArray *b = [RTShows builtInShowsForURL:s.url schedules:[self builtInSchedules]];
                    if ([b.firstObject[@"station"] isEqual:show[@"station"]]) { group = g.name; station = s.name; break; }
                }
                if (station) break;
            }
        } else if ([self.bookmarks stationNamed:show[@"station"] inGroup:show[@"group"]]) {
            group = show[@"group"];
            station = show[@"station"];
        }
        BOOL listening = NO;
        if (self.player.state != RTPlayerStateStopped) {
            if (builtIn) {
                NSString *url = [self currentStationObject].url;
                listening = url && [[RTShows builtInShowsForURL:url schedules:[self builtInSchedules]].firstObject[@"station"] isEqual:show[@"station"]];
            } else {
                listening = [self.currentGroup isEqual:show[@"group"]] && [self.currentStation isEqual:show[@"station"]];
            }
        }
        if (listening) continue;
        NSLog(@"RadioTray: avviso del programma seguito %@", show[@"name"]);
        NSString *title = [@"🎙 " stringByAppendingString:show[@"name"] ?: @""];
        NSString *message = [RTShows describeAlertForStation:show[@"station"] ?: @"" start:start now:now];
        if (station) [[RTNotifier shared] notifyListenTitle:title message:message info:@{ @"group": group, @"station": station }];
        else [[RTNotifier shared] notifyTitle:title message:message];
    }
}

- (void)openPrograms:(id)sender
{
    if (!self.programsWindow) {
        self.programsWindow = [RTProgramsWindowController new];
        self.programsWindow.delegate = self;
    }
    [self.programsWindow showPrograms:self.settings.programs];
}

- (RTBookmarks *)programsBookmarks
{
    return self.bookmarks;
}

- (void)programsDidChange:(NSArray<NSDictionary *> *)programs
{
    // la finestra può avere una copia vecchia: si tiene l'ultima accensione già registrata
    NSMutableArray *merged = [NSMutableArray array];
    for (NSDictionary *p in programs) {
        NSMutableDictionary *m = [p mutableCopy];
        for (NSDictionary *old in self.settings.programs) {
            if ([old[@"name"] isEqual:p[@"name"]] && [old[@"minutes"] isEqual:p[@"minutes"]] && [old[@"station"] isEqual:p[@"station"]]) {
                NSDate *a = old[@"lastFired"], *b = p[@"lastFired"];
                if ([a isKindOfClass:[NSDate class]] && (![b isKindOfClass:[NSDate class]] || [a compare:b] == NSOrderedDescending)) m[@"lastFired"] = a;
            }
        }
        [merged addObject:m];
    }
    self.settings.programs = merged;
}

- (void)checkPrograms:(NSDate *)now
{
    // fine di un programma con durata: si spegne solo se si sta ancora ascoltando quella stazione
    if (self.programStopAt && [now compare:self.programStopAt] != NSOrderedAscending) {
        NSString *station = self.programStopStation;
        self.programStopAt = nil;
        self.programStopStation = nil;
        if (self.player.state != RTPlayerStateStopped && [self.currentStation isEqualToString:station ?: @""]) {
            NSLog(@"RadioTray: fine del programma, %@", station);
            [self stopPlayback];
        }
    }
    NSArray<NSDictionary *> *programs = self.settings.programs;
    NSMutableArray *updated = [programs mutableCopy];
    BOOL changed = NO;
    for (NSUInteger i = 0; i < programs.count; i++) {
        NSDictionary *p = programs[i];
        if (![p isKindOfClass:[NSDictionary class]] || ![p[@"enabled"] boolValue]) continue;
        NSDate *last = [p[@"lastFired"] isKindOfClass:[NSDate class]] ? p[@"lastFired"] : nil;
        if (![RTAlarm shouldFireAt:now minutes:[p[@"minutes"] integerValue] days:(RTAlarmDays)[p[@"days"] unsignedIntegerValue]
                         lastFired:last calendar:[NSCalendar currentCalendar]]) continue;
        NSMutableDictionary *m = [p mutableCopy];
        m[@"lastFired"] = now;
        updated[i] = m;
        changed = YES;
        NSString *group = p[@"group"], *name = p[@"station"];
        if (![group isKindOfClass:[NSString class]] || ![name isKindOfClass:[NSString class]] || ![self.bookmarks stationNamed:name inGroup:group]) {
            [[RTNotifier shared] notifyTitle:p[@"name"] ?: @"Programma" message:@"La stazione scelta non è più nell'elenco"];
            continue;
        }
        NSLog(@"RadioTray: programma «%@», %@", p[@"name"], name);
        [self playStationNamed:name inGroup:group];
        NSInteger duration = [p[@"duration"] integerValue];
        self.programStopAt = duration > 0 ? [now dateByAddingTimeInterval:duration * 60] : nil;
        self.programStopStation = duration > 0 ? name : nil;
        NSString *message = duration > 0 ? [NSString stringWithFormat:@"%@ per %ld minuti", name, (long)duration] : name;
        [[RTNotifier shared] notifyTitle:[NSString stringWithFormat:@"🕒 %@", p[@"name"] ?: @"Programma"] message:message];
    }
    if (changed) self.settings.programs = updated;
}

- (void)configureAlarm:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *alert = [NSAlert new];
    alert.messageText = @"Radiosveglia";
    alert.informativeText = @"La radio si accende all'ora scelta. Il Mac deve essere acceso (lo stop dello schermo va bene, lo stop del computer no).";
    [alert addButtonWithTitle:@"Salva"];
    [alert addButtonWithTitle:@"Annulla"];

    NSView *view = [[NSView alloc] initWithFrame:NSMakeRect(0, 0, 380, 150)];
    NSButton *enabled = [NSButton checkboxWithTitle:@"Attiva la radiosveglia" target:nil action:NULL];
    enabled.frame = NSMakeRect(0, 126, 300, 20);
    enabled.state = self.settings.alarmEnabled ? NSControlStateValueOn : NSControlStateValueOff;
    [view addSubview:enabled];

    NSTextField *timeLabel = [NSTextField labelWithString:@"Ora:"];
    timeLabel.frame = NSMakeRect(0, 96, 70, 20);
    [view addSubview:timeLabel];
    NSDatePicker *picker = [[NSDatePicker alloc] initWithFrame:NSMakeRect(76, 93, 90, 26)];
    picker.datePickerStyle = NSTextFieldAndStepperDatePickerStyle;
    picker.datePickerElements = NSHourMinuteDatePickerElementFlag;
    picker.locale = [NSLocale localeWithLocaleIdentifier:@"it_IT"];
    NSCalendar *cal = [NSCalendar currentCalendar];
    picker.dateValue = [cal dateBySettingHour:self.settings.alarmMinutes / 60 minute:self.settings.alarmMinutes % 60 second:0
                                       ofDate:[NSDate date] options:0];
    [view addSubview:picker];

    NSTextField *daysLabel = [NSTextField labelWithString:@"Giorni:"];
    daysLabel.frame = NSMakeRect(0, 64, 70, 20);
    [view addSubview:daysLabel];
    NSArray *dayNames = @[@"Lu", @"Ma", @"Me", @"Gi", @"Ve", @"Sa", @"Do"];
    NSMutableArray<NSButton *> *dayBoxes = [NSMutableArray array];
    for (NSUInteger i = 0; i < 7; i++) {
        NSButton *b = [NSButton checkboxWithTitle:dayNames[i] target:nil action:NULL];
        b.frame = NSMakeRect(76 + i * 43, 64, 43, 20);
        b.state = (self.settings.alarmDays & (1u << i)) ? NSControlStateValueOn : NSControlStateValueOff;
        [view addSubview:b];
        [dayBoxes addObject:b];
    }

    NSTextField *stationLabel = [NSTextField labelWithString:@"Stazione:"];
    stationLabel.frame = NSMakeRect(0, 33, 70, 20);
    [view addSubview:stationLabel];
    NSPopUpButton *stations = [[NSPopUpButton alloc] initWithFrame:NSMakeRect(72, 28, 308, 26) pullsDown:NO];
    for (RTGroup *g in self.bookmarks.groups) {
        for (RTStation *st in g.stations) {
            NSString *title = g.isRoot ? st.name : [NSString stringWithFormat:@"%@ ▸ %@", g.name, st.name];
            [stations addItemWithTitle:title];
            stations.lastItem.representedObject = @[g.name, st.name];
        }
    }
    NSString *wantGroup = self.settings.alarmGroup ?: self.currentGroup, *wantName = self.settings.alarmStation ?: self.currentStation;
    for (NSMenuItem *item in stations.itemArray) {
        NSArray *key = item.representedObject;
        if ([key[0] isEqualToString:wantGroup ?: @""] && [key[1] isEqualToString:wantName ?: @""]) [stations selectItem:item];
    }
    [view addSubview:stations];

    NSButton *fade = [NSButton checkboxWithTitle:@"Volume crescente (da basso al volume abituale in 2 minuti)" target:nil action:NULL];
    fade.frame = NSMakeRect(0, 2, 380, 20);
    fade.state = self.settings.alarmFadeIn ? NSControlStateValueOn : NSControlStateValueOff;
    [view addSubview:fade];

    alert.accessoryView = view;
    if (stations.numberOfItems == 0) {
        [self showAlert:@"Nessuna stazione" text:@"Aggiungi prima almeno una stazione."];
        return;
    }
    if ([alert runModal] != NSAlertFirstButtonReturn) return;

    NSUInteger days = 0;
    for (NSUInteger i = 0; i < 7; i++) if (dayBoxes[i].state == NSControlStateValueOn) days |= (1u << i);
    NSDateComponents *c = [cal components:NSCalendarUnitHour | NSCalendarUnitMinute fromDate:picker.dateValue];
    NSArray *key = stations.selectedItem.representedObject;
    BOOL on = enabled.state == NSControlStateValueOn;
    if (on && days == 0) {
        [self showAlert:@"Radiosveglia non attivata" text:@"Scegli almeno un giorno della settimana."];
        return;
    }
    self.settings.alarmEnabled = on;
    self.settings.alarmMinutes = c.hour * 60 + c.minute;
    self.settings.alarmDays = days;
    self.settings.alarmGroup = key[0];
    self.settings.alarmStation = key[1];
    self.settings.alarmFadeIn = fade.state == NSControlStateValueOn;
    // se si imposta per un'ora appena passata, non deve suonare subito
    NSDate *now = [NSDate date];
    if ([RTAlarm shouldFireAt:now minutes:self.settings.alarmMinutes days:days lastFired:nil calendar:cal]) {
        self.settings.alarmLastFired = now;
    }
    if (on && self.settings.notifications) {
        NSDate *next = [RTAlarm nextFireAfter:now minutes:self.settings.alarmMinutes days:days calendar:cal];
        NSDateFormatter *df = [NSDateFormatter new];
        df.locale = [NSLocale localeWithLocaleIdentifier:@"it_IT"];
        df.dateFormat = @"EEEE d MMMM 'alle' HH:mm";
        [[RTNotifier shared] notifyTitle:@"⏰ Radiosveglia attivata"
                                 message:next ? [NSString stringWithFormat:@"Prossima: %@", [df stringFromDate:next]] : nil];
    }
    [self refresh];
}

- (void)sleepTimerChosen:(id)sender
{
    if (self.fadeOutTimer) {
        // spegnimento graduale in corso: si annulla e si torna al volume di prima
        [self.fadeOutTimer invalidate];
        self.fadeOutTimer = nil;
        self.player.volume = self.settings.volume;
        [self refresh];
        return;
    }
    if (self.sleepTimer) {
        [self.sleepTimer invalidate];
        self.sleepTimer = nil;
        if (self.settings.notifications) [[RTNotifier shared] notifyTitle:@"Timer di spegnimento annullato" message:nil];
        [self refresh];
        return;
    }
    NSString *text = [self askText:@"Timer di spegnimento"
                              info:@"Dopo quanti minuti spegnere la radio?"
                             value:[NSString stringWithFormat:@"%ld", (long)self.settings.sleepTimerMinutes] width:80];
    if (!text) return;
    NSInteger minutes = text.integerValue;
    if (minutes < 1 || minutes > RTMaxSleepMinutes) {
        [self showAlert:@"Valore non valido" text:[NSString stringWithFormat:@"Inserisci un numero di minuti tra 1 e %ld.", (long)RTMaxSleepMinutes]];
        return;
    }
    self.settings.sleepTimerMinutes = minutes;
    self.sleepTimer = [NSTimer scheduledTimerWithTimeInterval:minutes * 60.0 target:self
                                                     selector:@selector(sleepTimerFired:) userInfo:nil repeats:NO];
    self.sleepTimer.tolerance = 5;
    if (self.settings.notifications) {
        [[RTNotifier shared] notifyTitle:@"Timer di spegnimento"
                                 message:[NSString stringWithFormat:@"La radio si spegnerà tra %ld minuti", (long)minutes]];
    }
    [self refresh];
}

- (void)sleepTimerFired:(NSTimer *)timer
{
    self.sleepTimer = nil;
    [self.fadeOutTimer invalidate];
    self.fadeOutTimer = nil;
    if (self.player.state == RTPlayerStateStopped) {
        [self refresh];
        return;
    }
    // spegnimento graduale: il volume scende fino a zero in 60 secondi (30 passi da 2 s), poi la radio si spegne
    NSInteger start = self.player.volume;
    __block NSInteger step = 0;
    __block NSInteger lastSet = start;
    __weak typeof(self) weakSelf = self;
    void (^finish)(void) = ^{
        typeof(self) strongSelf = weakSelf;
        [strongSelf.fadeOutTimer invalidate];
        strongSelf.fadeOutTimer = nil;
        if (strongSelf.player.state != RTPlayerStateStopped) [strongSelf stopPlayback];
        strongSelf.player.volume = strongSelf.settings.volume;   // la prossima volta si riparte dal volume abituale
        if (strongSelf.settings.notifications) [[RTNotifier shared] notifyTitle:@"Timer di spegnimento" message:@"La radio è stata spenta"];
        [strongSelf refresh];
    };
    if (start <= 2) {
        finish();
        return;
    }
    self.fadeOutTimer = [NSTimer scheduledTimerWithTimeInterval:2 repeats:YES block:^(NSTimer *t) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf) { [t invalidate]; return; }
        // radio spenta a mano o volume cambiato: lo spegnimento graduale si ferma, la radio resta com'è
        if (strongSelf.player.state == RTPlayerStateStopped || strongSelf.player.volume != lastSet) {
            [t invalidate];
            strongSelf.fadeOutTimer = nil;
            if (strongSelf.player.state == RTPlayerStateStopped) strongSelf.player.volume = strongSelf.settings.volume;
            [strongSelf refresh];
            return;
        }
        step++;
        if (step >= 30) {
            finish();
            return;
        }
        lastSet = start - start * step / 30;
        strongSelf.player.volume = lastSet;
        [strongSelf refresh];
    }];
    [self refresh];
}

- (void)toggleLoginItem:(id)sender
{
    BOOL enable = ![RTLoginItem isEnabled];
    NSString *problem = [RTLoginItem setEnabled:enable appPath:[NSBundle mainBundle].bundlePath];
    if (problem) {
        [self showAlert:enable ? @"Avvio automatico non attivato" : @"Avvio automatico non disattivato" text:problem];
    } else if (self.settings.notifications) {
        [[RTNotifier shared] notifyTitle:enable ? @"Avvio automatico attivato" : @"Avvio automatico disattivato"
                                 message:enable ? @"RadioTray partirà da solo a ogni accesso" : nil];
    }
    [self refresh];
}

- (void)openStationEditor:(id)sender
{
    [self installDefaultBookmarksIfNeeded];
    if (!self.stationEditor) {
        self.stationEditor = [[RTStationEditorController alloc] initWithBookmarksPath:self.settings.bookmarksPath];
        self.stationEditor.delegate = self;
    } else {
        [self.stationEditor reloadFromDisk];
    }
    [self.stationEditor showAndFocus];
}

- (void)stationEditorDidSaveBookmarks
{
    // l'editor ha già scritto il file: si aggiorna il menu senza notifiche
    [self.bookmarksWatcher rememberCurrentContents];
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:self.settings.bookmarksPath error:NULL];
    if (!b) return;
    self.bookmarks = b;
    [self.menuLogoCache removeAllObjects];
    // la stazione scelta potrebbe essere stata rinominata o eliminata: si tiene solo se esiste ancora
    if (self.currentGroup && ![b stationNamed:self.currentStation ?: @"" inGroup:self.currentGroup] &&
        self.player.state == RTPlayerStateStopped) {
        self.currentGroup = nil;
        self.currentStation = nil;
    }
    [self buildMenu];
    // il logo della stazione corrente potrebbe essere stato cambiato nell'editor
    RTStation *current = [self currentStationObject];
    if (current) {
        [[RTStationLogo shared] forgetStationURL:current.url];
        [self loadStationLogo:current];
    }
    [self refresh];
}

- (void)openStationCheck:(id)sender
{
    [self installDefaultBookmarksIfNeeded];
    if (!self.stationCheck) {
        self.stationCheck = [[RTStationCheckWindowController alloc] initWithBookmarksPath:self.settings.bookmarksPath];
        self.stationCheck.delegate = self;
    }
    [self.stationCheck showAndStart];
}

- (void)stationCheckPlayName:(NSString *)name url:(NSString *)url
{
    RTStation *station = [RTStation new];
    station.name = name;
    station.url = url;
    self.adhocNamed = YES;
    [self playStation:station group:nil];
}

- (void)stationCheckDidSaveBookmarks
{
    [self stationEditorDidSaveBookmarks];
    [self.stationEditor reloadFromDisk];
}

- (void)stationEditorPlayStation:(NSString *)name group:(NSString *)group
{
    [self playStationNamed:name inGroup:group];
}

- (void)stationEditorOpenJSON
{
    [self editBookmarks:nil];
}

- (void)editBookmarks:(id)sender
{
    [self installDefaultBookmarksIfNeeded];
    NSURL *file = [NSURL fileURLWithPath:self.settings.bookmarksPath];
    NSURL *textEdit = [[NSWorkspace sharedWorkspace] URLForApplicationWithBundleIdentifier:@"com.apple.TextEdit"];
    BOOL opened = NO;
    if (textEdit) {
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wdeprecated-declarations"
        opened = [[NSWorkspace sharedWorkspace] openURLs:@[file] withApplicationAtURL:textEdit
                                                 options:NSWorkspaceLaunchDefault configuration:@{} error:NULL] != nil;
#pragma clang diagnostic pop
    }
    if (!opened) [[NSWorkspace sharedWorkspace] openURL:file];
}

- (void)revealBookmarks:(id)sender
{
    [self installDefaultBookmarksIfNeeded];
    [[NSWorkspace sharedWorkspace] activateFileViewerSelectingURLs:@[[NSURL fileURLWithPath:self.settings.bookmarksPath]]];
}

- (void)addItalianStations:(id)sender
{
    NSString *listPath = [[NSBundle mainBundle] pathForResource:@"stazioni-italiane" ofType:@"json"];
    NSString *error = nil;
    RTBookmarks *list = listPath ? [RTBookmarks bookmarksWithContentsOfFile:listPath error:&error] : nil;
    if (!list) {
        [self showAlert:@"Elenco non disponibile" text:error ?: @"Il file delle radio italiane manca dall'app."];
        return;
    }
    [self installDefaultBookmarksIfNeeded];
    NSString *path = self.settings.bookmarksPath;
    NSData *data = [NSData dataWithContentsOfFile:path] ?: [@"[]" dataUsingEncoding:NSUTF8StringEncoding];
    NSUInteger added = 0;
    NSData *updated = [RTBookmarks dataByMergingStations:list intoData:data added:&added error:&error];
    if (!updated) {
        [self showAlert:@"Stazioni non aggiunte" text:error];
        return;
    }
    if (added == 0) {
        [self showAlert:@"Nessuna stazione da aggiungere" text:@"Le radio italiane consigliate sono già tutte nelle tue stazioni."];
        return;
    }
    NSError *writeError = nil;
    if (![updated writeToFile:path options:NSDataWritingAtomic error:&writeError]) {
        [self showAlert:@"Stazioni non aggiunte" text:writeError.localizedDescription];
        return;
    }
    [self reloadBookmarksInteractive:YES];
    [[RTNotifier shared] notifyTitle:@"Radio italiane aggiunte"
                             message:[NSString stringWithFormat:@"%lu stazioni nei gruppi «Radio italiane» e «Rai»", (unsigned long)added]];
}

- (void)reloadBookmarks:(id)sender
{
    [self reloadBookmarksInteractive:YES];
}

/// interactive: richiesta dal menu (errori in una finestra); altrimenti dopo un salvataggio (errori in una notifica).
- (void)reloadBookmarksInteractive:(BOOL)interactive
{
    NSString *error = nil;
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:self.settings.bookmarksPath error:&error];
    if (interactive) [self.bookmarksWatcher rememberCurrentContents];
    if (!b) {
        if (interactive) {
            [self showAlert:@"Stazioni non ricaricate" text:[error stringByAppendingString:@"\n\nRimane in uso l'elenco precedente."]];
        } else {
            [[RTNotifier shared] notifyTitle:@"Errore nel file delle stazioni" message:error];
        }
        return;
    }
    self.bookmarks = b;
    [self buildMenu];
    [self refresh];
    if (self.settings.notifications) {
        [[RTNotifier shared] notifyTitle:@"Stazioni ricaricate"
                                 message:[NSString stringWithFormat:@"%lu stazioni", (unsigned long)b.stationCount]];
    }
}

- (void)toggleNotifications:(id)sender { self.settings.notifications = !self.settings.notifications; [self refresh]; }
- (void)toggleVerbose:(id)sender { self.settings.verboseNotifications = !self.settings.verboseNotifications; [self refresh]; }
- (void)toggleSplit:(id)sender { self.settings.splitTitle = !self.settings.splitTitle; [self refresh]; }

- (void)toggleRootBottom:(id)sender
{
    self.settings.rootGroupAtBottom = !self.settings.rootGroupAtBottom;
    [self buildMenu];
    [self refresh];
}

- (void)about:(id)sender
{
    [NSApp activateIgnoringOtherApps:YES];
    [NSApp orderFrontStandardAboutPanel:nil];
}

- (void)quit:(id)sender
{
    [NSApp terminate:nil];
}

- (void)showAlert:(NSString *)title text:(NSString *)text
{
    [NSApp activateIgnoringOtherApps:YES];
    NSAlert *alert = [NSAlert new];
    alert.messageText = title;
    alert.informativeText = text ?: @"";
    alert.alertStyle = NSAlertStyleWarning;
    [alert addButtonWithTitle:@"OK"];
    [alert runModal];
}

/// Rai: la pagina di RaiPlay Sound del programma in onda, per Riascolta (RTOnAirDelegate).
- (void)onAirProgramPath:(NSString *)path
{
    if ([path isEqualToString:self.onAirProgramPath ?: @""] || (!path && !self.onAirProgramPath)) return;
    self.onAirProgramPath = path;
    [self refresh];
}
@end

