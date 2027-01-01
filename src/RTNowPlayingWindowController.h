// Finestra "In riproduzione": copertina grande, titolo, artista, stazione, formato,
// pulsanti ◀︎ ⏯ ▶︎ ★ 🔔 e volume. Può restare sempre in primo piano.
#import <Cocoa/Cocoa.h>
#import "RTSkin.h"

NS_ASSUME_NONNULL_BEGIN

@protocol RTNowPlayingDelegate <NSObject>
- (void)nowPlayingPrevious;
- (void)nowPlayingTogglePlay;
- (void)nowPlayingNext;
- (void)nowPlayingFavorite;
/// Pulsante 🔔: segui (o non seguire più) il programma in onda.
- (void)nowPlayingFollow;
/// Tasto destro ▸ Apri il sito della stazione.
- (void)nowPlayingOpenSite;
- (void)nowPlayingLyrics;
- (void)nowPlayingVolumeChanged:(NSInteger)volume;
- (void)nowPlayingFloatingChanged:(BOOL)floating;
- (void)nowPlayingAtLaunchChanged:(BOOL)atLaunch;
- (void)nowPlayingClosed;
- (void)nowPlayingHideTitleChanged:(BOOL)hide;
/// Trascina e ascolta: un link o un file .pls / .m3u lasciato sulla finestra. NO se non c'era niente da ascoltare.
- (BOOL)nowPlayingDropped:(NSPasteboard *)pasteboard;
/// Pulsante "Aggiorna a X.Y.Z": installa (o scarica) la nuova versione.
- (void)nowPlayingUpdate;
/// Barra della puntata: salta a quel punto (in secondi).
- (void)nowPlayingSeekTo:(NSTimeInterval)seconds;
/// Radio d'epoca: una stazione scelta sulla scala.
- (void)nowPlayingChooseStation:(NSString *)name;
@end

@interface RTNowPlayingWindowController : NSWindowController
@property (nonatomic, weak, nullable) id<RTNowPlayingDelegate> delegate;
- (instancetype)initFloating:(BOOL)floating;
- (void)showWithoutActivating;
/// Rimette la finestra dove l'hai lasciata: da chiamare alla fine della preparazione, quando la dimensione è quella giusta.
- (void)restorePosition;
/// Colori del mese (nil = classica, i colori di macOS).
- (void)applySkin:(nullable RTSkin *)skin;
/// Aspetto "Radio d'epoca": @"radio" (chiara o scura come il Mac), @"radio-light", @"radio-dark"; nil = la finestra normale.
- (void)setRadioStyle:(nullable NSString *)style;
/// Le stazioni sulla scala della radio d'epoca (NSNotFound = nessuna scelta).
- (void)setStations:(NSArray<NSString *> *)names current:(NSUInteger)index;
/// Il programma in onda sulla seconda scala: inizio, fine e punto a cui è (0…1; negativo = non si sa).
- (void)setShowStart:(NSString *)start end:(NSString *)end at:(double)at;
/// Barra del titolo solo al passaggio del mouse (sopra il contenuto) invece che sempre.
- (void)setHidesTitleBar:(BOOL)hide;
/// Pulsante 🔔 del programma in onda: -1 nascosto (nessun programma da seguire), 0 da seguire, 1 seguito.
- (void)setFollowState:(NSInteger)state;
/// Puntata: i pulsanti ◀︎ e ▶︎▶︎ diventano −30 e +30 secondi.
- (void)setSeekMode:(BOOL)seek;
/// Barra della puntata sotto il titolo: tempo trascorso, barra (trascinabile), durata. position < 0 = nessuna puntata
/// (la barra sparisce); duration 0 = durata non ancora nota (solo il tempo trascorso, senza barra).
- (void)setProgress:(NSTimeInterval)position duration:(NSTimeInterval)duration;
/// Stato della casella "Apri all'avvio".
- (void)setOpensAtLaunch:(BOOL)atLaunch;
/// In basso a destra: "RadioTray 1.38.0", oppure il pulsante "Aggiorna a X.Y.Z" se c'è una versione nuova
/// ("Aggiornamento in corso…" mentre si installa).
- (void)setVersion:(NSString *)version update:(nullable NSString *)newVersion installing:(BOOL)installing;
- (void)updateTitle:(NSString *)title artist:(nullable NSString *)artist station:(nullable NSString *)station
            quality:(nullable NSString *)quality artwork:(nullable NSImage *)artwork playing:(BOOL)playing
             active:(BOOL)active favorite:(BOOL)favorite canFavorite:(BOOL)canFavorite
        hasPrevious:(BOOL)hasPrevious hasNext:(BOOL)hasNext volume:(NSInteger)volume;
@end

NS_ASSUME_NONNULL_END
