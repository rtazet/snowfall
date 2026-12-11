"""Optional weather mode: above +2 °C -> rain, otherwise snow.

Data: Open-Meteo (https://open-meteo.com) — aggregates international forecast models
(ECMWF, NOAA GFS, DWD ICON ...), no API key. Only the typed city name (geocoding) and the
coordinates (temperature) are sent, and only while the weather mode is on.
No GTK imports here: network work runs in a thread, `post` hands results back to the UI thread.
"""
import json
import threading
import time
import urllib.parse
import urllib.request

UA = {"User-Agent": "Snowfall/1.0"}


class NotFound(Exception):
    pass


def _get(host, path, params):
    url = "https://%s%s?%s" % (host, path, urllib.parse.urlencode(params))
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=10) as r:
        return json.loads(r.read().decode("utf-8"))


def geocode(city, lang="en"):
    # Open-Meteo matches names only in the requested language (a Russian spelling is not found with
    # language=be), so try the UI language first, then the others.
    langs = [lang] + [l for l in ("ru", "be", "uk", "en") if l != lang]
    # Belarusian names in Open-Meteo sometimes contain a Latin "i" instead of the Cyrillic "\u0456".
    names = [city]
    if u"\u0456" in city:
        names.append(city.replace(u"\u0456", "i"))
    for name in names:
        for l in langs:
            data = _get("geocoding-api.open-meteo.com", "/v1/search",
                        {"name": name, "count": 1, "language": l, "format": "json"})
            results = data.get("results") or []
            if results:
                r = results[0]
                return {"name": r.get("name", city), "country": r.get("country", ""),
                        "lat": float(r["latitude"]), "lon": float(r["longitude"])}
    raise NotFound(city)


def temperature(place):
    data = _get("api.open-meteo.com", "/v1/forecast",
                {"latitude": place["lat"], "longitude": place["lon"],
                 "current": "temperature_2m", "timezone": "auto"})
    return float(data["current"]["temperature_2m"])


class Weather(object):
    """state: idle | checking | ok | notfound | offline"""

    def __init__(self, settings, save, post=None, on_change=None):
        self.s = settings              # shared dict: weather(bool), city(str), place(dict|None)
        self.save = save
        self.post = post or (lambda fn: fn())
        self.on_change = on_change or (lambda: None)
        self.temp = None
        self.state = "idle"
        self.last_ok = 0.0
        self._req = 0

    @property
    def enabled(self):
        return bool(self.s.get("weather"))

    @property
    def city(self):
        return self.s.get("city", "")

    @property
    def place(self):
        return self.s.get("place")

    def is_rain(self):
        return self.enabled and self.temp is not None and self.temp > 2.0

    def set_enabled(self, on):
        self.s["weather"] = bool(on)
        self.save(self.s)
        if on:
            self.refresh()
        else:
            self.state = "idle"
        self.on_change()

    def set_city(self, city, lang, done=None):
        """Look the city up; on success switch the mode on and fetch the temperature."""
        self._req += 1
        req = self._req
        self.s["city"] = city
        self.s["place"] = None
        self.temp = None
        self.state = "checking"
        self.on_change()

        def work():
            try:
                place = geocode(city, lang)
                err = None
            except NotFound:
                place, err = None, "notfound"
            except Exception:
                place, err = None, "offline"
            self.post(lambda: self._city_done(req, place, err, done))

        threading.Thread(target=work, daemon=True).start()

    def _city_done(self, req, place, err, done):
        if req != self._req:
            return                       # stale answer for a previous city
        if place is None:
            self.state = err
            self.on_change()
            if done:
                done(False)
            return
        self.s["place"] = place
        self.s["weather"] = True
        self.save(self.s)
        self.refresh()
        if done:
            done(True)

    def refresh(self):
        if not self.enabled:
            return
        if not self.place:
            if self.city:
                self.set_city(self.city, "en")
            return
        place = self.place
        if self.temp is None:
            self.state = "checking"
            self.on_change()

        def work():
            try:
                t = temperature(place)
            except Exception:
                t = None
            self.post(lambda: self._temp_done(t))

        threading.Thread(target=work, daemon=True).start()

    def maybe_refresh(self):
        """Call about once a minute: retry soon after an error, otherwise refresh every 30 minutes."""
        if not self.enabled or self.state == "checking":
            return
        if self.state == "offline" or time.time() - self.last_ok > 1800:
            self.refresh()

    def _temp_done(self, t):
        if t is not None:
            self.temp, self.state, self.last_ok = t, "ok", time.time()
        else:
            self.state = "offline" if self.temp is None else "ok"   # keep the last known value
        self.on_change()
