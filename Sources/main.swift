// Снегопад — предновогодний снег поверх всех окон macOS.
// Снег падает сверху, ложится сугробами на верхние края открытых окон
// и время от времени ссыпается вниз (на окна ниже или за край экрана).

import Cocoa
import QuartzCore
import ServiceManagement

// MARK: - Локализация (основной язык — английский)

enum Lang: String, CaseIterable {
    case en, ru, be, uk
    var nativeName: String {
        switch self {
        case .en: return "English"
        case .ru: return "Русский"
        case .be: return "Беларуская"
        case .uk: return "Українська"
        }
    }
}

var currentLang: Lang = Lang(rawValue: UserDefaults.standard.string(forKey: "lang") ?? "en") ?? .en

// ключ = английский текст; порядок переводов: ru, be, uk
let translations: [String: [Lang: String]] = [
    "Until New Year": [.ru: "До Нового года", .be: "Да Новага года", .uk: "До Нового року"],
    "Weather mode (rain above +2 °C)": [.ru: "Режим погоды (дождь выше +2 °C)", .be: "Рэжым надвор'я (дождж вышэй за +2 °C)", .uk: "Режим погоди (дощ вище +2 °C)"],
    "City…": [.ru: "Город…", .be: "Горад…", .uk: "Місто…"],
    "Enter your city": [.ru: "Введите ваш город", .be: "Увядзіце ваш горад", .uk: "Введіть ваше місто"],
    "Only used to ask a weather service (Open-Meteo) for the temperature: rain above +2 °C, snow otherwise.": [
        .ru: "Используется только для запроса температуры у сервиса погоды (Open-Meteo): выше +2 °C — дождь, иначе снег.",
        .be: "Выкарыстоўваецца толькі для запыту тэмпературы ў сэрвісу надвор'я (Open-Meteo): вышэй за +2 °C — дождж, іначай снег.",
        .uk: "Використовується лише для запиту температури в сервісу погоди (Open-Meteo): вище +2 °C — дощ, інакше сніг."],
    "Cancel": [.ru: "Отмена", .be: "Скасаваць", .uk: "Скасувати"],
    "City not found": [.ru: "Город не найден", .be: "Горад не знойдзены", .uk: "Місто не знайдено"],
    "Weather: set your city": [.ru: "Погода: укажите город", .be: "Надвор'е: пакажыце горад", .uk: "Погода: вкажіть місто"],
    "Checking weather…": [.ru: "Проверяю погоду…", .be: "Правяраю надвор'е…", .uk: "Перевіряю погоду…"],
    "No weather data": [.ru: "Нет данных о погоде", .be: "Няма даных пра надвор'е", .uk: "Немає даних про погоду"],
    "rain": [.ru: "дождь", .be: "дождж", .uk: "дощ"],
    "snow": [.ru: "снег", .be: "снег", .uk: "сніг"],
    "Light snowfall": [.ru: "Лёгкий снегопад", .be: "Лёгкі снегапад", .uk: "Легкий снігопад"],
    "Normal snowfall": [.ru: "Обычный снегопад", .be: "Звычайны снегапад", .uk: "Звичайний снігопад"],
    "Heavy snowfall": [.ru: "Сильный снегопад", .be: "Моцны снегапад", .uk: "Сильний снігопад"],
    "Blizzard": [.ru: "Метель", .be: "Завея", .uk: "Завірюха"],
    "🎄 Happy New Year!": [.ru: "🎄 С наступающим!", .be: "🎄 З надыходзячым!", .uk: "🎄 З наступаючим!"],
    "Happy New Year!": [.ru: "С наступающим Новым годом!", .be: "З надыходзячым Новым годам!", .uk: "З наступаючим Новим роком!"],
    "Snow drifts on windows": [.ru: "Сугробы на окнах", .be: "Гурбы на вокнах", .uk: "Кучугури на вікнах"],
    "Shake snow off windows": [.ru: "Стряхнуть снег с окон", .be: "Страсці снег з вокнаў", .uk: "Струсити сніг з вікон"],
    "Pause": [.ru: "Пауза", .be: "Паўза", .uk: "Пауза"],
    "Resume": [.ru: "Продолжить", .be: "Працягнуць", .uk: "Продовжити"],
    "Launch at login": [.ru: "Запускать при входе", .be: "Запускаць пры ўваходзе", .uk: "Запускати при вході"],
    "Language": [.ru: "Язык", .be: "Мова", .uk: "Мова"],
    "Quit": [.ru: "Выход", .be: "Выйсці", .uk: "Вийти"],
    "Couldn't change launch at login": [.ru: "Не удалось изменить автозапуск", .be: "Не ўдалося змяніць аўтазапуск", .uk: "Не вдалося змінити автозапуск"],
    "Move the app to Applications and add it manually: System Settings → General → Login Items.": [
        .ru: "Переложите приложение в «Программы» и добавьте вручную: Системные настройки → Основные → Объекты входа.",
        .be: "Перакладзіце праграму ў «Праграмы» і дадайце ўручную: Сістэмныя налады → Агульныя → Аб'екты ўваходу.",
        .uk: "Перемістіть застосунок у «Програми» та додайте вручну: Системні параметри → Загальні → Елементи входу."],
]

/// Units for the countdown: days, hours, minutes
let unitNames: [Lang: [String]] = [
    .en: ["d", "h", "min"], .ru: ["дн.", "ч", "мин"], .be: ["дз.", "гадз.", "хв"], .uk: ["дн.", "год.", "хв"]]

/// "Until New Year: 20 d 4 h 12 min" (to the next 1 January 00:00, local time)
func countdownText(now: Date = Date()) -> String {
    let cal = Calendar.current
    let year = cal.component(.year, from: now) + 1
    let target = cal.date(from: DateComponents(year: year, month: 1, day: 1)) ?? now
    let mins = max(0, Int(target.timeIntervalSince(now) / 60))
    let u = unitNames[currentLang] ?? unitNames[.en]!
    return "\(L("Until New Year")) \(year): \(mins / 1440) \(u[0]) \((mins / 60) % 24) \(u[1]) \(mins % 60) \(u[2])"
}

func L(_ s: String) -> String { translations[s]?[currentLang] ?? s }

// MARK: - Константы

let bucketW: CGFloat = 3          // ширина «столбика» сугроба, px
let maxPileH: CGFloat = 13        // высота, после которой сугроб начинает сползать
let repose: CGFloat = 1.6         // макс. перепад высот соседних столбиков (угол естественного откоса)
let lumpVolume: CGFloat = 30      // «объём» одного комка снега при обвале
let maxFlakes = 1800

typealias WID = CGWindowID

enum Intensity: Int, CaseIterable {
    case light, normal, heavy, blizzard

    var title: String {
        switch self {
        case .light: return L("Light snowfall")
        case .normal: return L("Normal snowfall")
        case .heavy: return L("Heavy snowfall")
        case .blizzard: return L("Blizzard")
        }
    }
    /// Снежинок в секунду на каждые 1000 px ширины экрана
    var rate: CGFloat {
        switch self {
        case .light: return 8
        case .normal: return 20
        case .heavy: return 45
        case .blizzard: return 100
        }
    }
    /// Амплитуда ветра, px/s
    var wind: CGFloat {
        switch self {
        case .light: return 10
        case .normal: return 18
        case .heavy: return 30
        case .blizzard: return 85
        }
    }
}

// MARK: - Модель

struct Flake {
    var x: CGFloat, y: CGFloat
    var vx: CGFloat, vy: CGFloat
    var size: CGFloat
    var alpha: CGFloat
    var phase: CGFloat
    var swayAmp: CGFloat
    var swayFreq: CGFloat
    var z: CGFloat
    var lump: Bool
    var ignoreID: WID
    var volume: CGFloat
    var rain: Bool = false
}

struct WinInfo {
    let id: WID
    let rect: CGRect      // координаты Cocoa (начало внизу слева, главный экран)
}

struct Platform {
    let id: WID
    let y: CGFloat
    let x0: CGFloat
    let x1: CGFloat
}

struct Slide {
    var center: Int
    var half: Int
    var ticks: Int
    var acc: CGFloat = 0
    var lumpVol: CGFloat
}

final class Pile {
    var h: [CGFloat]
    var rect: CGRect
    var slides: [Slide] = []
    var edgeL: CGFloat = 0
    var edgeR: CGFloat = 0
    var moveAccum: CGFloat = 0
    var shakeCooldown: CFTimeInterval = 0
    var lastSeen: CFTimeInterval
    var visible = true

    init(rect: CGRect, now: CFTimeInterval) {
        self.rect = rect
        self.h = [CGFloat](repeating: 0, count: Pile.count(for: rect.width))
        self.lastSeen = now
    }

    static func count(for width: CGFloat) -> Int { max(1, Int(ceil(width / bucketW))) }

    static func taper(_ d: CGFloat) -> CGFloat {
        let t = min(1, max(0, d / 16))
        return t * t * (3 - 2 * t)
    }

    func resize(to newRect: CGRect) {
        rect = newRect
        let n = Pile.count(for: newRect.width)
        if n > h.count { h += [CGFloat](repeating: 0, count: n - h.count) }
        else if n < h.count { h.removeLast(h.count - n) }
    }

    /// Высота сугроба над верхним краем окна в глобальной точке x
    func height(at gx: CGFloat) -> CGFloat {
        let lx = gx - rect.minX
        guard lx >= 0, lx < rect.width, !h.isEmpty else { return 0 }
        let i = min(h.count - 1, Int(lx / bucketW))
        return h[i] * Pile.taper(min(lx, rect.width - lx))
    }

    func add(volume: CGFloat, atGlobalX gx: CGFloat, radius: Int) {
        let n = h.count
        let c = Int((gx - rect.minX) / bucketW)
        var total: CGFloat = 0
        for k in -radius...radius { total += CGFloat(radius + 1 - abs(k)) }
        for k in -radius...radius {
            let i = c + k
            if i < 0 || i >= n { continue }
            h[i] += (volume / bucketW) * CGFloat(radius + 1 - abs(k)) / total
        }
    }
}

// MARK: - Картинка снежинки

func makeFlakeImage() -> CGImage {
    let s = 64
    let cs = CGColorSpaceCreateDeviceRGB()
    let ctx = CGContext(data: nil, width: s, height: s, bitsPerComponent: 8, bytesPerRow: 0,
                        space: cs, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let c = CGPoint(x: 32, y: 32)
    // лёгкий голубоватый ореол, чтобы снег был виден и на белых окнах
    let halo = CGGradient(colorsSpace: cs, colors: [
        CGColor(red: 0.55, green: 0.70, blue: 0.95, alpha: 0.30),
        CGColor(red: 0.55, green: 0.70, blue: 0.95, alpha: 0.0)] as CFArray, locations: [0, 1])!
    ctx.drawRadialGradient(halo, startCenter: c, startRadius: 0, endCenter: c, endRadius: 32, options: [])
    let core = CGGradient(colorsSpace: cs, colors: [
        CGColor(red: 1, green: 1, blue: 1, alpha: 1),
        CGColor(red: 1, green: 1, blue: 1, alpha: 0.95),
        CGColor(red: 1, green: 1, blue: 1, alpha: 0.0)] as CFArray, locations: [0, 0.65, 1])!
    ctx.drawRadialGradient(core, startCenter: c, startRadius: 0, endCenter: c, endRadius: 21, options: [])
    return ctx.makeImage()!
}

/// Капля дождя: тонкая полоска, прозрачная сверху и светлая снизу (по направлению падения)
func makeRainImage() -> CGImage {
    let w = 4, h = 64
    let cs = CGColorSpaceCreateDeviceRGB()
    let ctx = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
                        space: cs, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let grad = CGGradient(colorsSpace: cs, colors: [
        CGColor(red: 0.78, green: 0.88, blue: 1.0, alpha: 0.0),
        CGColor(red: 0.78, green: 0.88, blue: 1.0, alpha: 0.9)] as CFArray, locations: [0, 1])!
    for (col, f) in [(0, 0.35), (1, 1.0), (2, 1.0), (3, 0.35)] as [(Int, CGFloat)] {
        ctx.saveGState()
        ctx.clip(to: CGRect(x: col, y: 0, width: 1, height: h))
        ctx.setAlpha(f)
        ctx.drawLinearGradient(grad, start: CGPoint(x: 0, y: h), end: CGPoint(x: 0, y: 0), options: [])
        ctx.restoreGState()
    }
    return ctx.makeImage()!
}

// MARK: - Окно-оверлей на один экран

final class Overlay {
    let screen: NSScreen
    let frame: CGRect
    let window: NSWindow
    let root: CALayer
    let pileContainer = CALayer()
    let flakeContainer = CALayer()
    var flakeLayers: [CALayer] = []
    var pileLayers: [WID: CAShapeLayer] = [:]
    var layerIsRain: [Bool] = []
    let image: CGImage
    let rainImage: CGImage
    let scale: CGFloat

    init(screen: NSScreen, image: CGImage, rainImage: CGImage) {
        self.screen = screen
        self.frame = screen.frame
        self.image = image
        self.rainImage = rainImage
        self.scale = screen.backingScaleFactor

        window = NSWindow(contentRect: screen.frame, styleMask: .borderless, backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        window.ignoresMouseEvents = true
        window.level = .screenSaver
        window.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
        window.isReleasedWhenClosed = false
        window.setFrame(screen.frame, display: false)

        let v = NSView(frame: CGRect(origin: .zero, size: screen.frame.size))
        v.wantsLayer = true
        window.contentView = v
        root = v.layer!
        root.backgroundColor = .clear
        root.masksToBounds = true

        pileContainer.frame = root.bounds
        flakeContainer.frame = root.bounds
        root.addSublayer(pileContainer)
        root.addSublayer(flakeContainer)
        window.orderFrontRegardless()
    }

    func close() {
        window.orderOut(nil)
        window.close()
    }

    func render(flakes: [Flake]) {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        while flakeLayers.count < flakes.count {
            let l = CALayer()
            l.contents = image
            l.contentsScale = scale
            l.isHidden = true
            flakeContainer.addSublayer(l)
            flakeLayers.append(l)
            layerIsRain.append(false)
        }
        let f = frame
        for i in 0..<flakes.count {
            let fl = flakes[i]
            let l = flakeLayers[i]
            let lx = fl.x - f.minX, ly = fl.y - f.minY
            if lx < -20 || lx > f.width + 20 || ly < -20 || ly > f.height + 20 {
                if !l.isHidden { l.isHidden = true }
                continue
            }
            if l.isHidden { l.isHidden = false }
            if fl.rain != layerIsRain[i] {
                layerIsRain[i] = fl.rain
                l.contents = fl.rain ? rainImage : image
                if !fl.rain { l.setAffineTransform(.identity) }
            }
            if fl.rain {
                // капля — тонкая полоска вдоль вектора скорости
                let w = 1.2 + fl.z * 1.1
                if l.bounds.width != w || l.bounds.height != fl.size { l.bounds = CGRect(x: 0, y: 0, width: w, height: fl.size) }
                l.setAffineTransform(CGAffineTransform(rotationAngle: atan2(fl.vx, -fl.vy)))
            } else {
                let s = fl.size * 1.7
                if l.bounds.width != s || l.bounds.height != s { l.bounds = CGRect(x: 0, y: 0, width: s, height: s) }
            }
            l.position = CGPoint(x: lx, y: ly)
            l.opacity = Float(fl.alpha)
        }
        if flakeLayers.count > flakes.count {
            for i in flakes.count..<flakeLayers.count where !flakeLayers[i].isHidden {
                flakeLayers[i].isHidden = true
            }
        }
        CATransaction.commit()
    }

    func updatePiles(wins: [WinInfo], piles: [WID: Pile]) {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        var seen = Set<WID>()
        let f = frame
        for (z, w) in wins.enumerated() {
            guard let pile = piles[w.id] else { continue }
            if !w.rect.insetBy(dx: -20, dy: -30).intersects(f) { continue }
            let path = buildPath(win: w, z: z, pile: pile, wins: wins)
            guard let path = path else { continue }
            seen.insert(w.id)
            let layer: CAShapeLayer
            if let l = pileLayers[w.id] { layer = l } else {
                layer = CAShapeLayer()
                layer.frame = CGRect(origin: .zero, size: f.size)
                layer.fillColor = CGColor(red: 0.97, green: 0.985, blue: 1.0, alpha: 1)
                layer.strokeColor = CGColor(red: 0.97, green: 0.985, blue: 1.0, alpha: 1)
                layer.lineWidth = 1.6
                layer.lineJoin = .round
                layer.shadowColor = CGColor(gray: 0, alpha: 1)
                layer.shadowOpacity = 0.35
                layer.shadowRadius = 3
                layer.shadowOffset = CGSize(width: 0, height: -1)
                pileContainer.addSublayer(layer)
                pileLayers[w.id] = layer
            }
            layer.path = path
            layer.shadowPath = path
        }
        for (id, l) in pileLayers where !seen.contains(id) {
            l.removeFromSuperlayer()
            pileLayers[id] = nil
        }
        CATransaction.commit()
    }

    private func buildPath(win w: WinInfo, z: Int, pile: Pile, wins: [WinInfo]) -> CGPath? {
        let n = pile.h.count
        let f = frame
        let ox = w.rect.minX - f.minX
        let baseY = w.rect.maxY - f.minY - 0.5
        let yTest = w.rect.maxY + 1.5
        // окна спереди, перекрывающие этот уровень — под ними сугроб не рисуем
        var cover: [CGRect] = []
        for j in 0..<z where wins[j].rect.minY < yTest && wins[j].rect.maxY > yTest { cover.append(wins[j].rect) }

        var hs = [CGFloat](repeating: 0, count: n)
        for i in 0..<n {
            let a = pile.h[max(0, i - 1)], b = pile.h[i], c = pile.h[min(n - 1, i + 1)]
            let dl = CGFloat(i) * bucketW + bucketW / 2
            hs[i] = (a + 2 * b + c) / 4 * Pile.taper(min(dl, w.rect.width - dl))
        }
        func vis(_ i: Int) -> Bool {
            if hs[i] < 0.3 { return false }
            let gx = w.rect.minX + (CGFloat(i) + 0.5) * bucketW
            for r in cover where gx >= r.minX && gx <= r.maxX { return false }
            return true
        }

        let path = CGMutablePath()
        var any = false
        var i = 0
        while i < n {
            if !vis(i) { i += 1; continue }
            var j = i
            while j + 1 < n && vis(j + 1) { j += 1 }
            let x0 = ox + CGFloat(i) * bucketW
            let x1 = ox + CGFloat(j + 1) * bucketW
            path.move(to: CGPoint(x: x0, y: baseY))
            for k in i...j { path.addLine(to: CGPoint(x: ox + (CGFloat(k) + 0.5) * bucketW, y: baseY + hs[k])) }
            path.addLine(to: CGPoint(x: x1, y: baseY))
            path.closeSubpath()
            any = true
            i = j + 1
        }
        return any ? path : nil
    }
}

// MARK: - Симуляция

final class Snowfall: NSObject {
    var overlays: [Overlay] = []
    var flakes: [Flake] = []
    var piles: [WID: Pile] = [:]
    var wins: [WinInfo] = []
    var platforms: [Platform] = []
    let image = makeFlakeImage()
    let rainImage = makeRainImage()
    let weather = WeatherController()
    var precipRain = false

    var intensity: Intensity
    var accumulate: Bool
    var running = false

    var timer: Timer?
    var lastTime: CFTimeInterval = 0
    var time: CFTimeInterval = 0
    var tickAcc: CFTimeInterval = 0
    var spawnAcc: Double = 0
    let debug = ProcessInfo.processInfo.environment["SNOW_DEBUG"] != nil
    var lastDebug: CFTimeInterval = 0

    override init() {
        let d = UserDefaults.standard
        intensity = Intensity(rawValue: d.object(forKey: "intensity") as? Int ?? 1) ?? .normal
        accumulate = d.object(forKey: "accumulate") as? Bool ?? true
        super.init()
        flakes.reserveCapacity(maxFlakes + 500)
        weather.onChange = { [weak self] in self?.applyPrecip() }
        NotificationCenter.default.addObserver(self, selector: #selector(screensChanged),
                                               name: NSApplication.didChangeScreenParametersNotification, object: nil)
    }

    var totalWidth: CGFloat { overlays.reduce(0) { $0 + $1.frame.width } }

    // Запуск / пауза

    func start() {
        guard !running else { return }
        running = true
        rebuildOverlays()
        if flakes.isEmpty { prefill() }
        weather.start()
        lastTime = CACurrentMediaTime()
        let t = Timer(timeInterval: 1.0 / 60.0, repeats: true) { [weak self] _ in self?.frame() }
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    func stop() {
        running = false
        timer?.invalidate(); timer = nil
        weather.stop()
        overlays.forEach { $0.close() }
        overlays = []
    }

    @objc func screensChanged() {
        if running { rebuildOverlays() }
    }

    func rebuildOverlays() {
        overlays.forEach { $0.close() }
        overlays = NSScreen.screens.map { Overlay(screen: $0, image: image, rainImage: rainImage) }
    }

    func prefill() {
        // капли падают быстро: их нужно больше, но «в воздухе» они живут ~1,5 с вместо ~9 с
        let n = min(1200, Int(intensity.rate * (precipRain ? 6 : 1) * totalWidth / 1000 * (precipRain ? 1.5 : 9)))
        for _ in 0..<n { spawnFlake(prefill: true) }
    }

    /// Погода изменилась: переключаем снег ↔ дождь
    func applyPrecip() {
        let rain = weather.isRain
        if rain != precipRain {
            precipRain = rain
            flakes.removeAll(keepingCapacity: true)
            if running { prefill() }
        }
    }

    func clearSnow() {
        for p in piles.values {
            p.slides = [Slide(center: p.h.count / 2, half: p.h.count, ticks: 14, lumpVol: lumpVolume * 4)]
        }
    }

    // Кадр

    func frame() {
        let now = CACurrentMediaTime()
        let dt = min(now - lastTime, 0.05)
        lastTime = now
        time += dt
        simulateFlakes(CGFloat(dt))
        tickAcc += dt
        if tickAcc >= 1.0 / 30.0 {
            tickAcc = 0
            pollWindows(now: now)
            updatePiles(now: now)
            for o in overlays { o.updatePiles(wins: wins, piles: piles) }
        }
        for o in overlays { o.render(flakes: flakes) }
        if debug && now - lastDebug > 3 {
            lastDebug = now
            let vol = piles.values.reduce(0) { $0 + $1.h.reduce(0, +) * bucketW }
            let mx = piles.values.map { $0.h.max() ?? 0 }.max() ?? 0
            let lumps = flakes.filter { $0.lump }.count
            FileHandle.standardError.write("flakes=\(flakes.count) lumps=\(lumps) wins=\(wins.count) platforms=\(platforms.count) pileVol=\(Int(vol)) maxH=\(String(format: "%.1f", mx)) slides=\(piles.values.reduce(0) { $0 + $1.slides.count })\n".data(using: .utf8)!)
        }
    }

    func currentWind() -> CGFloat {
        intensity.wind * CGFloat(0.6 * sin(time * 0.23) + 0.4 * sin(time * 0.61 + 1.3))
    }

    func spawnFlake(prefill: Bool) {
        guard !overlays.isEmpty else { return }
        var r = CGFloat.random(in: 0..<totalWidth)
        var fr = overlays[0].frame
        for o in overlays {
            if r < o.frame.width { fr = o.frame; break }
            r -= o.frame.width
        }
        let z = CGFloat.random(in: 0...1)
        if precipRain {
            flakes.append(Flake(
                x: CGFloat.random(in: (fr.minX - 80)...(fr.maxX + 80)),
                y: prefill ? CGFloat.random(in: fr.minY...fr.maxY) : fr.maxY + 24,
                vx: 0, vy: -(520 + 380 * z),
                size: 8 + 14 * z, alpha: 0.30 + 0.35 * z,
                phase: 0, swayAmp: 0, swayFreq: 0,
                z: z, lump: false, ignoreID: 0, volume: 0, rain: true))
            return
        }
        let size = 1.4 + 4.2 * z * z
        flakes.append(Flake(
            x: CGFloat.random(in: (fr.minX - 60)...(fr.maxX + 60)),
            y: prefill ? CGFloat.random(in: fr.minY...fr.maxY) : fr.maxY + 8,
            vx: 0, vy: -(45 + 120 * z),
            size: size, alpha: 0.5 + 0.5 * z,
            phase: CGFloat.random(in: 0...(2 * .pi)),
            swayAmp: CGFloat.random(in: 4...16), swayFreq: CGFloat.random(in: 0.6...1.8),
            z: z, lump: false, ignoreID: 0, volume: 0.4 * size * size))
    }

    func spawnLump(x: CGFloat, y: CGFloat, vx: CGFloat, vy: CGFloat, volume: CGFloat, ignore: WID) {
        guard flakes.count < maxFlakes + 400 else { return }
        let size = min(sqrt(volume) * 0.95, 9)
        flakes.append(Flake(x: x, y: y, vx: vx, vy: vy, size: size, alpha: 1, phase: 0,
                            swayAmp: 0, swayFreq: 0, z: 1, lump: true, ignoreID: ignore, volume: volume))
    }

    func simulateFlakes(_ dt: CGFloat) {
        guard !overlays.isEmpty else { return }
        // новые снежинки
        spawnAcc += Double(intensity.rate * (precipRain ? 6 : 1) * totalWidth / 1000) * Double(dt)
        while spawnAcc >= 1 {
            spawnAcc -= 1
            if flakes.count < maxFlakes { spawnFlake(prefill: false) }
        }

        let wind = currentWind()
        let minY = overlays.map { $0.frame.minY }.min()! - 30
        let minX = overlays.map { $0.frame.minX }.min()! - 80
        let maxX = overlays.map { $0.frame.maxX }.max()! + 80

        var i = 0
        while i < flakes.count {
            var f = flakes[i]
            let prevY = f.y
            if f.lump {
                f.vy = max(f.vy - 1000 * dt, -1100)
                f.vx *= (1 - 0.6 * dt)
            } else if f.rain {
                f.vx += (wind * 2.5 - f.vx) * min(1, dt * 3)   // дождь слегка косой
            } else {
                f.phase += f.swayFreq * dt
                let target = wind * (0.4 + 0.8 * f.z) + sin(f.phase) * f.swayAmp
                f.vx += (target - f.vx) * min(1, dt * 2)
            }
            f.x += f.vx * dt
            f.y += f.vy * dt

            var remove = false
            if f.ignoreID != 0 {
                if let p = piles[f.ignoreID], f.y < p.rect.maxY - 30 { f.ignoreID = 0 }
                else if piles[f.ignoreID] == nil { f.ignoreID = 0 }
            }

            // посадка на сугроб/верхний край окна
            if f.y < prevY {
                var bestSurf = -CGFloat.infinity
                var bestPile: Pile?
                for p in platforms {
                    if f.x < p.x0 || f.x > p.x1 || p.id == f.ignoreID { continue }
                    if prevY < p.y || f.y >= p.y + 24 { continue }
                    guard let pile = piles[p.id] else { continue }
                    let surf = p.y + pile.height(at: f.x)
                    if prevY >= surf && f.y < surf && surf > bestSurf { bestSurf = surf; bestPile = pile }
                }
                if let pile = bestPile {
                    if accumulate && !f.rain {
                        let r = f.lump ? 3 + Int(sqrt(f.volume) / 2) : 3
                        pile.add(volume: f.volume, atGlobalX: f.x, radius: r)
                    }
                    remove = true
                }
            }

            if f.y < minY { remove = true }
            if f.x < minX { if f.lump { remove = true } else { f.x = maxX } }
            else if f.x > maxX { if f.lump { remove = true } else { f.x = minX } }

            if remove {
                flakes[i] = flakes[flakes.count - 1]
                flakes.removeLast()
            } else {
                flakes[i] = f
                i += 1
            }
        }
    }

    // MARK: Окна

    func pollWindows(now: CFTimeInterval) {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID)
                as? [[String: Any]] else { return }
        let primaryH = NSScreen.screens.first?.frame.height ?? 0
        let myPID = ProcessInfo.processInfo.processIdentifier
        var out: [WinInfo] = []
        for d in list {
            guard let layer = d[kCGWindowLayer as String] as? Int, layer == 0 else { continue }
            guard let pid = d[kCGWindowOwnerPID as String] as? Int32, pid != myPID else { continue }
            if (d[kCGWindowAlpha as String] as? Double ?? 1) < 0.3 { continue }
            if (d[kCGWindowOwnerName as String] as? String) == "Window Server" { continue }
            guard let num = d[kCGWindowNumber as String] as? Int,
                  let bd = d[kCGWindowBounds as String] as? NSDictionary,
                  let b = CGRect(dictionaryRepresentation: bd as CFDictionary) else { continue }
            if b.width < 140 || b.height < 80 { continue }
            out.append(WinInfo(id: WID(num),
                               rect: CGRect(x: b.minX, y: primaryH - b.maxY, width: b.width, height: b.height)))
        }
        wins = out

        var seen = Set<WID>()
        for w in out {
            seen.insert(w.id)
            if let p = piles[w.id] {
                let dist = abs(w.rect.minX - p.rect.minX) + abs(w.rect.maxY - p.rect.maxY)
                p.moveAccum = p.moveAccum * 0.85 + dist
                p.resize(to: w.rect)
                p.lastSeen = now
                p.visible = true
                // окно таскают — стряхиваем снег
                if p.moveAccum > 90 && now > p.shakeCooldown && p.h.contains(where: { $0 > 1 }) {
                    p.shakeCooldown = now + 1.5
                    p.moveAccum = 0
                    p.slides = [Slide(center: p.h.count / 2, half: p.h.count, ticks: 12, lumpVol: lumpVolume * 3)]
                }
            } else {
                piles[w.id] = Pile(rect: w.rect, now: now)
            }
        }
        for (id, p) in piles where !seen.contains(id) {
            p.visible = false
            if now - p.lastSeen > 300 { piles[id] = nil }
        }
        computePlatforms()
    }

    func computePlatforms() {
        var out: [Platform] = []
        let screens = NSScreen.screens.map { $0.frame }
        for (i, w) in wins.enumerated() {
            let y = w.rect.maxY
            // окно «во весь экран» вплотную к верху — сугроб там не виден
            if screens.contains(where: { y >= $0.maxY - 1 && w.rect.midX >= $0.minX && w.rect.midX <= $0.maxX }) { continue }
            var segs: [(CGFloat, CGFloat)] = [(w.rect.minX + 6, w.rect.maxX - 6)]
            for j in 0..<i {
                let r = wins[j].rect
                if r.minY < y && r.maxY > y {
                    var next: [(CGFloat, CGFloat)] = []
                    for s in segs {
                        if r.maxX <= s.0 || r.minX >= s.1 { next.append(s); continue }
                        if r.minX > s.0 { next.append((s.0, r.minX)) }
                        if r.maxX < s.1 { next.append((r.maxX, s.1)) }
                    }
                    segs = next
                    if segs.isEmpty { break }
                }
            }
            for s in segs where s.1 - s.0 > 6 { out.append(Platform(id: w.id, y: y, x0: s.0, x1: s.1)) }
        }
        platforms = out
    }

    // MARK: Сугробы

    func updatePiles(now: CFTimeInterval) {
        for (pid, pile) in piles where pile.visible {
            let n = pile.h.count
            if n < 3 { continue }
            var h = pile.h

            // под дождём сугробы тают
            if precipRain {
                for i in 0..<n { h[i] = max(0, h[i] - (0.08 + 0.05 * h[i]) / 30) }
            }

            // угол естественного откоса: слишком крутой снег сползает
            for _ in 0..<2 {
                for i in 0..<(n - 1) {
                    let d = h[i] - h[i + 1]
                    if abs(d) > repose {
                        let t = (abs(d) - repose) * 0.3
                        if d > 0 { h[i] -= t; h[i + 1] += t } else { h[i] += t; h[i + 1] -= t }
                    }
                }
            }
            // лёгкое сглаживание
            var s = h
            for i in 1..<(n - 1) { s[i] = h[i] + 0.08 * (h[i - 1] + h[i + 1] - 2 * h[i]) }
            h = s

            // у краёв окна снег осыпается вниз
            let lim: CGFloat = 1.0
            if h[0] > lim { let d = (h[0] - lim) * 0.5; h[0] -= d; pile.edgeL += d * bucketW }
            if h[n - 1] > lim { let d = (h[n - 1] - lim) * 0.5; h[n - 1] -= d; pile.edgeR += d * bucketW }
            let topY = pile.rect.maxY
            while pile.edgeL >= 6 {
                pile.edgeL -= 6
                spawnLump(x: pile.rect.minX - 1, y: topY + 1, vx: -CGFloat.random(in: 8...30),
                          vy: 0, volume: 6, ignore: 0)
            }
            while pile.edgeR >= 6 {
                pile.edgeR -= 6
                spawnLump(x: pile.rect.maxX + 1, y: topY + 1, vx: CGFloat.random(in: 8...30),
                          vy: 0, volume: 6, ignore: 0)
            }

            // слишком высокий сугроб — обвал
            if pile.slides.isEmpty, let mv = h.max(), mv > maxPileH, let mi = h.firstIndex(of: mv) {
                pile.slides.append(Slide(center: mi, half: Int.random(in: 8...24), ticks: 22, lumpVol: lumpVolume))
            }

            // обработка обвалов: снег уходит из сугроба и падает комками
            var k = 0
            while k < pile.slides.count {
                var sl = pile.slides[k]
                let lo = max(0, sl.center - sl.half), hi = min(n - 1, sl.center + sl.half)
                if lo <= hi {
                    for i in lo...hi {
                        let u = abs(CGFloat(i - sl.center)) / CGFloat(sl.half + 1)
                        let w = 0.35 + 0.65 * (1 - u * u)
                        let r = min(h[i], (h[i] * 0.12 + 0.12) * w)
                        h[i] -= r
                        sl.acc += r * bucketW
                    }
                }
                while sl.acc >= sl.lumpVol {
                    sl.acc -= sl.lumpVol
                    if lo <= hi {
                        let bi = Int.random(in: lo...hi)
                        spawnLump(x: pile.rect.minX + (CGFloat(bi) + CGFloat.random(in: 0...1)) * bucketW,
                                  y: topY + h[bi] * 0.6,
                                  vx: CGFloat.random(in: -14...14), vy: -CGFloat.random(in: 0...40),
                                  volume: sl.lumpVol, ignore: pid)
                    }
                }
                sl.ticks -= 1
                if sl.ticks <= 0 { pile.slides.remove(at: k) } else { pile.slides[k] = sl; k += 1 }
            }
            pile.h = h
        }
    }
}

// MARK: - Приложение

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let snow = Snowfall()
    var statusItem: NSStatusItem!
    var intensityItems: [NSMenuItem] = []
    var langItems: [NSMenuItem] = []
    var accumulateItem: NSMenuItem!
    var pauseItem: NSMenuItem!
    var loginItem: NSMenuItem!
    var countdownItem: NSMenuItem!
    var weatherItem: NSMenuItem!
    var weatherStatusItem: NSMenuItem!

    func applicationDidFinishLaunching(_ notification: Notification) {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.image = Self.menuBarSnowflake()
        buildMenu()
        snow.start()
    }

    /// Snowflake drawn in code; template image = adapts to light/dark menu bar
    static func menuBarSnowflake() -> NSImage {
        let img = NSImage(size: NSSize(width: 18, height: 18), flipped: false) { _ in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            let c = CGPoint(x: 9, y: 9), R: CGFloat = 8
            ctx.setStrokeColor(CGColor(gray: 0, alpha: 1))
            ctx.setLineCap(.round); ctx.setLineWidth(1.3)
            for k in 0..<6 {
                let a = CGFloat(k) * .pi / 3 + .pi / 2
                let d = CGPoint(x: cos(a), y: sin(a))
                ctx.move(to: c); ctx.addLine(to: CGPoint(x: c.x + d.x * R, y: c.y + d.y * R))
                let p = CGPoint(x: c.x + d.x * R * 0.55, y: c.y + d.y * R * 0.55)
                for sgn in [-1.0, 1.0] {
                    let b = a + CGFloat(sgn) * .pi / 3
                    ctx.move(to: p); ctx.addLine(to: CGPoint(x: p.x + cos(b) * R * 0.32, y: p.y + sin(b) * R * 0.32))
                }
            }
            ctx.strokePath()
            return true
        }
        img.isTemplate = true
        return img
    }

    func buildMenu() {
        statusItem.button?.toolTip = L("Happy New Year!")
        intensityItems = []
        langItems = []

        let menu = NSMenu()
        menu.delegate = self
        let head = NSMenuItem(title: L("🎄 Happy New Year!"), action: nil, keyEquivalent: "")
        head.isEnabled = false
        menu.addItem(head)
        countdownItem = NSMenuItem(title: countdownText(), action: nil, keyEquivalent: "")
        countdownItem.isEnabled = false
        menu.addItem(countdownItem)
        menu.addItem(.separator())

        for lvl in Intensity.allCases {
            let it = NSMenuItem(title: lvl.title, action: #selector(setIntensity(_:)), keyEquivalent: "")
            it.target = self
            it.tag = lvl.rawValue
            menu.addItem(it)
            intensityItems.append(it)
        }
        menu.addItem(.separator())

        accumulateItem = NSMenuItem(title: L("Snow drifts on windows"), action: #selector(toggleAccumulate), keyEquivalent: "")
        accumulateItem.target = self
        menu.addItem(accumulateItem)

        let shake = NSMenuItem(title: L("Shake snow off windows"), action: #selector(shakeOff), keyEquivalent: "")
        shake.target = self
        menu.addItem(shake)
        menu.addItem(.separator())

        weatherItem = NSMenuItem(title: L("Weather mode (rain above +2 °C)"), action: #selector(toggleWeather), keyEquivalent: "")
        weatherItem.target = self
        menu.addItem(weatherItem)
        let cityItem = NSMenuItem(title: L("City…"), action: #selector(askCity), keyEquivalent: "")
        cityItem.target = self
        menu.addItem(cityItem)
        weatherStatusItem = NSMenuItem(title: "", action: nil, keyEquivalent: "")
        weatherStatusItem.isEnabled = false
        menu.addItem(weatherStatusItem)
        menu.addItem(.separator())

        pauseItem = NSMenuItem(title: L("Pause"), action: #selector(togglePause), keyEquivalent: "")
        pauseItem.target = self
        menu.addItem(pauseItem)

        loginItem = NSMenuItem(title: L("Launch at login"), action: #selector(toggleLogin), keyEquivalent: "")
        loginItem.target = self
        menu.addItem(loginItem)

        let langRoot = NSMenuItem(title: L("Language"), action: nil, keyEquivalent: "")
        let langMenu = NSMenu()
        for lang in Lang.allCases {
            let it = NSMenuItem(title: lang.nativeName, action: #selector(setLanguage(_:)), keyEquivalent: "")
            it.target = self
            it.representedObject = lang.rawValue
            langMenu.addItem(it)
            langItems.append(it)
        }
        langRoot.submenu = langMenu
        menu.addItem(langRoot)
        menu.addItem(.separator())

        menu.addItem(NSMenuItem(title: L("Quit"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))
        statusItem.menu = menu
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        countdownItem.title = countdownText()
        statusItem.button?.toolTip = L("Happy New Year!") + "\n" + countdownText()
        for it in intensityItems { it.state = it.tag == snow.intensity.rawValue ? .on : .off }
        for it in langItems { it.state = (it.representedObject as? String) == currentLang.rawValue ? .on : .off }
        accumulateItem.state = snow.accumulate ? .on : .off
        weatherItem.state = snow.weather.enabled ? .on : .off
        weatherStatusItem.title = weatherStatusText()
        weatherStatusItem.isHidden = !snow.weather.enabled && snow.weather.city.isEmpty
        pauseItem.title = snow.running ? L("Pause") : L("Resume")
        loginItem.state = SMAppService.mainApp.status == .enabled ? .on : .off
    }

    @objc func setLanguage(_ s: NSMenuItem) {
        guard let raw = s.representedObject as? String, let lang = Lang(rawValue: raw) else { return }
        currentLang = lang
        UserDefaults.standard.set(raw, forKey: "lang")
        buildMenu()
    }

    @objc func setIntensity(_ s: NSMenuItem) {
        snow.intensity = Intensity(rawValue: s.tag) ?? .normal
        UserDefaults.standard.set(snow.intensity.rawValue, forKey: "intensity")
    }

    @objc func toggleAccumulate() {
        snow.accumulate.toggle()
        UserDefaults.standard.set(snow.accumulate, forKey: "accumulate")
    }

    @objc func shakeOff() { snow.clearSnow() }

    func weatherStatusText() -> String {
        let w = snow.weather
        if w.city.isEmpty { return L("Weather: set your city") }
        switch w.state {
        case .checking: return L("Checking weather…")
        case .notFound: return L("City not found")
        default: break
        }
        guard let t = w.tempC else { return L("No weather data") }
        return String(format: "%@: %.1f °C → %@", w.place?.name ?? w.city, t, L(w.isRain ? "rain" : "snow"))
    }

    @objc func toggleWeather() {
        if snow.weather.enabled { snow.weather.setEnabled(false); return }
        if snow.weather.city.isEmpty { askCity() } else { snow.weather.setEnabled(true) }
    }

    @objc func askCity() {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = L("Enter your city")
        a.informativeText = L("Only used to ask a weather service (Open-Meteo) for the temperature: rain above +2 °C, snow otherwise.")
        let tf = NSTextField(frame: NSRect(x: 0, y: 0, width: 260, height: 24))
        tf.stringValue = snow.weather.city
        a.accessoryView = tf
        a.addButton(withTitle: "OK")
        a.addButton(withTitle: L("Cancel"))
        a.window.initialFirstResponder = tf
        guard a.runModal() == .alertFirstButtonReturn else { return }
        let city = tf.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        if city.isEmpty { return }
        snow.weather.setCity(city, lang: currentLang.rawValue) { [weak self] ok in
            guard let self = self else { return }
            if !ok {
                let e = NSAlert()
                e.messageText = self.snow.weather.state == .notFound ? L("City not found") : L("No weather data")
                e.informativeText = city
                e.runModal()
            }
        }
    }

    @objc func togglePause() {
        if snow.running { snow.stop() } else { snow.start() }
    }

    @objc func toggleLogin() {
        do {
            if SMAppService.mainApp.status == .enabled { try SMAppService.mainApp.unregister() }
            else { try SMAppService.mainApp.register() }
        } catch {
            let a = NSAlert()
            a.messageText = L("Couldn't change launch at login")
            a.informativeText = "\(error.localizedDescription)\n\n" + L("Move the app to Applications and add it manually: System Settings → General → Login Items.")
            a.runModal()
        }
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
