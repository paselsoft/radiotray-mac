// Titoli per le radio che non li mandano nello stream ma li pubblicano sul loro sito:
// Radio Deejay, Radio Capital e m2o, Radio Italia, Radio Paradise (brano in onda con copertina) e le radio Rai (programma in onda).
// Gli indirizzi dei siti non sono ufficiali: se cambiano, semplicemente non arriva nulla.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

@protocol RTOnAirDelegate <NSObject>
/// Brano in onda (artista può essere vuoto se il sito non lo distingue).
- (void)onAirSong:(NSString *)title artist:(NSString *)artist cover:(nullable NSString *)cover;
/// Programma in onda con la sua immagine (nil: nessun programma, oppure va in onda un brano).
- (void)onAirProgram:(nullable NSString *)program cover:(nullable NSString *)cover;
@optional
/// Rai: la pagina di RaiPlay Sound del programma in onda ("/programmi/….json"), per Riascolta; nil se non si sa.
- (void)onAirProgramPath:(nullable NSString *)path;
/// Programma successivo (Rai) e la sua ora di inizio; nil se non si sa. Arriva prima di onAirProgram:cover:.
- (void)onAirNextProgram:(nullable NSString *)program start:(nullable NSDate *)start;
@end

@interface RTOnAir : NSObject
@property (nonatomic, weak, nullable) id<RTOnAirDelegate> delegate;
/// "gedi:https://www.deejay.it", "rai:rai-radio-2"… per gli indirizzi della stazione; nil se non si sa (testabile).
+ (nullable NSString *)sourceForURLs:(NSArray<NSString *> *)urls;
- (void)startWithSource:(NSString *)source;
- (void)stop;

/// Pagina ufficiale del palinsesto della radio (si apre nel browser), per l'indirizzo della stazione;
/// nil se non la si conosce (testabile).
+ (nullable NSURL *)scheduleURLForStationURL:(NSString *)url name:(nullable NSString *)name;
/// {"title", "artist", "cover"} dal JSON "onair" dei siti GEDI; senza "artist" se è un programma (testabile).
+ (nullable NSDictionary<NSString *, NSString *> *)songFromGediJSON:(nullable NSData *)data;
/// {"title", "artist", "cover"} dal servizio "now_playing" di Radio Paradise (testabile).
+ (nullable NSDictionary<NSString *, NSString *> *)songFromRadioParadiseJSON:(nullable NSData *)data;
/// {"title", "artist"} dal servizio "onAir" di Radio Italia; senza "artist" (il programma, con "cover") se non c'è un brano (testabile).
+ (nullable NSDictionary<NSString *, NSString *> *)songFromRadioItaliaJSON:(nullable NSData *)data;
/// RTL 102.5 e Radiofreccia: la playlist HLS del lettore ufficiale (con il brano nei tag ID3) per l'indirizzo della
/// stazione (anche lo stream Shoutcast, che manda solo il nome); nil per le altre (testabile).
+ (nullable NSString *)rtlPlaylistForURL:(NSString *)url;
/// Dai primi byte di un segmento di RTL / Radiofreccia: {"title", "artist", "cover"} del brano; durante il parlato e la
/// pubblicità {"title": programma, "artist": ""}; nil se i tag non dicono niente (testabile).
+ (nullable NSDictionary<NSString *, NSString *> *)songFromRTLSegment:(nullable NSData *)data;
/// "ESTATE" → "Estate": i titoli tutti maiuscoli diventano normali; gli altri restano come sono (testabile).
+ (NSString *)sentence:(NSString *)text;
/// {"title", "cover", "next", "nextStart", "path"} del programma Rai in onda in quel momento (immagine quadrata di RaiPlay
/// Sound; il successivo con l'inizio in secondi dal 1970, se il palinsesto del giorno lo contiene) (testabile).
+ (nullable NSDictionary<NSString *, NSString *> *)programInfoFromRaiJSON:(nullable NSData *)data atDate:(NSDate *)date;
/// Titolo del programma Rai in onda in quel momento, dal palinsesto del giorno (testabile).
+ (nullable NSString *)programFromRaiJSON:(nullable NSData *)data atDate:(NSDate *)date;
@end

NS_ASSUME_NONNULL_END
