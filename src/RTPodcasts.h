// Riascolta l'ultima puntata: il podcast del programma si trova nel catalogo di Apple Podcasts (lo stesso nome e lo
// stesso editore usati per la copertina), le puntate nel suo feed RSS. Come windows/RadioTray.Core/Podcasts.cs.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

/// Quante puntate si mostrano nel menu.
extern const NSUInteger RTMaxEpisodes;

@interface RTPodcasts : NSObject
/// Il feed RSS del podcast con lo stesso nome e lo stesso editore, oppure nil (testabile).
+ (nullable NSString *)feedURLFromJSON:(nullable NSData *)data name:(NSString *)name publisher:(NSString *)publisher;
/// Le ultime puntate (dalla più recente), solo quelle con un file audio: [{"title", "url", "image"?, "date"?: NSDate}];
/// nil se non è un feed RSS (testabile).
+ (nullable NSArray<NSDictionary *> *)episodesFromRSS:(nullable NSData *)data max:(NSUInteger)max;
/// Come episodesFromRSS:, ma cercando gli elementi nel testo (per i feed che il lettore XML rifiuta) (testabile).
+ (NSArray<NSDictionary *> *)episodesFromLooseRSS:(NSString *)text max:(NSUInteger)max;
/// Data RFC 822 dei feed ("Fri, 04 Dec 2026 20:45:00 GMT", "+0100"…); nil se non si capisce (testabile).
+ (nullable NSDate *)dateFromRFC822:(nullable NSString *)text;
/// Voce del menu: "ven 4 dic · La zanzara del 4 dicembre 2026" (data nel fuso indicato) (testabile).
+ (NSString *)labelForEpisode:(NSDictionary *)episode timeZone:(NSTimeZone *)zone;
/// Le puntate di un programma da RaiPlay Sound ("/programmi/….json"): come episodesFromRSS:, con "duration" (secondi);
/// nil se non è la pagina di un programma (testabile).
+ (nullable NSArray<NSDictionary *> *)episodesFromRaiProgramJSON:(nullable NSData *)data max:(NSUInteger)max;
/// "01:03:41", "63:41" o "3821" → secondi; 0 se non si capisce (testabile).
+ (NSTimeInterval)durationFromString:(nullable NSString *)text;
/// Le puntate preparate dal sito dei palinsesti (puntate.json, ogni 3 ore), quando il feed non si legge.
extern NSString *const RTSiteEpisodesURL;
/// Da puntate.json del sito: le puntate del programma di quella radio; nil se non ci sono (testabile).
+ (nullable NSArray<NSDictionary *> *)episodesFromSiteJSON:(nullable NSData *)data radio:(NSString *)radio show:(NSString *)show;
/// "1:05:09" o "12:34" (testabile).
+ (NSString *)clock:(NSTimeInterval)seconds;
/// "4 dic" per il nome della puntata in ascolto.
+ (NSString *)shortDate:(NSDate *)date timeZone:(NSTimeZone *)zone;
@end

NS_ASSUME_NONNULL_END
