// Controlla su GitHub se è uscita una versione più recente (al massimo una volta al giorno).
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

/// release: il dizionario di releaseFromJSON: (con "dmg", "sha256", "size" se si può installare dall'app).
typedef void (^RTUpdateCompletion)(NSString *_Nullable newVersion, NSURL *_Nullable pageURL,
                                   NSDictionary<NSString *, id> *_Nullable release, NSString *_Nullable error);

@interface RTUpdateChecker : NSObject
/// Chiede l'ultima versione pubblicata; completamento sulla coda principale.
/// newVersion è nil se quella in uso è già la più recente.
+ (void)checkWithCurrentVersion:(NSString *)current completion:(RTUpdateCompletion)completion;

/// "1.10.0" è più recente di "1.9.2"; il prefisso "v" è ignorato (testabile).
+ (BOOL)version:(NSString *)candidate isNewerThan:(NSString *)current;
/// Dalla risposta JSON di GitHub: "version" e "url" (pagina); se c'è il .dmg con la sua impronta anche
/// "dmg" (indirizzo https), "sha256" (esadecimale minuscolo) e "size" (NSNumber, byte). Testabile.
+ (nullable NSDictionary<NSString *, id> *)releaseFromJSON:(NSData *)data;
/// "sha256:AB12…" → "ab12…"; nil se non è un'impronta SHA-256 (testabile).
+ (nullable NSString *)sha256FromDigest:(nullable NSString *)digest;
/// Impronta SHA-256 di un file, in esadecimale minuscolo (nil se non si legge).
+ (nullable NSString *)sha256OfFileAtPath:(NSString *)path;

/// Scarica il .dmg, ne controlla dimensione e impronta, ne copia RadioTray.app in una cartella temporanea e avvia
/// uno script che, appena RadioTray si chiude, sostituisce l'app in bundlePath e la riapre (se la copia non riesce
/// rimette quella vecchia). Completamento sulla coda principale: error nil = pronto, ora l'app deve chiudersi.
+ (void)installRelease:(NSDictionary<NSString *, id> *)release replacingBundleAt:(NSString *)bundlePath
            completion:(void (^)(NSString *_Nullable error))completion;
@end

NS_ASSUME_NONNULL_END
