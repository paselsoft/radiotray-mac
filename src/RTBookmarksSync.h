// Sincronizzazione di bookmarks.json fra più computer (Mac e Windows) attraverso un Gist segreto di GitHub.
// Unione "a tre vie" con l'ultimo elenco sincronizzato: le aggiunte di tutti restano, le eliminazioni valgono
// ovunque. Una stazione è riconosciuta da gruppo + nome; i loghi presi da un file del Mac restano solo qui.
// Stessa logica di windows/RadioTray.Core/BookmarksSync.cs.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

extern NSString *const RTSyncGistFileName;
/// Secondo file dello stesso Gist: i brani preferiti, condivisi anche con il sito dei palinsesti.
extern NSString *const RTSyncTracksFileName;
extern NSString *const RTSyncNewTokenURL;

typedef void (^RTSyncCompletion)(NSDictionary *_Nullable result, NSString *_Nullable error);

@interface RTBookmarksSync : NSObject

// --- logica (senza rete) ---
+ (BOOL)isLocalImage:(nullable id)value;
/// L'elenco come va su GitHub: senza i loghi locali.
+ (NSArray *)sharedList:(nullable NSArray *)doc;
/// JSON compatto con le chiavi in ordine: due elenchi uguali danno lo stesso testo.
+ (NSString *)canonical:(id)value;
+ (BOOL)sameList:(NSArray *)a as:(NSArray *)b;
/// baseDoc nil = prima sincronizzazione (unione senza doppioni di indirizzo). localWins: chi vince se la
/// stessa stazione è cambiata in tutti e due i posti. Il risultato è senza loghi locali.
+ (NSArray *)mergeBase:(nullable NSArray *)baseDoc local:(NSArray *)local remote:(NSArray *)remote localWins:(BOOL)localWins;
/// Rimette i loghi locali di questo computer (stesso gruppo e nome).
+ (NSArray *)list:(NSArray *)merged withLocalImagesFrom:(NSArray *)local;
/// "2 stazioni nuove, 1 eliminata"; nil se non cambia nulla.
+ (nullable NSString *)describeChangesFrom:(NSArray *)before to:(NSArray *)after;

// --- risposte dell'API dei Gist ---
/// id, html_url, updated_at, content (assente se manca il file), raw_url, truncated
+ (nullable NSDictionary *)gistFromJSON:(NSData *)data;
+ (nullable NSString *)gistIdInList:(NSData *)data;
+ (NSData *)gistBody:(NSString *)content create:(BOOL)create;
/// Come sopra, con anche il file dei brani preferiti; nil per non toccare un file.
+ (NSData *)gistBody:(nullable NSString *)content tracks:(nullable NSString *)tracks create:(BOOL)create;
/// Come sopra, con anche il file dei podcast (posizioni, ascoltate e coda, condivise con il sito dei podcast).
+ (NSData *)gistBody:(nullable NSString *)content tracks:(nullable NSString *)tracks podcast:(nullable NSString *)podcast create:(BOOL)create;
/// Il file dello stato dei podcast: podcast-stato.json, nella cartella dei brani preferiti.
+ (NSString *)podcastStatePathFor:(NSString *)favoritesPath;
/// Serie TV seguite ed episodi visti: serie-stato.json, nella cartella dei brani preferiti (result "seriesJSON").
+ (NSString *)seriesStatePathFor:(NSString *)favoritesPath;
+ (NSData *)gistBody:(nullable NSString *)content tracks:(nullable NSString *)tracks podcast:(nullable NSString *)podcast
              series:(nullable NSString *)series create:(BOOL)create;
+ (NSString *)apiErrorForStatus:(NSInteger)status body:(nullable NSData *)body;
+ (nullable NSDate *)dateFromISO:(nullable NSString *)iso;

// --- chiave nel portachiavi ---
+ (nullable NSString *)token;
+ (BOOL)saveToken:(nullable NSString *)token;   // nil = elimina

/// Una sincronizzazione completa in un thread a parte; il completamento arriva sul thread principale.
/// result: gistId, gistURL, changes (se l'elenco di qui è cambiato), uploaded, created.
/// favoritesPath: i brani preferiti (secondo file del Gist; result "tracksChanges" se sono cambiati qui).
/// Terzo file: lo stato dei podcast (podcastStatePathFor:), unito a quello del Gist: result "podcastJSON" (NSData), che
/// l'app unisce di nuovo al suo stato in memoria e salva.
+ (void)syncWithToken:(NSString *)token gistId:(nullable NSString *)gistId bookmarksPath:(NSString *)path
             basePath:(NSString *)basePath favoritesPath:(NSString *)favoritesPath completion:(RTSyncCompletion)completion;
/// Le stazioni di qui sono cambiate dopo l'ultima sincronizzazione?
+ (BOOL)localChangedAt:(NSString *)path basePath:(NSString *)basePath;
@end

NS_ASSUME_NONNULL_END
