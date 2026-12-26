#import "RTRadioDial.h"

@implementation RTRadioDial

+ (NSString *)styleForSetting:(NSString *)setting
{
    NSString *s = [setting stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]].lowercaseString ?: @"";
    return [@[@"radio", @"radio-light", @"radio-dark"] containsObject:s] ? s : nil;
}

+ (NSDictionary<NSString *, NSString *> *)colorsDark:(BOOL)dark
{
    return dark ? @{ @"wood1": @"#8C3A1B", @"wood2": @"#3B1308", @"grain": @"#260B04", @"edge": @"#1A0903", @"lip1": @"#6E3A16", @"lip2": @"#C98443", @"gold": @"#DDBB6E",
                     @"cloth1": @"#A98757", @"cloth2": @"#6B4926", @"glass": @"#17120D", @"line": @"#7D6A3D", @"ink": @"#F4E6B4",
                     @"soft": @"#C0AA72", @"needle": @"#FF5A44", @"knob1": @"#F6ECD8", @"knob2": @"#B9A682", @"key": @"#3A2A18", @"badge": @"#E2C483" }
                : @{ @"wood1": @"#B9824C", @"wood2": @"#8A5829", @"grain": @"#7A4A20", @"edge": @"#5F3917", @"lip1": @"#A06A36", @"lip2": @"#E6BC86", @"gold": @"#E7CF8E",
                     @"cloth1": @"#E6D3A3", @"cloth2": @"#CDB47C", @"glass": @"#F3E7A6", @"line": @"#B9A95C", @"ink": @"#17352B",
                     @"soft": @"#6A6130", @"needle": @"#C62F1D", @"knob1": @"#FFFAF0", @"knob2": @"#D9CBB0", @"key": @"#3A2A18", @"badge": @"#FFF4D6" };
}

+ (NSString *)shortName:(NSString *)name
{
    static const NSUInteger kMax = 14;
    NSString *s = [name stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    if (s.length <= kMax) return s;
    if ([s.lowercaseString hasPrefix:@"radio "] && s.length > 8) s = [s substringFromIndex:6];
    if (s.length <= kMax) return s;
    // parole intere finché ci stanno; una parola sola troppo lunga si tronca
    NSString *out = @"";
    for (NSString *word in [s componentsSeparatedByString:@" "]) {
        NSString *longer = out.length ? [NSString stringWithFormat:@"%@ %@", out, word] : word;
        if (longer.length > kMax) break;
        out = longer;
    }
    if (out.length) return out;
    return [[s substringToIndex:[s rangeOfComposedCharacterSequenceAtIndex:kMax - 1].location] stringByAppendingString:@"…"];
}

+ (NSRange)rangeForCount:(NSUInteger)count current:(NSUInteger)current visible:(NSUInteger)visible
{
    if (count <= visible) return NSMakeRange(0, count);
    if (current == NSNotFound || current >= count) return NSMakeRange(0, visible);
    NSUInteger start = current > visible / 2 ? current - visible / 2 : 0;
    return NSMakeRange(MIN(start, count - visible), visible);
}

@end
