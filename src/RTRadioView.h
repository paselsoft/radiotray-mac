// La finestra In riproduzione come una radio d'epoca: legno, tela, vetro con la scala delle stazioni e la lancetta, due
// manopole (volume e stazioni) e i tasti. Tutto disegnato in codice, a qualsiasi dimensione; sotto i 480 × 298 punti
// passa alla forma compatta. Si impostano le proprietà e si chiama reload.
#import <Cocoa/Cocoa.h>

NS_ASSUME_NONNULL_BEGIN

@protocol RTRadioViewDelegate <NSObject>
/// @"prev", @"play", @"next", @"fav", @"follow", @"lyrics", @"update"
- (void)radioPressed:(NSString *)key;
- (void)radioVolume:(NSInteger)volume;
- (void)radioStation:(NSString *)name;
- (void)radioSeek:(NSTimeInterval)seconds;
@end

@interface RTRadioView : NSView
@property (nonatomic, weak, nullable) id<RTRadioViewDelegate> delegate;
@property (nonatomic) BOOL dark;
@property (nonatomic, copy) NSString *title, *artist, *station;    // station: "Radio 105 · MP3 128 kbps"
@property (nonatomic, strong, nullable) NSImage *artwork;
@property (nonatomic) BOOL active, favorite, canFavorite, canLyrics, hasPrevious, hasNext, seekMode;
@property (nonatomic) NSInteger followState;                       // -1 nessun programma, 0 da seguire, 1 seguito
@property (nonatomic) NSInteger volume;
@property (nonatomic, copy) NSArray<NSString *> *stations;
@property (nonatomic) NSUInteger current;                          // NSNotFound = nessuna
/// Seconda scala: il programma in onda (scaleSeconds 0) o la puntata (durata in secondi: ci si può spostare).
/// scaleAt < 0 = niente scala.
@property (nonatomic, copy) NSString *scaleStart, *scaleEnd;
@property (nonatomic) double scaleAt;                              // 0…1
@property (nonatomic) NSTimeInterval scaleSeconds;
@property (nonatomic, copy) NSString *version, *updateTitle;       // updateTitle vuoto = nessuna versione nuova
@property (nonatomic) BOOL updateEnabled;
- (void)reload;
/// Il centro di un comando nelle coordinate della vista: i nomi dei tasti, @"volume", @"stations", @"station:<nome>",
/// @"scale:<0…1>". NSZeroPoint se non c'è (per le prove).
- (NSPoint)pointFor:(NSString *)control;
@end

NS_ASSUME_NONNULL_END
