using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyLuma
{
    // Adapted from the Toolkit Hub ScreenGifEncoder's GDI+ scaling and RGB565 packing.
    internal sealed class S75Animation
    {
        internal const int Width = 135, Height = 240, ChunkSize = 4096, MaxFrames = 141;
        internal readonly BitmapSource[] Preview;
        internal readonly int[] Delays;
        internal readonly byte[] DeviceImage;
        internal readonly int SourceFrames;
        internal readonly bool ShortenedDelays;

        private S75Animation(BitmapSource[] frames, int[] delays, byte[] data, int original, bool shortened)
        {
            Preview = frames; Delays = delays; DeviceImage = data; SourceFrames = original; ShortenedDelays = shortened;
        }

        internal static S75Animation Load(string path, bool cover)
        {
            if (new FileInfo(path).Length > 48 * 1024 * 1024) throw new IOException("Chọn ảnh dưới 48 MB.");
            using (var source = System.Drawing.Image.FromFile(path))
            {
                if (source.Width > 8192 || source.Height > 8192 || (long)source.Width * source.Height > 24000000)
                    throw new IOException("Ảnh có kích thước quá lớn.");
                var dimension = FrameDimension.Time;
                int input = source.FrameDimensionsList.Contains(dimension.Guid) ? source.GetFrameCount(dimension) : 1;
                int count = Math.Min(input, MaxFrames);
                int frameSize = Width * Height * 2;
                int size = 256 + count * frameSize;
                byte[] data = Enumerable.Repeat((byte)0xFF, (size + ChunkSize - 1) / ChunkSize * ChunkSize).ToArray();
                data[0] = (byte)count;
                var frames = new BitmapSource[count];
                var delays = new int[count];
                byte[] timing = source.PropertyIdList.Contains(0x5100) ? source.GetPropertyItem(0x5100).Value : new byte[0];
                float scaleX = (float)Width / source.Width, scaleY = (float)Height / source.Height;
                float scale = cover ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
                float w = source.Width * scale, h = source.Height * scale;
                bool shortened = false;
                using (var bitmap = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var graphics = Graphics.FromImage(bitmap))
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    var destination = Rectangle.Round(new RectangleF((Width - w) / 2, (Height - h) / 2, w, h));
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;
                    for (int i = 0; i < count; i++)
                    {
                        int frame = i * input / count;
                        if (input > 1) source.SelectActiveFrame(dimension, frame);
                        graphics.Clear(System.Drawing.Color.Black);
                        graphics.DrawImage(source, destination, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
                        byte[] bgra = new byte[Width * Height * 4];
                        var scan = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        try
                        {
                            for (int y = 0; y < Height; y++) Marshal.Copy(IntPtr.Add(scan.Scan0, y * scan.Stride), bgra, y * Width * 4, Width * 4);
                        }
                        finally { bitmap.UnlockBits(scan); }
                        PackPixels(bgra, data, 256 + i * frameSize);
                        var view = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, bgra, Width * 4);
                        view.Freeze(); frames[i] = view;
                        long delay = 0;
                        for (int j = frame; j < (i + 1) * input / count; j++)
                        {
                            uint centiseconds = timing.Length >= j * 4 + 4 ? BitConverter.ToUInt32(timing, j * 4) : 0;
                            delay += centiseconds == 0 ? 50 : centiseconds * 10L;
                        }
                        shortened |= input > 1 && delay > 510;
                        int ticks = (int)Math.Min(255, Math.Max(1, (delay + 1) / 2));
                        data[1 + i] = (byte)ticks;
                        delays[i] = ticks * 2;
                    }
                }
                return new S75Animation(frames, delays, data, input, shortened);
            }
        }

        internal static void PackPixels(byte[] bgra, byte[] buffer, int offset)
        {
            for (int pixel = 0; pixel < bgra.Length; pixel += 4)
            {
                int color = ((bgra[pixel + 2] & 0xF8) << 8) | ((bgra[pixel + 1] & 0xFC) << 3) | (bgra[pixel] >> 3);
                buffer[offset++] = (byte)color;
                buffer[offset++] = (byte)(color >> 8);
            }
        }
    }
}

