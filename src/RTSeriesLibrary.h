// Serie TV di RaiPlay (come sito/serie/serie.js e windows/RadioTray.Core/SeriesLibrary.cs): il catalogo del sito delle
// serie TV, gli episodi letti da RaiPlay, il prossimo episodio da vedere, e lo stato condiviso con il sito (serie
// seguite ed episodi visti: file radiotray-serie.json del Gist). Il video si guarda su RaiPlay, nel browser.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

extern NSString *const RTSeriesCatalogURL;
extern NSString *const RTSeriesSiteURL;
extern NSString *const RTRaiPlayURL;
extern NSString *const RTSyncSeriesFileName;

/// {follow: {id: {on, t}}, seen: {id: {on, t}}}: per ogni voce vince la modifica più recente.
@interface RTSeriesState : NSObject
@property (nonatomic, strong, readonly) NSMutableDictionary<NSString *, NSDictionary *> *follow;
@property (nonatomic, strong, readonly) NSMutableDictionary<NSString *, NSDictionary *> *seen;
+ (instancetype)stateFromData:(nullable NSData *)data;
- (NSData *)dataRepresentation;
- (BOOL)isSameAs:(nullable RTSeriesState *)other;
- (BOOL)isFollowing:(nullable NSString *)titleId;
- (BOOL)isSeen:(nullable NSString *)episodeId;
/// Le serie seguite, dalla più recente.
- (NSArray<NSString *> *)followed;
- (void)setSeen:(NSString *)episodeId on:(BOOL)on now:(long long)now;
+ (RTSeriesState *)merge:(RTSeriesState *)a with:(RTSeriesState *)b;
@end

@interface RTSeriesLibrary : NSObject
/// {id: {id, kind ("serie"|"programmi"), title, image?, sets: [percorsi delle stagioni da seguire]}}; nil se non si capisce (testabile).
+ (nullable NSDictionary<NSString *, NSDictionary *> *)titlesFromCatalog:(nullable NSData *)data;
/// [{id, titleId, season, number, episodeTitle, name, duration, url, image?, label}]; nil se non si capisce (testabile).
+ (nullable NSArray<NSDictionary *> *)episodesFromSet:(nullable NSData *)data titleId:(NSString *)titleId;
/// Il prossimo episodio da vedere (per le serie dopo l'ultimo visto, per i programmi la puntata più recente non vista).
+ (nullable NSDictionary *)nextIn:(NSArray<NSDictionary *> *)episodes title:(NSDictionary *)title state:(RTSeriesState *)state;
@end

NS_ASSUME_NONNULL_END
