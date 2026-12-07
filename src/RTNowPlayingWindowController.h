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
@end

@interface RTNowPlayingWindowController : NSWindowController
@property (nonatomic, weak, nullable) id<RTNowPlayingDelegate> delegate;
- (instancetype)initFloating:(BOOL)floating;
- (void)showWithoutActivating;
/// Colori del mese (nil = classica, i colori di macOS).
- (void)applySkin:(nullable RTSkin *)skin;
/// Barra del titolo solo al passaggio del mouse (sopra il contenuto) invece che sempre.
- (void)setHidesTitleBar:(BOOL)hide;
/// Pulsante 🔔 del programma in onda: -1 nascosto (nessun programma da seguire), 0 da seguire, 1 seguito.
- (void)setFollowState:(NSInteger)state;
/// Puntata: i pulsanti ◀︎ e ▶︎▶︎ diventano −30 e +30 secondi.
- (void)setSeekMode:(BOOL)seek;
/// Stato della casella "Apri all'avvio".
- (void)setOpensAtLaunch:(BOOL)atLaunch;
- (void)updateTitle:(NSString *)title artist:(nullable NSString *)artist station:(nullable NSString *)station
            quality:(nullable NSString *)quality artwork:(nullable NSImage *)artwork playing:(BOOL)playing
             active:(BOOL)active favorite:(BOOL)favorite canFavorite:(BOOL)canFavorite
        hasPrevious:(BOOL)hasPrevious hasNext:(BOOL)hasNext volume:(NSInteger)volume;
@end

NS_ASSUME_NONNULL_END
