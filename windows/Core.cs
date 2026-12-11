// Snowfall simulation core. Pure logic, no Windows calls. C# 5.
// Coordinates: screen pixels, Y grows DOWN; a window's top edge is y = win.Y.
using System;
using System.Collections.Generic;

namespace Snowfall
{
    internal static class Cfg
    {
        public const float Bucket = 3f;      // width of one drift column, px
        public const float MaxPile = 13f;    // drift height at which a section starts to slide
        public const float Repose = 1.6f;    // max height difference of neighbouring columns
        public const float LumpVol = 30f;    // "volume" of one falling lump
        public const int MaxFlakes = 500;    // hard cap of flakes in the air
        public const int MaxWins = 128;
        public const int MaxPlats = 512;
    }

    internal struct Mon { public int X, Y, W, H; }

    internal struct Flake
    {
        public float X, Y, Vx, Vy, Size, Alpha, Phase, SwayAmp, SwayFreq, Z, Volume;
        public bool Lump, Rain;
        public int IgnoreId;
    }

    internal sealed class WinRect
    {
        public int Id;
        public float X, Y, W, H;
        public bool Fullscreen;
    }

    internal struct Plat { public int Id; public float Y, X0, X1; }

    internal sealed class Slide
    {
        public int Center, Half, Ticks;
        public float Acc, LumpVol;
    }

    internal sealed class Pile
    {
        public float[] H;          // drift height per column
        public float[] Hs;         // smoothed heights for rendering
        public int[] SegA, SegB;   // visible runs of columns (inclusive)
        public int SegCount;
        public float X, Y, W;
        public readonly List<Slide> Slides = new List<Slide>();
        public float EdgeL, EdgeR, MoveAccum;
        public double ShakeCooldown, LastSeen;
        public bool Visible = true, Active;

        public Pile(WinRect w, double now)
        {
            X = w.X; Y = w.Y; W = w.W; LastSeen = now;
            Alloc(Count(w.W));
        }

        public static int Count(float w) { return Math.Max(1, (int)Math.Ceiling(w / Cfg.Bucket)); }

        void Alloc(int n)
        {
            H = new float[n]; Hs = new float[n];
            SegA = new int[n / 2 + 2]; SegB = new int[n / 2 + 2];
            SegCount = 0;
        }

        public void Resize(WinRect w)
        {
            X = w.X; Y = w.Y; W = w.W;
            int n = Count(w.W);
            if (n != H.Length)
            {
                float[] old = H;
                Alloc(n);
                Array.Copy(old, H, Math.Min(old.Length, n));
            }
        }

        public static float Taper(float d)
        {
            float t = Math.Min(1f, Math.Max(0f, d / 16f));
            return t * t * (3f - 2f * t);
        }

        public float HeightAt(float gx)
        {
            float lx = gx - X;
            if (lx < 0 || lx >= W || H.Length == 0) return 0f;
            int i = Math.Min(H.Length - 1, (int)(lx / Cfg.Bucket));
            return H[i] * Taper(Math.Min(lx, W - lx));
        }

        public void Add(float volume, float gx, int radius)
        {
            int n = H.Length;
            int c = (int)Math.Floor((gx - X) / Cfg.Bucket);
            float total = 0f;
            for (int k = -radius; k <= radius; k++) total += radius + 1 - Math.Abs(k);
            for (int k = -radius; k <= radius; k++)
            {
                int i = c + k;
                if (i < 0 || i >= n) continue;
                H[i] += (volume / Cfg.Bucket) * (radius + 1 - Math.Abs(k)) / total;
            }
            Active = true;
        }
    }

    internal sealed class World
    {
        // rate = flakes/s per 1000 px of width, wind = amplitude px/s
        public static readonly float[] Rate = { 5f, 11f, 26f, 60f };
        public static readonly float[] Wind = { 10f, 18f, 30f, 85f };

        public Mon[] Monitors = new Mon[0];
        public int Intensity = 1;
        public bool Accumulate = true;
        public float Throttle = 1f;     // 0..1, set by the resource governor
        public bool Rain;               // weather mode: rain instead of snow
        const float RainK = 6f;         // rain drops spawned per snow flake

        public Flake[] Flakes = new Flake[Cfg.MaxFlakes + 300];
        public int FlakeCount;
        public readonly Dictionary<int, Pile> Piles = new Dictionary<int, Pile>();
        public readonly WinRect[] Wins = new WinRect[Cfg.MaxWins];   // front-to-back
        public int WinCount;
        readonly Plat[] plats = new Plat[Cfg.MaxPlats];
        int platCount;

        double time, spawnAcc;
        readonly Random rnd = new Random();
        readonly List<int> tmpIds = new List<int>();
        readonly float[] segA0 = new float[64], segA1 = new float[64], segB0 = new float[64], segB1 = new float[64];

        public World()
        {
            for (int i = 0; i < Wins.Length; i++) Wins[i] = new WinRect();
        }

        float R(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }

        float TotalWidth()
        {
            float s = 0f;
            for (int i = 0; i < Monitors.Length; i++) s += Monitors[i].W;
            return s;
        }

        public void Prefill()
        {
            // raindrops fall fast: more of them, but they stay in the air ~1.5 s instead of ~9 s
            int n = Math.Min(300, (int)(Rate[Intensity] * (Rain ? RainK : 1f) * TotalWidth() / 1000f * (Rain ? 1.5f : 9f) * Throttle));
            for (int i = 0; i < n; i++) SpawnFlake(true);
        }

        /// <summary>Switch snow / rain (clears the air and refills it with the other kind).</summary>
        public void SetRain(bool rain)
        {
            if (rain == Rain) return;
            Rain = rain;
            FlakeCount = 0;
            Prefill();
        }

        void SpawnFlake(bool prefill)
        {
            if (Monitors.Length == 0 || FlakeCount >= Cfg.MaxFlakes) return;
            float r = R(0f, TotalWidth());
            Mon m = Monitors[0];
            for (int i = 0; i < Monitors.Length; i++)
            {
                if (r < Monitors[i].W) { m = Monitors[i]; break; }
                r -= Monitors[i].W;
            }
            float z = (float)rnd.NextDouble();
            if (Rain)
            {
                Flake d = new Flake();
                d.X = R(m.X - 80f, m.X + m.W + 80f);
                d.Y = prefill ? R(m.Y, m.Y + m.H) : m.Y - 24f;
                d.Vy = 520f + 380f * z;
                d.Size = 8f + 14f * z;            // streak length
                d.Alpha = 0.30f + 0.35f * z;
                d.Z = z; d.Rain = true;
                Flakes[FlakeCount++] = d;
                return;
            }
            float size = 1.6f + 4.0f * z * z;
            Flake f = new Flake();
            f.X = R(m.X - 60f, m.X + m.W + 60f);
            f.Y = prefill ? R(m.Y, m.Y + m.H) : m.Y - 8f;
            f.Vy = 45f + 120f * z;
            f.Size = size; f.Alpha = 0.55f + 0.45f * z;
            f.Phase = R(0f, 6.2831853f); f.SwayAmp = R(4f, 16f); f.SwayFreq = R(0.6f, 1.8f);
            f.Z = z; f.Volume = 0.4f * size * size;
            Flakes[FlakeCount++] = f;
        }

        void SpawnLump(float x, float y, float vx, float vy, float volume, int ignoreId)
        {
            if (FlakeCount >= Flakes.Length) return;
            Flake f = new Flake();
            f.X = x; f.Y = y; f.Vx = vx; f.Vy = vy;
            f.Size = Math.Min((float)Math.Sqrt(volume) * 0.95f, 9f); f.Alpha = 1f;
            f.Z = 1f; f.Lump = true; f.IgnoreId = ignoreId; f.Volume = volume;
            Flakes[FlakeCount++] = f;
        }

        float CurrentWind()
        {
            return Wind[Intensity] * (0.6f * (float)Math.Sin(time * 0.23) + 0.4f * (float)Math.Sin(time * 0.61 + 1.3));
        }

        /// <summary>Move flakes one step (every frame).</summary>
        public void Step(float dt)
        {
            if (Monitors.Length == 0) return;
            time += dt;
            spawnAcc += Rate[Intensity] * (Rain ? RainK : 1f) * TotalWidth() / 1000f * Throttle * dt;
            int cap = Math.Max(20, (int)(Cfg.MaxFlakes * Throttle));
            while (spawnAcc >= 1.0)
            {
                spawnAcc -= 1.0;
                if (FlakeCount < cap) SpawnFlake(false);
            }

            float wind = CurrentWind();
            float maxY = float.MinValue, minX = float.MaxValue, maxX = float.MinValue;
            for (int i = 0; i < Monitors.Length; i++)
            {
                maxY = Math.Max(maxY, Monitors[i].Y + Monitors[i].H);
                minX = Math.Min(minX, Monitors[i].X);
                maxX = Math.Max(maxX, Monitors[i].X + Monitors[i].W);
            }
            maxY += 30f; minX -= 80f; maxX += 80f;

            int idx = 0;
            while (idx < FlakeCount)
            {
                Flake f = Flakes[idx];
                float prevY = f.Y;
                if (f.Lump)
                {
                    f.Vy = Math.Min(f.Vy + 1000f * dt, 1100f);
                    f.Vx *= (1f - 0.6f * dt);
                }
                else if (f.Rain)
                {
                    f.Vx += (wind * 2.5f - f.Vx) * Math.Min(1f, dt * 3f);   // slightly slanted rain
                }
                else
                {
                    f.Phase += f.SwayFreq * dt;
                    float target = wind * (0.4f + 0.8f * f.Z) + (float)Math.Sin(f.Phase) * f.SwayAmp;
                    f.Vx += (target - f.Vx) * Math.Min(1f, dt * 2f);
                }
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;

                if (f.IgnoreId != 0)
                {
                    Pile ip;
                    if (!Piles.TryGetValue(f.IgnoreId, out ip) || f.Y > ip.Y + 30f) f.IgnoreId = 0;
                }

                bool remove = false;
                if (f.Y > prevY)
                {
                    float bestSurf = float.MaxValue;
                    Pile bestPile = null;
                    for (int p = 0; p < platCount; p++)
                    {
                        if (f.X < plats[p].X0 || f.X > plats[p].X1 || prevY > plats[p].Y ||
                            f.Y <= plats[p].Y - 24f || plats[p].Id == f.IgnoreId) continue;
                        Pile pile;
                        if (!Piles.TryGetValue(plats[p].Id, out pile)) continue;
                        float surf = plats[p].Y - pile.HeightAt(f.X);
                        if (prevY <= surf && f.Y > surf && surf < bestSurf) { bestSurf = surf; bestPile = pile; }
                    }
                    if (bestPile != null)
                    {
                        if (Accumulate && !f.Rain)
                            bestPile.Add(f.Volume, f.X, f.Lump ? 3 + (int)(Math.Sqrt(f.Volume) / 2) : 3);
                        remove = true;
                    }
                }

                if (f.Y > maxY) remove = true;
                if (f.X < minX) { if (f.Lump) remove = true; else f.X = maxX; }
                else if (f.X > maxX) { if (f.Lump) remove = true; else f.X = minX; }

                if (remove) { Flakes[idx] = Flakes[FlakeCount - 1]; FlakeCount--; }
                else { Flakes[idx] = f; idx++; }
            }
        }

        // ------------------------------------------------------------ windows

        public void BeginWindows() { WinCount = 0; }

        public void AddWindow(int id, float x, float y, float w, float h, bool fullscreen)
        {
            if (WinCount >= Wins.Length) return;
            WinRect r = Wins[WinCount++];
            r.Id = id; r.X = x; r.Y = y; r.W = w; r.H = h; r.Fullscreen = fullscreen;
        }

        public void EndWindows(double now)
        {
            tmpIds.Clear();
            for (int i = 0; i < WinCount; i++)
            {
                WinRect w = Wins[i];
                if (w.Fullscreen) continue;
                tmpIds.Add(w.Id);
                Pile p;
                if (Piles.TryGetValue(w.Id, out p))
                {
                    float dtp = (float)Math.Max(0.0, now - p.LastSeen);
                    float dist = Math.Abs(w.X - p.X) + Math.Abs(w.Y - p.Y);
                    p.MoveAccum = p.MoveAccum * (float)Math.Pow(0.85, dtp * 30f) + dist;
                    p.Resize(w);
                    p.LastSeen = now;
                    p.Visible = true;
                    // window is being dragged: shake the snow off
                    if (p.MoveAccum > 90f && now > p.ShakeCooldown && p.Active)
                    {
                        p.ShakeCooldown = now + 1.5;
                        p.MoveAccum = 0f;
                        p.Slides.Clear();
                        p.Slides.Add(MakeSlide(p.H.Length / 2, p.H.Length, 12, Cfg.LumpVol * 3f));
                    }
                }
                else Piles[w.Id] = new Pile(w, now);
            }
            // piles of windows that are not visible now: keep for 5 minutes (other desktop, minimized)
            List<int> dead = null;
            foreach (KeyValuePair<int, Pile> kv in Piles)
            {
                if (tmpIds.Contains(kv.Key)) continue;
                kv.Value.Visible = false;
                if (now - kv.Value.LastSeen > 300.0)
                {
                    if (dead == null) dead = new List<int>();
                    dead.Add(kv.Key);
                }
            }
            if (dead != null) for (int i = 0; i < dead.Count; i++) Piles.Remove(dead[i]);
            ComputePlatforms();
        }

        static Slide MakeSlide(int center, int half, int ticks, float lumpVol)
        {
            Slide s = new Slide();
            s.Center = center; s.Half = half; s.Ticks = ticks; s.LumpVol = lumpVol;
            return s;
        }

        void ComputePlatforms()
        {
            platCount = 0;
            for (int i = 0; i < WinCount; i++)
            {
                WinRect w = Wins[i];
                if (w.Fullscreen) continue;
                float y = w.Y, cx = w.X + w.W / 2f;
                bool onTop = false;
                for (int m = 0; m < Monitors.Length; m++)
                    if (y <= Monitors[m].Y + 1 && cx >= Monitors[m].X && cx <= Monitors[m].X + Monitors[m].W) onTop = true;
                if (onTop) continue;

                float[] a0 = segA0, a1 = segA1, b0 = segB0, b1 = segB1;
                int na = 1;
                a0[0] = w.X + 6f; a1[0] = w.X + w.W - 6f;
                for (int j = 0; j < i && na > 0; j++)
                {
                    WinRect r = Wins[j];
                    if (!(r.Y < y && r.Y + r.H > y)) continue;
                    int nb = 0;
                    for (int s = 0; s < na; s++)
                    {
                        if (r.X + r.W <= a0[s] || r.X >= a1[s]) { if (nb < 63) { b0[nb] = a0[s]; b1[nb] = a1[s]; nb++; } continue; }
                        if (r.X > a0[s] && nb < 63) { b0[nb] = a0[s]; b1[nb] = r.X; nb++; }
                        if (r.X + r.W < a1[s] && nb < 63) { b0[nb] = r.X + r.W; b1[nb] = a1[s]; nb++; }
                    }
                    float[] t0 = a0, t1 = a1; a0 = b0; a1 = b1; b0 = t0; b1 = t1; na = nb;
                }
                for (int s = 0; s < na; s++)
                {
                    if (a1[s] - a0[s] > 6f && platCount < plats.Length)
                    {
                        plats[platCount].Id = w.Id; plats[platCount].Y = y;
                        plats[platCount].X0 = a0[s]; plats[platCount].X1 = a1[s];
                        platCount++;
                    }
                }
            }
        }

        // ------------------------------------------------------------ drift physics

        /// <summary>Slopes, edges, avalanches (about 20 times a second).</summary>
        public void TickPiles(float dt)
        {
            foreach (KeyValuePair<int, Pile> kv in Piles)
            {
                Pile pile = kv.Value;
                if (!pile.Visible || !pile.Active) continue;
                float[] h = pile.H;
                int n = h.Length;
                if (n < 3) continue;

                if (Rain)   // drifts melt in the rain
                    for (int i = 0; i < n; i++)
                    {
                        float v = h[i] - (0.08f + 0.05f * h[i]) * dt;
                        h[i] = v < 0f ? 0f : v;
                    }

                // angle of repose
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < n - 1; i++)
                    {
                        float d = h[i] - h[i + 1];
                        if (d > Cfg.Repose) { float t = (d - Cfg.Repose) * 0.3f; h[i] -= t; h[i + 1] += t; }
                        else if (d < -Cfg.Repose) { float t = (-d - Cfg.Repose) * 0.3f; h[i] += t; h[i + 1] -= t; }
                    }
                }
                // gentle smoothing (in place, remembering the previous value)
                float prev = h[0];
                for (int i = 1; i < n - 1; i++)
                {
                    float cur = h[i];
                    h[i] = cur + 0.08f * (prev + h[i + 1] - 2f * cur);
                    prev = cur;
                }

                // snow trickles off the window edges
                const float lim = 1f;
                if (h[0] > lim) { float d = (h[0] - lim) * 0.5f; h[0] -= d; pile.EdgeL += d * Cfg.Bucket; }
                if (h[n - 1] > lim) { float d = (h[n - 1] - lim) * 0.5f; h[n - 1] -= d; pile.EdgeR += d * Cfg.Bucket; }
                float topY = pile.Y;
                while (pile.EdgeL >= 6f) { pile.EdgeL -= 6f; SpawnLump(pile.X - 1f, topY - 1f, -R(8f, 30f), 0f, 6f, 0); }
                while (pile.EdgeR >= 6f) { pile.EdgeR -= 6f; SpawnLump(pile.X + pile.W + 1f, topY - 1f, R(8f, 30f), 0f, 6f, 0); }

                // drift too high: avalanche
                if (pile.Slides.Count == 0)
                {
                    int mi = 0;
                    for (int i = 1; i < n; i++) if (h[i] > h[mi]) mi = i;
                    if (h[mi] > Cfg.MaxPile)
                        pile.Slides.Add(MakeSlide(mi, rnd.Next(8, 25), 22, Cfg.LumpVol));
                }

                // process avalanches: snow leaves the drift and falls as lumps
                int k = 0;
                while (k < pile.Slides.Count)
                {
                    Slide sl = pile.Slides[k];
                    int lo = Math.Max(0, sl.Center - sl.Half), hi = Math.Min(n - 1, sl.Center + sl.Half);
                    for (int i = lo; i <= hi; i++)
                    {
                        float u = Math.Abs(i - sl.Center) / (sl.Half + 1f);
                        float wgt = 0.35f + 0.65f * (1f - u * u);
                        float r = Math.Min(h[i], (h[i] * 0.12f + 0.12f) * wgt);
                        h[i] -= r;
                        sl.Acc += r * Cfg.Bucket;
                    }
                    while (sl.Acc >= sl.LumpVol)
                    {
                        sl.Acc -= sl.LumpVol;
                        if (lo <= hi)
                        {
                            int bi = rnd.Next(lo, hi + 1);
                            SpawnLump(pile.X + (bi + (float)rnd.NextDouble()) * Cfg.Bucket, topY - h[bi] * 0.6f,
                                R(-14f, 14f), R(0f, 40f), sl.LumpVol, kv.Key);
                        }
                    }
                    sl.Ticks--;
                    if (sl.Ticks <= 0) pile.Slides.RemoveAt(k); else k++;
                }

                float mx = 0f;
                for (int i = 0; i < n; i++) if (h[i] > mx) mx = h[i];
                if (mx < 0.02f && pile.Slides.Count == 0) pile.Active = false;
            }
        }

        public void ShakeAll()
        {
            foreach (KeyValuePair<int, Pile> kv in Piles)
            {
                if (!kv.Value.Active) continue;
                kv.Value.Slides.Clear();
                kv.Value.Slides.Add(MakeSlide(kv.Value.H.Length / 2, kv.Value.H.Length, 14, Cfg.LumpVol * 4f));
            }
        }

        // ------------------------------------------------------------ render data

        /// <summary>Smoothed heights and visible column runs for every window with snow.</summary>
        public void PrepareAll()
        {
            for (int index = 0; index < WinCount; index++)
            {
                WinRect w = Wins[index];
                Pile pile;
                if (w.Fullscreen) continue;
                if (!Piles.TryGetValue(w.Id, out pile)) continue;
                if (!pile.Active) { pile.SegCount = 0; continue; }
                int n = pile.H.Length;
                float yTest = w.Y - 1.5f;
                for (int i = 0; i < n; i++)
                {
                    float a = pile.H[Math.Max(0, i - 1)], b = pile.H[i], c = pile.H[Math.Min(n - 1, i + 1)];
                    float dl = i * Cfg.Bucket + Cfg.Bucket / 2f;
                    pile.Hs[i] = (a + 2f * b + c) / 4f * Pile.Taper(Math.Min(dl, w.W - dl));
                }
                int segs = 0, run = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool vis = false;
                    if (i < n && pile.Hs[i] >= 0.3f)
                    {
                        vis = true;
                        float gx = w.X + (i + 0.5f) * Cfg.Bucket;
                        for (int j = 0; j < index; j++)
                        {
                            WinRect r = Wins[j];
                            if (r.Y < yTest && r.Y + r.H > yTest && gx >= r.X && gx <= r.X + r.W) { vis = false; break; }
                        }
                    }
                    if (vis) { if (run < 0) run = i; }
                    else if (run >= 0)
                    {
                        if (segs < pile.SegA.Length) { pile.SegA[segs] = run; pile.SegB[segs] = i - 1; segs++; }
                        run = -1;
                    }
                }
                pile.SegCount = segs;
            }
        }
    }
}
