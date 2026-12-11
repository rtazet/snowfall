// Погодный режим (необязательный): выше +2 °C — дождь, иначе снег.
// Данные: Open-Meteo (https://open-meteo.com) — сервис, собирающий международные модели прогноза
// (ECMWF, NOAA GFS, DWD ICON и др.), без ключа API. В сеть уходит только название города
// (геокодинг) и координаты (температура); и только когда режим погоды включён.

import Foundation

struct Place: Codable {
    var name: String
    var country: String
    var lat: Double
    var lon: Double
}

enum WeatherError: Error { case notFound, offline }

final class WeatherController {
    enum State { case idle, checking, ok, notFound, offline }

    private let d = UserDefaults.standard
    private(set) var enabled: Bool
    private(set) var city: String
    private(set) var place: Place?
    private(set) var tempC: Double?
    private(set) var state: State = .idle
    var onChange: (() -> Void)?
    private var timer: Timer?
    private var lastOK: Date = .distantPast

    init() {
        enabled = d.bool(forKey: "weatherEnabled")
        city = d.string(forKey: "weatherCity") ?? ""
        if let data = d.data(forKey: "weatherPlace"), let p = try? JSONDecoder().decode(Place.self, from: data) { place = p }
    }

    /// Дождь только если режим включён и известна температура строго выше +2 °C
    var isRain: Bool { enabled && (tempC ?? -99) > 2.0 }

    // MARK: управление

    func start() {
        stop()
        // проверка раз в минуту: после ошибки сети повтор скоро, иначе обновление раз в 30 минут
        timer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in self?.maybeRefresh() }
        refresh()
    }

    func stop() { timer?.invalidate(); timer = nil }

    private func maybeRefresh() {
        guard enabled, state != .checking else { return }
        if state == .offline || Date().timeIntervalSince(lastOK) > 1800 { refresh() }
    }

    func setEnabled(_ on: Bool) {
        enabled = on
        d.set(on, forKey: "weatherEnabled")
        if on { refresh() } else { state = .idle }
        onChange?()
    }

    /// Новый город: находим координаты, при успехе включаем режим и запрашиваем температуру
    func setCity(_ c: String, lang: String, done: @escaping (Bool) -> Void) {
        city = c
        d.set(c, forKey: "weatherCity")
        place = nil; tempC = nil; state = .checking
        onChange?()
        Self.geocode(c, lang: lang) { [weak self] result in
            DispatchQueue.main.async {
                guard let self = self, self.city == c else { return }   // stale answer for a previous city
                switch result {
                case .success(let p):
                    self.place = p
                    if let data = try? JSONEncoder().encode(p) { self.d.set(data, forKey: "weatherPlace") }
                    self.enabled = true
                    self.d.set(true, forKey: "weatherEnabled")
                    self.fetchTemperature()
                    done(true)
                case .failure(let e):
                    self.state = (e == .notFound) ? .notFound : .offline
                    self.onChange?()
                    done(false)
                }
            }
        }
    }

    func refresh() {
        guard enabled else { return }
        if place == nil {
            if !city.isEmpty { setCity(city, lang: "en") { _ in } }
            return
        }
        fetchTemperature()
    }

    private func fetchTemperature() {
        guard let p = place else { return }
        if tempC == nil { state = .checking; onChange?() }
        Self.temperature(p) { [weak self] result in
            DispatchQueue.main.async {
                guard let self = self else { return }
                switch result {
                case .success(let t): self.tempC = t; self.state = .ok; self.lastOK = Date()
                case .failure: self.state = self.tempC == nil ? .offline : .ok   // keep the last known value
                }
                self.onChange?()
            }
        }
    }

    // MARK: сеть (Open-Meteo)

    private static func request(_ host: String, _ path: String, _ items: [URLQueryItem],
                                _ done: @escaping (Result<[String: Any], WeatherError>) -> Void) {
        var c = URLComponents()
        c.scheme = "https"; c.host = host; c.path = path; c.queryItems = items
        guard let url = c.url else { done(.failure(.offline)); return }
        var req = URLRequest(url: url, timeoutInterval: 10)
        req.setValue("Snowfall/1.0", forHTTPHeaderField: "User-Agent")
        URLSession.shared.dataTask(with: req) { data, resp, _ in
            guard let data = data, (resp as? HTTPURLResponse)?.statusCode == 200,
                  let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                done(.failure(.offline)); return
            }
            done(.success(json))
        }.resume()
    }

    /// Open-Meteo matches names only in the requested language, so a Russian spelling is not found with
    /// language=be. Try the UI language first, then the others, until something is found.
    static func geocode(_ city: String, lang: String, _ done: @escaping (Result<Place, WeatherError>) -> Void) {
        var langs = [lang]
        for l in ["ru", "be", "uk", "en"] where !langs.contains(l) { langs.append(l) }
        // The Belarusian names in Open-Meteo sometimes contain a Latin "i" instead of the Cyrillic "і".
        let alt = city.replacingOccurrences(of: "\u{0456}", with: "i")
        geocode(city, langs: langs) { r in
            if case .failure(.notFound) = r, alt != city { geocode(alt, langs: langs, done) } else { done(r) }
        }
    }

    private static func geocode(_ city: String, langs: [String], _ done: @escaping (Result<Place, WeatherError>) -> Void) {
        guard let lang = langs.first else { done(.failure(.notFound)); return }
        request("geocoding-api.open-meteo.com", "/v1/search", [
            URLQueryItem(name: "name", value: city), URLQueryItem(name: "count", value: "1"),
            URLQueryItem(name: "language", value: lang), URLQueryItem(name: "format", value: "json")]) { r in
            switch r {
            case .failure(let e): done(.failure(e))
            case .success(let json):
                guard let first = (json["results"] as? [[String: Any]])?.first,
                      let lat = first["latitude"] as? Double, let lon = first["longitude"] as? Double else {
                    geocode(city, langs: Array(langs.dropFirst()), done); return
                }
                done(.success(Place(name: first["name"] as? String ?? city,
                                    country: first["country"] as? String ?? "", lat: lat, lon: lon)))
            }
        }
    }

    static func temperature(_ p: Place, _ done: @escaping (Result<Double, WeatherError>) -> Void) {
        request("api.open-meteo.com", "/v1/forecast", [
            URLQueryItem(name: "latitude", value: String(p.lat)), URLQueryItem(name: "longitude", value: String(p.lon)),
            URLQueryItem(name: "current", value: "temperature_2m"), URLQueryItem(name: "timezone", value: "auto")]) { r in
            switch r {
            case .failure(let e): done(.failure(e))
            case .success(let json):
                if let t = (json["current"] as? [String: Any])?["temperature_2m"] as? Double { done(.success(t)) }
                else { done(.failure(.offline)) }
            }
        }
    }
}
