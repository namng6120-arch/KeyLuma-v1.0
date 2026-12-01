using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AulaRgbStudio
{
    /// <summary>
    /// Pure C# Animated GIF89a Encoder (NETSCAPE2.0 infinite loop + per-frame Graphic Control Extension + LZW).
    /// Uses a crisp 256-color RGB palette (6x6x6 color cube + 40 grayscale/vivid steps) so LED GIFs stay vibrant
    /// and play seamlessly in AULA Toolkit Hub, Keylux, S75 Pro Driver, Windows, and Discord!
    /// </summary>
    public static class AnimatedGifExporter
    {
        private static readonly byte[] GlobalPalette = BuildPalette();

        private static byte[] BuildPalette()
        {
            byte[] pal = new byte[256 * 3];
            int idx = 0;
            // 0..215: 6x6x6 RGB cube (0, 51, 102, 153, 204, 255)
            for (int r = 0; r < 6; r++)
                for (int g = 0; g < 6; g++)
                    for (int b = 0; b < 6; b++)
                    {
                        pal[idx * 3] = (byte)(r * 51);
                        pal[idx * 3 + 1] = (byte)(g * 51);
                        pal[idx * 3 + 2] = (byte)(b * 51);
                        idx++;
                    }
            // 216..255: 40 extra smooth neon/gray levels
            for (int i = 0; i < 40; i++)
            {
                byte v = (byte)Math.Min(255, i * 6 + 10);
                pal[idx * 3] = v;
                pal[idx * 3 + 1] = v;
                pal[idx * 3 + 2] = v;
                idx++;
            }
            return pal;
        }

        private static byte MapRgbToPaletteIndex(byte r, byte g, byte b)
        {
            if (r < 10 && g < 10 && b < 10) return 0;
            int ri = (r * 5 + 127) / 255;
            int gi = (g * 5 + 127) / 255;
            int bi = (b * 5 + 127) / 255;
            return (byte)(ri * 36 + gi * 6 + bi);
        }

        public static void SaveGif(string path, int width, int height, List<Tuple<byte[], int>> rgbFramesWithDelayMs)
        {
            if (rgbFramesWithDelayMs == null || rgbFramesWithDelayMs.Count == 0)
                throw new ArgumentException("No frames to export");

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                // Header: GIF89a
                bw.Write(Encoding.ASCII.GetBytes("GIF89a"));
                // Logical Screen Descriptor
                bw.Write((ushort)width);
                bw.Write((ushort)height);
                bw.Write((byte)0xF7); // Global Color Table Flag=1, ColorRes=7, Sort=0, Size=7 (256 colors)
                bw.Write((byte)0);    // Background Color Index
                bw.Write((byte)0);    // Pixel Aspect Ratio

                // Global Color Table (256 * 3 = 768 bytes)
                bw.Write(GlobalPalette);

                // Application Extension: NETSCAPE2.0 (infinite loop)
                bw.Write((byte)0x21);
                bw.Write((byte)0xFF);
                bw.Write((byte)11);
                bw.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                bw.Write((byte)3);
                bw.Write((byte)1);
                bw.Write((ushort)0); // loop forever
                bw.Write((byte)0);

                byte[] indices = new byte[width * height];
                foreach (var frame in rgbFramesWithDelayMs)
                {
                    byte[] rgb = frame.Item1; // R,G,B * width * height
                    int delayCs = Math.Max(2, Math.Min(6500, (int)Math.Round(frame.Item2 / 10.0)));

                    // Graphic Control Extension
                    bw.Write((byte)0x21);
                    bw.Write((byte)0xF9);
                    bw.Write((byte)4);
                    bw.Write((byte)0x04); // Dispose: do not dispose, no transparency
                    bw.Write((ushort)delayCs);
                    bw.Write((byte)0);
                    bw.Write((byte)0);

                    // Image Descriptor
                    bw.Write((byte)0x2C);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)width);
                    bw.Write((ushort)height);
                    bw.Write((byte)0); // No local color table

                    for (int i = 0; i < width * height; i++)
                        indices[i] = MapRgbToPaletteIndex(rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]);

                    WriteLzwImageData(bw, indices, 8);
                }

                // GIF Trailer
                bw.Write((byte)0x3B);
            }
        }

        private static void WriteLzwImageData(BinaryWriter bw, byte[] indices, int minCodeSize)
        {
            bw.Write((byte)minCodeSize);
            int clearCode = 1 << minCodeSize;
            int eoiCode = clearCode + 1;
            int nextCode = eoiCode + 1;
            int codeSize = minCodeSize + 1;

            var subBlock = new byte[255];
            int subLen = 0;
            int bitBuf = 0;
            int bitCount = 0;

            Action<int, int> emitBits = (code, bits) =>
            {
                bitBuf |= (code << bitCount);
                bitCount += bits;
                while (bitCount >= 8)
                {
                    subBlock[subLen++] = (byte)(bitBuf & 0xFF);
                    bitBuf >>= 8;
                    bitCount -= 8;
                    if (subLen == 255)
                    {
                        bw.Write((byte)255);
                        bw.Write(subBlock, 0, 255);
                        subLen = 0;
                    }
                }
            };

            var dict = new Dictionary<int, int>(4096);
            emitBits(clearCode, codeSize);

            if (indices.Length > 0)
            {
                int prefix = indices[0];
                for (int i = 1; i < indices.Length; i++)
                {
                    int k = indices[i];
                    int key = (prefix << 8) | k;
                    int found;
                    if (dict.TryGetValue(key, out found))
                    {
                        prefix = found;
                    }
                    else
                    {
                        emitBits(prefix, codeSize);
                        if (nextCode < 4096)
                        {
                            dict[key] = nextCode++;
                            if (nextCode > (1 << codeSize) && codeSize < 12)
                                codeSize++;
                        }
                        else
                        {
                            emitBits(clearCode, codeSize);
                            dict.Clear();
                            nextCode = eoiCode + 1;
                            codeSize = minCodeSize + 1;
                        }
                        prefix = k;
                    }
                }
                emitBits(prefix, codeSize);
            }

            emitBits(eoiCode, codeSize);
            if (bitCount > 0)
                subBlock[subLen++] = (byte)(bitBuf & 0xFF);
            if (subLen > 0)
            {
                bw.Write((byte)subLen);
                bw.Write(subBlock, 0, subLen);
            }
            bw.Write((byte)0); // Block terminator
        }

        /// <summary>
        /// Renders a KeyboardModel + key colors array into a crisp RGB24 frame buffer (e.g. 160x64)
        /// suitable for saving as an LED GIF compatible with AULA Toolkit Hub, Keylux, and S75 Pro Driver.
        /// </summary>
        public static byte[] RenderKeysToRgb24(KeyboardModel model, RgbColor[] colors, int outW, int outH)
        {
            byte[] rgb = new byte[outW * outH * 3];
            using (var bmp = new Bitmap(outW, outH, PixelFormat.Format24bppRgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float bw = Math.Max(1f, model.MaxX - model.MinX);
                float bh = Math.Max(1f, model.MaxY - model.MinY);

                for (int i = 0; i < model.Keys.Count; i++)
                {
                    var k = model.Keys[i];
                    RgbColor c = (colors != null && i < colors.Length) ? colors[i] : RgbColor.Black;
                    if (c.R == 0 && c.G == 0 && c.B == 0) continue;
                    float x = (k.X - model.MinX) / bw * outW;
                    float y = (k.Y - model.MinY) / bh * outH;
                    float w = Math.Max(2f, k.W / bw * outW + 1.2f);
                    float h = Math.Max(2f, k.H / bh * outH + 1.2f);
                    using (var br = new SolidBrush(c.ToDrawingColor()))
                        g.FillRectangle(br, x, y, w, h);
                }

                var bd = bmp.LockBits(new Rectangle(0, 0, outW, outH), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    int stride = bd.Stride;
                    byte[] row = new byte[stride];
                    for (int y = 0; y < outH; y++)
                    {
                        Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + y * stride), row, 0, stride);
                        for (int x = 0; x < outW; x++)
                        {
                            int o = (y * outW + x) * 3;
                            rgb[o] = row[x * 3 + 2];     // R
                            rgb[o + 1] = row[x * 3 + 1]; // G
                            rgb[o + 2] = row[x * 3];     // B
                        }
                    }
                }
                finally { bmp.UnlockBits(bd); }
            }
            return rgb;
        }

        /// <summary>
        /// Generates a smooth scrolling text LED GIF (160x64) for any custom text string!
        /// </summary>
        public static List<Tuple<byte[], int>> GenerateScrollingTextFrames(
            string text, RgbColor textColor, RgbColor bgColor, bool rainbowText, int outW, int outH, int fps)
        {
            if (string.IsNullOrWhiteSpace(text)) text = "AULA HUB";
            var frames = new List<Tuple<byte[], int>>();
            int delayMs = Math.Max(30, 1000 / Math.Max(8, Math.Min(25, fps)));

            using (var tmp = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(tmp))
            using (var font = new Font("Segoe UI", outH * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                SizeF sz = mg.MeasureString(text, font);
                int textW = Math.Max(outW / 2, (int)Math.Ceiling(sz.Width));
                int totalTravel = outW + textW;
                int frameCount = Math.Max(24, Math.Min(120, totalTravel / 4));

                for (int f = 0; f < frameCount; f++)
                {
                    float progress = (float)f / frameCount;
                    float drawX = outW - progress * totalTravel;

                    using (var bmp = new Bitmap(outW, outH, PixelFormat.Format24bppRgb))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(bgColor.ToDrawingColor());
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        float drawY = (outH - sz.Height) * 0.5f;

                        if (rainbowText)
                        {
                            using (var br = new LinearGradientBrush(new Rectangle(0, 0, outW, outH), Color.Cyan, Color.Magenta, 0f))
                            {
                                var cb = new ColorBlend
                                {
                                    Positions = new[] { 0f, 0.25f, 0.5f, 0.75f, 1f },
                                    Colors = new[]
                                    {
                                        RgbEngine.HsvToRgb((progress * 360f) % 360f, 1f, 1f).ToDrawingColor(),
                                        RgbEngine.HsvToRgb((progress * 360f + 90f) % 360f, 1f, 1f).ToDrawingColor(),
                                        RgbEngine.HsvToRgb((progress * 360f + 180f) % 360f, 1f, 1f).ToDrawingColor(),
                                        RgbEngine.HsvToRgb((progress * 360f + 270f) % 360f, 1f, 1f).ToDrawingColor(),
                                        RgbEngine.HsvToRgb((progress * 360f) % 360f, 1f, 1f).ToDrawingColor()
                                    }
                                };
                                br.InterpolationColors = cb;
                                g.DrawString(text, font, br, drawX, drawY);
                            }
                        }
                        else
                        {
                            using (var br = new SolidBrush(textColor.ToDrawingColor()))
                                g.DrawString(text, font, br, drawX, drawY);
                        }

                        byte[] rgb = BitmapToRgb24(bmp);
                        frames.Add(Tuple.Create(rgb, delayMs));
                    }
                }
            }
            return frames;
        }

        private static byte[] BitmapToRgb24(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            byte[] rgb = new byte[w * h * 3];
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = bd.Stride;
                byte[] row = new byte[stride];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + y * stride), row, 0, stride);
                    for (int x = 0; x < w; x++)
                    {
                        int o = (y * w + x) * 3;
                        rgb[o] = row[x * 3 + 2];
                        rgb[o + 1] = row[x * 3 + 1];
                        rgb[o + 2] = row[x * 3];
                    }
                }
            }
            finally { bmp.UnlockBits(bd); }
            return rgb;
        }
    }
}
