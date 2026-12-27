#import "RTRadioView.h"
#import "RTRadioDial.h"
#import "RTSkin.h"

/// Un comando della radio per VoiceOver.
@interface RTRadioElement : NSAccessibilityElement
@property (nonatomic, copy, nullable) void (^press)(void);
@property (nonatomic, copy, nullable) void (^step)(NSInteger direction);
@end
@implementation RTRadioElement
- (BOOL)accessibilityPerformPress { if (!self.press) return NO; self.press(); return YES; }
- (BOOL)accessibilityPerformIncrement { if (!self.step) return NO; self.step(1); return YES; }
- (BOOL)accessibilityPerformDecrement { if (!self.step) return NO; self.step(-1); return YES; }
@end

@implementation RTRadioView {
    // geometria, in coordinate "di progetto" (origine in alto a sinistra), poi scalate di _scale
    BOOL _big;
    CGFloat _scale, _w, _h;
    NSRect _inset, _cover, _plate, _glass, _scaleRect, _updateRect;
    CGFloat _dialX0, _dialX1, _dialY, _knobR;
    NSPoint _volumeKnob, _stationKnob;
    NSArray<NSString *> *_keys;
    NSRect _keyRects[6];
    NSImage *_backdrop;
    NSString *_backdropKey;
    // lancetta (0…1 lungo la scala, negativa = nascosta)
    double _needle;
    NSTimer *_animation;
    // trascinamenti
    NSString *_drag;          // tasto premuto, @"volume", @"stations", @"dial", @"scale"
    BOOL _dragInside;
    NSPoint _dragLast;
    double _dragValue;
    NSUInteger _pending;      // stazione sotto la lancetta mentre si cerca
    BOOL _pendingFromKnob;
    double _scroll;
    NSMutableDictionary<NSString *, NSNumber *> *_widths;   // larghezza dei nomi sulla scala
}

- (instancetype)initWithFrame:(NSRect)frame
{
    if ((self = [super initWithFrame:frame])) {
        _title = _artist = _station = _scaleStart = _scaleEnd = _version = _updateTitle = @"";
        _stations = @[];
        _current = _pending = NSNotFound;
        _scaleAt = -1;
        _followState = -1;
        _needle = -1;
        [self computeLayout];
    }
    return self;
}

- (BOOL)isFlipped { return YES; }
- (BOOL)isOpaque { return YES; }
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (BOOL)mouseDownCanMoveWindow { return NO; }   // la finestra si sposta da mouseDown, fuori dai comandi

- (void)setFrameSize:(NSSize)size
{
    [super setFrameSize:size];
    [self computeLayout];
    self.needsDisplay = YES;
}

#pragma mark - Geometria

- (void)computeLayout
{
    CGFloat W = MAX(50, NSWidth(self.bounds)), H = MAX(30, NSHeight(self.bounds));
    _big = W >= 480 && H >= 298;
    _scale = _big ? MIN(W / 600, H / 372) : MIN(W / 440, H / 170);
    _w = W / _scale;
    _h = H / _scale;
    if (_big) {
        _inset = NSMakeRect(18, 16, _w - 36, _h - 54);
        CGFloat cloth = NSHeight(_inset) - 156;
        CGFloat side = MIN(cloth - 32, (_w - 36) * 0.42);
        _cover = NSMakeRect(38, 16 + (cloth - side) / 2, side, side);
        _plate = NSMakeRect(NSMaxX(_cover) + 20, NSMinY(_cover), _w - 36 - NSMaxX(_cover) - 20, side);
        CGFloat top = 16 + cloth;
        _glass = NSMakeRect(18, top, _w - 36, 112);
        _dialX0 = 142;
        _dialX1 = _w - 142;
        _dialY = top + 15;
        _knobR = 24;
        _volumeKnob = NSMakePoint(61, top + 46);
        _stationKnob = NSMakePoint(_w - 61, top + 46);
        _scaleRect = NSMakeRect(_dialX0 + 16, top + 82, _dialX1 - _dialX0 - 32, 16);
        _updateRect = NSMakeRect(_w - 218, _h - 32, 200, 24);
        _keys = @[@"prev", @"play", @"next", @"fav", @"follow", @"lyrics"];
        [self placeKeys:NSMakeRect((_w - 352) / 2, top + 119, 352, 28)];
    } else {
        _inset = NSMakeRect(10, 10, _w - 20, _h - 20);
        CGFloat side = MIN(_h - 44, _w * 0.4);
        _cover = NSMakeRect(22, (_h - side) / 2, side, side);
        CGFloat x = NSMaxX(_cover) + 14;
        _plate = NSMakeRect(x, 20, _w - 20 - x, _h - 74);
        _glass = NSZeroRect;
        _dialX0 = x + 20;
        _dialX1 = _w - 40;
        _dialY = NSMaxY(_plate) - 22;
        _knobR = 13;
        _volumeKnob = NSMakePoint(_w - 44, _h - 32);
        _stationKnob = NSZeroPoint;
        _scaleRect = NSMakeRect(x + 46, NSMaxY(_plate) - 26, NSWidth(_plate) - 92, 16);
        _updateRect = NSZeroRect;
        _keys = @[@"prev", @"play", @"next", @"fav"];
        [self placeKeys:NSMakeRect(x + 6, _h - 44, _w - 76 - x, 24)];
    }
    [self removeAllToolTips];
    for (NSUInteger i = 0; i < _keys.count; i++) [self tip:_keyRects[i]];
    [self tip:[self knobRect:_volumeKnob]];
    if (_big) [self tip:[self knobRect:_stationKnob]];
    [self tip:_plate];
    [self tip:_scaleRect];
}

- (void)placeKeys:(NSRect)r
{
    CGFloat gap = 3, w = (NSWidth(r) - gap * (_keys.count - 1)) / _keys.count;
    for (NSUInteger i = 0; i < _keys.count; i++) _keyRects[i] = NSMakeRect(NSMinX(r) + i * (w + gap), NSMinY(r), w, NSHeight(r));
}

- (NSRect)knobRect:(NSPoint)c { return NSMakeRect(c.x - _knobR - (_big ? 13 : 5), c.y - _knobR - (_big ? 13 : 5), 2 * _knobR + (_big ? 26 : 10), 2 * _knobR + (_big ? 26 : 10)); }

- (NSRect)real:(NSRect)r { return NSMakeRect(r.origin.x * _scale, r.origin.y * _scale, r.size.width * _scale, r.size.height * _scale); }

- (void)tip:(NSRect)r { [self addToolTipRect:[self real:r] owner:self userData:NULL]; }

/// Le stazioni che stanno sulla scala adesso.
- (NSRange)shown
{
    NSUInteger center = _pending != NSNotFound && _pendingFromKnob ? _pending : self.current;
    if (!_big) return [RTRadioDial rangeForCount:self.stations.count current:center visible:13];
    // quante ne stanno con il nome intero: se sono lunghi se ne mostrano meno
    NSRange r = NSMakeRange(0, 0);
    for (NSUInteger visible = MAX((NSUInteger)5, (NSUInteger)((_dialX1 - _dialX0) / 26) + 1); visible >= 5; visible--) {
        r = [RTRadioDial rangeForCount:self.stations.count current:center visible:visible];
        BOOL fits = YES;
        for (NSUInteger i = 0; i < r.length && fits; i++) fits = [self nameWidth:self.stations[r.location + i]] <= NSWidth([self nameRect:i of:r.length]);
        if (fits) break;
    }
    return r;
}

- (CGFloat)nameWidth:(NSString *)station
{
    if (!_widths) _widths = [NSMutableDictionary dictionary];
    NSNumber *w = _widths[station];
    if (!w) _widths[station] = w = @([self width:[RTRadioDial shortName:station] font:[self narrow:13 bold:NO]]);
    return w.doubleValue;
}

- (CGFloat)xForSlot:(NSUInteger)slot of:(NSUInteger)count
{
    return count < 2 ? (_dialX0 + _dialX1) / 2 : _dialX0 + (_dialX1 - _dialX0) * slot / (count - 1);
}

- (NSRect)nameRect:(NSUInteger)slot of:(NSUInteger)count
{
    CGFloat step = count < 2 ? 200 : (_dialX1 - _dialX0) / (count - 1);
    CGFloat w = MIN(118, 3 * step - 4);
    return NSMakeRect([self xForSlot:slot of:count] - w / 2, _dialY + 10 + 18 * (slot % 3), w, 18);
}

/// Il posto del nome, scostato dalla lancetta (dove si fermerà) se la tocca appena.
- (NSRect)placedName:(NSUInteger)slot in:(NSRange)r
{
    NSRect n = [self nameRect:slot of:r.length];
    NSUInteger chosen = _pending != NSNotFound ? _pending : self.current;
    if (chosen == NSNotFound || !NSLocationInRange(chosen, r) || chosen - r.location == slot) return n;
    NSInteger at = (NSInteger)(chosen - r.location), beside = (NSInteger)slot + ((NSInteger)slot < at ? -3 : 3);   // il nome accanto, dalla parte opposta
    CGFloat half = MIN(NSWidth(n), [self nameWidth:self.stations[r.location + slot]]) / 2, room = 12;
    if (beside >= 0 && beside < (NSInteger)r.length) {
        CGFloat other = MIN(NSWidth(n), [self nameWidth:self.stations[r.location + (NSUInteger)beside]]) / 2;
        room = fabs([self xForSlot:(NSUInteger)beside of:r.length] - NSMidX(n)) - half - other - 6;
    }
    n.origin.x += [RTRadioDial nudgeForCenter:NSMidX(n) half:half needle:[self xForSlot:(NSUInteger)at of:r.length] room:room];
    return n;
}

/// La stazione più vicina al punto: prima il nome sotto il mouse, poi la tacca.
- (NSUInteger)stationAt:(NSPoint)p
{
    NSRange r = [self shown];
    if (!r.length) return NSNotFound;
    if (_big) {
        for (NSUInteger i = 0; i < r.length; i++) {
            NSRect n = [self placedName:i in:r];
            CGFloat w = MIN(NSWidth(n), [self nameWidth:self.stations[r.location + i]]) + 6;
            if (NSPointInRect(p, NSMakeRect(NSMidX(n) - w / 2, NSMinY(n), w, NSHeight(n)))) return r.location + i;
        }
    }
    if (r.length == 1) return r.location;
    double f = (p.x - _dialX0) / (_dialX1 - _dialX0);
    return r.location + (NSUInteger)lround(MIN(1, MAX(0, f)) * (r.length - 1));
}

- (NSRect)dialRect
{
    return NSMakeRect(_dialX0 - 24, _dialY - 10, _dialX1 - _dialX0 + 48, _big ? 76 : 24);
}

/// Nella forma compatta c'è posto per una scala sola: con una puntata, quella del tempo.
- (BOOL)scaleVisible { return self.scaleAt >= 0 && (_big || self.scaleSeconds > 0); }
- (BOOL)dialVisible { return _big || ![self scaleVisible]; }

- (NSPoint)pointFor:(NSString *)control
{
    NSPoint p = NSZeroPoint;
    NSUInteger key = [_keys indexOfObject:control];
    if (key != NSNotFound) p = NSMakePoint(NSMidX(_keyRects[key]), NSMidY(_keyRects[key]));
    else if ([control isEqualToString:@"volume"]) p = _volumeKnob;
    else if ([control isEqualToString:@"stations"]) p = _stationKnob;
    else if ([control hasPrefix:@"scale:"]) p = NSMakePoint(NSMinX(_scaleRect) + NSWidth(_scaleRect) * [control substringFromIndex:6].doubleValue, NSMidY(_scaleRect));
    else if ([control hasPrefix:@"station:"]) {
        NSRange r = [self shown];
        NSUInteger i = [self.stations indexOfObject:[control substringFromIndex:8]];
        if (i != NSNotFound && NSLocationInRange(i, r)) {
            NSRect n = [self placedName:i - r.location in:r];
            p = _big ? NSMakePoint(NSMidX(n), NSMidY(n)) : NSMakePoint([self xForSlot:i - r.location of:r.length], _dialY);
        }
    }
    return NSMakePoint(p.x * _scale, p.y * _scale);
}

#pragma mark - Stato

- (void)reload
{
    if (_pending != NSNotFound && _pending >= self.stations.count) _pending = NSNotFound;
    if (self.current != NSNotFound && self.current >= self.stations.count) self.current = NSNotFound;
    [self moveNeedle];
    self.needsDisplay = YES;
}

- (double)needleTarget
{
    NSUInteger i = _pending != NSNotFound ? _pending : self.current;
    NSRange r = [self shown];
    if (i == NSNotFound || !NSLocationInRange(i, r)) return -1;
    return r.length < 2 ? 0.5 : (double)(i - r.location) / (r.length - 1);
}

/// La lancetta scorre fino alla stazione scelta (subito, se la finestra è nascosta o si preferisce ridurre il movimento).
- (void)moveNeedle
{
    double target = [self needleTarget];
    BOOL still = [NSWorkspace sharedWorkspace].accessibilityDisplayShouldReduceMotion;
    if (_needle < 0 || target < 0 || still || !self.window.visible) {
        [_animation invalidate];
        _animation = nil;
        _needle = target;
        return;
    }
    if (_animation || fabs(_needle - target) < 0.001) return;
    __weak typeof(self) weakSelf = self;
    _animation = [NSTimer timerWithTimeInterval:1.0 / 40 repeats:YES block:^(NSTimer *timer) {
        typeof(self) me = weakSelf;
        if (!me) { [timer invalidate]; return; }
        double goal = [me needleTarget];
        me->_needle += (goal - me->_needle) * 0.25;
        if (goal < 0 || fabs(goal - me->_needle) < 0.002) {
            me->_needle = goal;
            [timer invalidate];
            me->_animation = nil;
        }
        me.needsDisplay = YES;
    }];
    [[NSRunLoop mainRunLoop] addTimer:_animation forMode:NSRunLoopCommonModes];
}

- (BOOL)enabled:(NSString *)key
{
    if ([key isEqualToString:@"prev"]) return self.hasPrevious;
    if ([key isEqualToString:@"next"]) return self.hasNext;
    if ([key isEqualToString:@"fav"]) return self.canFavorite && !self.favorite;
    if ([key isEqualToString:@"follow"]) return self.followState >= 0;
    if ([key isEqualToString:@"lyrics"]) return self.canLyrics;
    if ([key isEqualToString:@"update"]) return self.updateTitle.length > 0 && self.updateEnabled;
    return YES;
}

/// I tasti che restano abbassati, come nelle radio vere.
- (BOOL)down:(NSString *)key
{
    if (_dragInside && [_drag isEqualToString:key]) return YES;
    if ([key isEqualToString:@"play"]) return self.active;
    if ([key isEqualToString:@"fav"]) return self.favorite;
    if ([key isEqualToString:@"follow"]) return self.followState > 0;
    return NO;
}

- (NSString *)describe:(NSString *)key
{
    if ([key isEqualToString:@"prev"]) return self.seekMode ? @"Indietro di 30 secondi" : @"Stazione precedente";
    if ([key isEqualToString:@"next"]) return self.seekMode ? @"Avanti di 30 secondi" : @"Stazione successiva";
    if ([key isEqualToString:@"play"]) return self.active ? @"Spegni" : @"Accendi";
    if ([key isEqualToString:@"fav"]) return self.favorite ? @"Già nei brani preferiti" : @"Aggiungi ai brani preferiti (⌃⌥F)";
    if ([key isEqualToString:@"follow"]) return self.followState > 0 ? @"Programma seguito: ti avviso prima che inizi (clic: non seguire più)"
                                                                     : @"Segui questo programma: ti avviso prima che inizi";
    if ([key isEqualToString:@"lyrics"]) return @"Testo della canzone in ascolto";
    return self.updateTitle;
}

- (NSString *)view:(NSView *)view stringForToolTip:(NSToolTipTag)tag point:(NSPoint)point userData:(void *)data
{
    NSPoint p = NSMakePoint(point.x / _scale, point.y / _scale);
    for (NSUInteger i = 0; i < _keys.count; i++) if (NSPointInRect(p, _keyRects[i])) return [self describe:_keys[i]];
    if (NSPointInRect(p, [self knobRect:_volumeKnob])) return [NSString stringWithFormat:@"Volume %ld%%: trascina o usa la rotella", (long)self.volume];
    if (_big && NSPointInRect(p, [self knobRect:_stationKnob])) return @"Stazioni: trascina o usa la rotella";
    if (NSPointInRect(p, _scaleRect) && self.scaleSeconds > 0) return @"Clic o trascina per saltare a un punto della puntata";
    if (NSPointInRect(p, _plate)) {
        NSMutableArray *lines = [NSMutableArray array];
        for (NSString *s in @[self.title, self.artist, self.station]) if (s.length) [lines addObject:s];
        return [lines componentsJoinedByString:@"\n"];
    }
    return @"";
}

#pragma mark - Mouse

- (NSPoint)pointOf:(NSEvent *)event
{
    NSPoint p = [self convertPoint:event.locationInWindow fromView:nil];
    return NSMakePoint(p.x / _scale, p.y / _scale);
}

- (void)mouseDown:(NSEvent *)event
{
    NSPoint p = [self pointOf:event];
    _drag = nil;
    _dragLast = p;
    _dragInside = NO;
    [self finishScroll];
    for (NSUInteger i = 0; i < _keys.count; i++) {
        if (!NSPointInRect(p, _keyRects[i])) continue;
        if ([self enabled:_keys[i]]) { _drag = _keys[i]; _dragInside = YES; self.needsDisplay = YES; }
        return;
    }
    if (NSPointInRect(p, [self knobRect:_volumeKnob])) {
        _drag = @"volume";
        _dragValue = self.volume;
    } else if (_big && NSPointInRect(p, [self knobRect:_stationKnob]) && self.stations.count) {
        _drag = @"stations";
        _dragValue = 0;
    } else if ([self scaleVisible] && self.scaleSeconds > 0 && NSPointInRect(p, NSInsetRect(_scaleRect, -6, -4))) {
        _drag = @"scale";
        [self mouseDragged:event];
    } else if ([self dialVisible] && self.stations.count && NSPointInRect(p, [self dialRect])) {
        _drag = @"dial";
        [self mouseDragged:event];
    } else if (self.updateTitle.length && self.updateEnabled && NSPointInRect(p, _updateRect)) {
        _drag = @"update";
        _dragInside = YES;
    } else {
        [self.window performWindowDragWithEvent:event];
    }
}

- (void)mouseDragged:(NSEvent *)event
{
    NSPoint p = [self pointOf:event];
    double moved = (p.x - _dragLast.x) - (p.y - _dragLast.y);   // a destra o in su = di più
    if ([_drag isEqualToString:@"volume"]) {
        _dragLast = p;
        [self changeVolume:_dragValue + moved * 0.6];
    } else if ([_drag isEqualToString:@"stations"]) {
        _dragLast = p;
        _dragValue += moved / 14;
        NSInteger steps = (NSInteger)_dragValue;
        _dragValue -= steps;
        [self step:steps];
    } else if ([_drag isEqualToString:@"dial"]) {
        _pendingFromKnob = NO;
        _pending = [self stationAt:p];
        [self reload];
    } else if ([_drag isEqualToString:@"scale"]) {
        self.scaleAt = MIN(1, MAX(0, (p.x - NSMinX(_scaleRect)) / NSWidth(_scaleRect)));
        _dragValue = self.scaleAt;
        self.needsDisplay = YES;
    } else if (_drag) {
        NSUInteger i = [_keys indexOfObject:_drag];
        BOOL inside = NSPointInRect(p, i == NSNotFound ? _updateRect : _keyRects[i]);
        if (inside != _dragInside) { _dragInside = inside; self.needsDisplay = YES; }
    }
}

- (void)mouseUp:(NSEvent *)event
{
    NSString *drag = _drag;
    BOOL inside = _dragInside;
    _drag = nil;
    _dragInside = NO;
    self.needsDisplay = YES;
    if ([drag isEqualToString:@"dial"] || [drag isEqualToString:@"stations"]) [self commitStation];
    else if ([drag isEqualToString:@"scale"]) [self.delegate radioSeek:_dragValue * self.scaleSeconds];
    else if (inside) [self.delegate radioPressed:drag];
}

- (void)scrollWheel:(NSEvent *)event
{
    NSPoint p = [self pointOf:event];
    double d = event.scrollingDeltaY - event.scrollingDeltaX;
    if (event.directionInvertedFromDevice) d = -d;   // scorrimento "naturale": in su alza comunque
    if (NSPointInRect(p, [self knobRect:_volumeKnob])) {
        _dragValue = self.volume;
        _scroll += event.hasPreciseScrollingDeltas ? d * 0.4 : d * 4;
        NSInteger whole = (NSInteger)_scroll;
        _scroll -= whole;
        if (whole) [self changeVolume:self.volume + whole];
    } else if (_big && self.stations.count && (NSPointInRect(p, [self knobRect:_stationKnob]) || NSPointInRect(p, [self dialRect]))) {
        _scroll += event.hasPreciseScrollingDeltas ? d / 14 : (d > 0 ? 1 : d < 0 ? -1 : 0);
        NSInteger whole = (NSInteger)_scroll;
        _scroll -= whole;
        if (!whole) return;
        [self step:whole];
        // la radio cambia quando ci si ferma, non a ogni scatto
        [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(commitStation) object:nil];
        [self performSelector:@selector(commitStation) withObject:nil afterDelay:0.5];
    } else {
        [super scrollWheel:event];
    }
}

- (void)finishScroll
{
    _scroll = 0;
    [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(commitStation) object:nil];
    _pending = NSNotFound;
}

- (void)changeVolume:(double)value
{
    _dragValue = MIN(100, MAX(0, value));
    NSInteger v = (NSInteger)lround(_dragValue);
    if (v == self.volume) return;
    self.volume = v;
    self.needsDisplay = YES;
    [self.delegate radioVolume:v];
}

- (void)step:(NSInteger)steps
{
    if (!steps || !self.stations.count) return;
    NSUInteger from = _pending != NSNotFound ? _pending : self.current;
    NSInteger to = from == NSNotFound ? (steps > 0 ? 0 : (NSInteger)self.stations.count - 1) : (NSInteger)from + steps;
    _pendingFromKnob = YES;
    _pending = (NSUInteger)MIN((NSInteger)self.stations.count - 1, MAX(0, to));
    [self reload];
}

- (void)commitStation
{
    NSUInteger i = _pending;
    _pending = NSNotFound;
    if (i == NSNotFound || i >= self.stations.count) return;
    BOOL same = i == self.current && self.active && !self.seekMode;
    self.current = i;
    [self reload];
    if (!same) [self.delegate radioStation:self.stations[i]];
}

#pragma mark - Disegno

- (NSColor *)color:(NSString *)name
{
    CGFloat r, g, b;
    [RTSkin components:[RTRadioDial colorsDark:self.dark][name] red:&r green:&g blue:&b];
    return [NSColor colorWithSRGBRed:r green:g blue:b alpha:1];
}

- (NSFont *)narrow:(CGFloat)size bold:(BOOL)bold
{
    return [NSFont fontWithName:bold ? @"AvenirNextCondensed-Bold" : @"AvenirNextCondensed-DemiBold" size:size] ?: [NSFont boldSystemFontOfSize:size - 1];
}

- (CGFloat)width:(NSString *)s font:(NSFont *)font { return ceil([s sizeWithAttributes:@{ NSFontAttributeName: font }].width); }

/// Una riga di testo, troncata se non ci sta; y è il centro delle maiuscole.
- (void)text:(NSString *)s x:(CGFloat)x width:(CGFloat)w middle:(CGFloat)y font:(NSFont *)font color:(NSColor *)color align:(NSTextAlignment)align
{
    if (!s.length || w < 4) return;
    // con CoreText la linea di base cade dove si vuole: le misure di Avenir Next Condensed spostano in basso drawInRect
    NSDictionary *attrs = @{ (__bridge id)kCTFontAttributeName: font, (__bridge id)kCTForegroundColorAttributeName: (__bridge id)color.CGColor };
    CTLineRef line = CTLineCreateWithAttributedString((__bridge CFAttributedStringRef)[[NSAttributedString alloc] initWithString:s attributes:attrs]);
    double width = CTLineGetTypographicBounds(line, NULL, NULL, NULL);
    if (width > w) {
        CTLineRef dots = CTLineCreateWithAttributedString((__bridge CFAttributedStringRef)[[NSAttributedString alloc] initWithString:@"…" attributes:attrs]);
        CTLineRef cut = CTLineCreateTruncatedLine(line, w, kCTLineTruncationEnd, dots);
        CFRelease(dots);
        if (cut) {
            CFRelease(line);
            line = cut;
            width = CTLineGetTypographicBounds(line, NULL, NULL, NULL);
        }
    }
    CGFloat left = align == NSTextAlignmentCenter ? x + (w - width) / 2 : align == NSTextAlignmentRight ? x + w - width : x;
    CGContextRef ctx = [NSGraphicsContext currentContext].CGContext;
    CGContextSaveGState(ctx);
    CGContextSetTextMatrix(ctx, CGAffineTransformMake(1, 0, 0, -1, left, y + font.capHeight / 2));   // la vista ha l'origine in alto
    CTLineDraw(line, ctx);
    CGContextRestoreGState(ctx);
    CFRelease(line);
}

- (void)line:(NSPoint)a to:(NSPoint)b width:(CGFloat)w color:(NSColor *)c
{
    NSBezierPath *path = [NSBezierPath bezierPath];
    path.lineWidth = w;
    [path moveToPoint:a];
    [path lineToPoint:b];
    [c setStroke];
    [path stroke];
}

- (void)frame:(NSRect)r radius:(CGFloat)radius width:(CGFloat)w color:(NSColor *)c
{
    NSBezierPath *path = [NSBezierPath bezierPathWithRoundedRect:r xRadius:radius yRadius:radius];
    path.lineWidth = w;
    [c setStroke];
    [path stroke];
}

/// Mobile, tela, vetro e profili: si ridisegnano solo quando cambiano dimensione o tema.
- (void)drawBackdrop
{
    NSRect all = NSMakeRect(0, 0, _w, _h);
    [[[NSGradient alloc] initWithStartingColor:[self color:@"wood1"] endingColor:[self color:@"wood2"]] drawInRect:all angle:90];
    static const CGFloat wave[] = { 3, -2, 4, -4, 2 };
    NSUInteger i = 0;
    for (CGFloat y = 5; y < _h; y += 9, i++) {
        CGFloat q = wave[i % 5];
        NSBezierPath *g = [NSBezierPath bezierPath];
        g.lineWidth = 1 + i % 2;
        [g moveToPoint:NSMakePoint(0, y)];
        [g curveToPoint:NSMakePoint(_w, y + q * 0.6) controlPoint1:NSMakePoint(_w * 0.3, y + q) controlPoint2:NSMakePoint(_w * 0.6, y - q * 1.6)];
        [[[self color:@"grain"] colorWithAlphaComponent:0.12 + 0.06 * (i % 3)] setStroke];
        [g stroke];
    }

    [[[NSGradient alloc] initWithStartingColor:[NSColor colorWithWhite:1 alpha:0.07] endingColor:[NSColor colorWithWhite:1 alpha:0]]
        drawInRect:NSMakeRect(0, 0, _w, _h * 0.3) angle:90];   // legno lucido

    CGFloat radius = _big ? 20 : 10;
    NSBezierPath *inner = [NSBezierPath bezierPathWithRoundedRect:_inset xRadius:radius yRadius:radius];
    if (_big) {
        // cornice a gradini: filo d'oro, poi un bordo più chiaro in basso che fa sembrare il pannello incassato
        NSRect rim = NSInsetRect(_inset, -7, -7);
        NSBezierPath *lip = [NSBezierPath bezierPathWithRoundedRect:rim xRadius:26 yRadius:26];
        [[[NSGradient alloc] initWithStartingColor:[self color:@"lip1"] endingColor:[self color:@"lip2"]] drawInBezierPath:lip angle:90];
        [self frame:NSInsetRect(rim, -1.5, -1.5) radius:27.5 width:1.5 color:[[self color:@"edge"] colorWithAlphaComponent:0.7]];
        [self frame:rim radius:26 width:2.5 color:[self color:@"gold"]];
    }
    [NSGraphicsContext saveGraphicsState];
    [inner addClip];
    // tela intrecciata
    NSRect cloth = _big ? NSMakeRect(NSMinX(_inset), NSMinY(_inset), NSWidth(_inset), NSMinY(_glass) - NSMinY(_inset)) : _inset;
    [[self color:@"cloth2"] setFill];
    NSRectFill(cloth);
    [[self color:@"cloth1"] setFill];
    for (CGFloat y = NSMinY(cloth); y < NSMaxY(cloth); y += 8) {
        NSRectFill(NSMakeRect(NSMinX(cloth), y + 1, NSWidth(cloth), 2));
        for (CGFloat x = NSMinX(cloth) - 3; x < NSMaxX(cloth); x += 8) {
            NSRectFill(NSMakeRect(x, y + 5, 6, 2));
            NSRectFill(NSMakeRect(x + 6, y + 4, 2, 4));
        }
    }
    if (_big) {
        [[self color:@"glass"] setFill];
        NSRectFill(_glass);
        // righe dorate ai lati della scala, dietro le manopole
        NSColor *thread = [[self color:self.dark ? @"gold" : @"line"] colorWithAlphaComponent:0.55];
        for (CGFloat y = NSMinY(_glass) + 10; y <= NSMinY(_glass) + 78; y += 8.5) {
            [self line:NSMakePoint(NSMinX(_glass), y) to:NSMakePoint(NSMinX(_glass) + 78, y) width:1 color:thread];
            [self line:NSMakePoint(NSMaxX(_glass) - 78, y) to:NSMakePoint(NSMaxX(_glass), y) width:1 color:thread];
        }
        [[self color:@"glass"] setFill];
        for (int k = 0; k < 2; k++) {
            NSPoint c = k ? _stationKnob : _volumeKnob;
            [[NSBezierPath bezierPathWithOvalInRect:NSMakeRect(c.x - _knobR - 16, c.y - _knobR - 16, 2 * _knobR + 32, 2 * _knobR + 32)] fill];
        }
        // barra dorata a più fili tra la tela e il vetro
        NSRect bar = NSMakeRect(NSMinX(_inset), NSMinY(_glass) - 9, NSWidth(_inset), 11);
        NSColor *gold = [self color:@"gold"], *edge = [self color:@"edge"];
        [[[NSGradient alloc] initWithColors:@[[gold blendedColorWithFraction:0.45 ofColor:edge], [gold blendedColorWithFraction:0.35 ofColor:NSColor.whiteColor],
                                              gold, [gold blendedColorWithFraction:0.5 ofColor:edge]]] drawInRect:bar angle:90];
        [[edge colorWithAlphaComponent:0.55] setFill];
        for (NSNumber *y in @[@0, @3.5, @7, @10.2]) NSRectFillUsingOperation(NSMakeRect(NSMinX(bar), NSMinY(bar) + y.doubleValue, NSWidth(bar), 0.8), NSCompositingOperationSourceOver);
        // la mensola dei tasti
        NSRect shelf = NSMakeRect(NSMinX(_inset), NSMaxY(_glass), NSWidth(_inset), 44);
        [[[NSGradient alloc] initWithStartingColor:[self color:@"lip1"] endingColor:[self color:@"lip2"]] drawInRect:shelf angle:90];
        [[self color:@"gold"] setFill];
        NSRectFill(NSMakeRect(NSMinX(shelf), NSMinY(shelf) - 1.5, NSWidth(shelf), 2));
        [[[NSGradient alloc] initWithStartingColor:[NSColor colorWithWhite:0 alpha:0.35] endingColor:[NSColor colorWithWhite:0 alpha:0]]
            drawInRect:NSMakeRect(NSMinX(shelf), NSMinY(shelf) + 0.5, NSWidth(shelf), 8) angle:90];
    }
    // l'ombra della cornice sulla tela
    [[[NSGradient alloc] initWithStartingColor:[NSColor colorWithWhite:0 alpha:0.4] endingColor:[NSColor colorWithWhite:0 alpha:0]]
        drawInRect:NSMakeRect(NSMinX(_inset), NSMinY(_inset), NSWidth(_inset), _big ? 13 : 7) angle:90];
    [NSGraphicsContext restoreGraphicsState];
    [self frame:_inset radius:radius width:_big ? 1.5 : 2.5 color:[self color:_big ? @"edge" : @"gold"]];

    // copertina e targhetta poggiano sulla tela
    [NSGraphicsContext saveGraphicsState];
    NSShadow *shadow = [NSShadow new];
    shadow.shadowColor = [NSColor colorWithWhite:0 alpha:0.45];
    shadow.shadowBlurRadius = 5 * _scale;
    shadow.shadowOffset = NSMakeSize(0, -2 * _scale);
    [shadow set];
    [[self color:@"gold"] setFill];
    [[NSBezierPath bezierPathWithRoundedRect:NSInsetRect(_plate, -1.2, -1.2) xRadius:6 yRadius:6] fill];
    NSRectFillUsingOperation(NSInsetRect(_cover, -2, -2), NSCompositingOperationSourceOver);
    [NSGraphicsContext restoreGraphicsState];
    [[self color:@"glass"] setFill];
    [[NSBezierPath bezierPathWithRoundedRect:_plate xRadius:5 yRadius:5] fill];
    [self frame:_plate radius:5 width:2.5 color:[self color:@"gold"]];

    if (_big) {
        // il blocco d'avorio dei tasti, con le due alette
        NSRect k = NSUnionRect(_keyRects[0], _keyRects[_keys.count - 1]);
        CGFloat l = NSMinX(k) - 46, r = NSMaxX(k) + 46, t = NSMinY(k) - 5, b = NSMaxY(k) + 7;
        NSBezierPath *block = [NSBezierPath bezierPath];
        [block moveToPoint:NSMakePoint(l, t)];
        [block lineToPoint:NSMakePoint(r, t)];
        [block curveToPoint:NSMakePoint(r - 22, b) controlPoint1:NSMakePoint(r - 1, t + 20) controlPoint2:NSMakePoint(r - 8, b)];
        [block lineToPoint:NSMakePoint(l + 22, b)];
        [block curveToPoint:NSMakePoint(l, t) controlPoint1:NSMakePoint(l + 8, b) controlPoint2:NSMakePoint(l + 1, t + 20)];
        [block closePath];
        [[[NSGradient alloc] initWithStartingColor:[self color:@"knob1"] endingColor:[self color:@"knob2"]] drawInBezierPath:block angle:90];
        [[[self color:@"edge"] colorWithAlphaComponent:0.8] setStroke];
        block.lineWidth = 1;
        [block stroke];
        [self text:@"RadioTray" x:_w / 2 - 80 width:160 middle:_h - 19 font:[self narrow:17 bold:YES] color:[self color:@"badge"] align:NSTextAlignmentCenter];
    }
}

/// ring: quante tacche della ghiera sono accese (0…1); negativa = ghiera senza valore.
- (void)drawKnob:(NSPoint)c angle:(double)degrees ring:(double)ring label:(NSString *)label
{
    NSColor *gold = [self color:@"gold"], *edge = [self color:@"edge"];
    if (_big) {
        for (int i = 0; i <= 30; i++) {
            double a = (135 + 9.0 * i) * M_PI / 180, from = _knobR + 6.5, to = _knobR + (i % 5 ? 10.5 : 13);
            BOOL lit = ring >= 0 && i <= ring * 30 + 0.001;
            [self line:NSMakePoint(c.x + cos(a) * from, c.y + sin(a) * from) to:NSMakePoint(c.x + cos(a) * to, c.y + sin(a) * to)
                 width:lit ? 1.8 : 1.2 color:[self color:lit ? @"ink" : ring < 0 ? @"soft" : @"line"]];
        }
    }
    NSRect r = NSMakeRect(c.x - _knobR, c.y - _knobR, 2 * _knobR, 2 * _knobR);
    [NSGraphicsContext saveGraphicsState];
    NSShadow *shadow = [NSShadow new];
    shadow.shadowColor = [NSColor colorWithWhite:0 alpha:0.5];
    shadow.shadowBlurRadius = 4 * _scale;
    shadow.shadowOffset = NSMakeSize(0, -2 * _scale);
    [shadow set];
    [edge setFill];
    [[NSBezierPath bezierPathWithOvalInRect:NSInsetRect(r, -4, -4)] fill];
    [NSGraphicsContext restoreGraphicsState];
    // anello di metallo, corpo d'avorio e cappuccio appena incavato
    [[[NSGradient alloc] initWithStartingColor:[gold blendedColorWithFraction:0.5 ofColor:NSColor.whiteColor] endingColor:[gold blendedColorWithFraction:0.45 ofColor:edge]]
        drawInBezierPath:[NSBezierPath bezierPathWithOvalInRect:NSInsetRect(r, -3, -3)] angle:90];
    [[[NSGradient alloc] initWithStartingColor:[self color:@"knob1"] endingColor:[self color:@"knob2"]]
        drawInBezierPath:[NSBezierPath bezierPathWithOvalInRect:r] relativeCenterPosition:NSMakePoint(-0.25, -0.4)];
    CGFloat cap = _knobR * 0.36;
    NSBezierPath *dish = [NSBezierPath bezierPathWithOvalInRect:NSInsetRect(r, cap, cap)];
    [[[NSGradient alloc] initWithStartingColor:[self color:@"knob2"] endingColor:[self color:@"knob1"]] drawInBezierPath:dish angle:90];
    [[[self color:@"key"] colorWithAlphaComponent:0.25] setStroke];
    dish.lineWidth = 0.8;
    [dish stroke];
    double a = degrees * M_PI / 180;
    NSBezierPath *mark = [NSBezierPath bezierPath];
    mark.lineWidth = _big ? 3 : 2;
    mark.lineCapStyle = NSRoundLineCapStyle;
    [mark moveToPoint:NSMakePoint(c.x + cos(a) * _knobR * 0.72, c.y + sin(a) * _knobR * 0.72)];
    [mark lineToPoint:NSMakePoint(c.x + cos(a) * _knobR * 0.92, c.y + sin(a) * _knobR * 0.92)];
    [[NSColor colorWithSRGBRed:0.78 green:0.18 blue:0.11 alpha:1] setStroke];   // sull'avorio, uguale nei due temi
    [mark stroke];
    if (_big) [self text:label x:c.x - 45 width:90 middle:c.y + _knobR + 22 font:[self narrow:13 bold:NO] color:[self color:@"ink"] align:NSTextAlignmentCenter];
}

- (void)drawKeyIcon:(NSString *)key center:(NSPoint)c color:(NSColor *)color
{
    NSBezierPath *p = [NSBezierPath bezierPath];
    if ([key isEqualToString:@"play"]) {
        if (self.active) {
            [p appendBezierPathWithRect:NSMakeRect(c.x - 6, c.y - 7, 4, 14)];
            [p appendBezierPathWithRect:NSMakeRect(c.x + 2, c.y - 7, 4, 14)];
        } else {
            [p moveToPoint:NSMakePoint(c.x - 5, c.y - 8)];
            [p lineToPoint:NSMakePoint(c.x + 8, c.y)];
            [p lineToPoint:NSMakePoint(c.x - 5, c.y + 8)];
            [p closePath];
        }
    } else if ([key isEqualToString:@"fav"]) {
        for (int i = 0; i < 10; i++) {
            double a = -M_PI_2 + i * M_PI / 5, r = i % 2 ? 3.6 : 8.6;
            NSPoint q = NSMakePoint(c.x + cos(a) * r, c.y + 0.5 + sin(a) * r);
            if (i) [p lineToPoint:q]; else [p moveToPoint:q];
        }
        [p closePath];
        if (!self.favorite) { p.lineWidth = 1.4; p.lineJoinStyle = NSRoundLineJoinStyle; [color setStroke]; [p stroke]; return; }
        color = [NSColor colorWithSRGBRed:0.79 green:0.47 blue:0.05 alpha:1];
    } else {
        CGFloat s = [key isEqualToString:@"next"] ? 1 : -1;
        [p moveToPoint:NSMakePoint(c.x - 5 * s, c.y - 6.5)];
        [p lineToPoint:NSMakePoint(c.x + 4 * s, c.y)];
        [p lineToPoint:NSMakePoint(c.x - 5 * s, c.y + 6.5)];
        [p closePath];
        [p appendBezierPathWithRect:NSMakeRect(s > 0 ? c.x + 4 : c.x - 6.4, c.y - 6.5, 2.4, 13)];
    }
    [color setFill];
    [p fill];
}

- (void)drawKeys
{
    NSRect first = _keyRects[0], last = _keyRects[_keys.count - 1];
    [[self color:@"edge"] setFill];
    CGFloat out = _big ? 2 : 4;
    [[NSBezierPath bezierPathWithRoundedRect:NSMakeRect(NSMinX(first) - out, NSMinY(first) - out + 1, NSMaxX(last) - NSMinX(first) + 2 * out, NSHeight(first) + 2 * out - 1)
                                     xRadius:4 yRadius:4] fill];
    NSGradient *ivory = [[NSGradient alloc] initWithColorsAndLocations:[self color:@"knob1"], 0.0, [self color:@"knob2"], 0.85, [self color:@"edge"], 1.0, nil];
    for (NSUInteger i = 0; i < _keys.count; i++) {
        NSString *key = _keys[i];
        BOOL down = [self down:key], on = [self enabled:key] || down;
        NSRect r = _keyRects[i];
        if (down) { r.origin.y += 3; r.size.height -= 3; }
        NSBezierPath *shape = [NSBezierPath bezierPathWithRoundedRect:r xRadius:3 yRadius:3];
        [ivory drawInBezierPath:shape angle:90];
        if (down) { [[NSColor colorWithSRGBRed:0 green:0 blue:0 alpha:0.12] setFill]; [shape fill]; }
        NSColor *c = [[self color:@"key"] colorWithAlphaComponent:on ? 1 : 0.38];
        NSPoint center = NSMakePoint(NSMidX(r), NSMidY(r) - 1);
        NSString *text = [key isEqualToString:@"follow"] ? @"Segui" : [key isEqualToString:@"lyrics"] ? @"Testo"
                       : self.seekMode && [key isEqualToString:@"prev"] ? @"−30" : self.seekMode && [key isEqualToString:@"next"] ? @"+30" : nil;
        if (text) [self text:text x:NSMinX(r) width:NSWidth(r) middle:center.y font:[self narrow:14 bold:NO] color:c align:NSTextAlignmentCenter];
        else [self drawKeyIcon:key center:center color:c];
    }
}

- (void)drawDial
{
    NSColor *line = [self color:@"line"], *ink = [self color:@"ink"], *soft = [self color:@"soft"];
    [self line:NSMakePoint(_dialX0 - 14, _dialY) to:NSMakePoint(_dialX1 + 14, _dialY) width:1 color:line];
    NSRange r = [self shown];
    NSUInteger ticks = MAX((NSUInteger)2, r.length);
    for (NSUInteger i = 0; i <= (ticks - 1) * 4; i++) {
        CGFloat x = _dialX0 + (_dialX1 - _dialX0) * i / ((ticks - 1) * 4);
        BOOL main = i % 4 == 0;
        [self line:NSMakePoint(x, _dialY) to:NSMakePoint(x, _dialY + (main ? 8 : 4)) width:main ? 1.5 : 1 color:main ? ink : line];
    }
    // ci sono altre stazioni oltre i bordi della scala
    if (_big && r.location > 0) [self text:@"‹" x:_dialX0 - 28 width:12 middle:_dialY - 1 font:[self narrow:16 bold:YES] color:soft align:NSTextAlignmentCenter];
    if (_big && NSMaxRange(r) < self.stations.count) [self text:@"›" x:_dialX1 + 16 width:12 middle:_dialY - 1 font:[self narrow:16 bold:YES] color:soft align:NSTextAlignmentCenter];
    if (_needle >= 0) {
        CGFloat x = _dialX0 + (_dialX1 - _dialX0) * _needle;
        [[self color:@"needle"] setFill];
        NSRectFill(NSMakeRect(x - 1.5, _dialY - 9, 3, _big ? 73 : 24));
    }
    if (!_big) return;
    NSUInteger chosen = _pending != NSNotFound ? _pending : self.current;
    CGFloat needle = _dialX0 + (_dialX1 - _dialX0) * _needle;
    for (int pass = 0; pass < 2; pass++) {   // prima gli sfondi (la lancetta passa dietro ai nomi), poi i nomi
        for (NSUInteger i = 0; i < r.length; i++) {
            BOOL on = r.location + i == chosen;
            NSString *name = [RTRadioDial shortName:self.stations[r.location + i]];
            NSFont *font = [self narrow:on ? 14.5 : 13 bold:on];
            NSRect n = [self placedName:i in:r];
            if (on) n = NSInsetRect(n, -10, 0);
            if (pass == 1) {
                [self text:name x:NSMinX(n) width:NSWidth(n) middle:NSMidY(n) font:font color:on ? ink : soft align:NSTextAlignmentCenter];
                continue;
            }
            CGFloat half = MIN(NSWidth(n), [self width:name font:font]) / 2 + 3;
            if (_needle < 0 || fabs(needle - NSMidX(n)) >= half + 1.5) continue;
            // copre la lancetta per intero, anche quando il nome ne tocca solo il bordo
            CGFloat left = MIN(NSMidX(n) - half, needle - 2), right = MAX(NSMidX(n) + half, needle + 2);
            [[self color:@"glass"] setFill];
            NSRectFill(NSMakeRect(left, NSMinY(n), right - left, NSHeight(n)));
        }
    }
}

- (void)drawScale
{
    NSColor *line = [self color:@"line"], *soft = [self color:@"soft"];
    CGFloat y = NSMaxY(_scaleRect) - 4, x = NSMinX(_scaleRect), w = NSWidth(_scaleRect);
    [self line:NSMakePoint(x, y) to:NSMakePoint(x + w, y) width:1 color:line];
    for (int i = 0; i <= 4; i++) [self line:NSMakePoint(x + w * i / 4, y - 5) to:NSMakePoint(x + w * i / 4, y) width:1 color:line];
    double at = [_drag isEqualToString:@"scale"] ? _dragValue : self.scaleAt;
    NSBezierPath *mark = [NSBezierPath bezierPath];
    CGFloat mx = x + w * MIN(1, MAX(0, at));
    [mark moveToPoint:NSMakePoint(mx, y)];
    [mark lineToPoint:NSMakePoint(mx - 5, y - 10)];
    [mark lineToPoint:NSMakePoint(mx + 5, y - 10)];
    [mark closePath];
    [[self color:@"needle"] setFill];
    [mark fill];
    NSFont *f = [self narrow:12.5 bold:NO];
    [self text:self.scaleStart x:x - 48 width:42 middle:y - 3 font:f color:soft align:NSTextAlignmentRight];
    [self text:self.scaleEnd x:x + w + 6 width:42 middle:y - 3 font:f color:soft align:NSTextAlignmentLeft];
}

- (BOOL (^)(NSString *))fits:(CGFloat)w font:(NSFont *)font
{
    return ^BOOL(NSString *s) {
        CTLineRef line = CTLineCreateWithAttributedString((__bridge CFAttributedStringRef)[[NSAttributedString alloc] initWithString:s
            attributes:@{ (__bridge id)kCTFontAttributeName: font }]);
        double width = CTLineGetTypographicBounds(line, NULL, NULL, NULL);
        CFRelease(line);
        return width <= w;
    };
}

- (NSString *)fitArtist:(CGFloat)w font:(NSFont *)font { return [RTRadioDial fitLine:self.artist fits:[self fits:w font:font]]; }

- (void)drawPlate
{
    NSColor *ink = [self color:@"ink"], *soft = [self color:@"soft"];
    CGFloat x = NSMinX(_plate) + (_big ? 16 : 10), w = NSWidth(_plate) - (_big ? 32 : 20);
    if (_big) {
        // "Radio 105 · FM 96.1 · Tutto Esaurito": il nome in evidenza, il resto sulla riga sotto
        NSRange dot = [self.station rangeOfString:@" · "];
        NSString *name = dot.location == NSNotFound ? self.station : [self.station substringToIndex:dot.location];
        NSString *rest = dot.location == NSNotFound ? @"" : [self.station substringFromIndex:NSMaxRange(dot)];
        CGFloat y = NSMidY(_plate) - 65;
        [self text:self.title x:x width:w middle:y + 27 font:[self narrow:25 bold:YES] color:ink align:NSTextAlignmentLeft];
        [self text:[self fitArtist:w font:[NSFont systemFontOfSize:16]] x:x width:w middle:y + 54 font:[NSFont systemFontOfSize:16] color:ink align:NSTextAlignmentLeft];
        [self text:name x:x width:w middle:y + 86 font:[NSFont systemFontOfSize:13.5 weight:NSFontWeightSemibold] color:ink align:NSTextAlignmentLeft];
        [self text:[RTRadioDial fitStation:rest fits:[self fits:w font:[NSFont systemFontOfSize:13]]] x:x width:w middle:y + 106 font:[NSFont systemFontOfSize:13] color:soft align:NSTextAlignmentLeft];
    } else {
        CGFloat y = NSMinY(_plate);
        [self text:self.title x:x width:w middle:y + 17 font:[self narrow:19 bold:YES] color:ink align:NSTextAlignmentLeft];
        [self text:[self fitArtist:w font:[NSFont systemFontOfSize:12.5]] x:x width:w middle:y + 37 font:[NSFont systemFontOfSize:12.5] color:ink align:NSTextAlignmentLeft];
        [self text:[RTRadioDial fitStation:self.station fits:[self fits:w font:[NSFont systemFontOfSize:11.5]]] x:x width:w middle:y + 54 font:[NSFont systemFontOfSize:11.5] color:soft align:NSTextAlignmentLeft];
    }
}

- (void)drawCover
{
    [[self color:@"knob1"] setFill];
    NSRectFill(_cover);
    NSSize s = self.artwork.size;
    if (self.artwork && s.width > 0 && s.height > 0) {
        CGFloat k = MIN(NSWidth(_cover) / s.width, NSHeight(_cover) / s.height);
        NSRect r = NSMakeRect(NSMidX(_cover) - s.width * k / 2, NSMidY(_cover) - s.height * k / 2, s.width * k, s.height * k);
        [self.artwork drawInRect:r fromRect:NSZeroRect operation:NSCompositingOperationSourceOver fraction:1 respectFlipped:YES
                           hints:@{ NSImageHintInterpolation: @(NSImageInterpolationHigh) }];
    }
    [self frame:NSInsetRect(_cover, -1.25, -1.25) radius:1 width:2.5 color:[self color:@"gold"]];
}

- (void)drawRect:(NSRect)dirty
{
    NSString *key = [NSString stringWithFormat:@"%@ %d", NSStringFromSize(self.bounds.size), self.dark];
    if (![key isEqualToString:_backdropKey]) {
        __weak typeof(self) weakSelf = self;
        CGFloat scale = _scale;
        _backdrop = [NSImage imageWithSize:self.bounds.size flipped:YES drawingHandler:^BOOL(NSRect rect) {
            NSAffineTransform *t = [NSAffineTransform transform];
            [t scaleBy:scale];
            [t concat];
            [weakSelf drawBackdrop];
            return YES;
        }];
        _backdropKey = key;
    }
    [_backdrop drawInRect:self.bounds fromRect:NSZeroRect operation:NSCompositingOperationSourceOver fraction:1 respectFlipped:YES hints:nil];

    [NSGraphicsContext saveGraphicsState];
    NSAffineTransform *t = [NSAffineTransform transform];
    [t scaleBy:_scale];
    [t concat];
    [self drawCover];
    [self drawPlate];
    if ([self dialVisible]) [self drawDial];
    if ([self scaleVisible]) [self drawScale];
    [self drawKnob:_volumeKnob angle:135 + 2.7 * self.volume ring:self.volume / 100.0 label:[NSString stringWithFormat:@"Volume %ld%%", (long)self.volume]];
    if (_big) {
        [self drawKnob:_stationKnob angle:_needle >= 0 ? 135 + 270 * _needle : 135 ring:-1 label:@"Stazioni"];
        BOOL update = self.updateTitle.length > 0;
        [self text:update ? self.updateTitle : self.version x:NSMinX(_updateRect) width:NSWidth(_updateRect) middle:NSMidY(_updateRect)
              font:update ? [self narrow:14 bold:YES] : [NSFont systemFontOfSize:10.5] color:[self color:@"badge"] align:NSTextAlignmentRight];
    }
    [self drawKeys];
    [NSGraphicsContext restoreGraphicsState];
}

#pragma mark - VoiceOver

- (BOOL)isAccessibilityElement { return NO; }

- (NSArray *)accessibilityChildren
{
    NSMutableArray *out = [NSMutableArray array];
    __weak typeof(self) weakSelf = self;
    RTRadioElement *(^add)(NSString *, NSAccessibilityRole, NSRect) = ^(NSString *label, NSAccessibilityRole role, NSRect r) {
        RTRadioElement *e = [RTRadioElement new];
        e.accessibilityParent = self;
        e.accessibilityRole = role;
        e.accessibilityLabel = label;
        e.accessibilityFrame = [self.window convertRectToScreen:[self convertRect:[self real:r] toView:nil]];
        [out addObject:e];
        return e;
    };
    NSString *now = [self view:self stringForToolTip:0 point:NSMakePoint(NSMidX(_plate) * _scale, (NSMinY(_plate) + 4) * _scale) userData:NULL];
    add(now, NSAccessibilityStaticTextRole, _plate).accessibilityValue = now;
    for (NSUInteger i = 0; i < _keys.count; i++) {
        NSString *key = _keys[i];
        RTRadioElement *e = add([self describe:key], NSAccessibilityButtonRole, _keyRects[i]);
        e.accessibilityEnabled = [self enabled:key];
        e.press = ^{ if ([weakSelf enabled:key]) [weakSelf.delegate radioPressed:key]; };
    }
    RTRadioElement *volume = add(@"Volume", NSAccessibilitySliderRole, [self knobRect:_volumeKnob]);
    volume.accessibilityValue = @(self.volume);
    volume.step = ^(NSInteger d) { typeof(self) me = weakSelf; [me changeVolume:me.volume + 5 * d]; };
    if (_big && self.stations.count) {
        RTRadioElement *dial = add(@"Stazioni", NSAccessibilitySliderRole, [self dialRect]);
        dial.accessibilityValue = self.current != NSNotFound ? self.stations[self.current] : @"nessuna";
        dial.step = ^(NSInteger d) { [weakSelf step:d]; [weakSelf commitStation]; };
    }
    if (_big && [self enabled:@"update"]) {
        add(self.updateTitle, NSAccessibilityButtonRole, _updateRect).press = ^{ [weakSelf.delegate radioPressed:@"update"]; };
    }
    return out;
}

@end
