#import "RTPodcastLibrary.h"
#import "RTPodcasts.h"

NSString *const RTPodcastEpisodesURL = @"https://paselsoft.github.io/radiotray-mac/podcast/episodi.json";
NSString *const RTPodcastSiteURL = @"https://paselsoft.github.io/radiotray-mac/podcast/";
NSString *const RTSyncPodcastFileName = @"radiotray-podcast.json";

static NSString *RTStr(NSDictionary *o, NSString *k)
{
    id v = o[k];
    return [v isKindOfClass:[NSString class]] ? [v stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]] : @"";
}

static NSString *RTHttp(NSString *s) { return [s.lowercaseString hasPrefix:@"http"] ? s : nil; }

static long long RTLong(id v) { return [v isKindOfClass:[NSNumber class]] ? [v longLongValue] : 0; }

@implementation RTPodcastState

- (instancetype)init
{
    if ((self = [super init])) {
        _positions = [NSMutableDictionary dictionary];
        _done = [NSMutableDictionary dictionary];
        _queue = [NSMutableArray array];
        _added = @[];
    }
    return self;
}

+ (long long)now { return (long long)([NSDate date].timeIntervalSince1970 * 1000); }

+ (instancetype)stateFromData:(NSData *)data
{
    RTPodcastState *st = [self new];
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSDictionary class]]) return st;
    NSDictionary *pos = [root[@"pos"] isKindOfClass:[NSDictionary class]] ? root[@"pos"] : nil;
    for (NSString *k in pos) {
        NSDictionary *o = pos[k];
        if (![o isKindOfClass:[NSDictionary class]] || ![o[@"s"] isKindOfClass:[NSNumber class]]) continue;
        NSMutableDictionary *p = [@{ @"s": @((long long)floor([o[@"s"] doubleValue])), @"t": @(RTLong(o[@"t"])) } mutableCopy];
        double d = [o[@"d"] isKindOfClass:[NSNumber class]] ? [o[@"d"] doubleValue] : 0;
        if (d > 0) p[@"d"] = @((long long)floor(d));
        st.positions[k] = p;
    }
    NSDictionary *done = [root[@"done"] isKindOfClass:[NSDictionary class]] ? root[@"done"] : nil;
    for (NSString *k in done) if ([done[k] isKindOfClass:[NSNumber class]]) st.done[k] = @(RTLong(done[k]));
    if ([root[@"queue"] isKindOfClass:[NSArray class]]) {
        for (id q in root[@"queue"]) if ([q isKindOfClass:[NSString class]] && ![st.queue containsObject:q]) [st.queue addObject:q];
    }
    st.queueAt = RTLong(root[@"queueAt"]);
    if (root[@"added"] && root[@"added"] != [NSNull null]) st.added = root[@"added"];
    st.addedAt = RTLong(root[@"addedAt"]);
    return st;
}

- (NSData *)dataRepresentation
{
    NSDictionary *d = @{ @"pos": self.positions, @"done": self.done, @"queue": self.queue, @"queueAt": @(self.queueAt),
                         @"added": self.added ?: @[], @"addedAt": @(self.addedAt) };
    return [NSJSONSerialization dataWithJSONObject:d options:NSJSONWritingSortedKeys error:NULL] ?: [NSData data];
}

- (BOOL)isSameAs:(RTPodcastState *)other { return other && [[self dataRepresentation] isEqualToData:[other dataRepresentation]]; }

- (NSTimeInterval)positionOf:(NSString *)episodeId { return episodeId ? [self.positions[episodeId][@"s"] doubleValue] : 0; }
- (BOOL)isDone:(NSString *)episodeId { return episodeId && self.done[episodeId] != nil; }
- (BOOL)inQueue:(NSString *)episodeId { return episodeId && [self.queue containsObject:episodeId]; }

- (void)setPosition:(NSTimeInterval)seconds duration:(NSTimeInterval)duration of:(NSString *)episodeId now:(long long)now
{
    if (!episodeId) return;
    if (duration > 0 && seconds > duration - 30) { [self markDone:episodeId now:now]; return; }
    if (seconds <= 5) return;
    NSMutableDictionary *p = [@{ @"s": @((long long)floor(seconds)), @"t": @(now) } mutableCopy];
    if (duration > 0) p[@"d"] = @((long long)floor(duration));
    self.positions[episodeId] = p;
    [self.done removeObjectForKey:episodeId];
}

- (void)markDone:(NSString *)episodeId now:(long long)now
{
    [self.positions removeObjectForKey:episodeId];
    self.done[episodeId] = @(now);
    if ([self.queue containsObject:episodeId]) {
        [self.queue removeObject:episodeId];
        self.queueAt = now;
    }
}

- (void)markNotDone:(NSString *)episodeId { [self.done removeObjectForKey:episodeId]; }

- (void)toggleQueue:(NSString *)episodeId now:(long long)now
{
    if ([self.queue containsObject:episodeId]) [self.queue removeObject:episodeId];
    else [self.queue addObject:episodeId];
    self.queueAt = now;
}

- (NSString *)nextInQueueAfter:(NSString *)episodeId
{
    NSUInteger i = episodeId ? [self.queue indexOfObject:episodeId] : NSNotFound;
    NSUInteger from = i == NSNotFound ? 0 : i + 1;
    for (NSUInteger k = from; k < self.queue.count; k++) if (![self.queue[k] isEqualToString:episodeId ?: @""]) return self.queue[k];
    return nil;
}

+ (RTPodcastState *)merge:(RTPodcastState *)local with:(RTPodcastState *)remote
{
    RTPodcastState *o = [RTPodcastState new];
    [o.positions addEntriesFromDictionary:local.positions];
    for (NSString *k in remote.positions) {
        NSDictionary *mine = o.positions[k];
        if (!mine || RTLong(remote.positions[k][@"t"]) > RTLong(mine[@"t"])) o.positions[k] = remote.positions[k];
    }
    [o.done addEntriesFromDictionary:local.done];
    for (NSString *k in remote.done) {
        if (!o.done[k] || [remote.done[k] longLongValue] > [o.done[k] longLongValue]) o.done[k] = remote.done[k];
    }
    // ripresa dopo essere stata segnata come ascoltata → di nuovo da ascoltare; altrimenti vince "ascoltata"
    for (NSString *k in o.done.allKeys) {
        NSDictionary *p = o.positions[k];
        if (!p) continue;
        if (RTLong(p[@"t"]) > [o.done[k] longLongValue]) [o.done removeObjectForKey:k];
        else [o.positions removeObjectForKey:k];
    }
    BOOL remoteQueue = remote.queueAt > local.queueAt;
    o.queue = [(remoteQueue ? remote.queue : local.queue) mutableCopy];
    o.queueAt = remoteQueue ? remote.queueAt : local.queueAt;
    BOOL remoteAdded = remote.addedAt > local.addedAt;
    o.added = remoteAdded ? remote.added : local.added;
    o.addedAt = remoteAdded ? remote.addedAt : local.addedAt;
    return o;
}

@end

@implementation RTPodcastLibrary

+ (NSArray<NSDictionary *> *)showsFromData:(NSData *)data
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSDictionary class]] || ![root[@"podcasts"] isKindOfClass:[NSArray class]]) return nil;
    NSISO8601DateFormatter *iso = [NSISO8601DateFormatter new];
    NSMutableArray *shows = [NSMutableArray array];
    for (NSDictionary *o in root[@"podcasts"]) {
        if (![o isKindOfClass:[NSDictionary class]]) continue;
        NSString *showId = RTStr(o, @"id"), *title = RTStr(o, @"title");
        if (!showId.length || !title.length) continue;
        NSString *image = RTHttp(RTStr(o, @"image"));
        NSMutableArray *episodes = [NSMutableArray array];
        NSArray *eps = [o[@"episodes"] isKindOfClass:[NSArray class]] ? o[@"episodes"] : @[];
        for (NSDictionary *x in eps) {
            if (![x isKindOfClass:[NSDictionary class]]) continue;
            NSString *url = RTStr(x, @"url");
            if (![url.lowercaseString hasPrefix:@"http"] || !RTStr(x, @"id").length) continue;
            NSMutableDictionary *e = [@{ @"id": RTStr(x, @"id"), @"title": RTStr(x, @"title"), @"url": url, @"podcast": title,
                                         @"duration": @([x[@"duration"] isKindOfClass:[NSNumber class]] ? [x[@"duration"] doubleValue] : 0) } mutableCopy];
            if (RTHttp(RTStr(x, @"image"))) e[@"image"] = RTStr(x, @"image");
            if (RTHttp(RTStr(x, @"link"))) e[@"link"] = RTStr(x, @"link");
            if (image) e[@"podcastImage"] = image;
            NSDate *date = RTStr(x, @"date").length ? [iso dateFromString:RTStr(x, @"date")] : nil;
            if (date) e[@"date"] = date;
            [episodes addObject:e];
        }
        [episodes sortUsingComparator:^NSComparisonResult(NSDictionary *a, NSDictionary *b) {
            return [(b[@"date"] ?: [NSDate distantPast]) compare:(a[@"date"] ?: [NSDate distantPast])];
        }];
        NSMutableDictionary *show = [@{ @"id": showId, @"title": title, @"author": RTStr(o, @"author"), @"episodes": episodes } mutableCopy];
        if (image) show[@"image"] = image;
        if (RTHttp(RTStr(o, @"site"))) show[@"site"] = RTStr(o, @"site");
        [shows addObject:show];
    }
    return shows;
}

+ (NSArray<NSDictionary *> *)addedShowsIn:(RTPodcastState *)state
{
    NSMutableArray *list = [NSMutableArray array];
    if (![state.added isKindOfClass:[NSArray class]]) return list;
    for (NSDictionary *o in state.added) {
        if (![o isKindOfClass:[NSDictionary class]]) continue;
        NSString *source = RTStr(o, @"source"), *key = RTStr(o, @"key"), *title = RTStr(o, @"title");
        id v = o[@"id"];
        NSString *remoteId = [v isKindOfClass:[NSNumber class]] ? [NSString stringWithFormat:@"%lld", [v longLongValue]]
                           : [v isKindOfClass:[NSString class]] ? v : @"";
        if (!([source isEqualToString:@"apple"] || [source isEqualToString:@"spreaker"]) || !key.length || !remoteId.length || !title.length) continue;
        NSMutableDictionary *show = [@{ @"id": key, @"title": title, @"author": RTStr(o, @"author"), @"added": @YES, @"episodes": @[] } mutableCopy];
        if (RTHttp(RTStr(o, @"image"))) show[@"image"] = RTStr(o, @"image");
        [list addObject:@{ @"show": show, @"source": source, @"remoteId": remoteId }];
    }
    return list;
}

+ (NSString *)addedEpisodesURLForSource:(NSString *)source remoteId:(NSString *)remoteId
{
    NSString *rid = [remoteId stringByAddingPercentEncodingWithAllowedCharacters:[NSCharacterSet URLPathAllowedCharacterSet]] ?: @"";
    return [source isEqualToString:@"apple"]
        ? [NSString stringWithFormat:@"https://itunes.apple.com/lookup?id=%@&entity=podcastEpisode&limit=30&country=it", rid]
        : [NSString stringWithFormat:@"https://api.spreaker.com/v2/shows/%@/episodes?limit=30", rid];
}

+ (NSMutableDictionary *)addedEpisode:(NSDictionary *)show episodeId:(NSString *)episodeId title:(NSString *)title url:(NSString *)url
                                 date:(NSString *)date duration:(double)duration image:(NSString *)image link:(NSString *)link
{
    NSMutableDictionary *e = [@{ @"id": episodeId, @"title": title.length ? title : @"Puntata", @"url": url, @"podcast": show[@"title"] ?: @"",
                                 @"duration": @(duration) } mutableCopy];
    if (RTHttp(image ?: @"")) e[@"image"] = image;
    if (RTHttp(link ?: @"")) e[@"link"] = link;
    if (show[@"image"]) e[@"podcastImage"] = show[@"image"];
    NSDate *d = date.length ? [[NSISO8601DateFormatter new] dateFromString:date] : nil;
    if (d) e[@"date"] = d;
    return e;
}

+ (NSArray *)newestFirst:(NSMutableArray *)list
{
    [list sortUsingComparator:^NSComparisonResult(NSDictionary *a, NSDictionary *b) {
        return [(b[@"date"] ?: [NSDate distantPast]) compare:(a[@"date"] ?: [NSDate distantPast])];
    }];
    return list;
}

+ (NSArray<NSDictionary *> *)episodesFromApple:(NSData *)data show:(NSDictionary *)show
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSDictionary class]] || ![root[@"results"] isKindOfClass:[NSArray class]]) return nil;
    NSMutableArray *list = [NSMutableArray array];
    for (NSDictionary *x in root[@"results"]) {
        if (![x isKindOfClass:[NSDictionary class]] || ![RTStr(x, @"wrapperType") isEqualToString:@"podcastEpisode"]) continue;
        if (!RTHttp(RTStr(x, @"episodeUrl")) || ![x[@"trackId"] isKindOfClass:[NSNumber class]]) continue;
        double ms = [x[@"trackTimeMillis"] isKindOfClass:[NSNumber class]] ? [x[@"trackTimeMillis"] doubleValue] : 0;
        [list addObject:[self addedEpisode:show episodeId:[NSString stringWithFormat:@"a%lld", [x[@"trackId"] longLongValue]]
                                     title:RTStr(x, @"trackName") url:RTStr(x, @"episodeUrl") date:RTStr(x, @"releaseDate")
                                  duration:round(ms / 1000) image:RTStr(x, @"artworkUrl600") link:RTStr(x, @"trackViewUrl")]];
    }
    return [self newestFirst:list];
}

+ (NSArray<NSDictionary *> *)episodesFromSpreaker:(NSData *)data show:(NSDictionary *)show
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    NSDictionary *response = [root isKindOfClass:[NSDictionary class]] && [root[@"response"] isKindOfClass:[NSDictionary class]] ? root[@"response"] : nil;
    if (![response[@"items"] isKindOfClass:[NSArray class]]) return nil;
    NSMutableArray *list = [NSMutableArray array];
    for (NSDictionary *x in response[@"items"]) {
        if (![x isKindOfClass:[NSDictionary class]] || !RTHttp(RTStr(x, @"playback_url")) || ![x[@"episode_id"] isKindOfClass:[NSNumber class]]) continue;
        NSString *date = RTStr(x, @"published_at");
        if (date.length) date = [[date stringByReplacingOccurrencesOfString:@" " withString:@"T"] stringByAppendingString:@"Z"];
        double ms = [x[@"duration"] isKindOfClass:[NSNumber class]] ? [x[@"duration"] doubleValue] : 0;
        NSString *image = RTStr(x, @"image_original_url").length ? RTStr(x, @"image_original_url") : RTStr(x, @"image_url");
        [list addObject:[self addedEpisode:show episodeId:[NSString stringWithFormat:@"s%lld", [x[@"episode_id"] longLongValue]]
                                     title:RTStr(x, @"title") url:RTStr(x, @"playback_url") date:date duration:round(ms / 1000)
                                     image:image link:RTStr(x, @"site_url")]];
    }
    return [self newestFirst:list];
}

+ (NSArray<NSDictionary *> *)latestIn:(NSArray<NSDictionary *> *)shows state:(RTPodcastState *)state max:(NSUInteger)max
{
    NSMutableArray *all = [NSMutableArray array];
    for (NSDictionary *s in shows) for (NSDictionary *e in s[@"episodes"]) if (![state isDone:e[@"id"]]) [all addObject:e];
    [all sortUsingComparator:^NSComparisonResult(NSDictionary *a, NSDictionary *b) {
        return [(b[@"date"] ?: [NSDate distantPast]) compare:(a[@"date"] ?: [NSDate distantPast])];
    }];
    return all.count > max ? [all subarrayWithRange:NSMakeRange(0, max)] : all;
}

+ (BOOL)isNew:(NSDictionary *)episode state:(RTPodcastState *)state now:(NSDate *)now
{
    NSDate *date = episode[@"date"];
    return date && [now timeIntervalSinceDate:date] < 3 * 86400 && ![state isDone:episode[@"id"]] && [state positionOf:episode[@"id"]] <= 0;
}

+ (NSDictionary *)episodeWithId:(NSString *)episodeId in:(NSArray<NSDictionary *> *)shows
{
    if (!episodeId) return nil;
    for (NSDictionary *s in shows) for (NSDictionary *e in s[@"episodes"]) if ([e[@"id"] isEqualToString:episodeId]) return e;
    return nil;
}

+ (NSString *)labelFor:(NSDictionary *)episode state:(RTPodcastState *)state now:(NSDate *)now
           withPodcast:(BOOL)withPodcast timeZone:(NSTimeZone *)zone
{
    NSString *text = [RTPodcasts labelForEpisode:episode timeZone:zone];
    if (withPodcast && [episode[@"podcast"] length]) text = [NSString stringWithFormat:@"%@ · %@", episode[@"podcast"], text];
    NSTimeInterval pos = [state positionOf:episode[@"id"]];
    NSString *mark = [state isDone:episode[@"id"]] ? @"✓ " : [self isNew:episode state:state now:now] ? @"● " : @"";
    NSString *resume = pos > 0 ? [NSString stringWithFormat:@"  (riprendi da %@)", [RTPodcasts clock:pos]] : @"";
    return [NSString stringWithFormat:@"%@%@%@", mark, text, resume];
}

@end
