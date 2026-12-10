#import "RTSeriesLibrary.h"

NSString *const RTSeriesCatalogURL = @"https://paselsoft.github.io/radiotray-mac/serie/catalogo.json";
NSString *const RTSeriesSiteURL = @"https://paselsoft.github.io/radiotray-mac/serie/";
NSString *const RTRaiPlayURL = @"https://www.raiplay.it";
NSString *const RTSyncSeriesFileName = @"radiotray-serie.json";

static NSString *RTSStr(NSDictionary *o, NSString *k)
{
    id v = [o isKindOfClass:[NSDictionary class]] ? o[k] : nil;
    if ([v isKindOfClass:[NSNumber class]]) return [v stringValue];
    return [v isKindOfClass:[NSString class]] ? [v stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]] : @"";
}

@implementation RTSeriesState

- (instancetype)init
{
    if ((self = [super init])) {
        _follow = [NSMutableDictionary dictionary];
        _seen = [NSMutableDictionary dictionary];
    }
    return self;
}

+ (void)read:(id)map into:(NSMutableDictionary *)into
{
    if (![map isKindOfClass:[NSDictionary class]]) return;
    for (NSString *k in map) {
        NSDictionary *o = map[k];
        if (![o isKindOfClass:[NSDictionary class]]) continue;
        BOOL on = [o[@"on"] isKindOfClass:[NSNumber class]] && [o[@"on"] boolValue];
        long long t = [o[@"t"] isKindOfClass:[NSNumber class]] ? [o[@"t"] longLongValue] : 0;
        into[k] = @{ @"on": @(on), @"t": @(t) };
    }
}

+ (instancetype)stateFromData:(NSData *)data
{
    RTSeriesState *st = [self new];
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSDictionary class]]) return st;
    [self read:root[@"follow"] into:st.follow];
    [self read:root[@"seen"] into:st.seen];
    return st;
}

- (NSData *)dataRepresentation
{
    // "on" come true/false (non 1/0), come nel sito
    NSMutableDictionary *(^write)(NSDictionary *) = ^NSMutableDictionary *(NSDictionary *map) {
        NSMutableDictionary *d = [NSMutableDictionary dictionary];
        for (NSString *k in map) d[k] = @{ @"on": [map[k][@"on"] boolValue] ? (id)kCFBooleanTrue : (id)kCFBooleanFalse, @"t": map[k][@"t"] ?: @0 };
        return d;
    };
    return [NSJSONSerialization dataWithJSONObject:@{ @"follow": write(self.follow), @"seen": write(self.seen) }
                                           options:NSJSONWritingSortedKeys error:NULL] ?: [NSData data];
}

- (BOOL)isSameAs:(RTSeriesState *)other { return other && [[self dataRepresentation] isEqualToData:[other dataRepresentation]]; }
- (BOOL)isFollowing:(NSString *)titleId { return titleId && [self.follow[titleId][@"on"] boolValue]; }
- (BOOL)isSeen:(NSString *)episodeId { return episodeId && [self.seen[episodeId][@"on"] boolValue]; }

- (NSArray<NSString *> *)followed
{
    NSMutableArray *ids = [NSMutableArray array];
    for (NSString *k in self.follow) if ([self isFollowing:k]) [ids addObject:k];
    [ids sortUsingComparator:^NSComparisonResult(NSString *a, NSString *b) {
        return [self.follow[b][@"t"] compare:self.follow[a][@"t"]];
    }];
    return ids;
}

- (void)setSeen:(NSString *)episodeId on:(BOOL)on now:(long long)now { self.seen[episodeId] = @{ @"on": @(on), @"t": @(now) }; }

+ (RTSeriesState *)merge:(RTSeriesState *)a with:(RTSeriesState *)b
{
    RTSeriesState *o = [RTSeriesState new];
    for (NSArray *pair in @[@[a.follow, o.follow], @[b.follow, o.follow], @[a.seen, o.seen], @[b.seen, o.seen]]) {
        NSDictionary *from = pair[0];
        NSMutableDictionary *to = pair[1];
        for (NSString *k in from) {
            NSDictionary *cur = to[k];
            if (!cur || [from[k][@"t"] longLongValue] > [cur[@"t"] longLongValue]) to[k] = from[k];
        }
    }
    return o;
}

@end

@implementation RTSeriesLibrary

+ (NSDictionary<NSString *, NSDictionary *> *)titlesFromCatalog:(NSData *)data
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSDictionary class]] || ![root[@"titles"] isKindOfClass:[NSDictionary class]]) return nil;
    NSMutableDictionary *out = [NSMutableDictionary dictionary];
    NSDictionary *titles = root[@"titles"];
    for (NSString *tid in titles) {
        NSDictionary *o = titles[tid];
        NSString *name = RTSStr(o, @"title");
        if (!name.length) continue;
        NSString *kind = [RTSStr(o, @"kind") isEqualToString:@"programmi"] ? @"programmi" : @"serie";
        NSArray *blocks = [o[@"blocks"] isKindOfClass:[NSArray class]] ? o[@"blocks"] : @[];
        NSUInteger bi = 0;
        for (NSUInteger i = 0; i < blocks.count; i++) {
            NSString *bn = RTSStr(blocks[i], @"name").lowercaseString;
            if ([bn containsString:@"episodi"] || [bn containsString:@"puntate"]) { bi = i; break; }
        }
        NSMutableArray *paths = [NSMutableArray array];
        NSArray *sets = bi < blocks.count && [blocks[bi][@"sets"] isKindOfClass:[NSArray class]] ? blocks[bi][@"sets"] : @[];
        for (NSDictionary *s in sets) if ([RTSStr(s, @"path") hasPrefix:@"/programmi/"]) [paths addObject:RTSStr(s, @"path")];
        if (![kind isEqualToString:@"serie"] && paths.count > 1) [paths removeObjectsInRange:NSMakeRange(1, paths.count - 1)];
        NSMutableDictionary *t = [@{ @"id": tid, @"kind": kind, @"title": name, @"sets": paths } mutableCopy];
        if (RTSStr(o, @"image").length) t[@"image"] = RTSStr(o, @"image");
        out[tid] = t;
    }
    return out;
}

+ (NSArray<NSDictionary *> *)episodesFromSet:(NSData *)data titleId:(NSString *)titleId
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSDictionary class]] || ![root[@"items"] isKindOfClass:[NSArray class]]) return nil;
    NSMutableArray *out = [NSMutableArray array];
    for (NSDictionary *e in root[@"items"]) {
        if (![e isKindOfClass:[NSDictionary class]]) continue;
        NSString *eid = RTSStr(e, @"id");
        if ([eid hasPrefix:@"ContentItem-"]) eid = [eid substringFromIndex:12];
        NSString *link = RTSStr(e, @"weblink").length ? RTSStr(e, @"weblink") : RTSStr(e, @"path_id");
        if (!eid.length || ![link hasPrefix:@"/"]) continue;
        if ([link hasSuffix:@".json"]) link = [[link substringToIndex:link.length - 5] stringByAppendingString:@".html"];
        if (![link hasSuffix:@".html"]) link = [link stringByAppendingString:@".html"];
        NSString *season = RTSStr(e, @"season"), *number = RTSStr(e, @"episode"), *etitle = RTSStr(e, @"episode_title");
        NSString *name = RTSStr(e, @"name").length ? RTSStr(e, @"name") : RTSStr(e, @"toptitle");
        NSString *label = season.length && number.length && etitle.length ? [NSString stringWithFormat:@"S%@ E%@ · %@", season, number, etitle]
                        : (name.length ? name : @"Episodio");
        NSMutableDictionary *ep = [@{ @"id": eid, @"titleId": titleId, @"season": season, @"number": number, @"label": label,
                                      @"duration": RTSStr(e, @"duration_in_minutes"), @"url": [RTRaiPlayURL stringByAppendingString:link] } mutableCopy];
        NSDictionary *images = [e[@"images"] isKindOfClass:[NSDictionary class]] ? e[@"images"] : nil;
        NSString *pic = RTSStr(images, @"landscape").length ? RTSStr(images, @"landscape") : RTSStr(images, @"landscape43");
        if ([pic hasPrefix:@"/dl/"]) ep[@"image"] = [NSString stringWithFormat:@"%@/resizegd/400x-%@", RTRaiPlayURL, pic];
        [out addObject:ep];
    }
    return out;
}

+ (NSDictionary *)nextIn:(NSArray<NSDictionary *> *)episodes title:(NSDictionary *)title state:(RTSeriesState *)state
{
    if (![title[@"kind"] isEqualToString:@"serie"]) {
        for (NSDictionary *e in episodes) if (![state isSeen:e[@"id"]]) return e;
        return nil;
    }
    NSInteger last = -1;
    for (NSUInteger k = 0; k < episodes.count; k++) if ([state isSeen:episodes[k][@"id"]]) last = (NSInteger)k;
    for (NSUInteger k = (NSUInteger)(last + 1); k < episodes.count; k++) if (![state isSeen:episodes[k][@"id"]]) return episodes[k];
    for (NSDictionary *e in episodes) if (![state isSeen:e[@"id"]]) return e;
    return nil;
}

@end
