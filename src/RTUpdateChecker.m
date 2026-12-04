#import "RTUpdateChecker.h"
#import <CommonCrypto/CommonDigest.h>

static NSString *const RTLatestReleaseAPI = @"https://api.github.com/repos/paselsoft/radiotray-mac/releases/latest";

@implementation RTUpdateChecker

+ (NSArray<NSNumber *> *)parts:(NSString *)version
{
    NSString *v = [version stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    if ([v.lowercaseString hasPrefix:@"v"]) v = [v substringFromIndex:1];
    NSMutableArray *out = [NSMutableArray array];
    for (NSString *p in [v componentsSeparatedByString:@"."]) [out addObject:@(p.integerValue)];
    return out;
}

+ (BOOL)version:(NSString *)candidate isNewerThan:(NSString *)current
{
    NSArray<NSNumber *> *a = [self parts:candidate], *b = [self parts:current];
    for (NSUInteger i = 0; i < MAX(a.count, b.count); i++) {
        NSInteger x = i < a.count ? a[i].integerValue : 0, y = i < b.count ? b[i].integerValue : 0;
        if (x != y) return x > y;
    }
    return NO;
}

+ (NSString *)sha256FromDigest:(NSString *)digest
{
    if (![digest isKindOfClass:[NSString class]]) return nil;
    NSString *d = [digest stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]].lowercaseString;
    if (![d hasPrefix:@"sha256:"]) return nil;
    d = [d substringFromIndex:7];
    NSCharacterSet *notHex = [[NSCharacterSet characterSetWithCharactersInString:@"0123456789abcdef"] invertedSet];
    return d.length == 64 && [d rangeOfCharacterFromSet:notHex].location == NSNotFound ? d : nil;
}

+ (NSDictionary<NSString *, id> *)releaseFromJSON:(NSData *)data
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSDictionary class]]) return nil;
    NSString *tag = root[@"tag_name"], *url = root[@"html_url"];
    if (![tag isKindOfClass:[NSString class]] || ![url isKindOfClass:[NSString class]] || tag.length == 0) return nil;
    if ([root[@"draft"] boolValue] || [root[@"prerelease"] boolValue]) return nil;
    NSMutableDictionary *out = [@{ @"version": [tag.lowercaseString hasPrefix:@"v"] ? [tag substringFromIndex:1] : tag, @"url": url } mutableCopy];
    NSArray *assets = [root[@"assets"] isKindOfClass:[NSArray class]] ? root[@"assets"] : @[];
    NSRegularExpression *re = [NSRegularExpression regularExpressionWithPattern:@"^RadioTray-[0-9]+(\\.[0-9]+)*\\.dmg$"
                                                                        options:NSRegularExpressionCaseInsensitive error:NULL];
    for (NSDictionary *asset in assets) {
        if (![asset isKindOfClass:[NSDictionary class]]) continue;
        NSString *name = asset[@"name"], *dmg = asset[@"browser_download_url"];
        if (![name isKindOfClass:[NSString class]] || ![dmg isKindOfClass:[NSString class]] || ![dmg hasPrefix:@"https://"]) continue;
        if (![re firstMatchInString:name options:0 range:NSMakeRange(0, name.length)]) continue;
        NSString *sha = [self sha256FromDigest:asset[@"digest"]];
        if (!sha) continue;
        out[@"dmg"] = dmg;
        out[@"sha256"] = sha;
        out[@"size"] = [asset[@"size"] isKindOfClass:[NSNumber class]] ? asset[@"size"] : @0;
        break;
    }
    return out;
}

+ (NSString *)sha256OfFileAtPath:(NSString *)path
{
    NSFileHandle *fh = [NSFileHandle fileHandleForReadingAtPath:path];
    if (!fh) return nil;
    CC_SHA256_CTX ctx;
    CC_SHA256_Init(&ctx);
    while (YES) {
        @autoreleasepool {
            NSData *chunk = [fh readDataOfLength:1 << 20];
            if (chunk.length == 0) break;
            CC_SHA256_Update(&ctx, chunk.bytes, (CC_LONG)chunk.length);
        }
    }
    [fh closeFile];
    unsigned char md[CC_SHA256_DIGEST_LENGTH];
    CC_SHA256_Final(md, &ctx);
    NSMutableString *hex = [NSMutableString string];
    for (int i = 0; i < CC_SHA256_DIGEST_LENGTH; i++) [hex appendFormat:@"%02x", md[i]];
    return hex;
}

/// Esegue un comando e ne aspetta la fine; vero se esce con 0.
+ (BOOL)run:(NSString *)tool arguments:(NSArray<NSString *> *)args
{
    NSTask *task = [NSTask new];
    task.launchPath = tool;
    task.arguments = args;
    task.standardOutput = [NSFileHandle fileHandleWithNullDevice];
    task.standardError = [NSFileHandle fileHandleWithNullDevice];
    @try { [task launch]; } @catch (NSException *e) { return NO; }
    [task waitUntilExit];
    return task.terminationStatus == 0;
}

+ (void)installRelease:(NSDictionary<NSString *, id> *)release replacingBundleAt:(NSString *)bundlePath
            completion:(void (^)(NSString *))completion
{
    void (^finish)(NSString *) = ^(NSString *error) { dispatch_async(dispatch_get_main_queue(), ^{ completion(error); }); };
    NSURL *dmgURL = [release[@"dmg"] isKindOfClass:[NSString class]] ? [NSURL URLWithString:release[@"dmg"]] : nil;
    NSString *sha = release[@"sha256"];
    if (!dmgURL || !sha) { finish(@"GitHub non indica l'impronta del file da scaricare"); return; }
    NSString *parent = bundlePath.stringByDeletingLastPathComponent;
    if (![bundlePath.pathExtension isEqualToString:@"app"] || ![[NSFileManager defaultManager] isWritableFileAtPath:parent]) {
        finish([NSString stringWithFormat:@"non si può scrivere nella cartella %@", parent]);
        return;
    }
    NSMutableURLRequest *req = [NSMutableURLRequest requestWithURL:dmgURL];
    req.timeoutInterval = 60;
    // NSURLSession non mette l'attributo di quarantena: l'app installata si apre senza l'avviso di Gatekeeper
    NSURLSessionDownloadTask *task = [[NSURLSession sharedSession] downloadTaskWithRequest:req
        completionHandler:^(NSURL *location, NSURLResponse *response, NSError *error) {
            NSInteger status = [response isKindOfClass:[NSHTTPURLResponse class]] ? ((NSHTTPURLResponse *)response).statusCode : 0;
            if (!location || error || status != 200) {
                finish(error.localizedDescription ?: [NSString stringWithFormat:@"GitHub risponde HTTP %ld", (long)status]);
                return;
            }
            NSFileManager *fm = [NSFileManager defaultManager];
            NSString *work = [NSTemporaryDirectory() stringByAppendingPathComponent:
                              [NSString stringWithFormat:@"RadioTray-aggiornamento-%@", [NSUUID UUID].UUIDString]];
            [fm createDirectoryAtPath:work withIntermediateDirectories:YES attributes:nil error:NULL];
            NSString *dmg = [work stringByAppendingPathComponent:@"RadioTray.dmg"];
            if (![fm moveItemAtPath:location.path toPath:dmg error:NULL]) { finish(@"il file scaricato non si salva"); return; }
            void (^fail)(NSString *) = ^(NSString *why) { [fm removeItemAtPath:work error:NULL]; finish(why); };

            long long expected = [release[@"size"] longLongValue];
            long long size = [[fm attributesOfItemAtPath:dmg error:NULL] fileSize];
            if (expected > 0 && size != expected) {
                fail([NSString stringWithFormat:@"dimensione diversa (%lld byte invece di %lld)", size, expected]);
                return;
            }
            if (![[self sha256OfFileAtPath:dmg] isEqualToString:sha]) { fail(@"l'impronta del file non corrisponde"); return; }

            NSString *mount = [work stringByAppendingPathComponent:@"volume"];
            if (![self run:@"/usr/bin/hdiutil" arguments:@[ @"attach", dmg, @"-nobrowse", @"-noautoopen", @"-readonly", @"-mountpoint", mount ]]) {
                fail(@"l'immagine disco non si apre");
                return;
            }
            NSString *newApp = [mount stringByAppendingPathComponent:@"RadioTray.app"];
            NSString *staged = [work stringByAppendingPathComponent:@"RadioTray.app"];
            NSDictionary *info = [NSDictionary dictionaryWithContentsOfFile:[newApp stringByAppendingPathComponent:@"Contents/Info.plist"]];
            NSString *myId = [NSBundle mainBundle].bundleIdentifier;
            BOOL sameApp = info && (!myId || [info[@"CFBundleIdentifier"] isEqual:myId]);
            BOOL copied = sameApp && [self run:@"/usr/bin/ditto" arguments:@[ newApp, staged ]];
            [self run:@"/usr/bin/hdiutil" arguments:@[ @"detach", mount, @"-force" ]];
            if (!copied) { fail(sameApp ? @"la copia della nuova versione non è riuscita" : @"nell'immagine disco non c'è RadioTray"); return; }

            // lo script aspetta che RadioTray si chiuda, scambia le app, la riapre; se qualcosa va male rimette la vecchia
            NSString *script = [work stringByAppendingPathComponent:@"installa.sh"];
            NSString *body =
                @"#!/bin/sh\n"
                @"pid=\"$1\"; new=\"$2\"; dest=\"$3\"; work=\"$4\"\n"
                @"i=0; while kill -0 \"$pid\" 2>/dev/null && [ $i -lt 120 ]; do sleep 0.5; i=$((i+1)); done\n"
                @"rm -rf \"$dest.old\"\n"
                @"if mv \"$dest\" \"$dest.old\"; then\n"
                @"  if /usr/bin/ditto \"$new\" \"$dest\"; then rm -rf \"$dest.old\"; /usr/bin/open \"$dest\" --args --aggiornato\n"
                @"  else rm -rf \"$dest\"; mv \"$dest.old\" \"$dest\"; /usr/bin/open \"$dest\"; fi\n"
                @"else /usr/bin/open \"$dest\"; fi\n"
                @"rm -rf \"$work\"\n";
            if (![body writeToFile:script atomically:YES encoding:NSUTF8StringEncoding error:NULL]) { fail(@"lo script di installazione non si scrive"); return; }
            NSTask *helper = [NSTask new];
            helper.launchPath = @"/bin/sh";
            helper.arguments = @[ script, [NSString stringWithFormat:@"%d", [NSProcessInfo processInfo].processIdentifier], staged, bundlePath, work ];
            helper.standardOutput = [NSFileHandle fileHandleWithNullDevice];
            helper.standardError = [NSFileHandle fileHandleWithNullDevice];
            @try { [helper launch]; } @catch (NSException *e) { fail(@"lo script di installazione non parte"); return; }
            finish(nil);
        }];
    [task resume];
}

+ (void)checkWithCurrentVersion:(NSString *)current completion:(RTUpdateCompletion)completion
{
    NSMutableURLRequest *req = [NSMutableURLRequest requestWithURL:[NSURL URLWithString:RTLatestReleaseAPI]];
    req.timeoutInterval = 15;
    [req setValue:@"application/vnd.github+json" forHTTPHeaderField:@"Accept"];
    [req setValue:[NSString stringWithFormat:@"RadioTray-Mac/%@", current] forHTTPHeaderField:@"User-Agent"];
    NSURLSessionDataTask *task = [[NSURLSession sharedSession] dataTaskWithRequest:req
        completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
            NSDictionary *release = [RTUpdateChecker releaseFromJSON:data];
            dispatch_async(dispatch_get_main_queue(), ^{
                if (!release) {
                    completion(nil, nil, nil, error.localizedDescription ?: @"Risposta di GitHub non valida");
                } else if ([RTUpdateChecker version:release[@"version"] isNewerThan:current]) {
                    completion(release[@"version"], [NSURL URLWithString:release[@"url"]], release, nil);
                } else {
                    completion(nil, nil, nil, nil);
                }
            });
        }];
    [task resume];
}

@end
