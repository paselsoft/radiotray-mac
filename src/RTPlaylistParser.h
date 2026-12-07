// Riconosce e decodifica le playlist delle radio (PLS, M3U, ASX, XSPF) e decide quando un URL
// o un Content-Type è già uno stream audio. Solo Foundation: testabile senza interfaccia.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

@interface RTPlaylistParser : NSObject

/// YES se l'URL va dato direttamente al lettore (estensione audio, oppure HLS .m3u8).
+ (BOOL)urlLooksDirect:(NSString *)url;
/// Playlist M3U estesa e PLS (versione 2) con le stazioni: dizionari con "name" e "url" (testabile).
+ (NSString *)m3uForStations:(NSArray<NSDictionary<NSString *, NSString *> *> *)stations;
+ (NSString *)plsForStations:(NSArray<NSDictionary<NSString *, NSString *> *> *)stations;

/// YES se il Content-Type indica audio vero e proprio (non una playlist).
+ (BOOL)contentTypeIsAudio:(nullable NSString *)contentType;

/// YES se il contenuto è una playlist HLS (va suonata direttamente, non decodificata).
+ (BOOL)isHLSContentType:(nullable NSString *)contentType data:(NSData *)data;

/// Decodifica una playlist. Restituisce gli URL trovati (relativi risolti rispetto a baseURL),
/// un array vuoto se il formato è riconosciuto ma senza voci, nil se non è una playlist.
+ (nullable NSArray<NSString *> *)urlsFromData:(NSData *)data
                                   contentType:(nullable NSString *)contentType
                                       baseURL:(nullable NSURL *)baseURL
                                    formatName:(NSString *_Nullable *_Nullable)formatName;

/// Stazioni da importare da un file .pls / .m3u scaricato dal sito di una radio:
/// [{"name", "url", "mirrors": [altri server della stessa radio]}].
/// Le voci con lo stesso titolo (o senza titolo) sono server di riserva della stessa radio: una stazione sola.
/// fileName: nome del file, usato come nome quando la playlist non ne ha. nil se non è una playlist;
/// *problem spiega il motivo in italiano.
+ (nullable NSArray<NSDictionary<NSString *, NSString *> *> *)stationsFromPlaylistData:(NSData *)data
                                                                               fileName:(NSString *)fileName
                                                                                problem:(NSString *_Nullable *_Nullable)problem;

/// L'indirizzo web in un testo trascinato o incollato (un link dal browser, anche "<https://…>" o con altre righe):
/// il primo http/https; nil se non c'è.
+ (nullable NSString *)linkFromText:(nullable NSString *)text;

/// I file che si possono trascinare o aprire come playlist (.pls, .m3u, .m3u8, .xspf, .asx).
+ (BOOL)isPlaylistFileName:(NSString *)fileName;

@end

NS_ASSUME_NONNULL_END
