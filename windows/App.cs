// Snowfall for Windows: tray app + click-through layered overlay. C# 5 (csc.exe in the box).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Snowfall
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex single = new Mutex(true, @"Local\Snowfall.Overlay", out created))
            {
                if (!created) return;
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
                // EcoQoS ("efficiency mode"): Windows keeps us on efficient cores / low clocks
                try
                {
                    PROCESS_POWER_THROTTLING_STATE st = new PROCESS_POWER_THROTTLING_STATE();
                    st.Version = 1; st.ControlMask = 1; st.StateMask = 1;   // EXECUTION_SPEED throttling on
                    Native.SetProcessInformation(Native.GetCurrentProcess(), 4, ref st, 12);
                }
                catch (Exception) { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new SnowApp());
                GC.KeepAlive(single);
            }
        }
    }

    /// <summary>Full-monitor, click-through, topmost layered window. Its pixels come from UpdateLayeredWindow.</summary>
    internal sealed class OverlayForm : Form
    {
        public OverlayForm(Mon m)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(m.X, m.Y, m.W, m.H);
            TopMost = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = new IntPtr(-1); return; }   // WM_NCHITTEST -> HTTRANSPARENT
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
    }

    internal sealed class SnowApp : ApplicationContext
    {
        // ---------------------------------------------------------------- localisation (English is the main language)
        static readonly string[][] Langs = {
            new string[] { "en", "English" }, new string[] { "ru", "Русский" },
            new string[] { "be", "Беларуская" }, new string[] { "uk", "Українська" },
            new string[] { "kk", "Қазақша" } };

        // key = English text; order of translations: ru, be, uk, kk
        static readonly Dictionary<string, string[]> Tr = new Dictionary<string, string[]>
        {
            { "Weather mode (rain above +2 °C)", new string[] { "Режим погоды (дождь выше +2 °C)", "Рэжым надвор'я (дождж вышэй за +2 °C)", "Режим погоди (дощ вище +2 °C)", "Ауа райы режимі (+2 °C-тан жоғары — жаңбыр)" } },
            { "City…", new string[] { "Город…", "Горад…", "Місто…", "Қала…" } },
            { "Enter your city", new string[] { "Введите ваш город", "Увядзіце ваш горад", "Введіть ваше місто", "Қалаңызды енгізіңіз" } },
            { "Only used to ask a weather service (Open-Meteo) for the temperature: rain above +2 °C, snow otherwise.", new string[] {
                "Используется только для запроса температуры у сервиса погоды (Open-Meteo): выше +2 °C — дождь, иначе снег.",
                "Выкарыстоўваецца толькі для запыту тэмпературы ў сэрвісу надвор'я (Open-Meteo): вышэй за +2 °C — дождж, іначай снег.",
                "Використовується лише для запиту температури в сервісу погоди (Open-Meteo): вище +2 °C — дощ, інакше сніг.",
                "Ауа райы қызметінен (Open-Meteo) температураны білу үшін ғана қолданылады: +2 °C-тан жоғары болса — жаңбыр, басқа жағдайда — қар." } },
            { "Cancel", new string[] { "Отмена", "Скасаваць", "Скасувати", "Бас тарту" } },
            { "City not found", new string[] { "Город не найден", "Горад не знойдзены", "Місто не знайдено", "Қала табылмады" } },
            { "Weather: set your city", new string[] { "Погода: укажите город", "Надвор'е: пакажыце горад", "Погода: вкажіть місто", "Ауа райы: қаланы көрсетіңіз" } },
            { "Checking weather…", new string[] { "Проверяю погоду…", "Правяраю надвор'е…", "Перевіряю погоду…", "Ауа райы тексерілуде…" } },
            { "No weather data", new string[] { "Нет данных о погоде", "Няма даных пра надвор'е", "Немає даних про погоду", "Ауа райы деректері жоқ" } },
            { "rain", new string[] { "дождь", "дождж", "дощ", "жаңбыр" } },
            { "snow", new string[] { "снег", "снег", "сніг", "қар" } },
            { "Light snowfall", new string[] { "Лёгкий снегопад", "Лёгкі снегапад", "Легкий снігопад", "Аздаған қар" } },
            { "Normal snowfall", new string[] { "Обычный снегопад", "Звычайны снегапад", "Звичайний снігопад", "Қалыпты қар" } },
            { "Heavy snowfall", new string[] { "Сильный снегопад", "Моцны снегапад", "Сильний снігопад", "Қалың қар" } },
            { "Blizzard", new string[] { "Метель", "Завея", "Завірюха", "Боран" } },
            { "Happy New Year!", new string[] { "С наступающим!", "З надыходзячым!", "З наступаючим!", "Жаңа жыл құтты болсын!" } },
            { "Until New Year", new string[] { "До Нового года", "Да Новага года", "До Нового року", "Жаңа жылға дейін" } },
            { "Snow drifts on windows", new string[] { "Сугробы на окнах", "Гурбы на вокнах", "Кучугури на вікнах", "Терезелерге қар жиналуы" } },
            { "Shake snow off windows", new string[] { "Стряхнуть снег с окон", "Страсці снег з вокнаў", "Струсити сніг з вікон", "Терезелерден қарды сілку" } },
            { "Pause", new string[] { "Пауза", "Паўза", "Пауза", "Кідірту" } },
            { "Resume", new string[] { "Продолжить", "Працягнуць", "Продовжити", "Жалғастыру" } },
            { "Launch at login", new string[] { "Запускать при входе", "Запускаць пры ўваходзе", "Запускати при вході", "Жүйеге кіргенде іске қосу" } },
            { "Language", new string[] { "Язык", "Мова", "Мова", "Тіл" } },
            { "Quit", new string[] { "Выход", "Выйсці", "Вийти", "Шығу" } },
        };
        static readonly string[] UnitsEn = { "d", "h", "min" }, UnitsRu = { "дн.", "ч", "мин" },
            UnitsBe = { "дз.", "гадз.", "хв" }, UnitsUk = { "дн.", "год.", "хв" }, UnitsKk = { "күн", "сағ", "мин" };
        static readonly string[] IntensityKeys = { "Light snowfall", "Normal snowfall", "Heavy snowfall", "Blizzard" };

        // quality levels of the resource governor
        static readonly int[] FpsTable = { 30, 24, 20, 15 };
        static readonly float[] ThrottleTable = { 1f, 0.7f, 0.45f, 0.25f };

        // windows that never hold snow
        static readonly HashSet<string> SkipClasses = new HashSet<string> {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
            "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland" };

        readonly string settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Snowfall\settings.ini");
        readonly string logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Snowfall\error.log");

        string lang = "en";
        int intensity = 1;
        bool accumulate = true;

        readonly World world = new World();
        readonly List<OverlayForm> forms = new List<OverlayForm>();
        readonly List<Surface> surfaces = new List<Surface>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer frameTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer slowTimer = new System.Windows.Forms.Timer();
        readonly EnumWindowsProc enumProc;
        readonly StringBuilder classBuf = new StringBuilder(128);
        readonly uint myPid;

        readonly WeatherService weather;
        readonly Control ui;
        NotifyIcon tray;
        IntPtr trayHIcon;
        ContextMenuStrip menu;
        ToolStripMenuItem weatherItem, cityItem, weatherStatusItem, headItem, countdownItem, driftsItem, shakeItem, pauseItem, autostartItem, langRoot, quitItem;
        readonly ToolStripMenuItem[] intensityItems = new ToolStripMenuItem[4];
        readonly ToolStripMenuItem[] langItems = new ToolStripMenuItem[Langs.Length];

        readonly bool stats = Array.IndexOf(Environment.GetCommandLineArgs(), "--stats") >= 0;
        bool userPaused, busy, locked, suspended, failed, eco;
        int quality;
        double emaMs, goodSince, lastFrame, lastPoll;
        float tickAcc;
        int frames, prepCount, slowCount;

        public SnowApp()
        {
            myPid = (uint)Process.GetCurrentProcess().Id;
            enumProc = OnWindow;
            ui = new Control();                  // only used to hop back to the UI thread from network callbacks
            IntPtr uiHandle = ui.Handle;
            weather = new WeatherService(ui);
            weather.OnChange = OnWeatherChange;
            weather.Save = SaveSettings;
            LoadSettings();

            world.Intensity = intensity;
            world.Accumulate = accumulate;

            BuildTray();
            RebuildOverlays();

            frameTimer.Tick += OnFrame;
            slowTimer.Interval = 2000;
            slowTimer.Tick += OnSlowTick;
            slowTimer.Start();

            Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerMode;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

            UpdateEco();
            ApplyQuality();
            UpdateActive();
            if (weather.Enabled) weather.Refresh();
        }

        // ---------------------------------------------------------------- helpers

        string T(string key)
        {
            int i = Array.IndexOf(new string[] { "ru", "be", "uk", "kk" }, lang);
            string[] v;
            if (i < 0 || !Tr.TryGetValue(key, out v) || i >= v.Length) return key;
            return v[i];
        }

        string Countdown()
        {
            DateTime now = DateTime.Now;
            int year = now.Year + 1;
            long mins = (long)Math.Max(0.0, (new DateTime(year, 1, 1) - now).TotalMinutes);
            string[] u = lang == "ru" ? UnitsRu : lang == "be" ? UnitsBe : lang == "uk" ? UnitsUk : lang == "kk" ? UnitsKk : UnitsEn;
            return T("Until New Year") + " " + year + ": " + (mins / 1440) + " " + u[0] + " " +
                   ((mins / 60) % 24) + " " + u[1] + " " + (mins % 60) + " " + u[2];
        }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(settingsPath)) return;
                foreach (string line in File.ReadAllLines(settingsPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    if (k == "lang" && (v == "en" || v == "ru" || v == "be" || v == "uk" || v == "kk")) lang = v;
                    else if (k == "intensity") { int n; if (int.TryParse(v, out n) && n >= 0 && n <= 3) intensity = n; }
                    else if (k == "accumulate") accumulate = v != "0";
                    else if (k == "weather") weather.Enabled = v == "1";
                    else if (k == "city") weather.City = v;
                    else if (k == "pname") { if (weather.Place == null) weather.Place = new Place(); weather.Place.Name = v; }
                    else if (k == "pcountry") { if (weather.Place == null) weather.Place = new Place(); weather.Place.Country = v; }
                    else if (k == "plat") { double d; if (weather.Place == null) weather.Place = new Place(); if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) weather.Place.Lat = d; }
                    else if (k == "plon") { double d; if (weather.Place == null) weather.Place = new Place(); if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) weather.Place.Lon = d; }
                }
            }
            catch (Exception) { }
        }

        void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                File.WriteAllText(settingsPath,
                    "lang=" + lang + "\r\nintensity=" + intensity + "\r\naccumulate=" + (accumulate ? "1" : "0") + "\r\n" +
                    "weather=" + (weather.Enabled ? "1" : "0") + "\r\ncity=" + weather.City + "\r\n" +
                    (weather.Place != null
                        ? "pname=" + weather.Place.Name + "\r\npcountry=" + weather.Place.Country + "\r\nplat=" +
                          weather.Place.Lat.ToString(CultureInfo.InvariantCulture) + "\r\nplon=" +
                          weather.Place.Lon.ToString(CultureInfo.InvariantCulture) + "\r\n"
                        : ""));
            }
            catch (Exception) { }
        }

        void LogError(string what, Exception e)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                FileInfo fi = new FileInfo(logPath);
                if (fi.Exists && fi.Length > 100000) fi.Delete();
                File.AppendAllText(logPath, DateTime.Now.ToString("s") + " " + what + ": " + e + "\r\n");
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------------- tray + menu

        static Icon MakeTrayIcon(out IntPtr hIcon)
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, 32, 32),
                    Color.FromArgb(40, 90, 170), Color.FromArgb(70, 140, 215), 90f))
                    g.FillEllipse(bg, 1, 1, 30, 30);
                using (Pen pen = new Pen(Color.White, 2.2f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    for (int k = 0; k < 6; k++)
                    {
                        double a = k * Math.PI / 3.0 + Math.PI / 2.0;
                        double dx = Math.Cos(a), dy = Math.Sin(a);
                        float cx = 16f, cy = 16f, R = 11f;
                        g.DrawLine(pen, cx, cy, cx + (float)(dx * R), cy + (float)(dy * R));
                        float px = cx + (float)(dx * R * 0.55), py = cy + (float)(dy * R * 0.55);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            double b = a + s * Math.PI / 3.0;
                            g.DrawLine(pen, px, py, px + (float)(Math.Cos(b) * R * 0.33), py + (float)(Math.Sin(b) * R * 0.33));
                        }
                    }
                }
                hIcon = bmp.GetHicon();
            }
            return Icon.FromHandle(hIcon);
        }

        void BuildTray()
        {
            menu = new ContextMenuStrip();
            headItem = new ToolStripMenuItem(); headItem.Enabled = false;
            countdownItem = new ToolStripMenuItem(); countdownItem.Enabled = false;
            menu.Items.Add(headItem);
            menu.Items.Add(countdownItem);
            menu.Items.Add(new ToolStripSeparator());
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                intensityItems[i] = new ToolStripMenuItem();
                intensityItems[i].Click += delegate { SetIntensity(idx); };
                menu.Items.Add(intensityItems[i]);
            }
            menu.Items.Add(new ToolStripSeparator());
            driftsItem = new ToolStripMenuItem();
            driftsItem.Click += delegate { accumulate = !accumulate; world.Accumulate = accumulate; SaveSettings(); };
            menu.Items.Add(driftsItem);
            shakeItem = new ToolStripMenuItem();
            shakeItem.Click += delegate { world.ShakeAll(); };
            menu.Items.Add(shakeItem);
            menu.Items.Add(new ToolStripSeparator());
            weatherItem = new ToolStripMenuItem();
            weatherItem.Click += delegate { ToggleWeather(); };
            menu.Items.Add(weatherItem);
            cityItem = new ToolStripMenuItem();
            cityItem.Click += delegate { AskCity(); };
            menu.Items.Add(cityItem);
            weatherStatusItem = new ToolStripMenuItem(); weatherStatusItem.Enabled = false;
            menu.Items.Add(weatherStatusItem);
            menu.Items.Add(new ToolStripSeparator());
            pauseItem = new ToolStripMenuItem();
            pauseItem.Click += delegate { userPaused = !userPaused; UpdateActive(); };
            menu.Items.Add(pauseItem);
            autostartItem = new ToolStripMenuItem();
            autostartItem.Click += delegate { SetAutostart(!IsAutostart()); };
            menu.Items.Add(autostartItem);
            langRoot = new ToolStripMenuItem();
            for (int i = 0; i < Langs.Length; i++)
            {
                string code = Langs[i][0];
                langItems[i] = new ToolStripMenuItem(Langs[i][1]);
                langItems[i].Click += delegate { lang = code; SaveSettings(); ApplyTexts(); };
                langRoot.DropDownItems.Add(langItems[i]);
            }
            menu.Items.Add(langRoot);
            menu.Items.Add(new ToolStripSeparator());
            quitItem = new ToolStripMenuItem();
            quitItem.Click += delegate { ExitThread(); };
            menu.Items.Add(quitItem);
            menu.Opening += delegate { ApplyTexts(); };

            tray = new NotifyIcon();
            tray.Icon = MakeTrayIcon(out trayHIcon);
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            ApplyTexts();
        }

        void ApplyTexts()
        {
            headItem.Text = "🎄 " + T("Happy New Year!");
            countdownItem.Text = Countdown();
            for (int i = 0; i < 4; i++)
            {
                intensityItems[i].Text = T(IntensityKeys[i]);
                intensityItems[i].Checked = i == intensity;
            }
            for (int i = 0; i < langItems.Length; i++) langItems[i].Checked = Langs[i][0] == lang;
            driftsItem.Text = T("Snow drifts on windows"); driftsItem.Checked = accumulate;
            shakeItem.Text = T("Shake snow off windows");
            weatherItem.Text = T("Weather mode (rain above +2 °C)"); weatherItem.Checked = weather.Enabled;
            cityItem.Text = T("City…");
            weatherStatusItem.Text = WeatherText();
            weatherStatusItem.Visible = weather.Enabled || weather.City.Length > 0;
            pauseItem.Text = T(userPaused ? "Resume" : "Pause");
            autostartItem.Text = T("Launch at login"); autostartItem.Checked = IsAutostart();
            langRoot.Text = T("Language");
            quitItem.Text = T("Quit");
            string tip = T("Happy New Year!") + " " + Countdown();
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        // ---------------------------------------------------------------- weather mode

        void OnWeatherChange()
        {
            world.SetRain(weather.IsRain);
            if (tray != null) ApplyTexts();
        }

        string WeatherText()
        {
            if (weather.City.Length == 0) return T("Weather: set your city");
            if (weather.State == "checking") return T("Checking weather…");
            if (weather.State == "notfound") return T("City not found");
            if (!weather.HasTemp) return T("No weather data");
            string place = weather.Place != null && weather.Place.Name.Length > 0 ? weather.Place.Name : weather.City;
            return place + ": " + weather.Temp.ToString("0.0", CultureInfo.InvariantCulture) + " °C → " + T(weather.IsRain ? "rain" : "snow");
        }

        void ToggleWeather()
        {
            if (weather.Enabled) weather.SetEnabled(false);
            else if (weather.City.Length == 0) AskCity();
            else weather.SetEnabled(true);
        }

        void AskCity()
        {
            string c = Prompt(T("Enter your city"),
                T("Only used to ask a weather service (Open-Meteo) for the temperature: rain above +2 °C, snow otherwise."),
                weather.City, "OK", T("Cancel"));
            if (string.IsNullOrEmpty(c)) return;
            weather.SetCity(c, lang, delegate(bool ok)
            {
                if (!ok)
                    MessageBox.Show(weather.City, T(weather.State == "notfound" ? "City not found" : "No weather data"),
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
        }

        static string Prompt(string title, string text, string value, string ok, string cancel)
        {
            using (Form f = new Form())
            {
                f.Text = title;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.MinimizeBox = false; f.MaximizeBox = false; f.TopMost = true;
                f.ClientSize = new Size(380, 150);
                Label l = new Label(); l.Text = text; l.SetBounds(12, 10, 356, 60);
                TextBox t = new TextBox(); t.Text = value; t.SetBounds(12, 76, 356, 24);
                Button b1 = new Button(); b1.Text = ok; b1.DialogResult = DialogResult.OK; b1.SetBounds(194, 112, 84, 28);
                Button b2 = new Button(); b2.Text = cancel; b2.DialogResult = DialogResult.Cancel; b2.SetBounds(284, 112, 84, 28);
                f.Controls.AddRange(new Control[] { l, t, b1, b2 });
                f.AcceptButton = b1; f.CancelButton = b2;
                return f.ShowDialog() == DialogResult.OK ? t.Text.Trim() : null;
            }
        }

        void SetIntensity(int i)
        {
            intensity = i; world.Intensity = i; SaveSettings(); ApplyTexts();
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static bool IsAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k != null && k.GetValue("Snowfall") != null;
            }
            catch (Exception) { return false; }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue("Snowfall", "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue("Snowfall", false);
                }
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------------- overlays

        void RebuildOverlays()
        {
            DisposeOverlays();
            Screen[] screens = Screen.AllScreens;
            Mon[] mons = new Mon[screens.Length];
            for (int i = 0; i < screens.Length; i++)
            {
                Rectangle b = screens[i].WorkingArea;   // work area: the overlay never overlaps the taskbar
                mons[i].X = b.X; mons[i].Y = b.Y; mons[i].W = b.Width; mons[i].H = b.Height;
            }
            world.Monitors = mons;
            try
            {
                for (int i = 0; i < mons.Length; i++)
                {
                    OverlayForm f = new OverlayForm(mons[i]);
                    f.Show();
                    IntPtr unused = f.Handle;
                    Native.SetWindowPos(f.Handle, Native.HWND_TOPMOST, mons[i].X, mons[i].Y, mons[i].W, mons[i].H,
                        Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                    forms.Add(f);
                    surfaces.Add(new Surface(mons[i]));
                }
            }
            catch (Exception e) { LogError("overlay", e); failed = true; }
            world.FlakeCount = 0;
            world.Prefill();
        }

        void DisposeOverlays()
        {
            for (int i = 0; i < surfaces.Count; i++) surfaces[i].Dispose();
            surfaces.Clear();
            for (int i = 0; i < forms.Count; i++) { forms[i].Close(); forms[i].Dispose(); }
            forms.Clear();
        }

        void OnDisplayChanged(object sender, EventArgs e) { RebuildOverlays(); UpdateActive(); }

        // ---------------------------------------------------------------- activity / resource safety

        bool ShouldRun { get { return !userPaused && !busy && !locked && !suspended && !failed && forms.Count > 0; } }

        /// <summary>The frame timer runs only when snow is actually visible; otherwise the app costs nothing.</summary>
        void UpdateActive()
        {
            bool run = ShouldRun;
            if (run && !frameTimer.Enabled)
            {
                for (int i = 0; i < forms.Count; i++) Native.ShowWindow(forms[i].Handle, Native.SW_SHOWNOACTIVATE);
                lastFrame = clock.Elapsed.TotalSeconds;
                frameTimer.Start();
            }
            else if (!run && frameTimer.Enabled)
            {
                frameTimer.Stop();
                for (int i = 0; i < forms.Count; i++) Native.ShowWindow(forms[i].Handle, Native.SW_HIDE);
            }
            ApplyTexts();
        }

        void UpdateEco()
        {
            bool onBattery = false, remote = false;
            try { onBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; } catch (Exception) { }
            try { remote = SystemInformation.TerminalServerSession; } catch (Exception) { }
            eco = onBattery || remote;
            if (eco && quality < 1) { quality = 1; ApplyQuality(); }
        }

        void ApplyQuality()
        {
            frameTimer.Interval = 1000 / FpsTable[quality];
            world.Throttle = ThrottleTable[quality];
        }

        /// <summary>Called every 60 frames: if frames are expensive, drop quality; recover slowly.</summary>
        void Govern()
        {
            double now = clock.Elapsed.TotalSeconds;
            if (emaMs > 3.5 && quality < 3) { quality++; ApplyQuality(); goodSince = now; }
            else if (emaMs < 1.5 && quality > (eco ? 1 : 0))
            {
                if (goodSince == 0) goodSince = now;
                if (now - goodSince > 30.0) { quality--; ApplyQuality(); goodSince = now; }
            }
            else goodSince = now;
        }

        void OnSlowTick(object sender, EventArgs e)
        {
            slowCount++;
            // pause while a game / video / presentation owns the screen
            int st;
            bool nowBusy = Native.SHQueryUserNotificationState(out st) == 0 && (st == 2 || st == 3 || st == 4);
            if (nowBusy != busy) { busy = nowBusy; UpdateActive(); }
            if (frameTimer.Enabled && slowCount % 5 == 0)
            {
                // Re-raising constantly makes the shell fight for the topmost band (taskbar icons flicker),
                // so only repair the flag if it was really lost.
                for (int i = 0; i < forms.Count; i++)
                    if ((Native.GetWindowLong(forms[i].Handle, -20) & 0x00000008) == 0)   // GWL_EXSTYLE, WS_EX_TOPMOST
                        Native.SetWindowPos(forms[i].Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            if (stats && slowCount % 5 == 0) LogStats();
            if (slowCount % 15 == 0) UpdateEco();
            if (slowCount % 30 == 0) weather.MaybeRefresh();
            if (slowCount % 30 == 0 || slowCount == 3) MemoryGuard(slowCount % 150 == 0 || slowCount == 3);
        }

        /// <summary>Memory safety net: trim, and quit by itself if memory ever grows beyond reason.</summary>
        void MemoryGuard(bool trim)
        {
            long priv = PrivateBytes();
            if (priv > 100L * 1024 * 1024)
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
                priv = PrivateBytes();
                if (priv > 250L * 1024 * 1024)
                {
                    LogError("memory guard", new Exception("private memory " + (priv >> 20) + " MB, exiting"));
                    ExitThread();
                    return;
                }
            }
            else if (trim)
            {
                // Collect the (tiny) heap first, so what is left is what the program really holds; then trim.
                GC.Collect();
                Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
            }
        }

        void LogStats()
        {
            try
            {
                string statsPath = Path.Combine(Path.GetDirectoryName(logPath), "stats.log");
                FileInfo fi = new FileInfo(statsPath);
                if (fi.Exists && fi.Length > 200000) fi.Delete();
                long ws;
                using (Process p = Process.GetCurrentProcess()) ws = p.WorkingSet64;
                File.AppendAllText(statsPath, DateTime.Now.ToString("HH:mm:ss") +
                    " active=" + frameTimer.Enabled + " quality=" + quality + " frameMs=" + emaMs.ToString("0.00") +
                    " flakes=" + world.FlakeCount + " wins=" + world.WinCount +
                    " private=" + (PrivateBytes() >> 20) + "MB workingSet=" + (ws >> 20) + "MB\r\n");
            }
            catch (Exception) { }
        }

        static long PrivateBytes()
        {
            using (Process p = Process.GetCurrentProcess()) return p.PrivateMemorySize64;
        }

        void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            switch (e.Reason)
            {
                case Microsoft.Win32.SessionSwitchReason.SessionLock:
                case Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect:
                case Microsoft.Win32.SessionSwitchReason.RemoteDisconnect:
                    locked = true; break;
                case Microsoft.Win32.SessionSwitchReason.SessionUnlock:
                case Microsoft.Win32.SessionSwitchReason.ConsoleConnect:
                case Microsoft.Win32.SessionSwitchReason.RemoteConnect:
                    locked = false; break;
            }
            UpdateActive();
        }

        void OnPowerMode(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) suspended = true;
            else if (e.Mode == Microsoft.Win32.PowerModes.Resume) suspended = false;
            UpdateEco();
            UpdateActive();
        }

        // ---------------------------------------------------------------- frame

        void OnFrame(object sender, EventArgs e)
        {
            try
            {
                long t0 = Stopwatch.GetTimestamp();
                double now = clock.Elapsed.TotalSeconds;
                float dt = (float)Math.Min(now - lastFrame, 0.1);
                lastFrame = now;

                if (now - lastPoll >= 0.066) { PollWindows(now); lastPoll = now; }
                world.Step(dt);
                tickAcc += dt;
                if (tickAcc >= 0.05f)
                {
                    tickAcc = 0f;
                    world.TickPiles(0.05f);
                    prepCount++;
                    if ((prepCount & 1) == 0) world.PrepareAll();
                }
                for (int i = 0; i < surfaces.Count; i++) surfaces[i].Render(world, forms[i].Handle);

                double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                emaMs = emaMs * 0.95 + ms * 0.05;
                if (++frames % 60 == 0) Govern();
            }
            catch (Exception ex)
            {
                // never keep failing every frame: stop, log, tell the user once
                LogError("frame", ex);
                failed = true;
                UpdateActive();
                tray.ShowBalloonTip(5000, "Snowfall", "Stopped after an error. See %APPDATA%\\Snowfall\\error.log", ToolTipIcon.Warning);
            }
        }

        void PollWindows(double now)
        {
            world.BeginWindows();
            Native.EnumWindows(enumProc, IntPtr.Zero);
            world.EndWindows(now);
        }

        // EnumWindows walks top-level windows front-to-back
        bool OnWindow(IntPtr h, IntPtr lParam)
        {
            if (world.WinCount >= Cfg.MaxWins) return false;
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == myPid) return true;
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;   // other desktop / hidden UWP
            if (Native.GetWindowTextLength(h) == 0) return true;
            classBuf.Length = 0;
            Native.GetClassName(h, classBuf, 128);
            if (SkipClasses.Contains(classBuf.ToString())) return true;

            RECT r;
            if (Native.DwmGetWindowAttribute(h, 9, out r, 16) != 0)   // visible frame, without invisible resize borders
                if (!Native.GetWindowRect(h, out r)) return true;
            int w = r.Right - r.Left, hh = r.Bottom - r.Top;
            if (w < 140 || hh < 80) return true;

            bool full = false;
            Mon[] mons = world.Monitors;
            for (int i = 0; i < mons.Length; i++)
                if (r.Left <= mons[i].X && r.Top <= mons[i].Y && r.Right >= mons[i].X + mons[i].W && r.Bottom >= mons[i].Y + mons[i].H)
                    full = true;
            world.AddWindow(h.ToInt32(), r.Left, r.Top, w, hh, full);
            return true;
        }

        // ---------------------------------------------------------------- shutdown

        protected override void ExitThreadCore()
        {
            frameTimer.Stop();
            slowTimer.Stop();
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerMode;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            DisposeOverlays();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (menu != null) menu.Dispose();
            if (trayHIcon != IntPtr.Zero) Native.DestroyIcon(trayHIcon);
            base.ExitThreadCore();
        }
    }
}
