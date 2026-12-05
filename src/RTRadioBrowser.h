// Ricerca di stazioni nell'archivio pubblico e gratuito Radio Browser (www.radio-browser.info),
// lo stesso usato da molte app di radio via Internet. Nessuna chiave o registrazione.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

@interface RTFoundStation : NSObject
@property (nonatomic, copy) NSString *name;
@property (nonatomic, copy) NSString *url;          // url_resolved se c'è, altrimenti url
@property (nonatomic, copy) NSString *country;      // codice ISO, per esempio "IT"
@property (nonatomic, copy) NSString *codec;        // "MP3", "AAC", "AAC+", "OGG"…
@property (nonatomic) NSInteger bitrate;            // kbps, 0 se sconosciuto
@property (nonatomic, copy) NSString *tags;
@property (nonatomic) NSInteger votes;
@property (nonatomic) BOOL hls;
@property (nonatomic, copy) NSString *favicon;      // logo della stazione (indirizzo), può essere vuoto
@property (nonatomic, copy, nullable) NSString *homepage;   // sito della stazione, se la fonte lo conosce
@property (nonatomic, copy) NSString *details;      // SomaFM: descrizione del canale
/// NO per i formati che macOS non sa riprodurre: WMA, e Ogg/Opus/FLAC se ffmpeg non è installato.
@property (nonatomic, readonly) BOOL playable;
/// Ogg/Opus/FLAC riproducibili con ffmpeg (di solito: ffmpeg è installato). Impostabile per i test.
+ (void)setFFmpegAvailable:(BOOL)available;
/// "MP3 128 kbps"
@property (nonatomic, readonly) NSString *formatDescription;
@end

typedef void (^RTSearchCompletion)(NSArray<RTFoundStation *> *_Nullable stations, NSString *_Nullable error);

@interface RTRadioBrowser : NSObject

/// Cerca per nome (e facoltativamente paese, codice ISO). Completamento sulla coda principale;
/// una nuova ricerca annulla la precedente. Le stazioni non riproducibili sono in fondo.
- (void)searchName:(NSString *)name country:(nullable NSString *)countryCode completion:(RTSearchCompletion)completion;
/// Cerca per genere ("jazz", "rock", "news"…), le più ascoltate per prime.
- (void)searchTag:(NSString *)tag country:(nullable NSString *)countryCode completion:(RTSearchCompletion)completion;
/// Le stazioni più ascoltate del paese (tutte se countryCode è vuoto).
- (void)topStationsInCountry:(nullable NSString *)countryCode completion:(RTSearchCompletion)completion;
- (void)cancel;

/// Segnala all'archivio che la stazione con questo indirizzo è stata ascoltata (il "clic" che
/// Radio Browser chiede alle app: serve a ordinare le stazioni per popolarità e a segnare quelle che
/// funzionano). Si cerca la stazione per indirizzo; se non è nell'archivio non si fa nulla.
/// Al massimo una volta al giorno per indirizzo.
+ (void)reportListeningToURL:(NSString *)url;

/// Estrae lo "stationuuid" del primo risultato (testabile).
+ (nullable NSString *)stationUUIDFromJSON:(nullable NSData *)data;

/// Nomi alternativi da provare quando la ricerca non trova nulla, nell'ordine:
/// sigle note ("Radio Monte Carlo Hits" → "RMC Hits"), nome senza "Radio", iniziali
/// ("Radio Dimensione Suono" → "RDS"). Mai il nome di partenza (testabile).
+ (NSArray<NSString *> *)alternativeNamesFor:(NSString *)name;

/// Le stazioni con almeno questo bitrate; quelle con bitrate sconosciuto (0) restano (testabile).
+ (NSArray<RTFoundStation *> *)stations:(NSArray<RTFoundStation *> *)stations withMinimumBitrate:(NSInteger)kbps;

/// Il gruppo da proporre per una stazione trovata, fra quelli che hai: prima quello che ha il nome nella stazione
/// ("Rai Radio 3" → "Rai"), poi quello del genere ("jazz" → "Jazz e lounge", "classical" → "Classica"), infine
/// quello del paese ("IT" → "Radio italiane"). nil se nessuno va bene (testabile).
+ (nullable NSString *)suggestedGroupForName:(NSString *)name tags:(nullable NSString *)tags country:(nullable NSString *)country
                                      groups:(NSArray<NSString *> *)groups;

/// Decodifica la risposta JSON dell'archivio (testabile senza rete).
+ (nullable NSArray<RTFoundStation *> *)stationsFromJSON:(NSData *)data;

// --- altre fonti: SomaFM e Xiph (elenco pubblico dei server Icecast); stessa logica di StationDirectories.cs ---
/// I canali di SomaFM (channels.json), con la playlist di qualità più alta in MP3 (o AAC). nil se non è valido.
+ (nullable NSArray<RTFoundStation *> *)somaFMFromJSON:(NSData *)data;
/// Le stazioni di yp.xml di Xiph che hanno un indirizzo. nil se non è XML valido.
+ (nullable NSArray<RTFoundStation *> *)xiphFromXML:(NSData *)data;
/// "audio/mpeg" → "MP3" e così via.
+ (NSString *)codecFromMime:(nullable NSString *)mime;
/// Ricerca locale: per nome (nome, descrizione e genere) o per genere; testo vuoto = tutte. Prima le riproducibili.
+ (NSArray<RTFoundStation *> *)search:(NSArray<RTFoundStation *> *)stations text:(nullable NSString *)text
                              byGenre:(BOOL)byGenre limit:(NSUInteger)limit;
/// I canali di SomaFM (letti una volta per sessione). Completamento sulla coda principale.
+ (void)loadSomaFM:(RTSearchCompletion)completion;
/// L'elenco di Xiph: dal file in cache se ha meno di un giorno, se no scaricato (circa 9 MB).
+ (void)loadXiph:(RTSearchCompletion)completion;

// --- sito della stazione ---
/// Un indirizzo web valido ("www.radio.it" → "http://www.radio.it"), esclusi quelli generici dei server; nil altrimenti.
+ (nullable NSString *)cleanHomepage:(nullable NSString *)url;
/// Il sito dalla risposta di Radio Browser "byurl": il primo che c'è.
+ (nullable NSString *)homepageFromJSON:(nullable NSData *)data;
/// Ricerca sul web del sito della stazione.
+ (NSString *)homepageSearchURLForStation:(NSString *)name;
/// Cerca il sito: Radio Browser per indirizzo, poi l'intestazione icy-url della radio. nil se non si trova.
+ (void)findHomepageForURL:(NSString *)url completion:(void (^)(NSString *_Nullable homepage))completion;

@end

NS_ASSUME_NONNULL_END
