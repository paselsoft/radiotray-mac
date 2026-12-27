// Aspetto "Radio d'epoca" della finestra In riproduzione: la parte di logica (colori, nomi e stazioni sulla scala).
// Solo Foundation: testabile. Il disegno è in RTRadioView.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

@interface RTRadioDial : NSObject
/// @"radio" (segue il tema del Mac), @"radio-light", @"radio-dark"; nil se l'impostazione è un'altra (skin del mese, classica).
+ (nullable NSString *)styleForSetting:(nullable NSString *)setting;
/// Colori "#RRGGBB": wood1, wood2, grain, edge, lip1, lip2, gold, cloth1, cloth2, glass, line, ink, soft, needle, knob1, knob2, key, badge.
+ (NSDictionary<NSString *, NSString *> *)colorsDark:(BOOL)dark;
/// Il nome come sta sulla scala: "Radio Monte Carlo" → "Monte Carlo", "RDS 100% Grandi Successi" → "RDS 100%".
+ (NSString *)shortName:(NSString *)name;
/// La riga sotto il titolo, accorciata perché si legga sempre quanto manca: "con X · 14:00–15:00 · mancano 6 min" perde prima
/// l'orario (è già sulla seconda scala), poi la fine dei nomi. fits dice se un testo sta nella finestra.
+ (NSString *)fitLine:(nullable NSString *)text fits:(BOOL (^)(NSString *s))fits;
/// Le stazioni da mostrare, al massimo visible, con quella scelta il più possibile al centro (current NSNotFound = le prime).
+ (NSRange)rangeForCount:(NSUInteger)count current:(NSUInteger)current visible:(NSUInteger)visible;
@end

NS_ASSUME_NONNULL_END
