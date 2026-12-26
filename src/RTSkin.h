// Skin mensili della finestra In riproduzione: i colori di ogni mese (gli stessi della versione Windows,
// windows/RadioTray.Core/MonthSkin.cs). Solo Foundation: testabile. Ogni testo ha un contrasto di almeno 4,5:1.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

@interface RTSkin : NSObject
@property (nonatomic, readonly) NSInteger month;          // 1…12
@property (nonatomic, copy, readonly) NSString *name;     // "Gennaio"
@property (nonatomic, copy, readonly) NSString *theme;    // "ghiaccio"
@property (nonatomic, readonly) BOOL dark;                // dicembre: fondo scuro
// colori come "#RRGGBB"
@property (nonatomic, copy, readonly) NSString *background, *text, *muted, *bar, *accent, *accentText,
                                              *button, *buttonText, *buttonBorder, *cover, *star;

/// Le 12 skin, da gennaio a dicembre.
+ (NSArray<RTSkin *> *)allSkins;
/// La skin da usare: @"auto" (o nil) = quella del mese di date, @"classic" e @"radio…" = nessuna (nil), @"1"…@"12" = un mese fisso.
+ (nullable RTSkin *)skinForSetting:(nullable NSString *)setting date:(NSDate *)date calendar:(NSCalendar *)calendar;
/// Rapporto di contrasto WCAG tra due colori "#RRGGBB" (1…21).
+ (double)contrastBetween:(NSString *)a and:(NSString *)b;
/// Componenti 0…1 di "#RRGGBB".
+ (void)components:(NSString *)hex red:(CGFloat *)r green:(CGFloat *)g blue:(CGFloat *)b;
@end

NS_ASSUME_NONNULL_END
