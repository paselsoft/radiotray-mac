// Logo della stazione, da mostrare quando non c'è la copertina del brano (jingle, parlato, radio
// che non mandano titoli). Prima l'immagine indicata nel file delle stazioni (campo "image",
// come in Radiotray-NG: percorso di un file o indirizzo web), poi quella dell'archivio Radio Browser
// cercata per indirizzo e poi per nome; se quel logo è piccolo (una favicon), quello di TuneIn (600×600),
// cercato per nome e per sito della radio. Cache su disco.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

typedef void (^RTLogoCompletion)(NSData *_Nullable imageData);

@interface RTStationLogo : NSObject
+ (instancetype)shared;
/// Completamento sulla coda principale; nil se non c'è nessun logo.
- (void)logoForStation:(NSString *)name url:(NSString *)url image:(nullable NSString *)image
            completion:(RTLogoCompletion)completion;
/// Logo già in cache (o file scelto dall'utente), senza rete: per i menu. nil se non c'è ancora.
- (nullable NSData *)cachedLogoForStationURL:(NSString *)url image:(nullable NSString *)image;
/// YES se è già noto che la stazione non ha un logo (ricerca fatta di recente, nessun risultato).
- (BOOL)knownMissingForStationURL:(NSString *)url;
/// Dimentica il logo in cache di una stazione (per esempio dopo averne scelto uno nuovo).
- (void)forgetStationURL:(NSString *)url;

/// Logo già noto per questo stream (web radio di RMC "rmcweb001"…, Rai Radio 1/2/3 e Isoradio), oppure nil (testabile).
+ (nullable NSString *)knownLogoForURL:(nullable NSString *)url;
/// Logo migliore tra i risultati JSON dell'archivio: niente SVG (macOS 10.13 non li legge)
/// né pagine di Facebook (testabile).
+ (nullable NSString *)bestFaviconFromJSON:(NSData *)data;
/// Tutti i loghi utilizzabili, nell'ordine (testabile).
+ (NSArray<NSString *> *)faviconsFromJSON:(nullable NSData *)data;
/// Il sito della radio dai risultati di Radio Browser, senza "www." ("smoothjazz.com"), oppure nil (testabile).
+ (nullable NSString *)homepageHostFromJSON:(nullable NSData *)data;
/// Indirizzo della ricerca di TuneIn (testabile).
+ (NSURL *)tuneInSearchURL:(NSString *)query;
/// Il logo grande (600×600) della stazione tra i risultati di TuneIn: una stazione il cui nome contiene tutte le parole
/// del nome della radio, altrimenti una con il sito nel nome ("SmoothJazz.com"); nil se nessuna corrisponde (testabile).
+ (nullable NSString *)tuneInLogoFromJSON:(nullable NSData *)data name:(nullable NSString *)name host:(nullable NSString *)host;
/// Lato più corto dell'immagine in pixel (l'immagine più grande, per le .ico); 0 se non è un'immagine (testabile).
+ (NSInteger)pixelSizeOfImageData:(nullable NSData *)data;
@end

NS_ASSUME_NONNULL_END
