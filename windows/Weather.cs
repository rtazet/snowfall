// Optional weather mode: above +2 C -> rain, otherwise snow. C# 5.
// Data: Open-Meteo (https://open-meteo.com) - aggregates international forecast models
// (ECMWF, NOAA GFS, DWD ICON ...), no API key. Only the typed city name (geocoding) and the
// coordinates (temperature) are sent, and only while the weather mode is on.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Snowfall
{
    internal sealed class Place
    {
        public string Name = "", Country = "";
        public double Lat, Lon;
    }

    internal sealed class WeatherService
    {
        public bool Enabled;
        public string City = "";
        public Place Place;
        public double Temp;
        public bool HasTemp;
        public string State = "idle";          // idle | checking | ok | notfound | offline
        public Action OnChange;                // called on the UI thread
        public Action Save;                    // persist settings

        readonly Control ui;                   // used to hop back to the UI thread
        int req;
        DateTime lastOk = DateTime.MinValue;

        public WeatherService(Control uiControl)
        {
            ui = uiControl;
            // .NET 4.0-style apps do not enable TLS 1.2 by default; Open-Meteo requires it
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch (Exception) { }
        }

        public bool IsRain { get { return Enabled && HasTemp && Temp > 2.0; } }

        void Changed() { if (OnChange != null) OnChange(); }
        void SaveNow() { if (Save != null) Save(); }
        void Post(Action a) { ui.BeginInvoke(new MethodInvoker(a)); }

        public void SetEnabled(bool on)
        {
            Enabled = on;
            SaveNow();
            if (on) Refresh(); else State = "idle";
            Changed();
        }

        /// <summary>Look the city up; on success switch the mode on and fetch the temperature.</summary>
        public void SetCity(string city, string lang, Action<bool> done)
        {
            int myReq = ++req;
            City = city; Place = null; HasTemp = false; State = "checking";
            SaveNow();
            Changed();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Place p = null;
                string err = null;
                try { p = Geocode(city, lang); if (p == null) err = "notfound"; }
                catch (Exception) { err = "offline"; }
                Post(delegate
                {
                    if (myReq != req) return;                  // stale answer for a previous city
                    if (p == null)
                    {
                        State = err; Changed();
                        if (done != null) done(false);
                        return;
                    }
                    Place = p; Enabled = true;
                    SaveNow();
                    Refresh();
                    if (done != null) done(true);
                });
            });
        }

        public void Refresh()
        {
            if (!Enabled) return;
            if (Place == null)
            {
                if (City.Length > 0) SetCity(City, "en", null);
                return;
            }
            Place p = Place;
            if (!HasTemp) { State = "checking"; Changed(); }
            ThreadPool.QueueUserWorkItem(delegate
            {
                double t = 0; bool ok = false;
                try { t = Temperature(p); ok = true; } catch (Exception) { }
                Post(delegate
                {
                    if (ok) { Temp = t; HasTemp = true; State = "ok"; lastOk = DateTime.Now; }
                    else State = HasTemp ? "ok" : "offline";   // keep the last known value
                    Changed();
                });
            });
        }

        /// <summary>Call about once a minute: retry soon after an error, otherwise refresh every 30 minutes.</summary>
        public void MaybeRefresh()
        {
            if (!Enabled || State == "checking") return;
            if (State == "offline" || (DateTime.Now - lastOk).TotalMinutes > 30.0) Refresh();
        }

        // ------------------------------------------------------------ network

        static string Get(string host, string path, string query)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create("https://" + host + path + "?" + query);
            r.Timeout = 10000;
            r.UserAgent = "Snowfall/1.0";
            using (WebResponse resp = r.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static double Num(object o) { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }

        // Open-Meteo matches names only in the requested language (a Russian spelling is not found with
        // language=be), so try the UI language first, then the others.
        static Place Geocode(string city, string lang)
        {
            List<string> langs = new List<string>();
            // For Kazakh the Russian spelling goes first: most Kazakh cities are spelled the same, and the
            // Kazakh index ranks some same-named places elsewhere first (e.g. a Kyrgyz one).
            if (lang == "kk") langs.Add("ru");
            langs.Add(lang);
            foreach (string l in new string[] { "ru", "be", "uk", "en", "kk" })
                if (!langs.Contains(l)) langs.Add(l);
            // Belarusian names in Open-Meteo sometimes contain a Latin "i" instead of the Cyrillic "\u0456".
            List<string> names = new List<string>();
            names.Add(city);
            if (city.IndexOf('\u0456') >= 0) names.Add(city.Replace('\u0456', 'i'));
            foreach (string name in names)
                foreach (string l in langs)
                {
                    Place p = GeocodeOne(name, l);
                    if (p != null) return p;
                }
            return null;
        }

        static Place GeocodeOne(string city, string lang)
        {
            string json = Get("geocoding-api.open-meteo.com", "/v1/search",
                "name=" + Uri.EscapeDataString(city) + "&count=1&language=" + lang + "&format=json");
            Dictionary<string, object> root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("results")) return null;
            IEnumerable list = root["results"] as IEnumerable;
            if (list == null) return null;
            foreach (object item in list)
            {
                Dictionary<string, object> r = item as Dictionary<string, object>;
                if (r == null) continue;
                Place p = new Place();
                p.Name = r.ContainsKey("name") ? Convert.ToString(r["name"], CultureInfo.InvariantCulture) : city;
                p.Country = r.ContainsKey("country") ? Convert.ToString(r["country"], CultureInfo.InvariantCulture) : "";
                p.Lat = Num(r["latitude"]); p.Lon = Num(r["longitude"]);
                return p;
            }
            return null;
        }

        static double Temperature(Place p)
        {
            string json = Get("api.open-meteo.com", "/v1/forecast",
                "latitude=" + p.Lat.ToString(CultureInfo.InvariantCulture) + "&longitude=" + p.Lon.ToString(CultureInfo.InvariantCulture) +
                "&current=temperature_2m&timezone=auto");
            Dictionary<string, object> root = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            Dictionary<string, object> cur = (Dictionary<string, object>)root["current"];
            return Num(cur["temperature_2m"]);
        }
    }
}
