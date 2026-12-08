// I podcast seguiti, come li prepara ogni ora il sito dei podcast (podcast/episodi.json), e lo stato condiviso con il
// sito (posizioni, ascoltate, coda: file radiotray-podcast.json del Gist della sincronizzazione).
// Come windows/RadioTray.Core/PodcastLibrary.cs.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

extern NSString *const RTPodcastEpisodesURL;
extern NSString *const RTPodcastSiteURL;
/// Il file dello stato dei podcast nel Gist.
extern NSString *const RTSyncPodcastFileName;

/// Posizioni {id: {s: secondi, t: quando in ms, d: durata}}, ascoltate {id: quando}, coda [id] con queueAt, e i podcast
/// aggiunti dal sito ("added"/"addedAt"), che l'app conserva senza toccarli. Unione come nel sito.
@interface RTPodcastState : NSObject
@property (nonatomic, strong, readonly) NSMutableDictionary<NSString *, NSDictionary *> *positions;
@property (nonatomic, strong, readonly) NSMutableDictionary<NSString *, NSNumber *> *done;
@property (nonatomic, strong) NSMutableArray<NSString *> *queue;
@property (nonatomic) long long queueAt;
@property (nonatomic, strong) id added;
@property (nonatomic) long long addedAt;

/// Millisecondi dal 1970, come Date.now() del sito.
+ (long long)now;
+ (instancetype)stateFromData:(nullable NSData *)data;
- (NSData *)dataRepresentation;
- (BOOL)isSameAs:(nullable RTPodcastState *)other;
- (NSTimeInterval)positionOf:(nullable NSString *)episodeId;
- (BOOL)isDone:(nullable NSString *)episodeId;
- (BOOL)inQueue:(nullable NSString *)episodeId;
/// Come il sito: negli ultimi 30 secondi la puntata è ascoltata, dopo i primi 5 si ricorda il punto.
- (void)setPosition:(NSTimeInterval)seconds duration:(NSTimeInterval)duration of:(NSString *)episodeId now:(long long)now;
/// Ascoltata: niente più posizione, fuori dalla coda.
- (void)markDone:(NSString *)episodeId now:(long long)now;
- (void)markNotDone:(NSString *)episodeId;
- (void)toggleQueue:(NSString *)episodeId now:(long long)now;
/// La puntata dopo questa nella coda (o la prima, se questa non c'è), oppure nil.
- (nullable NSString *)nextInQueueAfter:(nullable NSString *)episodeId;
+ (RTPodcastState *)merge:(RTPodcastState *)local with:(RTPodcastState *)remote;
@end

@interface RTPodcastLibrary : NSObject
/// [{id, title, author, image?, site?, episodes: [{id, title, url, image?, link?, date?: NSDate, duration, podcast,
/// podcastImage?}]}], puntate dalla più recente; nil se il file non si capisce (testabile).
+ (nullable NSArray<NSDictionary *> *)showsFromData:(nullable NSData *)data;
/// I podcast aggiunti dal sito con Scopri (campo "added" dello stato): [{show: {id (la "key" del sito), title, author,
/// image?, added: @YES, episodes: []}, source: "apple"|"spreaker", remoteId}] (testabile).
+ (NSArray<NSDictionary *> *)addedShowsIn:(RTPodcastState *)state;
+ (NSString *)addedEpisodesURLForSource:(NSString *)source remoteId:(NSString *)remoteId;
/// Puntate dal lookup di Apple Podcasts (id "a" + trackId, come il sito); nil se non si capisce (testabile).
+ (nullable NSArray<NSDictionary *> *)episodesFromApple:(nullable NSData *)data show:(NSDictionary *)show;
/// Puntate dal servizio di Spreaker (id "s" + episode_id, come il sito); nil se non si capisce (testabile).
+ (nullable NSArray<NSDictionary *> *)episodesFromSpreaker:(nullable NSData *)data show:(NSDictionary *)show;
/// Le puntate più recenti di tutti i podcast, senza le ascoltate.
+ (NSArray<NSDictionary *> *)latestIn:(NSArray<NSDictionary *> *)shows state:(RTPodcastState *)state max:(NSUInteger)max;
/// "● nuova": uscita da meno di 3 giorni, non ancora iniziata né ascoltata.
+ (BOOL)isNew:(NSDictionary *)episode state:(RTPodcastState *)state now:(NSDate *)now;
+ (nullable NSDictionary *)episodeWithId:(nullable NSString *)episodeId in:(nullable NSArray<NSDictionary *> *)shows;
/// "● ven 4 dic · Titolo  (riprendi da 12:30)", "✓ …" se ascoltata; con il podcast davanti se withPodcast.
+ (NSString *)labelFor:(NSDictionary *)episode state:(RTPodcastState *)state now:(NSDate *)now
           withPodcast:(BOOL)withPodcast timeZone:(NSTimeZone *)zone;
@end

NS_ASSUME_NONNULL_END
