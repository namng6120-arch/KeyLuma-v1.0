using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace AulaRgbStudio
{
    public enum SampleFitMode
    {
        Stretch,
        Cover,
        Contain
    }

    public enum LoopMode
    {
        Forward,
        Reverse,
        PingPong
    }

    public enum AnimDirection
    {
        Right,
        Left,
        Up,
        Down
    }

    /// <summary>
    /// Combines ALL Lumen 75 streamed animation modes + Keylux / S75Pro GIF & custom effects!
    /// </summary>
    public enum EffectSourceKind
    {
        GifAnimation,      // Lumen75 "Image" + Keylux GIF engine
        Stream,            // Lumen75 "Stream" (1-7 user colors flow across board)
        Breathing,         // Lumen75 "Breathing" (fades in & out, cycling user colors)
        Wave,              // Lumen75 "Wave" (bright crest sweeping over user colors)
        Sparkle,           // Lumen75 "Sparkle" (twinkling in user colors over dim glow)
        Gradient,          // Lumen75 "Gradient" (user colors spread still across board)
        Fire,              // Lumen75 "Fire" (flames rising from edge in user colors)
        Aurora,            // Lumen75 "Aurora" (drifting curtains of light)
        Ripple,            // Lumen75 "Ripple" (expanding rings across keys)
        Comet,             // Lumen75 "Comet" (racing perimeter comet with fading tail)
        MatrixRain,        // Classic cyber matrix rain
        HeartbeatPulse     // ECG pulse wave
    }

    public enum KeyMaskMode
    {
        Animated,
        StaticColor,
        Off
    }

    public class KeyOverride
    {
        public KeyMaskMode Mode { get; set; }
        public RgbColor StaticRgb { get; set; }
        public KeyOverride() { Mode = KeyMaskMode.Animated; StaticRgb = RgbColor.White; }
    }

    public class RenderSettings
    {
        public EffectSourceKind Source { get; set; }
        public SampleFitMode FitMode { get; set; }
        public LoopMode LoopMode { get; set; }
        public AnimDirection Direction { get; set; }
        public bool AreaAverageSampling { get; set; }
        public float Speed { get; set; }          // 0.1 .. 4.0
        public int TargetFps { get; set; }        // 5 .. 21
        public float Brightness { get; set; }     // 0.0 .. 1.0
        public float Saturation { get; set; }     // 0.0 .. 2.0
        public float Gamma { get; set; }          // 0.4 .. 2.5
        public float HueShiftDeg { get; set; }    // -180 .. +180
        public int BlackFloor { get; set; }       // 0 .. 60
        public float Zoom { get; set; }           // 0.5 .. 3.0
        public float PanX { get; set; }           // -1.0 .. +1.0
        public float PanY { get; set; }           // -1.0 .. +1.0
        public bool FlipX { get; set; }
        public bool FlipY { get; set; }
        public int RotateSteps { get; set; }      // 0, 1, 2, 3 (x90 deg)
        public List<RgbColor> Palette { get; set; } // 1..7 user colors (Lumen 75 style!)
        public float CalibR { get; set; }
        public float CalibG { get; set; }
        public float CalibB { get; set; }

        public RenderSettings()
        {
            Source = EffectSourceKind.GifAnimation;
            FitMode = SampleFitMode.Stretch;
            LoopMode = LoopMode.Forward;
            Direction = AnimDirection.Right;
            AreaAverageSampling = true;
            Speed = 1.0f;
            TargetFps = 20;
            Brightness = 1.0f;
            Saturation = 1.15f;
            Gamma = 1.0f;
            HueShiftDeg = 0f;
            BlackFloor = 8;
            Zoom = 1.0f;
            PanX = 0f;
            PanY = 0f;
            FlipX = false;
            FlipY = false;
            RotateSteps = 0;
            Palette = new List<RgbColor>
            {
                new RgbColor(255, 20, 147),
                new RgbColor(139, 92, 246),
                new RgbColor(0, 210, 255)
            };
            CalibR = 1.0f;
            CalibG = 1.0f;
            CalibB = 1.0f;
        }
    }

    public sealed class DecodedGifFrame
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public byte[] Bgra { get; set; }
        public int DelayMs { get; set; }
    }

    public sealed class LoadedAnimation : IDisposable
    {
        public string FilePath { get; set; }
        public string Name { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public List<DecodedGifFrame> Frames { get; private set; }
        public int TotalDurationMs { get; private set; }
        public Bitmap Thumbnail { get; private set; }

        public LoadedAnimation()
        {
            Frames = new List<DecodedGifFrame>();
        }

        public static LoadedAnimation LoadFromFile(string path, int maxFrames = 360)
        {
            using (var input = File.OpenRead(path))
                return Load(input, path, Path.GetFileName(path), maxFrames);
        }

        internal static LoadedAnimation Load(Stream input, string path, string name, int maxFrames)
        {
            var anim = new LoadedAnimation
            {
                FilePath = path,
                Name = name
            };

            using (var img = Image.FromStream(input))
            {
                int frameCount = 1;
                FrameDimension dim = null;
                try
                {
                    if (img.FrameDimensionsList.Length > 0)
                    {
                        dim = new FrameDimension(img.FrameDimensionsList[0]);
                        frameCount = Math.Max(1, img.GetFrameCount(dim));
                    }
                }
                catch { frameCount = 1; }

                int[] delays = new int[frameCount];
                for (int i = 0; i < frameCount; i++) delays[i] = 50;
                try
                {
                    if (Array.IndexOf(img.PropertyIdList, 0x5100) >= 0)
                    {
                        PropertyItem prop = img.GetPropertyItem(0x5100);
                        if (prop != null && prop.Value != null)
                        {
                            for (int i = 0; i < frameCount && (i * 4 + 3) < prop.Value.Length; i++)
                            {
                                int cs = BitConverter.ToInt32(prop.Value, i * 4);
                                int ms = cs * 10;
                                if (ms <= 15) ms = 50;
                                if (ms > 3000) ms = 3000;
                                delays[i] = ms;
                            }
                        }
                    }
                }
                catch { }

                int targetW = img.Width;
                int targetH = img.Height;
                if (targetW > 160 || targetH > 120)
                {
                    float scale = Math.Min(160f / targetW, 120f / targetH);
                    targetW = Math.Max(16, (int)Math.Round(targetW * scale));
                    targetH = Math.Max(6, (int)Math.Round(targetH * scale));
                }

                anim.Width = targetW;
                anim.Height = targetH;

                int step = frameCount > maxFrames ? (int)Math.Ceiling((double)frameCount / maxFrames) : 1;
                int totalMs = 0;

                using (var bmp = new Bitmap(targetW, targetH, PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;

                    for (int i = 0; i < frameCount; i += step)
                    {
                        if (dim != null && frameCount > 1)
                            img.SelectActiveFrame(dim, i);

                        g.Clear(Color.Black);
                        g.DrawImage(img, 0, 0, targetW, targetH);

                        if (anim.Thumbnail == null)
                            anim.Thumbnail = new Bitmap(bmp);

                        var bd = bmp.LockBits(new Rectangle(0, 0, targetW, targetH), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                        byte[] bytes = new byte[targetW * targetH * 4];
                        try { Marshal.Copy(bd.Scan0, bytes, 0, bytes.Length); }
                        finally { bmp.UnlockBits(bd); }

                        int combinedDelay = 0;
                        for (int s = 0; s < step && (i + s) < frameCount; s++)
                            combinedDelay += delays[i + s];

                        anim.Frames.Add(new DecodedGifFrame
                        {
                            Width = targetW,
                            Height = targetH,
                            Bgra = bytes,
                            DelayMs = Math.Max(20, combinedDelay)
                        });
                        totalMs += Math.Max(20, combinedDelay);
                    }
                }
                anim.TotalDurationMs = Math.Max(50, totalMs);
            }
            return anim;
        }

        public int FrameIndexAtTime(double elapsedMs, LoopMode loopMode)
        {
            int n = Frames.Count;
            if (n <= 1) return 0;

            if (loopMode == LoopMode.PingPong && n > 2)
            {
                double cycle = TotalDurationMs * 2.0;
                double t = ((elapsedMs % cycle) + cycle) % cycle;
                if (t >= TotalDurationMs) t = cycle - t;
                return FindFrameByTime(t);
            }
            else if (loopMode == LoopMode.Reverse)
            {
                double t = TotalDurationMs - (((elapsedMs % TotalDurationMs) + TotalDurationMs) % TotalDurationMs);
                return FindFrameByTime(t);
            }
            else
            {
                double t = ((elapsedMs % TotalDurationMs) + TotalDurationMs) % TotalDurationMs;
                return FindFrameByTime(t);
            }
        }

        private int FindFrameByTime(double tMs)
        {
            double acc = 0;
            for (int i = 0; i < Frames.Count; i++)
            {
                acc += Frames[i].DelayMs;
                if (tMs < acc) return i;
            }
            return Frames.Count - 1;
        }

        public void Dispose()
        {
            if (Thumbnail != null) { Thumbnail.Dispose(); Thumbnail = null; }
            Frames.Clear();
        }
    }

    public static class ScreenGifEncoder
    {
        public static List<ScreenFrameData> EncodeForScreen(string imagePath, ScreenSpec spec, bool coverMode, float panX, float panY, float zoom, int maxFrames, out List<Bitmap> previewBitmaps)
        {
            var result = new List<ScreenFrameData>();
            previewBitmaps = new List<Bitmap>();
            int limit = Math.Max(1, Math.Min(maxFrames, spec.MaxFrames));

            using (var img = Image.FromFile(imagePath))
            {
                int frameCount = 1;
                FrameDimension dim = null;
                try
                {
                    if (img.FrameDimensionsList.Length > 0)
                    {
                        dim = new FrameDimension(img.FrameDimensionsList[0]);
                        frameCount = Math.Max(1, img.GetFrameCount(dim));
                    }
                }
                catch { frameCount = 1; }

                int[] delays = new int[frameCount];
                for (int i = 0; i < frameCount; i++) delays[i] = 50;
                try
                {
                    if (Array.IndexOf(img.PropertyIdList, 0x5100) >= 0)
                    {
                        PropertyItem prop = img.GetPropertyItem(0x5100);
                        if (prop != null && prop.Value != null)
                        {
                            for (int i = 0; i < frameCount && (i * 4 + 3) < prop.Value.Length; i++)
                            {
                                int ms = BitConverter.ToInt32(prop.Value, i * 4) * 10;
                                delays[i] = Math.Max(30, Math.Min(500, ms <= 15 ? 50 : ms));
                            }
                        }
                    }
                }
                catch { }

                int outCount = Math.Min(frameCount, limit);
                double step = (double)frameCount / outCount;

                for (int k = 0; k < outCount; k++)
                {
                    int srcIdx = Math.Min(frameCount - 1, (int)Math.Floor(k * step));
                    if (dim != null && frameCount > 1) img.SelectActiveFrame(dim, srcIdx);

                    var bmp = new Bitmap(spec.Width, spec.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Black);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                        float sx = (float)spec.Width / img.Width;
                        float sy = (float)spec.Height / img.Height;
                        float baseScale = coverMode ? Math.Max(sx, sy) : Math.Min(sx, sy);
                        float scale = baseScale * Math.Max(0.5f, zoom);
                        float dw = img.Width * scale;
                        float dh = img.Height * scale;
                        float dx = (spec.Width - dw) * 0.5f + panX * spec.Width * 0.5f;
                        float dy = (spec.Height - dh) * 0.5f + panY * spec.Height * 0.5f;

                        g.DrawImage(img, dx, dy, dw, dh);
                    }

                    previewBitmaps.Add(bmp);

                    var bd = bmp.LockBits(new Rectangle(0, 0, spec.Width, spec.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    byte[] bgra = new byte[spec.Width * spec.Height * 4];
                    try { Marshal.Copy(bd.Scan0, bgra, 0, bgra.Length); }
                    finally { bmp.UnlockBits(bd); }

                    byte[] rgb565 = new byte[spec.Width * spec.Height * 2];
                    for (int p = 0, o = 0; p < spec.Width * spec.Height; p++, o += 2)
                    {
                        byte b = bgra[p * 4];
                        byte g = bgra[p * 4 + 1];
                        byte r = bgra[p * 4 + 2];
                        int v = ((r & 0xF8) << 8) | ((g & 0xFC) << 3) | (b >> 3);
                        rgb565[o] = (byte)(v & 0xFF);
                        rgb565[o + 1] = (byte)((v >> 8) & 0xFF);
                    }

                    int combinedDelay = Math.Max(30, Math.Min(500, (int)Math.Round(delays[srcIdx] * step)));
                    result.Add(new ScreenFrameData { Rgb565Le = rgb565, DelayMs = combinedDelay });
                }
            }

            return result;
        }
    }

    public static class RgbEngine
    {
        public static readonly KeyValuePair<string, RgbColor[]>[] ColorPresets = new[]
        {
            new KeyValuePair<string, RgbColor[]>("Sunset", new[] { new RgbColor(255, 20, 147), new RgbColor(255, 40, 20), new RgbColor(255, 165, 0) }),
            new KeyValuePair<string, RgbColor[]>("Cyberpunk", new[] { new RgbColor(0, 240, 255), new RgbColor(160, 40, 255), new RgbColor(255, 20, 140) }),
            new KeyValuePair<string, RgbColor[]>("Ocean", new[] { new RgbColor(0, 110, 255), new RgbColor(0, 220, 255), new RgbColor(40, 255, 190) }),
            new KeyValuePair<string, RgbColor[]>("Sakura", new[] { new RgbColor(255, 160, 205), new RgbColor(255, 220, 235), new RgbColor(220, 80, 170) }),
            new KeyValuePair<string, RgbColor[]>("Aurora", new[] { new RgbColor(16, 230, 150), new RgbColor(0, 180, 255), new RgbColor(140, 70, 255) }),
            new KeyValuePair<string, RgbColor[]>("Fire & Ice", new[] { new RgbColor(255, 70, 0), new RgbColor(255, 200, 30), new RgbColor(0, 210, 255) }),
            new KeyValuePair<string, RgbColor[]>("Rainbow", new[] { new RgbColor(255, 0, 0), new RgbColor(255, 200, 0), new RgbColor(0, 255, 80), new RgbColor(0, 200, 255), new RgbColor(140, 40, 255), new RgbColor(255, 0, 160) })
        };

        public static RgbColor SamplePalette(List<RgbColor> palette, float t)
        {
            if (palette == null || palette.Count == 0) return new RgbColor(0, 200, 255);
            if (palette.Count == 1) return palette[0];
            float w = ((t % 1f) + 1f) % 1f;
            float scaled = w * palette.Count;
            int idx0 = (int)Math.Floor(scaled) % palette.Count;
            int idx1 = (idx0 + 1) % palette.Count;
            float frac = scaled - (float)Math.Floor(scaled);
            return LerpColor(palette[idx0], palette[idx1], frac);
        }

        public static RgbColor SamplePaletteLinear(List<RgbColor> palette, float t)
        {
            if (palette == null || palette.Count == 0) return new RgbColor(0, 200, 255);
            if (palette.Count == 1) return palette[0];
            float w = Math.Max(0f, Math.Min(1f, t));
            float scaled = w * (palette.Count - 1);
            int idx0 = Math.Min(palette.Count - 1, (int)Math.Floor(scaled));
            int idx1 = Math.Min(palette.Count - 1, idx0 + 1);
            float frac = scaled - idx0;
            return LerpColor(palette[idx0], palette[idx1], frac);
        }

        public static void RenderFrame(
            KeyboardModel model,
            LoadedAnimation anim,
            RenderSettings cfg,
            Dictionary<int, KeyOverride> keyOverrides,
            double elapsedMs,
            int forcedGifFrame,
            RgbColor[] previewOut,
            RgbColor[] hardwareOut,
            out int currentGifFrame)
        {
            currentGifFrame = 0;
            int n = model.Keys.Count;
            float bw = Math.Max(1f, model.MaxX - model.MinX);
            float bh = Math.Max(1f, model.MaxY - model.MinY);

            DecodedGifFrame gifFrame = null;
            if (cfg.Source == EffectSourceKind.GifAnimation && anim != null && anim.Frames.Count > 0)
            {
                currentGifFrame = forcedGifFrame >= 0
                    ? (forcedGifFrame % anim.Frames.Count)
                    : anim.FrameIndexAtTime(elapsedMs * cfg.Speed, cfg.LoopMode);
                gifFrame = anim.Frames[currentGifFrame];
            }

            double tSec = (elapsedMs * 0.001) * cfg.Speed;

            for (int i = 0; i < n; i++)
            {
                var k = model.Keys[i];
                KeyOverride ov;
                if (keyOverrides != null && keyOverrides.TryGetValue(k.Code, out ov))
                {
                    if (ov.Mode == KeyMaskMode.Off)
                    {
                        previewOut[i] = RgbColor.Black;
                        hardwareOut[i] = RgbColor.Black;
                        continue;
                    }
                    if (ov.Mode == KeyMaskMode.StaticColor)
                    {
                        RgbColor sc = ApplyBrightnessOnly(ov.StaticRgb, cfg.Brightness);
                        previewOut[i] = sc;
                        hardwareOut[i] = ApplyCalibration(sc, cfg.CalibR, cfg.CalibG, cfg.CalibB);
                        continue;
                    }
                }

                float nx0 = (k.X - model.MinX) / bw;
                float ny0 = (k.Y - model.MinY) / bh;
                float nx1 = (k.X + k.W - model.MinX) / bw;
                float ny1 = (k.Y + k.H - model.MinY) / bh;
                float cx = (nx0 + nx1) * 0.5f;
                float cy = (ny0 + ny1) * 0.5f;

                RgbColor raw;
                if (cfg.Source == EffectSourceKind.GifAnimation && gifFrame != null)
                {
                    raw = SampleGifKey(gifFrame, nx0, ny0, nx1, ny1, cfg, bw / bh);
                }
                else
                {
                    EffectSourceKind eff = (cfg.Source == EffectSourceKind.GifAnimation) ? EffectSourceKind.Stream : cfg.Source;
                    raw = RenderProcedural(eff, cx, cy, tSec, cfg, i);
                }

                RgbColor graded = ApplyColorGrade(raw, cfg);
                previewOut[i] = graded;
                hardwareOut[i] = ApplyCalibration(graded, cfg.CalibR, cfg.CalibG, cfg.CalibB);
            }
        }

        private static float DirectedAxis(float x, float y, AnimDirection dir)
        {
            switch (dir)
            {
                case AnimDirection.Left: return 1f - x;
                case AnimDirection.Up: return 1f - y;
                case AnimDirection.Down: return y;
                default: return x;
            }
        }

        private static void TransformUv(ref float u, ref float v, RenderSettings cfg, float gifAspect, float boardAspect)
        {
            if (cfg.FlipX) u = 1f - u;
            if (cfg.FlipY) v = 1f - v;

            int rot = ((cfg.RotateSteps % 4) + 4) % 4;
            if (rot == 1) { float tmp = u; u = 1f - v; v = tmp; }
            else if (rot == 2) { u = 1f - u; v = 1f - v; }
            else if (rot == 3) { float tmp = u; u = v; v = 1f - tmp; }

            float scaleX = 1f, scaleY = 1f;
            if (cfg.FitMode == SampleFitMode.Cover)
            {
                if (gifAspect > boardAspect) scaleX = boardAspect / gifAspect;
                else scaleY = gifAspect / boardAspect;
            }
            else if (cfg.FitMode == SampleFitMode.Contain)
            {
                if (gifAspect > boardAspect) scaleY = gifAspect / boardAspect;
                else scaleX = boardAspect / gifAspect;
            }

            float zoom = Math.Max(0.25f, cfg.Zoom);
            u = 0.5f + ((u - 0.5f) * scaleX) / zoom - cfg.PanX * 0.5f;
            v = 0.5f + ((v - 0.5f) * scaleY) / zoom - cfg.PanY * 0.5f;
        }

        private static RgbColor SampleGifKey(DecodedGifFrame f, float nx0, float ny0, float nx1, float ny1, RenderSettings cfg, float boardAspect)
        {
            float gifAspect = (float)f.Width / Math.Max(1, f.Height);
            if (!cfg.AreaAverageSampling)
            {
                float u = (nx0 + nx1) * 0.5f;
                float v = (ny0 + ny1) * 0.5f;
                TransformUv(ref u, ref v, cfg, gifAspect, boardAspect);
                return SamplePixel(f, u, v, cfg.FitMode == SampleFitMode.Contain);
            }

            int sumR = 0, sumG = 0, sumB = 0;
            const int GRID = 3;
            for (int sy = 0; sy < GRID; sy++)
            {
                float py = ny0 + (ny1 - ny0) * ((sy + 0.5f) / GRID);
                for (int sx = 0; sx < GRID; sx++)
                {
                    float px = nx0 + (nx1 - nx0) * ((sx + 0.5f) / GRID);
                    float u = px, v = py;
                    TransformUv(ref u, ref v, cfg, gifAspect, boardAspect);
                    RgbColor p = SamplePixel(f, u, v, cfg.FitMode == SampleFitMode.Contain);
                    sumR += p.R; sumG += p.G; sumB += p.B;
                }
            }
            return new RgbColor((byte)(sumR / 9), (byte)(sumG / 9), (byte)(sumB / 9));
        }

        private static RgbColor SamplePixel(DecodedGifFrame f, float u, float v, bool blackOutside)
        {
            if (blackOutside && (u < 0f || u > 1f || v < 0f || v > 1f))
                return RgbColor.Black;

            int x = (int)Math.Floor(Math.Max(0f, Math.Min(0.9999f, u)) * f.Width);
            int y = (int)Math.Floor(Math.Max(0f, Math.Min(0.9999f, v)) * f.Height);
            int idx = (y * f.Width + x) * 4;
            return new RgbColor(f.Bgra[idx + 2], f.Bgra[idx + 1], f.Bgra[idx]);
        }

        private static RgbColor RenderProcedural(EffectSourceKind kind, float x, float y, double t, RenderSettings cfg, int keyIdx)
        {
            if (cfg.FlipX) x = 1f - x;
            if (cfg.FlipY) y = 1f - y;
            float axis = DirectedAxis(x, y, cfg.Direction);

            switch (kind)
            {
                case EffectSourceKind.Stream:
                {
                    float p = (float)(axis - t * 0.38);
                    return SamplePalette(cfg.Palette, p);
                }
                case EffectSourceKind.Breathing:
                {
                    int count = Math.Max(1, cfg.Palette.Count);
                    double period = 3.2;
                    int cycle = (int)Math.Floor(t / period);
                    double phase = (t % period) / period;
                    double b = 0.06 + 0.94 * Math.Pow(Math.Sin(phase * Math.PI), 1.4);
                    RgbColor col = cfg.Palette[Math.Abs(cycle) % count];
                    return ScaleRgb(col, (float)b);
                }
                case EffectSourceKind.Wave:
                {
                    RgbColor baseCol = SamplePaletteLinear(cfg.Palette, axis);
                    double crest = ((t * 0.65) % 1.4) - 0.2;
                    double dist = Math.Abs(axis - crest);
                    double boost = Math.Exp(-dist * dist * 42.0);
                    RgbColor lit = LerpColor(ScaleRgb(baseCol, 0.35f), RgbColor.White, (float)(boost * 0.55));
                    return LerpColor(lit, baseCol, (float)(boost * 0.45));
                }
                case EffectSourceKind.Sparkle:
                {
                    double h = Math.Sin(keyIdx * 12.9898 + 78.233) * 43758.5453;
                    double seed = h - Math.Floor(h);
                    double tw = Math.Pow(0.5 + 0.5 * Math.Sin(t * (2.6 + seed * 4.5) + seed * 60.0), 5.0);
                    RgbColor col = SamplePalette(cfg.Palette, (float)seed);
                    return ScaleRgb(col, (float)(0.10 + 0.90 * tw));
                }
                case EffectSourceKind.Gradient:
                {
                    return SamplePaletteLinear(cfg.Palette, axis);
                }
                case EffectSourceKind.Fire:
                {
                    float rise = 1f - y;
                    if (cfg.Direction == AnimDirection.Down) rise = y;
                    else if (cfg.Direction == AnimDirection.Right) rise = x;
                    else if (cfg.Direction == AnimDirection.Left) rise = 1f - x;

                    double n1 = Math.Sin(x * 11.0 + t * 4.2) * Math.Cos(y * 7.0 - t * 3.1);
                    double n2 = Math.Sin((x * 23.0 - y * 13.0) + t * 6.5) * 0.4;
                    double flame = Math.Max(0.0, Math.Min(1.0, (1.15 - rise * 1.1) + (n1 + n2) * 0.28));
                    RgbColor col = SamplePaletteLinear(cfg.Palette, (float)(1.0 - flame));
                    return ScaleRgb(col, (float)Math.Pow(flame, 1.25));
                }
                case EffectSourceKind.Aurora:
                {
                    double curtain = Math.Sin(x * 5.0 - t * 1.1) * 0.5 + Math.Cos(y * 3.5 + t * 0.7) * 0.5;
                    float p = (float)(0.5 + curtain * 0.5 + t * 0.08);
                    double glow = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(x * 3.2 + y * 2.5 - t * 1.7));
                    return ScaleRgb(SamplePalette(cfg.Palette, p), (float)glow);
                }
                case EffectSourceKind.Ripple:
                {
                    float dx = (x - 0.5f) * 1.65f;
                    float dy = (y - 0.5f);
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    double ring = 0.5 + 0.5 * Math.Sin((dist * 6.5 - t * 2.8) * Math.PI);
                    RgbColor col = SamplePalette(cfg.Palette, (float)(dist * 0.8 - t * 0.25));
                    return ScaleRgb(col, (float)(0.18 + 0.82 * Math.Pow(ring, 2.0)));
                }
                case EffectSourceKind.Comet:
                {
                    // Perimeter angle around the board
                    double angle = Math.Atan2(y - 0.5, (x - 0.5) * 1.8); // -pi..pi
                    double norm = (angle + Math.PI) / (2.0 * Math.PI);
                    double head = ((t * 0.55) % 1.0 + 1.0) % 1.0;
                    double d = head - norm;
                    if (d < 0) d += 1.0;
                    double edgeWeight = Math.Max(Math.Abs(x - 0.5) * 2.0, Math.Abs(y - 0.5) * 2.0);
                    double tail = d < 0.35 ? Math.Pow(1.0 - d / 0.35, 2.2) : 0.0;
                    double mask = Math.Max(0.08, Math.Pow(edgeWeight, 1.3));
                    RgbColor col = SamplePalette(cfg.Palette, (float)(norm + t * 0.1));
                    return ScaleRgb(col, (float)Math.Min(1.0, (0.06 + tail * 0.94) * mask));
                }
                case EffectSourceKind.MatrixRain:
                {
                    int colIdx = (int)(x * 16f);
                    double phase = (colIdx * 0.371 + Math.Sin(colIdx * 12.9898) * 0.5) % 1.0;
                    double dropY = ((t * (0.65 + (colIdx % 3) * 0.2) + phase) % 1.4) - 0.15;
                    double dist = dropY - y;
                    if (dist < 0 || dist > 0.55) return new RgbColor(0, 14, 4);
                    if (dist < 0.09) return new RgbColor(190, 255, 200);
                    double fade = 1.0 - (dist / 0.55);
                    fade *= fade;
                    return new RgbColor(0, (byte)(255 * fade), (byte)(45 * fade));
                }
                case EffectSourceKind.HeartbeatPulse:
                default:
                {
                    double ecgX = (t * 0.95) % 1.0;
                    double dx = x - ecgX;
                    if (dx > 0.5) dx -= 1.0;
                    if (dx < -0.5) dx += 1.0;
                    double peak = Math.Exp(-dx * dx * 85.0);
                    double targetY = 0.52 - 0.36 * Math.Sin(dx * 28.0) * peak;
                    double dy = Math.Abs(y - targetY);
                    double glow = Math.Max(0.0, Math.Min(1.0, Math.Exp(-dy * 9.0) * (0.25 + 0.75 * Math.Exp(-Math.Max(0, -dx) * 4.0))));
                    RgbColor col = cfg.Palette.Count > 0 ? cfg.Palette[0] : new RgbColor(255, 35, 85);
                    return ScaleRgb(col, (float)glow);
                }
            }
        }

        public static RgbColor LerpColor(RgbColor a, RgbColor b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return new RgbColor(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        public static RgbColor ScaleRgb(RgbColor c, float s)
        {
            s = Math.Max(0f, Math.Min(1f, s));
            return new RgbColor((byte)(c.R * s), (byte)(c.G * s), (byte)(c.B * s));
        }

        private static RgbColor ApplyBrightnessOnly(RgbColor c, float brightness)
        {
            return ScaleRgb(c, brightness);
        }

        private static RgbColor ApplyColorGrade(RgbColor c, RenderSettings cfg)
        {
            if (cfg.Source == EffectSourceKind.GifAnimation && c.R <= cfg.BlackFloor && c.G <= cfg.BlackFloor && c.B <= cfg.BlackFloor)
                return RgbColor.Black;

            float r = c.R / 255f;
            float g = c.G / 255f;
            float b = c.B / 255f;

            if (Math.Abs(cfg.Gamma - 1f) > 0.01f)
            {
                r = (float)Math.Pow(r, cfg.Gamma);
                g = (float)Math.Pow(g, cfg.Gamma);
                b = (float)Math.Pow(b, cfg.Gamma);
            }

            if (Math.Abs(cfg.HueShiftDeg) > 0.5f || Math.Abs(cfg.Saturation - 1f) > 0.01f)
            {
                float h, s, v;
                RgbToHsv(r, g, b, out h, out s, out v);
                h = ((h + cfg.HueShiftDeg) % 360f + 360f) % 360f;
                s = Math.Max(0f, Math.Min(1f, s * cfg.Saturation));
                RgbColor shifted = HsvToRgb(h, s, v);
                r = shifted.R / 255f;
                g = shifted.G / 255f;
                b = shifted.B / 255f;
            }

            float br = Math.Max(0f, Math.Min(1f, cfg.Brightness));
            return new RgbColor(
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(r * br * 255f))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(g * br * 255f))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(b * br * 255f))));
        }

        public static RgbColor ApplyCalibration(RgbColor c, float cr, float cg, float cb)
        {
            return new RgbColor(
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(c.R * cr))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(c.G * cg))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(c.B * cb))));
        }

        public static void RgbToHsv(float r, float g, float b, out float h, out float s, out float v)
        {
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            float d = max - min;
            v = max;
            s = max > 1e-4f ? d / max : 0f;
            if (d <= 1e-4f) { h = 0f; return; }
            if (max == r) h = ((g - b) / d) % 6f;
            else if (max == g) h = (b - r) / d + 2f;
            else h = (r - g) / d + 4f;
            h = (h * 60f + 360f) % 360f;
        }

        public static RgbColor HsvToRgb(float h, float s, float v)
        {
            float c = v * s;
            float x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
            float m = v - c;
            float r = 0, g = 0, b = 0;
            if (h < 60f) { r = c; g = x; }
            else if (h < 120f) { r = x; g = c; }
            else if (h < 180f) { g = c; b = x; }
            else if (h < 240f) { g = x; b = c; }
            else if (h < 300f) { r = x; b = c; }
            else { r = c; b = x; }
            return new RgbColor(
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round((r + m) * 255f))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round((g + m) * 255f))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round((b + m) * 255f))));
        }
    }
}
