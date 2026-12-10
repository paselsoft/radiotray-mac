#import "RTBookmarksSync.h"
#import "RTPodcastLibrary.h"
#import "RTSeriesLibrary.h"
#import "RTFavoriteTracks.h"
#import "RTBookmarks.h"
#import <Security/Security.h>

NSString *const RTSyncGistFileName = @"radiotray-bookmarks.json";
NSString *const RTSyncTracksFileName = @"radiotray-brani.json";
NSString *const RTSyncNewTokenURL = @"https://github.com/settings/tokens/new?scopes=gist&description=RadioTray%20-%20sincronizzazione%20stazioni";
static NSString *const kGistDescription = @"RadioTray: elenco delle stazioni (sincronizzazione fra i computer)";
static NSString *const kApiGists = @"https://api.github.com/gists";
static NSString *const kKeychainService = @"RadioTray – sincronizzazione stazioni";

#pragma mark - Vista di un elenco per l'unione

@interface RTSyncView : NSObject
@property (nonatomic, strong) NSMutableArray<NSString *> *groupOrder;
@property (nonatomic, strong) NSMutableDictionary<NSString *, NSDictionary *> *groupMeta;
@property (nonatomic, strong) NSMutableDictionary<NSString *, NSMutableArray<NSString *> *> *stationOrder;
@property (nonatomic, strong) NSMutableDictionary<NSString *, NSDictionary *> *stations;
- (instancetype)initWithList:(NSArray *)doc;
- (NSArray<NSString *> *)orderOf:(NSString *)group;
@end

static NSString *RTStr(id v) { return [v isKindOfClass:[NSString class]] ? [v stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]] : @""; }
static NSString *RTKey(NSString *group, NSString *station) { return [NSString stringWithFormat:@"%@\t%@", group, station]; }
static NSArray<NSDictionary *> *RTStationsOf(NSDictionary *g)
{
    NSMutableArray *out = [NSMutableArray array];
    id list = g[@"stations"];
    if ([list isKindOfClass:[NSArray class]])
        for (id s in list) if ([s isKindOfClass:[NSDictionary class]]) [out addObject:s];
    return out;
}

@implementation RTSyncView
- (instancetype)initWithList:(NSArray *)doc
{
    if ((self = [super init])) {
        _groupOrder = [NSMutableArray array];
        _groupMeta = [NSMutableDictionary dictionary];
        _stationOrder = [NSMutableDictionary dictionary];
        _stations = [NSMutableDictionary dictionary];
        for (id go in [RTBookmarksSync sharedList:doc]) {
            if (![go isKindOfClass:[NSDictionary class]]) continue;
            NSDictionary *g = go;
            NSString *name = RTStr(g[@"group"]);
            if (!name.length || self.groupMeta[name]) continue;
            NSMutableDictionary *meta = [g mutableCopy];
            [meta removeObjectForKey:@"stations"];
            [self.groupOrder addObject:name];
            self.groupMeta[name] = meta;
            NSMutableArray *order = [NSMutableArray array];
            self.stationOrder[name] = order;
            for (NSDictionary *s in RTStationsOf(g)) {
                NSString *sn = RTStr(s[@"name"]), *key = RTKey(name, sn);
                if (!sn.length || self.stations[key]) continue;
                [order addObject:sn];
                self.stations[key] = s;
            }
        }
    }
    return self;
}
- (NSArray<NSString *> *)orderOf:(NSString *)group { return self.stationOrder[group] ?: @[]; }
@end

@implementation RTBookmarksSync

#pragma mark - Logica

+ (BOOL)isLocalImage:(id)value
{
    if (![value isKindOfClass:[NSString class]]) return NO;
    NSString *s = [value lowercaseString];
    return ![s hasPrefix:@"http://"] && ![s hasPrefix:@"https://"];
}

+ (id)deepCopy:(id)v
{
    if ([v isKindOfClass:[NSDictionary class]]) {
        NSMutableDictionary *d = [NSMutableDictionary dictionary];
        [(NSDictionary *)v enumerateKeysAndObjectsUsingBlock:^(id k, id o, BOOL *stop) { d[k] = [self deepCopy:o]; }];
        return d;
    }
    if ([v isKindOfClass:[NSArray class]]) {
        NSMutableArray *a = [NSMutableArray array];
        for (id o in v) [a addObject:[self deepCopy:o]];
        return a;
    }
    return v;
}

+ (NSMutableDictionary *)sharedCopy:(NSDictionary *)d withStations:(BOOL)withStations
{
    NSMutableDictionary *c = [NSMutableDictionary dictionary];
    for (NSString *k in d) {
        id v = d[k];
        if ([k isEqualToString:@"image"] && (v == [NSNull null] || [self isLocalImage:v])) continue;
        if ([k isEqualToString:@"stations"]) {
            if (withStations) {
                NSMutableArray *list = [NSMutableArray array];
                for (NSDictionary *s in RTStationsOf(d)) [list addObject:[self sharedCopy:s withStations:NO]];
                c[@"stations"] = list;
            }
            continue;
        }
        c[k] = [self deepCopy:v];
    }
    return c;
}

+ (NSArray *)sharedList:(NSArray *)doc
{
    NSMutableArray *out = [NSMutableArray array];
    for (id g in doc ?: @[]) if ([g isKindOfClass:[NSDictionary class]]) [out addObject:[self sharedCopy:g withStations:YES]];
    return out;
}

+ (NSString *)canonical:(id)value
{
    if (!value) return @"null";
    NSData *data = [NSJSONSerialization dataWithJSONObject:@[value] options:NSJSONWritingSortedKeys error:NULL];
    return data ? [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding] : @"";
}

+ (BOOL)sameList:(NSArray *)a as:(NSArray *)b
{
    return [[self canonical:[self sharedList:a]] isEqualToString:[self canonical:[self sharedList:b]]];
}

/// Scelta fra base, locale e remoto per un elemento (nil = non c'è o eliminato).
+ (id)resolveBase:(id)b local:(id)l remote:(id)r localWins:(BOOL)localWins
{
    NSString *cb = b ? [self canonical:b] : nil, *cl = l ? [self canonical:l] : nil, *cr = r ? [self canonical:r] : nil;
    if (!b) {
        if (l && r) return [cl isEqualToString:cr] || localWins ? l : r;
        return l ?: r;
    }
    if (!l && !r) return nil;
    if (!l) return [cr isEqualToString:cb] ? nil : r;   // eliminato qui; se su GitHub è cambiato, resta
    if (!r) return [cl isEqualToString:cb] ? nil : l;   // eliminato altrove; se qui è cambiato, resta
    if ([cl isEqualToString:cb]) return r;
    if ([cr isEqualToString:cb]) return l;
    return localWins ? l : r;
}

/// Ordine unito: si parte da chi ha cambiato l'ordine e si inseriscono gli elementi nuovi dell'altro dopo quello che li precede.
+ (NSArray<NSString *> *)mergeOrderBase:(NSArray<NSString *> *)b local:(NSArray<NSString *> *)l remote:(NSArray<NSString *> *)r
                                   keep:(NSSet<NSString *> *)keep
{
    NSSet *bSet = [NSSet setWithArray:b], *rSet = [NSSet setWithArray:r];
    NSMutableArray *rInB = [NSMutableArray array], *bInR = [NSMutableArray array];
    for (NSString *x in r) if ([bSet containsObject:x]) [rInB addObject:x];
    for (NSString *x in b) if ([rSet containsObject:x]) [bInR addObject:x];
    BOOL remoteReordered = ![rInB isEqualToArray:bInR];
    NSArray *primary = remoteReordered ? r : l, *secondary = remoteReordered ? l : r;
    NSMutableArray *result = [NSMutableArray array];
    for (NSString *x in primary) if ([keep containsObject:x] && ![result containsObject:x]) [result addObject:x];
    NSString *previous = nil;
    BOOL first = YES;
    for (NSString *x in secondary) {
        if ([keep containsObject:x] && ![result containsObject:x]) {
            // dopo quello che lo precede; senza un precedente, in cima solo se era il primo, se no in fondo
            NSUInteger at = previous ? [result indexOfObject:previous] + 1 : (first ? 0 : result.count);
            [result insertObject:x atIndex:at];
        }
        if ([result containsObject:x]) previous = x;
        first = NO;
    }
    for (NSString *x in [keep.allObjects sortedArrayUsingSelector:@selector(compare:)])
        if (![result containsObject:x]) [result addObject:x];
    return result;
}

static NSString *RTUrlKey(NSString *url)
{
    NSString *u = url.lowercaseString ?: @"";
    if ([u hasPrefix:@"https://"]) u = [u substringFromIndex:8];
    else if ([u hasPrefix:@"http://"]) u = [u substringFromIndex:7];
    while ([u hasSuffix:@"/"]) u = [u substringToIndex:u.length - 1];
    return u;
}

+ (NSArray *)mergeBase:(NSArray *)baseDoc local:(NSArray *)local remote:(NSArray *)remote localWins:(BOOL)localWins
{
    RTSyncView *B = [[RTSyncView alloc] initWithList:baseDoc ?: @[]];
    RTSyncView *L = [[RTSyncView alloc] initWithList:local];
    RTSyncView *R = [[RTSyncView alloc] initWithList:remote];

    NSMutableSet *localUrls = [NSMutableSet set];
    for (NSDictionary *s in L.stations.allValues) [localUrls addObject:RTUrlKey(RTStr(s[@"url"]))];
    NSMutableOrderedSet *allKeys = [NSMutableOrderedSet orderedSet];
    [allKeys addObjectsFromArray:L.stations.allKeys];
    [allKeys addObjectsFromArray:R.stations.allKeys];
    [allKeys addObjectsFromArray:B.stations.allKeys];
    NSMutableDictionary<NSString *, NSDictionary *> *stations = [NSMutableDictionary dictionary];
    for (NSString *key in allKeys) {
        NSDictionary *b = B.stations[key], *l = L.stations[key], *r = R.stations[key];
        // prima sincronizzazione: una stazione che qui c'è già con un altro nome o in un altro gruppo non si raddoppia
        if (!baseDoc && !l && r && [localUrls containsObject:RTUrlKey(RTStr(r[@"url"]))]) continue;
        NSDictionary *v = [self resolveBase:b local:l remote:r localWins:localWins];
        if (v) stations[key] = v;
    }

    NSMutableOrderedSet *allGroups = [NSMutableOrderedSet orderedSet];
    [allGroups addObjectsFromArray:L.groupOrder];
    [allGroups addObjectsFromArray:R.groupOrder];
    [allGroups addObjectsFromArray:B.groupOrder];
    NSMutableDictionary<NSString *, NSDictionary *> *groups = [NSMutableDictionary dictionary];
    NSMutableDictionary<NSString *, NSMutableSet *> *keepByGroup = [NSMutableDictionary dictionary];
    for (NSString *key in stations) {
        NSRange tab = [key rangeOfString:@"\t"];
        NSString *g = [key substringToIndex:tab.location];
        if (!keepByGroup[g]) keepByGroup[g] = [NSMutableSet set];
        [keepByGroup[g] addObject:[key substringFromIndex:tab.location + 1]];
    }
    for (NSString *name in allGroups) {
        NSDictionary *b = B.groupMeta[name], *l = L.groupMeta[name], *r = R.groupMeta[name];
        NSDictionary *v = [self resolveBase:b local:l remote:r localWins:localWins];
        if (!v && keepByGroup[name].count) v = l ?: r ?: b ?: @{ @"group": name };
        if (v) groups[name] = v;
    }

    NSMutableArray *result = [NSMutableArray array];
    for (NSString *name in [self mergeOrderBase:B.groupOrder local:L.groupOrder remote:R.groupOrder keep:[NSSet setWithArray:groups.allKeys]]) {
        NSMutableDictionary *g = [self deepCopy:groups[name]];
        NSMutableArray *list = [NSMutableArray array];
        for (NSString *sn in [self mergeOrderBase:[B orderOf:name] local:[L orderOf:name] remote:[R orderOf:name]
                                             keep:keepByGroup[name] ?: [NSSet set]])
            [list addObject:[self deepCopy:stations[RTKey(name, sn)]]];
        g[@"stations"] = list;
        [result addObject:g];
    }
    return result;
}

+ (NSArray *)list:(NSArray *)merged withLocalImagesFrom:(NSArray *)local
{
    NSMutableDictionary *groupImages = [NSMutableDictionary dictionary], *stationImages = [NSMutableDictionary dictionary];
    for (id go in local ?: @[]) {
        if (![go isKindOfClass:[NSDictionary class]]) continue;
        NSString *gn = RTStr(go[@"group"]);
        if ([self isLocalImage:go[@"image"]] && !groupImages[gn]) groupImages[gn] = go[@"image"];
        for (NSDictionary *s in RTStationsOf(go)) {
            NSString *key = RTKey(gn, RTStr(s[@"name"]));
            if ([self isLocalImage:s[@"image"]] && !stationImages[key]) stationImages[key] = s[@"image"];
        }
    }
    NSMutableArray *result = [self deepCopy:merged];
    for (id go in result) {
        if (![go isKindOfClass:[NSMutableDictionary class]]) continue;
        NSMutableDictionary *g = go;
        NSString *gn = RTStr(g[@"group"]);
        if (!g[@"image"] && groupImages[gn]) g[@"image"] = groupImages[gn];
        for (NSDictionary *s0 in RTStationsOf(g)) {
            NSMutableDictionary *s = (NSMutableDictionary *)s0;   // copie modificabili (deepCopy)
            NSString *key = RTKey(gn, RTStr(s[@"name"]));
            if (!s[@"image"] && stationImages[key]) s[@"image"] = stationImages[key];
        }
    }
    return result;
}

+ (NSString *)describeChangesFrom:(NSArray *)before to:(NSArray *)after
{
    NSDictionary *a = [[RTSyncView alloc] initWithList:before].stations, *b = [[RTSyncView alloc] initWithList:after].stations;
    NSInteger added = 0, removed = 0, changed = 0;
    for (NSString *k in b) {
        if (!a[k]) added++;
        else if (![[self canonical:a[k]] isEqualToString:[self canonical:b[k]]]) changed++;
    }
    for (NSString *k in a) if (!b[k]) removed++;
    NSMutableArray *parts = [NSMutableArray array];
    if (added) [parts addObject:added == 1 ? @"1 stazione nuova" : [NSString stringWithFormat:@"%ld stazioni nuove", (long)added]];
    if (removed) [parts addObject:removed == 1 ? @"1 eliminata" : [NSString stringWithFormat:@"%ld eliminate", (long)removed]];
    if (changed) [parts addObject:changed == 1 ? @"1 modificata" : [NSString stringWithFormat:@"%ld modificate", (long)changed]];
    if (!parts.count) return [self sameList:before as:after] ? nil : @"elenco riordinato";
    return [parts componentsJoinedByString:@", "];
}

#pragma mark - API dei Gist

+ (NSDictionary *)gistFromJSON:(NSData *)data
{
    id d = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![d isKindOfClass:[NSDictionary class]] || ![d[@"id"] isKindOfClass:[NSString class]]) return nil;
    NSMutableDictionary *g = [NSMutableDictionary dictionary];
    g[@"id"] = d[@"id"];
    for (NSString *k in @[@"html_url", @"updated_at"]) if ([d[k] isKindOfClass:[NSString class]]) g[k] = d[k];
    id files = d[@"files"];
    NSDictionary *file = [files isKindOfClass:[NSDictionary class]] ? files[RTSyncGistFileName] : nil;
    if ([file isKindOfClass:[NSDictionary class]]) {
        if ([file[@"content"] isKindOfClass:[NSString class]]) g[@"content"] = file[@"content"];
        if ([file[@"raw_url"] isKindOfClass:[NSString class]]) g[@"raw_url"] = file[@"raw_url"];
        g[@"truncated"] = @([file[@"truncated"] isKindOfClass:[NSNumber class]] && [file[@"truncated"] boolValue]);
    }
    NSDictionary *tracks = [files isKindOfClass:[NSDictionary class]] ? files[RTSyncTracksFileName] : nil;
    if ([tracks isKindOfClass:[NSDictionary class]]) {
        if ([tracks[@"content"] isKindOfClass:[NSString class]]) g[@"tracks_content"] = tracks[@"content"];
        if ([tracks[@"raw_url"] isKindOfClass:[NSString class]]) g[@"tracks_raw_url"] = tracks[@"raw_url"];
        g[@"tracks_truncated"] = @([tracks[@"truncated"] isKindOfClass:[NSNumber class]] && [tracks[@"truncated"] boolValue]);
    }
    NSDictionary *pod = [files isKindOfClass:[NSDictionary class]] ? files[RTSyncPodcastFileName] : nil;
    if ([pod isKindOfClass:[NSDictionary class]]) {
        if ([pod[@"content"] isKindOfClass:[NSString class]]) g[@"podcast_content"] = pod[@"content"];
        if ([pod[@"raw_url"] isKindOfClass:[NSString class]]) g[@"podcast_raw_url"] = pod[@"raw_url"];
        g[@"podcast_truncated"] = @([pod[@"truncated"] isKindOfClass:[NSNumber class]] && [pod[@"truncated"] boolValue]);
    }
    NSDictionary *ser = [files isKindOfClass:[NSDictionary class]] ? files[RTSyncSeriesFileName] : nil;
    if ([ser isKindOfClass:[NSDictionary class]]) {
        if ([ser[@"content"] isKindOfClass:[NSString class]]) g[@"series_content"] = ser[@"content"];
        if ([ser[@"raw_url"] isKindOfClass:[NSString class]]) g[@"series_raw_url"] = ser[@"raw_url"];
        g[@"series_truncated"] = @([ser[@"truncated"] isKindOfClass:[NSNumber class]] && [ser[@"truncated"] boolValue]);
    }
    return g;
}

+ (NSString *)gistIdInList:(NSData *)data
{
    id list = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![list isKindOfClass:[NSArray class]]) return nil;
    NSString *tracksOnly = nil;   // creato dal sito: solo il file dei brani
    for (id o in list) {
        if (![o isKindOfClass:[NSDictionary class]] || ![o[@"id"] isKindOfClass:[NSString class]]) continue;
        id files = o[@"files"];
        if (![files isKindOfClass:[NSDictionary class]]) continue;
        if (files[RTSyncGistFileName]) return o[@"id"];
        if ((files[RTSyncTracksFileName] || files[RTSyncPodcastFileName] || files[RTSyncSeriesFileName]) && !tracksOnly) tracksOnly = o[@"id"];
    }
    return tracksOnly;
}

+ (NSData *)gistBody:(NSString *)content create:(BOOL)create
{
    return [self gistBody:content tracks:nil create:create];
}

+ (NSData *)gistBody:(NSString *)content tracks:(NSString *)tracks create:(BOOL)create
{
    return [self gistBody:content tracks:tracks podcast:nil create:create];
}

+ (NSData *)gistBody:(NSString *)content tracks:(NSString *)tracks podcast:(NSString *)podcast create:(BOOL)create
{
    return [self gistBody:content tracks:tracks podcast:podcast series:nil create:create];
}

+ (NSData *)gistBody:(NSString *)content tracks:(NSString *)tracks podcast:(NSString *)podcast series:(NSString *)series create:(BOOL)create
{
    NSMutableDictionary *d = [NSMutableDictionary dictionary];
    NSMutableDictionary *files = [NSMutableDictionary dictionary];
    if (content) files[RTSyncGistFileName] = @{ @"content": content };
    if (tracks) files[RTSyncTracksFileName] = @{ @"content": tracks };
    if (podcast) files[RTSyncPodcastFileName] = @{ @"content": podcast };
    if (series) files[RTSyncSeriesFileName] = @{ @"content": series };
    d[@"files"] = files;
    if (create) {
        d[@"description"] = kGistDescription;
        d[@"public"] = @NO;
    }
    return [NSJSONSerialization dataWithJSONObject:d options:0 error:NULL];
}

+ (NSString *)apiErrorForStatus:(NSInteger)status body:(NSData *)body
{
    id d = body.length ? [NSJSONSerialization JSONObjectWithData:body options:0 error:NULL] : nil;
    NSString *message = [d isKindOfClass:[NSDictionary class]] && [d[@"message"] isKindOfClass:[NSString class]] ? d[@"message"] : nil;
    switch (status) {
        case 401: return @"La chiave di GitHub non è valida o è scaduta: creane una nuova";
        case 403: return [message.lowercaseString containsString:@"rate limit"] ? @"GitHub chiede di aspettare un po' (troppe richieste)"
                                                                              : @"La chiave di GitHub non ha il permesso \"gist\"";
        case 404: return @"L'elenco su GitHub non c'è più";
        default: return message ? [NSString stringWithFormat:@"GitHub risponde HTTP %ld: %@", (long)status, message]
                                : [NSString stringWithFormat:@"GitHub risponde HTTP %ld", (long)status];
    }
}

+ (NSDate *)dateFromISO:(NSString *)iso
{
    if (!iso.length) return nil;
    NSDateFormatter *f = [NSDateFormatter new];
    f.locale = [NSLocale localeWithLocaleIdentifier:@"en_US_POSIX"];
    f.timeZone = [NSTimeZone timeZoneWithAbbreviation:@"UTC"];
    f.dateFormat = @"yyyy-MM-dd'T'HH:mm:ss'Z'";
    return [f dateFromString:iso];
}

#pragma mark - Portachiavi

+ (NSDictionary *)keychainQuery
{
    return @{ (__bridge id)kSecClass: (__bridge id)kSecClassGenericPassword,
              (__bridge id)kSecAttrService: kKeychainService,
              (__bridge id)kSecAttrAccount: @"github" };
}

+ (NSString *)token
{
    NSMutableDictionary *q = [[self keychainQuery] mutableCopy];
    q[(__bridge id)kSecReturnData] = @YES;
    q[(__bridge id)kSecMatchLimit] = (__bridge id)kSecMatchLimitOne;
    CFTypeRef result = NULL;
    if (SecItemCopyMatching((__bridge CFDictionaryRef)q, &result) != errSecSuccess || !result) return nil;
    NSData *data = CFBridgingRelease(result);
    NSString *t = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
    return t.length ? t : nil;
}

+ (BOOL)saveToken:(NSString *)token
{
    SecItemDelete((__bridge CFDictionaryRef)[self keychainQuery]);
    if (!token.length) return YES;
    NSMutableDictionary *q = [[self keychainQuery] mutableCopy];
    q[(__bridge id)kSecValueData] = [token dataUsingEncoding:NSUTF8StringEncoding];
    q[(__bridge id)kSecAttrLabel] = kKeychainService;
    return SecItemAdd((__bridge CFDictionaryRef)q, NULL) == errSecSuccess;
}

#pragma mark - Sincronizzazione

/// Richiesta sincrona (si usa solo nel thread della sincronizzazione). Errore → nil e messaggio.
+ (NSData *)send:(NSString *)method url:(NSString *)url token:(NSString *)token body:(NSData *)body
          status:(NSInteger *)statusOut error:(NSString **)error
{
    NSMutableURLRequest *req = [NSMutableURLRequest requestWithURL:[NSURL URLWithString:url]
                                                       cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:30];
    req.HTTPMethod = method;
    [req setValue:[@"Bearer " stringByAppendingString:token] forHTTPHeaderField:@"Authorization"];
    [req setValue:@"application/vnd.github+json" forHTTPHeaderField:@"Accept"];
    [req setValue:@"2022-11-28" forHTTPHeaderField:@"X-GitHub-Api-Version"];
    [req setValue:@"RadioTray-Mac (https://github.com/paselsoft/radiotray-mac)" forHTTPHeaderField:@"User-Agent"];
    if (body) {
        req.HTTPBody = body;
        [req setValue:@"application/json" forHTTPHeaderField:@"Content-Type"];
    }
    dispatch_semaphore_t done = dispatch_semaphore_create(0);
    __block NSData *result = nil;
    __block NSInteger status = 0;
    __block NSString *netError = nil;
    [[[NSURLSession sharedSession] dataTaskWithRequest:req completionHandler:^(NSData *data, NSURLResponse *response, NSError *e) {
        if (e) netError = [@"GitHub non raggiungibile: " stringByAppendingString:e.localizedDescription];
        status = [response isKindOfClass:[NSHTTPURLResponse class]] ? ((NSHTTPURLResponse *)response).statusCode : 0;
        result = data;
        dispatch_semaphore_signal(done);
    }] resume];
    dispatch_semaphore_wait(done, DISPATCH_TIME_FOREVER);
    if (statusOut) *statusOut = status;
    if (netError) { if (error) *error = netError; return nil; }
    if (status < 200 || status >= 300) { if (error) *error = [self apiErrorForStatus:status body:result]; return nil; }
    return result ?: [NSData data];
}

/// Il Gist; nil con errore nil se non esiste più (404).
+ (NSDictionary *)getGist:(NSString *)gistId token:(NSString *)token error:(NSString **)error
{
    NSInteger status = 0;
    NSString *e = nil;
    NSString *url = [kApiGists stringByAppendingFormat:@"/%@", [gistId stringByAddingPercentEncodingWithAllowedCharacters:[NSCharacterSet URLPathAllowedCharacterSet]]];
    NSData *data = [self send:@"GET" url:url token:token body:nil status:&status error:&e];
    if (!data) {
        if (status != 404 && error) *error = e;
        return nil;
    }
    return [self gistFromJSON:data];
}

/// Elenco valido di stazioni, oppure nil con il motivo.
+ (NSArray *)listFromData:(NSData *)data what:(NSString *)what error:(NSString **)error
{
    NSString *tmp = [NSTemporaryDirectory() stringByAppendingPathComponent:[NSString stringWithFormat:@"radiotray-sync-%@.json", [NSUUID UUID].UUIDString]];
    [data writeToFile:tmp atomically:NO];
    NSString *why = nil;
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:tmp error:&why];
    [[NSFileManager defaultManager] removeItemAtPath:tmp error:NULL];
    id list = [NSJSONSerialization JSONObjectWithData:data options:NSJSONReadingMutableContainers error:NULL];
    if (!b || ![list isKindOfClass:[NSArray class]]) {
        if (error) *error = [NSString stringWithFormat:@"%@ ha un errore: %@", what, why ?: @"non è un elenco di stazioni"];
        return nil;
    }
    return list;
}

+ (NSData *)prettyData:(NSArray *)list
{
    return [NSJSONSerialization dataWithJSONObject:list options:NSJSONWritingPrettyPrinted | NSJSONWritingSortedKeys error:NULL];
}

+ (BOOL)localChangedAt:(NSString *)path basePath:(NSString *)basePath
{
    NSData *l = [NSData dataWithContentsOfFile:path], *b = [NSData dataWithContentsOfFile:basePath];
    if (!l || !b) return YES;
    id local = [NSJSONSerialization JSONObjectWithData:l options:0 error:NULL];
    id base = [NSJSONSerialization JSONObjectWithData:b options:0 error:NULL];
    if (![local isKindOfClass:[NSArray class]] || ![base isKindOfClass:[NSArray class]]) return YES;
    return ![self sameList:local as:base];
}

+ (NSString *)stringFromData:(NSData *)data { return [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding] ?: @"[]"; }

+ (NSString *)podcastStatePathFor:(NSString *)favoritesPath
{
    return [[favoritesPath stringByDeletingLastPathComponent] stringByAppendingPathComponent:@"podcast-stato.json"];
}

+ (NSString *)seriesStatePathFor:(NSString *)favoritesPath
{
    return [[favoritesPath stringByDeletingLastPathComponent] stringByAppendingPathComponent:@"serie-stato.json"];
}

+ (NSDictionary *)runWithToken:(NSString *)token gistId:(NSString *)gistId path:(NSString *)path basePath:(NSString *)basePath
                 favoritesPath:(NSString *)favoritesPath error:(NSString **)error
{
    NSString *tracksBasePath = [[basePath stringByDeletingLastPathComponent] stringByAppendingPathComponent:@"brani-sincronizzati.json"];
    NSString *podcastPath = [self podcastStatePathFor:favoritesPath];
    RTPodcastState *localPodcasts = [RTPodcastState stateFromData:[NSData dataWithContentsOfFile:podcastPath]];
    RTFavoriteTracks *localTracks = [RTFavoriteTracks tracksWithContentsOfFile:favoritesPath error:NULL] ?: [RTFavoriteTracks new];
    NSString *e = nil;
    NSMutableDictionary *result = [NSMutableDictionary dictionary];
    NSDictionary *gist = gistId ? [self getGist:gistId token:token error:&e] : nil;
    if (e) { *error = e; return nil; }
    if (!gist) {
        NSData *list = [self send:@"GET" url:[kApiGists stringByAppendingString:@"?per_page=100"] token:token body:nil status:NULL error:&e];
        if (!list) { *error = e; return nil; }
        NSString *found = [self gistIdInList:list];
        if (found) {
            gist = [self getGist:found token:token error:&e];
            if (e) { *error = e; return nil; }
        }
    }

    NSData *localData = [NSData dataWithContentsOfFile:path];
    NSArray *local = localData ? [self listFromData:localData what:@"Il file delle stazioni di questo Mac" error:&e] : nil;
    if (!local) { *error = e ?: @"File delle stazioni non leggibile"; return nil; }

    if (!gist) {
        // primo computer: si crea il Gist segreto con le stazioni di qui
        NSData *content = [self prettyData:[self sharedList:local]];
        NSData *tracksData = [localTracks dataRepresentation];
        NSData *created = [self send:@"POST" url:kApiGists token:token
                                body:[self gistBody:[self stringFromData:content] tracks:[self stringFromData:tracksData]
                                            podcast:[self stringFromData:[localPodcasts dataRepresentation]] create:YES]
                              status:NULL error:&e];
        gist = created ? [self gistFromJSON:created] : nil;
        if (!gist) { *error = e ?: @"GitHub non ha creato l'elenco"; return nil; }
        [content writeToFile:basePath atomically:YES];
        [tracksData writeToFile:tracksBasePath atomically:YES];
        result[@"gistId"] = gist[@"id"];
        if (gist[@"html_url"]) result[@"gistURL"] = gist[@"html_url"];
        result[@"created"] = @YES;
        result[@"uploaded"] = @YES;
        return result;
    }
    result[@"gistId"] = gist[@"id"];
    if (gist[@"html_url"]) result[@"gistURL"] = gist[@"html_url"];

    NSString *remoteText = gist[@"content"];
    NSData *remoteData = [remoteText dataUsingEncoding:NSUTF8StringEncoding];
    if (remoteText && [gist[@"truncated"] boolValue] && gist[@"raw_url"]) {
        remoteData = [self send:@"GET" url:gist[@"raw_url"] token:token body:nil status:NULL error:&e];
        if (!remoteData) { *error = e; return nil; }
    }
    NSArray *remote = @[];
    if (remoteText) {
        remote = [self listFromData:remoteData what:@"L'elenco su GitHub" error:&e];
        if (!remote) { *error = e; return nil; }
    }

    NSArray *baseDoc = nil;
    NSData *baseData = remoteText ? [NSData dataWithContentsOfFile:basePath] : nil;
    if (baseData) {
        id b = [NSJSONSerialization JSONObjectWithData:baseData options:0 error:NULL];
        if ([b isKindOfClass:[NSArray class]]) baseDoc = b;
    }
    // se la stessa stazione è cambiata qui e altrove, vince la modifica più recente
    NSDate *remoteTime = [self dateFromISO:gist[@"updated_at"]] ?: [NSDate distantPast];
    NSDate *localTime = [[NSFileManager defaultManager] attributesOfItemAtPath:path error:NULL].fileModificationDate ?: [NSDate distantPast];
    BOOL localWins = [localTime compare:remoteTime] == NSOrderedDescending;
    NSArray *merged = [self mergeBase:baseDoc local:local remote:remote localWins:localWins];
    NSData *mergedData = [self prettyData:merged];

    // brani preferiti: stessa unione a tre vie, nel secondo file del Gist
    NSString *remoteTracksText = gist[@"tracks_content"];
    NSData *remoteTracksData = [remoteTracksText dataUsingEncoding:NSUTF8StringEncoding];
    if (remoteTracksText && [gist[@"tracks_truncated"] boolValue] && gist[@"tracks_raw_url"]) {
        remoteTracksData = [self send:@"GET" url:gist[@"tracks_raw_url"] token:token body:nil status:NULL error:&e];
        if (!remoteTracksData) { *error = e; return nil; }
    }
    RTFavoriteTracks *remoteTracks = (remoteTracksData ? [RTFavoriteTracks tracksWithData:remoteTracksData error:NULL] : nil) ?: [RTFavoriteTracks new];
    RTFavoriteTracks *baseTracks = remoteTracksText ? [RTFavoriteTracks tracksWithContentsOfFile:tracksBasePath error:NULL] : nil;
    if (baseTracks && ![[NSFileManager defaultManager] fileExistsAtPath:tracksBasePath]) baseTracks = nil;
    RTFavoriteTracks *mergedTracks = [RTFavoriteTracks syncMergeBase:baseTracks local:localTracks remote:remoteTracks];
    BOOL uploadTracks = !remoteTracksText || ![mergedTracks sameTracksAs:remoteTracks];

    // podcast: posizioni, ascoltate e coda unite con quelle del sito e degli altri computer (le salva l'app)
    NSString *remotePodcastText = gist[@"podcast_content"];
    NSData *remotePodcastData = [remotePodcastText dataUsingEncoding:NSUTF8StringEncoding];
    if (remotePodcastText && [gist[@"podcast_truncated"] boolValue] && gist[@"podcast_raw_url"]) {
        remotePodcastData = [self send:@"GET" url:gist[@"podcast_raw_url"] token:token body:nil status:NULL error:&e];
        if (!remotePodcastData) { *error = e; return nil; }
    }
    RTPodcastState *remotePodcasts = [RTPodcastState stateFromData:remotePodcastData];
    RTPodcastState *mergedPodcasts = [RTPodcastState merge:localPodcasts with:remotePodcasts];
    BOOL uploadPodcasts = remotePodcastText ? ![mergedPodcasts isSameAs:remotePodcasts]
                                            : mergedPodcasts.positions.count + mergedPodcasts.done.count + mergedPodcasts.queue.count > 0;
    result[@"podcastJSON"] = [mergedPodcasts dataRepresentation];

    // serie TV: seguite e viste, unite con quelle del sito delle serie (le salva l'app)
    NSString *remoteSeriesText = gist[@"series_content"];
    NSData *remoteSeriesData = [remoteSeriesText dataUsingEncoding:NSUTF8StringEncoding];
    if (remoteSeriesText && [gist[@"series_truncated"] boolValue] && gist[@"series_raw_url"]) {
        remoteSeriesData = [self send:@"GET" url:gist[@"series_raw_url"] token:token body:nil status:NULL error:&e];
        if (!remoteSeriesData) { *error = e; return nil; }
    }
    RTSeriesState *remoteSeries = [RTSeriesState stateFromData:remoteSeriesData];
    RTSeriesState *localSeries = [RTSeriesState stateFromData:[NSData dataWithContentsOfFile:[self seriesStatePathFor:favoritesPath]]];
    RTSeriesState *mergedSeries = [RTSeriesState merge:localSeries with:remoteSeries];
    BOOL uploadSeries = remoteSeriesText ? ![mergedSeries isSameAs:remoteSeries] : mergedSeries.follow.count + mergedSeries.seen.count > 0;
    result[@"seriesJSON"] = [mergedSeries dataRepresentation];

    BOOL uploadStations = !remoteText || ![[self canonical:merged] isEqualToString:[self canonical:[self sharedList:remote]]];
    if (uploadStations || uploadTracks || uploadPodcasts || uploadSeries) {
        NSString *url = [kApiGists stringByAppendingFormat:@"/%@", gist[@"id"]];
        if (![self send:@"PATCH" url:url token:token
                   body:[self gistBody:uploadStations ? [self stringFromData:mergedData] : nil
                                tracks:uploadTracks ? [self stringFromData:[mergedTracks dataRepresentation]] : nil
                               podcast:uploadPodcasts ? [self stringFromData:[mergedPodcasts dataRepresentation]] : nil
                                series:uploadSeries ? [self stringFromData:[mergedSeries dataRepresentation]] : nil create:NO]
                 status:NULL error:&e]) { *error = e; return nil; }
        result[@"uploaded"] = @YES;
    }
    if (![mergedTracks sameTracksAs:localTracks]) {
        NSUInteger added = 0, removed = 0;
        RTFavoriteTracks *final = [RTFavoriteTracks new];
        for (RTFavoriteTrack *t in mergedTracks.tracks) {
            // si tengono la data e la stazione di qui per i brani che c'erano già
            RTFavoriteTrack *mine = [localTracks trackWithTitle:t.title artist:t.artist];
            if (!mine) added++;
            RTFavoriteTrack *use = mine ?: t;
            [final addTitle:use.title artist:use.artist station:use.station date:use.added alreadyPresent:NULL];
        }
        for (RTFavoriteTrack *t in localTracks.tracks) if (![mergedTracks trackWithTitle:t.title artist:t.artist]) removed++;
        if (![[final dataRepresentation] writeToFile:favoritesPath atomically:YES]) { *error = @"Impossibile salvare i brani preferiti"; return nil; }
        NSMutableArray *parts = [NSMutableArray array];
        if (added) [parts addObject:[NSString stringWithFormat:@"%lu brani preferiti aggiunti", (unsigned long)added]];
        if (removed) [parts addObject:[NSString stringWithFormat:@"%lu tolti", (unsigned long)removed]];
        result[@"tracksChanges"] = [parts componentsJoinedByString:@", "];
    }
    [[mergedTracks dataRepresentation] writeToFile:tracksBasePath atomically:YES];

    NSArray *newLocal = [self list:merged withLocalImagesFrom:local];
    if (![[self canonical:newLocal] isEqualToString:[self canonical:local]]) {
        NSFileManager *fm = [NSFileManager defaultManager];
        NSString *dir = [path stringByDeletingLastPathComponent];
        NSString *firstBackup = [dir stringByAppendingPathComponent:@"bookmarks-prima-della-sincronizzazione.json"];
        if (![fm fileExistsAtPath:firstBackup]) [fm copyItemAtPath:path toPath:firstBackup error:NULL];
        NSString *bak = [path stringByAppendingString:@".bak"];
        [fm removeItemAtPath:bak error:NULL];
        [fm copyItemAtPath:path toPath:bak error:NULL];
        NSError *writeError = nil;
        if (![[self prettyData:newLocal] writeToFile:path options:NSDataWritingAtomic error:&writeError]) {
            *error = [@"Impossibile salvare le stazioni: " stringByAppendingString:writeError.localizedDescription];
            return nil;
        }
        result[@"changes"] = [self describeChangesFrom:local to:newLocal] ?: @"elenco aggiornato";
    }
    [mergedData writeToFile:basePath atomically:YES];
    return result;
}

+ (void)syncWithToken:(NSString *)token gistId:(NSString *)gistId bookmarksPath:(NSString *)path
             basePath:(NSString *)basePath favoritesPath:(NSString *)favoritesPath completion:(RTSyncCompletion)completion
{
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_UTILITY, 0), ^{
        NSString *error = nil;
        NSDictionary *result = [self runWithToken:token gistId:gistId path:path basePath:basePath favoritesPath:favoritesPath error:&error];
        dispatch_async(dispatch_get_main_queue(), ^{ completion(result, result ? nil : (error ?: @"errore sconosciuto")); });
    });
}

@end
