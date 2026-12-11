// Software renderer: draws straight into a 32-bit premultiplied-alpha DIB section that is handed to
// UpdateLayeredWindow. No GDI+ in the frame loop and no per-frame allocations.
using System;

namespace Snowfall
{
    /// <summary>Pre-rendered premultiplied flake sprites: size levels x opacity levels.</summary>
    internal static class Sprites
    {
        public const int NS = 10, NA = 4;
        public static readonly float[] AlphaLevel = { 0.6f, 0.75f, 0.9f, 1f };
        public static readonly int[] Side = new int[NS * NA];
        public static readonly uint[][] Data = new uint[NS * NA][];

        static Sprites()
        {
            for (int si = 0; si < NS; si++)
            {
                float d = 1.6f + si * (9.4f / (NS - 1));
                int s = (int)Math.Ceiling(d) + 4;
                for (int ai = 0; ai < NA; ai++)
                {
                    uint[] px = new uint[s * s];
                    float c = s / 2f, a = AlphaLevel[ai];
                    for (int y = 0; y < s; y++)
                    {
                        for (int x = 0; x < s; x++)
                        {
                            float dx = x + 0.5f - c, dy = y + 0.5f - c;
                            float r = (float)Math.Sqrt(dx * dx + dy * dy);
                            float core = Clamp01(d / 2f + 0.5f - r);
                            float halo = Clamp01(d / 2f + 1.4f - r) * 0.22f;
                            float ca = core * a;
                            float ha = halo * a * (1f - core);
                            float alpha = ca + ha;                               // total coverage
                            float red = 255f * ca + 140f * ha;                   // premultiplied
                            float green = 255f * ca + 170f * ha;
                            float blue = 255f * ca + 225f * ha;
                            px[y * s + x] = Pack(alpha * 255f, red, green, blue);
                        }
                    }
                    Side[si * NA + ai] = s;
                    Data[si * NA + ai] = px;
                }
            }
        }

        static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }

        static uint Pack(float a, float r, float g, float b)
        {
            return ((uint)(a + 0.5f) << 24) | ((uint)(Math.Min(255f, r) + 0.5f) << 16) |
                   ((uint)(Math.Min(255f, g) + 0.5f) << 8) | (uint)(Math.Min(255f, b) + 0.5f);
        }
    }

    internal sealed unsafe class Surface : IDisposable
    {
        public readonly Mon M;
        readonly IntPtr hdcScreen, hdcMem, hBmp, hOld;
        readonly uint* px;
        readonly int w, h;
        bool noZeroMemory;

        public Surface(Mon m)
        {
            M = m; w = m.W; h = m.H;
            hdcScreen = Native.GetDC(IntPtr.Zero);
            hdcMem = Native.CreateCompatibleDC(hdcScreen);
            BITMAPINFO bi = new BITMAPINFO();
            bi.bmiHeader.biSize = 40;
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h;          // top-down
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            IntPtr bits;
            hBmp = Native.CreateDIBSection(hdcMem, ref bi, 0, out bits, IntPtr.Zero, 0);
            if (hBmp == IntPtr.Zero || bits == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed");
            px = (uint*)bits.ToPointer();
            hOld = Native.SelectObject(hdcMem, hBmp);
        }

        void Clear()
        {
            if (!noZeroMemory)
            {
                try { Native.ZeroMemory(new IntPtr(px), new UIntPtr((uint)(w * h * 4))); return; }
                catch (EntryPointNotFoundException) { noZeroMemory = true; }
            }
            ulong* p = (ulong*)px;
            int n = w * h / 2;
            for (int i = 0; i < n; i++) p[i] = 0;
        }

        /// <summary>Draw drifts and flakes and push the frame to the layered window.</summary>
        public void Render(World world, IntPtr hwnd)
        {
            Clear();
            DrawDrifts(world);
            DrawFlakes(world);

            POINT dst = new POINT(); dst.X = M.X; dst.Y = M.Y;
            SIZE size = new SIZE(); size.CX = w; size.CY = h;
            POINT src = new POINT();
            BLENDFUNCTION bf = new BLENDFUNCTION();
            bf.BlendOp = 0; bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1;   // AC_SRC_OVER, per-pixel alpha
            Native.UpdateLayeredWindow(hwnd, hdcScreen, ref dst, ref size, hdcMem, ref src, 0, ref bf, Native.ULW_ALPHA);
        }

        // premultiplied source-over for one pixel
        static void Over(uint* p, uint s)
        {
            uint sa = s >> 24;
            if (sa == 255) { *p = s; return; }
            if (sa == 0) return;
            uint d = *p, inv = 255 - sa;
            uint a = sa + (((d >> 24) * inv + 127) / 255);
            uint r = ((s >> 16) & 255) + ((((d >> 16) & 255) * inv + 127) / 255);
            uint g = ((s >> 8) & 255) + ((((d >> 8) & 255) * inv + 127) / 255);
            uint b = (s & 255) + (((d & 255) * inv + 127) / 255);
            *p = (a << 24) | (Math.Min(r, 255u) << 16) | (Math.Min(g, 255u) << 8) | Math.Min(b, 255u);
        }

        const uint SnowBody = 0xFFF7FBFF;   // opaque white-blue

        void DrawDrifts(World world)
        {
            for (int wi = 0; wi < world.WinCount; wi++)
            {
                WinRect win = world.Wins[wi];
                if (win.Fullscreen) continue;
                Pile pile;
                if (!world.Piles.TryGetValue(win.Id, out pile) || pile.SegCount == 0) continue;
                float baseY = win.Y - M.Y, left = win.X - M.X;
                if (baseY < -40f || baseY > h + 2 || left > w || left + win.W < 0) continue;
                int yEnd = (int)Math.Floor(baseY) + 1;      // exclusive: covers the window's top border
                for (int sIdx = 0; sIdx < pile.SegCount; sIdx++)
                {
                    int i0 = pile.SegA[sIdx], i1 = pile.SegB[sIdx];
                    int cx0 = (int)Math.Floor(left + i0 * Cfg.Bucket);
                    int cx1 = (int)Math.Ceiling(left + (i1 + 1) * Cfg.Bucket) - 1;
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        if (cx < 0 || cx >= w) continue;
                        float t = (cx + 0.5f - left) / Cfg.Bucket - 0.5f;
                        int k = (int)Math.Floor(t);
                        float f = t - k;
                        float h0 = (k >= i0 && k <= i1) ? pile.Hs[k] : 0f;
                        float h1 = (k + 1 >= i0 && k + 1 <= i1) ? pile.Hs[k + 1] : 0f;
                        float hh = h0 + (h1 - h0) * f;
                        if (hh < 0.3f) continue;
                        float top = baseY - hh;
                        int yTop = (int)Math.Floor(top);
                        float cov = 1f - (top - yTop);
                        for (int y = yTop; y < yEnd; y++)
                        {
                            if (y < 0 || y >= h) continue;
                            uint* p = px + y * w + cx;
                            if (y == yTop)
                            {
                                // thin bluish outline so the drift stands out on white windows
                                uint a = (uint)(120f * cov);
                                uint col = (a << 24) | ((150 * a / 255) << 16) | ((178 * a / 255) << 8) | (222 * a / 255);
                                Over(p, col);
                            }
                            else *p = SnowBody;
                        }
                    }
                }
            }
        }

        /// <summary>Raindrop: a short streak along the velocity vector, fading toward the tail.</summary>
        void DrawDrop(Flake f)
        {
            float v = (float)Math.Sqrt(f.Vx * f.Vx + f.Vy * f.Vy);
            int len = (int)f.Size;
            if (v < 1f || len < 3) return;
            float ux = f.Vx / v, uy = f.Vy / v;
            float hx = f.X - M.X, hy = f.Y - M.Y;         // head of the drop
            int thick = f.Z >= 0.5f ? 2 : 1;
            for (int k = 0; k < len; k++)
            {
                int y = (int)(hy - uy * k);
                if (y < 0 || y >= h) continue;
                int x = (int)(hx - ux * k);
                uint al = (uint)(f.Alpha * (1f - (float)k / len) * 255f);
                uint col = (al << 24) | ((200 * al / 255) << 16) | ((224 * al / 255) << 8) | (255 * al / 255);
                for (int t = 0; t < thick; t++)
                {
                    int xx = x + t;
                    if (xx >= 0 && xx < w) Over(px + y * w + xx, col);
                }
            }
        }

        void DrawFlakes(World world)
        {
            int count = world.FlakeCount;
            Flake[] fl = world.Flakes;
            for (int i = 0; i < count; i++)
            {
                Flake f = fl[i];
                if (f.Rain) { DrawDrop(f); continue; }
                int si = (int)((f.Size - 1.6f) / (9.4f / (Sprites.NS - 1)) + 0.5f);
                if (si < 0) si = 0; else if (si >= Sprites.NS) si = Sprites.NS - 1;
                int ai = (int)((f.Alpha - 0.55f) / 0.45f * 3.999f);
                if (ai < 0) ai = 0; else if (ai >= Sprites.NA) ai = Sprites.NA - 1;
                int sp = si * Sprites.NA + ai;
                int s = Sprites.Side[sp];
                uint[] data = Sprites.Data[sp];
                int x0 = (int)(f.X - M.X - s / 2f), y0 = (int)(f.Y - M.Y - s / 2f);
                if (x0 + s <= 0 || y0 + s <= 0 || x0 >= w || y0 >= h) continue;
                for (int yy = 0; yy < s; yy++)
                {
                    int y = y0 + yy;
                    if (y < 0 || y >= h) continue;
                    for (int xx = 0; xx < s; xx++)
                    {
                        int x = x0 + xx;
                        if (x < 0 || x >= w) continue;
                        uint c = data[yy * s + xx];
                        if (c != 0) Over(px + y * w + x, c);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (hdcMem != IntPtr.Zero)
            {
                Native.SelectObject(hdcMem, hOld);
                Native.DeleteObject(hBmp);
                Native.DeleteDC(hdcMem);
            }
            if (hdcScreen != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, hdcScreen);
        }
    }
}
