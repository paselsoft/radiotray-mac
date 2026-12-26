#import "RTSkin.h"

@interface RTSkin ()
@property (nonatomic, readwrite) NSInteger month;
@property (nonatomic, copy, readwrite) NSString *name, *theme;
@property (nonatomic, readwrite) BOOL dark;
@property (nonatomic, copy, readwrite) NSString *background, *text, *muted, *bar, *accent, *accentText,
                                               *button, *buttonText, *buttonBorder, *cover, *star;
@end

@implementation RTSkin

+ (NSArray<RTSkin *> *)allSkins
{
    static NSArray<RTSkin *> *skins;
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        // mese, nome, tema, sfondo, testo, righe secondarie, striscia, pulsante principale e il suo testo,
        // pulsanti e il loro testo, bordo dei pulsanti, riquadro della copertina, stella
        NSArray<NSArray<NSString *> *> *rows = @[
            @[@"Gennaio", @"ghiaccio", @"#EAF2F8", @"#0F2A44", @"#3E5C76", @"#1F4E79", @"#2B6CB0", @"#FFFFFF", @"#FFFFFF", @"#0F2A44", @"#9DBBD6", @"#D2E3F1", @"#B06A00"],
            @[@"Febbraio", @"rosa", @"#FBEDEF", @"#3A1020", @"#7A3E50", @"#8E2442", @"#B83A5E", @"#FFFFFF", @"#FFFFFF", @"#3A1020", @"#E3AEBB", @"#F4D5DC", @"#B06A00"],
            @[@"Marzo", @"germogli", @"#EEF6E8", @"#1C3A1C", @"#48663C", @"#2F6B2F", @"#2E7D32", @"#FFFFFF", @"#FFFFFF", @"#1C3A1C", @"#A9CC9A", @"#D6EBCB", @"#B06A00"],
            @[@"Aprile", @"glicine", @"#F2EEF9", @"#2A1E45", @"#5E4E7A", @"#5B3F8C", @"#6E4FA8", @"#FFFFFF", @"#FFFFFF", @"#2A1E45", @"#C3B3E0", @"#E0D6F1", @"#B06A00"],
            @[@"Maggio", @"ginestra", @"#FFF8DC", @"#3D3000", @"#665314", @"#7A5F00", @"#F2C230", @"#3D3000", @"#FFFFFF", @"#3D3000", @"#E6CF7A", @"#FBEBA6", @"#B06A00"],
            @[@"Giugno", @"cielo", @"#E6F6FB", @"#08303C", @"#2F5D6B", @"#0B6E8A", @"#0E7A96", @"#FFFFFF", @"#FFFFFF", @"#08303C", @"#9FD3E3", @"#C7EAF4", @"#B06A00"],
            @[@"Luglio", @"corallo", @"#FFF1EA", @"#3B160C", @"#7A4232", @"#A63D24", @"#C24A28", @"#FFFFFF", @"#FFFFFF", @"#3B160C", @"#EDB9A3", @"#FBD8C8", @"#B06A00"],
            @[@"Agosto", @"sabbia", @"#FFF6E5", @"#3A2400", @"#6E4E1E", @"#8A5200", @"#E89B1A", @"#3A2400", @"#FFFFFF", @"#3A2400", @"#E8CB94", @"#F7E0B5", @"#B06A00"],
            @[@"Settembre", @"uva", @"#F5EEF3", @"#2E1028", @"#6A4562", @"#6B2D5C", @"#8E3B7A", @"#FFFFFF", @"#FFFFFF", @"#2E1028", @"#D3B2CA", @"#E8D3E2", @"#B06A00"],
            @[@"Ottobre", @"zucca", @"#FBF0E6", @"#3A1A08", @"#74462A", @"#8C3B12", @"#B4531A", @"#FFFFFF", @"#FFFFFF", @"#3A1A08", @"#E5BC9C", @"#F5D9C2", @"#B06A00"],
            @[@"Novembre", @"nebbia", @"#EFEDEA", @"#26211C", @"#5C544C", @"#4A4038", @"#7A5F3E", @"#FFFFFF", @"#FFFFFF", @"#26211C", @"#C9C1B6", @"#DDD8D1", @"#B06A00"],
            @[@"Dicembre", @"abete", @"#12261C", @"#F3F1E7", @"#B9C7B4", @"#0B1A13", @"#C8102E", @"#FFFFFF", @"#1C3A2B", @"#F3F1E7", @"#3E6650", @"#1C3A2B", @"#E3B23C"],
        ];
        NSMutableArray *out = [NSMutableArray array];
        [rows enumerateObjectsUsingBlock:^(NSArray<NSString *> *r, NSUInteger i, BOOL *stop) {
            RTSkin *s = [RTSkin new];
            s.month = (NSInteger)i + 1;
            s.name = r[0];
            s.theme = r[1];
            s.background = r[2];
            s.text = r[3];
            s.muted = r[4];
            s.bar = r[5];
            s.accent = r[6];
            s.accentText = r[7];
            s.button = r[8];
            s.buttonText = r[9];
            s.buttonBorder = r[10];
            s.cover = r[11];
            s.star = r[12];
            s.dark = i == 11;
            [out addObject:s];
        }];
        skins = out;
    });
    return skins;
}

+ (RTSkin *)skinForSetting:(NSString *)setting date:(NSDate *)date calendar:(NSCalendar *)calendar
{
    NSString *s = [setting stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]].lowercaseString ?: @"";
    if ([s isEqualToString:@"classic"] || [s hasPrefix:@"radio"]) return nil;   // radio d'epoca: vedi RTRadioDial
    NSInteger m = s.integerValue;
    if (m >= 1 && m <= 12 && [s isEqualToString:[NSString stringWithFormat:@"%ld", (long)m]]) return [self allSkins][(NSUInteger)m - 1];
    NSInteger month = [calendar component:NSCalendarUnitMonth fromDate:date];
    return [self allSkins][(NSUInteger)MAX(1, MIN(12, month)) - 1];
}

+ (void)components:(NSString *)hex red:(CGFloat *)r green:(CGFloat *)g blue:(CGFloat *)b
{
    unsigned int v = 0;
    NSString *h = [hex hasPrefix:@"#"] ? [hex substringFromIndex:1] : hex;
    [[NSScanner scannerWithString:h] scanHexInt:&v];
    if (r) *r = ((v >> 16) & 0xFF) / 255.0;
    if (g) *g = ((v >> 8) & 0xFF) / 255.0;
    if (b) *b = (v & 0xFF) / 255.0;
}

static double RTLinear(CGFloat c)
{
    return c <= 0.03928 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);
}

static double RTLuminance(NSString *hex)
{
    CGFloat r, g, b;
    [RTSkin components:hex red:&r green:&g blue:&b];
    return 0.2126 * RTLinear(r) + 0.7152 * RTLinear(g) + 0.0722 * RTLinear(b);
}

+ (double)contrastBetween:(NSString *)a and:(NSString *)b
{
    double x = RTLuminance(a), y = RTLuminance(b);
    return (MAX(x, y) + 0.05) / (MIN(x, y) + 0.05);
}

@end
