// Impostazioni salvate in NSUserDefaults (equivalente di radiotray-ng.json).
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

@interface RTSettings : NSObject
+ (instancetype)shared;
@property (nonatomic) NSInteger volume;                       // 0–100, predefinito 80
@property (nonatomic, copy, nullable) NSString *lastGroup;
@property (nonatomic, copy, nullable) NSString *lastStation;
@property (nonatomic) BOOL notifications;                     // predefinito YES
@property (nonatomic) BOOL verboseNotifications;              // predefinito NO
@property (nonatomic) BOOL splitTitle;                        // predefinito YES
@property (nonatomic) BOOL rootGroupAtBottom;                 // predefinito YES
@property (nonatomic) NSInteger sleepTimerMinutes;            // predefinito 30
@property (nonatomic, copy, nullable) NSString *lastOpenedURL; // ultimo indirizzo di "Apri URL…"
@property (nonatomic) BOOL hotKeys;                           // scorciatoie ⌃⌥, predefinito YES
@property (nonatomic) BOOL checkForUpdates;                   // predefinito YES
@property (nonatomic) BOOL installUpdates;
@property (nonatomic, copy) NSArray<NSString *> *followedShows;  // programmi seguiti (chiavi di RTShows followKeyForShow:)
@property (nonatomic) NSInteger showAlertMinutes;             // avviso dei programmi seguiti: minuti prima (0 = all'inizio); predefinito 5                    // nuova versione installata dall'app con un clic; predefinito YES
@property (nonatomic, strong, nullable) NSDate *lastUpdateCheck;
@property (nonatomic) BOOL titleInMenuBar;                    // "Artista – Titolo" accanto all'icona, predefinito NO
@property (nonatomic) BOOL artwork;                           // copertine degli album, predefinito YES
@property (nonatomic, copy) NSArray<NSDictionary *> *programs;   // accensioni programmate (finestra Programmi)
@property (nonatomic, copy) NSArray<NSString *> *watchArtists;          // "Avvisami quando passa…"
@property (nonatomic, copy) NSDictionary<NSString *, NSNumber *> *artistPlays;   // artista → brani ascoltati
@property (nonatomic, copy) NSDictionary<NSString *, NSString *> *artistNames;   // chiave normalizzata → nome mostrato
@property (nonatomic, strong, nullable) NSDate *statsSince;
@property (nonatomic, copy) NSArray<NSDictionary *> *shows;   // palinsesto personale
@property (nonatomic) BOOL dockIcon;                          // icona nel Dock, predefinito YES
@property (nonatomic) BOOL preferHTTPS;                       // https quando la radio lo offre, predefinito YES
@property (nonatomic) BOOL stationVolumes;                    // ricorda il volume di ogni stazione, predefinito YES
@property (nonatomic, copy) NSDictionary<NSString *, NSNumber *> *volumeForStation;   // chiave stazione → 0–100
@property (nonatomic, copy, nullable) NSString *outputDeviceUID;                      // nil = uscita di sistema
@property (nonatomic) BOOL reportListening;                   // segnala gli ascolti a Radio Browser, predefinito YES
@property (nonatomic) BOOL menuLogos;                         // loghi accanto alle stazioni nel menu, predefinito YES

// radiosveglia
@property (nonatomic) BOOL alarmEnabled;
@property (nonatomic) NSInteger alarmMinutes;                 // minuti dalla mezzanotte, predefinito 7:00
@property (nonatomic) NSUInteger alarmDays;                   // RTAlarmDays, predefinito lunedì–venerdì
@property (nonatomic, copy, nullable) NSString *alarmGroup;
@property (nonatomic, copy, nullable) NSString *alarmStation;
@property (nonatomic) BOOL alarmFadeIn;                       // volume crescente, predefinito YES
@property (nonatomic, strong, nullable) NSDate *alarmLastFired;

// finestra "In riproduzione"
@property (nonatomic) BOOL nowPlayingVisible;                 // predefinito NO
@property (nonatomic) BOOL nowPlayingFloating;                // sempre in primo piano, predefinito YES
@property (nonatomic) BOOL nowPlayingHideTitle;               // barra del titolo solo al passaggio del mouse, predefinito YES
@property (nonatomic) BOOL nowPlayingAtLaunch;                // si apre sempre all'avvio, predefinito NO
// pausa automatica
@property (nonatomic) BOOL pauseOnLock;                       // predefinito YES
@property (nonatomic) BOOL pauseOnHeadphones;                 // predefinito YES
@property (nonatomic) BOOL resumeAfterPause;                  // predefinito YES
// backup
@property (nonatomic) BOOL iCloudBackup;                      // copia giornaliera in iCloud Drive, predefinito YES
@property (nonatomic, strong, nullable) NSDate *lastBackup;
// sincronizzazione delle stazioni con GitHub (la chiave è nel portachiavi)
@property (nonatomic) BOOL syncEnabled;                       // predefinito NO
@property (nonatomic, copy, nullable) NSString *syncGistId;
@property (nonatomic, copy, nullable) NSString *syncGistURL;
@property (nonatomic, strong, nullable) NSDate *syncLast;     // ultima sincronizzazione riuscita
@property (nonatomic, copy, nullable) NSString *syncError;    // ultimo errore, nil se l'ultima è riuscita
@property (nonatomic, copy, nullable) NSString *fmPlace;      // frequenze FM per "RM-città", "RM", "SI-città", "SI"; nil = no

/// Stazioni che scrivono "Titolo - Artista" al contrario (chiave come per il tempo di ascolto).
@property (nonatomic, copy) NSArray<NSString *> *swappedStations;
/// Stazioni di cui ignorare i titoli (sbagliati o vecchi): si mostra il logo.
@property (nonatomic, copy) NSArray<NSString *> *ignoredTitleStations;

/// Aspetto della finestra In riproduzione: @"auto" (skin del mese, predefinito), @"classic", @"1"…@"12" (mese fisso),
/// @"radio" (radio d'epoca, chiara o scura come il Mac), @"radio-light", @"radio-dark".
@property (nonatomic, copy) NSString *nowPlayingSkin;
// telecomando dal telefono
@property (nonatomic) BOOL remoteControl;                     // predefinito NO
/// Codice di sicurezza nell'indirizzo del telecomando (creato la prima volta che serve).
@property (nonatomic, copy) NSString *remoteToken;

/// Secondi di ascolto per stazione (chiave "gruppo\nstazione").
@property (nonatomic, copy) NSDictionary<NSString *, NSNumber *> *listeningSeconds;

/// ~/Library/Application Support/RadioTray (creata se manca)
- (NSString *)supportDirectory;
- (NSString *)bookmarksPath;
@end

NS_ASSUME_NONNULL_END
