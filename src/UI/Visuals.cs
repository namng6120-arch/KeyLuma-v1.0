using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace KeyLuma
{
    internal static class ColorsUi
    {
        internal static Color Color(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        internal static SolidColorBrush Brush(string hex) { return Brush(Color(hex)); }
        internal static SolidColorBrush Brush(Color color)
        {
            var brush = new SolidColorBrush(color); brush.Freeze(); return brush;
        }
        internal static Color Mix(Color a, Color b, double amount)
        {
            amount = Math.Min(1, Math.Max(0, amount));
            return ColorFrom((byte)(a.R + (b.R - a.R) * amount), (byte)(a.G + (b.G - a.G) * amount), (byte)(a.B + (b.B - a.B) * amount));
        }
        private static Color ColorFrom(byte red, byte green, byte blue) { return System.Windows.Media.Color.FromRgb(red, green, blue); }
        internal static Color Alpha(Color color, byte alpha) { return System.Windows.Media.Color.FromArgb(alpha, color.R, color.G, color.B); }
        internal static LinearGradientBrush Gradient(string first, string second, double angle = 90)
        {
            var gradient = new LinearGradientBrush(Color(first), Color(second), angle); gradient.Freeze(); return gradient;
        }
    }

    internal sealed class StudioBackdrop : FrameworkElement
    {
        protected override void OnRender(DrawingContext drawing)
        {
            double w = ActualWidth, h = ActualHeight;
            var zone = new Rect(0, 0, w, h);
            drawing.PushClip(new RectangleGeometry(zone, 17, 17));
            drawing.DrawRectangle(ColorsUi.Gradient("#191C2D", "#121523", 90), null, zone);
            Glow(drawing, zone, .57, .64, .54, .60, "#503B8C", 130);
            Glow(drawing, zone, .94, .73, .46, .60, "#23545E", 95);
            Glow(drawing, zone, .10, .90, .51, .40, "#562C65", 55);
            var grid = new Pen(ColorsUi.Brush("#2349426C"), 1);
            for (double x = 14; x < w; x += 25)
                drawing.DrawLine(grid, new Point(x, 66), new Point(x, h));
            for (double y = 66; y < h; y += 25)
                drawing.DrawLine(grid, new Point(0, y), new Point(w, y));
            var center = new Point(w * .55, h * .66);
            for (int n = 0; n < 5; n++)
            {
                double spread = .26 + n * .068;
                drawing.DrawEllipse(null, new Pen(ColorsUi.Brush("#265E5993"), 1), center, w * spread, h * spread * .89);
            }
            drawing.Pop();
        }

        private static void Glow(DrawingContext drawing, Rect bounds, double x, double y, double rx, double ry, string color, byte opacity)
        {
            var main = ColorsUi.Color(color);
            var gradient = new RadialGradientBrush(ColorsUi.Alpha(main, opacity), ColorsUi.Alpha(main, 0)) {
                Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = rx, RadiusY = ry
            };
            drawing.DrawRectangle(gradient, null, bounds);
        }
    }

    internal sealed class KeyboardArt : FrameworkElement
    {
        private const double HeightUnits = 296;
        private readonly double widthUnits;
        private readonly List<Cap> caps = new List<Cap>();
        private readonly HashSet<Key> pressed = new HashSet<Key>();
        private readonly HashSet<Key> passed = new HashSet<Key>();
        private readonly bool s75;
        private readonly string model;
        private readonly bool tester;
        private Look look = Look.Presets[0].Copy();
        private double phase;
        private Func<S75Key, Color?> editorColor;
        private Action<S75Key, bool> editorClick;
        private int lastEditorKey;
        private bool editorDragging;
        internal int SelectedEditorKey { get; set; }

        internal void Edit(Func<S75Key, Color?> colors, Action<S75Key, bool> click)
        {
            editorColor = colors;
            editorClick = click;
            IsHitTestVisible = true;
            Cursor = Cursors.Hand;
            InvalidateVisual();
        }

        private void SelectAt(Point cursor, bool secondary)
        {
            if (editorClick == null) return;
            double scale = Math.Min(ActualWidth / widthUnits, ActualHeight / HeightUnits);
            if (scale <= 0) return;
            var pt = new Point((cursor.X - (ActualWidth - widthUnits * scale) / 2) / scale, (cursor.Y - (ActualHeight - HeightUnits * scale) / 2) / scale);
            var cap = caps.FirstOrDefault(item => item.Placement.Contains(pt));
            var key = cap == null ? null : HardwareKey(cap);
            if (key == null || key.Code == lastEditorKey) return;
            lastEditorKey = key.Code;
            editorClick(key, secondary);
            InvalidateVisual();
        }

        private static S75Key HardwareKey(Cap cap)
        {
            return S75Keys.Find(cap.Key == Key.None && cap.Text == "Fn" ? 175 : S75Keys.Usage(cap.Key));
        }

        protected override void OnMouseDown(MouseButtonEventArgs args)
        {
            base.OnMouseDown(args);
            if (editorClick == null || (args.ChangedButton != MouseButton.Left && args.ChangedButton != MouseButton.Right)) return;
            lastEditorKey = 0;
            editorDragging = true;
            CaptureMouse();
            SelectAt(args.GetPosition(this), args.ChangedButton == MouseButton.Right);
            args.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs args)
        {
            base.OnMouseMove(args);
            if (editorClick == null || !editorDragging) return;
            if (args.LeftButton == MouseButtonState.Pressed || args.RightButton == MouseButtonState.Pressed)
                SelectAt(args.GetPosition(this), args.RightButton == MouseButtonState.Pressed);
            else lastEditorKey = 0;
        }
        internal int PressCount { get { return passed.Count; } }
        internal int TotalKeys { get { return caps.Count(cap => cap.Key != Key.None); } }

        private sealed class Cap
        {
            internal string Text;
            internal Key Key;
            internal Rect Placement;
        }

        protected override void OnMouseUp(MouseButtonEventArgs args)
        {
            base.OnMouseUp(args);
            if (!editorDragging) return;
            editorDragging = false;
            ReleaseMouseCapture();
            args.Handled = true;
        }

        internal KeyboardArt(bool isS75, bool test) : this(isS75 ? "s75pro" : "f75", test) { }

        internal KeyboardArt(string model, bool test)
        {
            this.model = model;
            s75 = model == "s75pro" || model == "nova75" || model == "f75max";
            widthUnits = model == "f99pro" ? 841 : model == "l99" ? 766 : 720;
            tester = test;
            Focusable = false;
            IsHitTestVisible = false;
            if (model == "f99pro" || model == "l99")
            {
                var layout = model == "f99pro" ? OptionalLayouts.F99Pro : OptionalLayouts.L99;
                foreach (var key in layout)
                    caps.Add(new Cap { Text = key.Name, Key = KeyForUsage(key.Code), Placement = key.Position });
            }
            else BuildCaps();
        }

        private static Key KeyForUsage(int code)
        {
            foreach (Key key in Enum.GetValues(typeof(Key)))
                if (code != 0 && S75Keys.Usage(key) == code) return key;
            return Key.None;
        }

        internal void Show(Look value, double time)
        {
            look = value;
            phase = time;
            InvalidateVisual();
        }

        internal string SetPressed(Key key, bool down)
        {
            var cap = caps.FirstOrDefault(item => item.Key == key && key != Key.None);
            if (cap == null) return null;
            if (down) { pressed.Add(key); passed.Add(key); }
            else pressed.Remove(key);
            InvalidateVisual();
            return cap.Text;
        }

        internal void Release() { pressed.Clear(); InvalidateVisual(); }
        internal void Reset() { pressed.Clear(); passed.Clear(); InvalidateVisual(); }

        private void BuildCaps()
        {
            Add("Esc", Key.Escape, 0, 0);
            for (int index = 0; index < 12; index++)
                Add("F" + (index + 1), Key.F1 + index, 1.23 + index + .16 * (index / 4), 0);
            Add("Del", Key.Delete, 14.1, 0);
            double side = 15.52;
            Row(1.24, "˜|1|2|3|4|5|6|7|8|9|0|-|=|Backspace",
                new[] { Key.Oem3, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.D9, Key.D0, Key.OemMinus, Key.OemPlus, Key.Back },
                new[] { 1.93 }, 13);
            Row(2.24, "Tab|Q|W|E|R|T|Y|U|I|O|P|[|]|\\",
                new[] { Key.Tab, Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y, Key.U, Key.I, Key.O, Key.P, Key.OemOpenBrackets, Key.OemCloseBrackets, Key.Oem5 },
                new[] { 1.47, 1.46 }, 0, 13);
            Row(3.24, "Caps|A|S|D|F|G|H|J|K|L|;|'|Enter",
                new[] { Key.Capital, Key.A, Key.S, Key.D, Key.F, Key.G, Key.H, Key.J, Key.K, Key.L, Key.Oem1, Key.OemQuotes, Key.Enter },
                new[] { 1.72, 2.21 }, 0, 12);
            Row(4.24, "Shift|Z|X|C|V|B|N|M|,|.|/|Shift",
                new[] { Key.LeftShift, Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.OemComma, Key.OemPeriod, Key.OemQuestion, Key.RightShift },
                new[] { 2.21, 1.66 }, 0, 11);
            if (s75)
            {
                Add("Home", Key.Home, side, 1.24); Add("End", Key.End, side, 2.24);
                Row(5.24, "Ctrl|Win|Alt|Space|Alt|Fn|Ctrl",
                    new[] { Key.LeftCtrl, Key.LWin, Key.LeftAlt, Key.Space, Key.RightAlt, Key.None, Key.RightCtrl },
                    new[] { 1.25, 1.25, 1.25, 6.25 }, 0, 1, 2, 3);
            }
            else
            {
                Add("Home", Key.Home, side, 1.24); Add("PgUp", Key.PageUp, side, 2.24); Add("PgDn", Key.PageDown, side, 3.24);
                Row(5.24, "Ctrl|Win|Alt|Space|Fn|Ctrl",
                    new[] { Key.LeftCtrl, Key.LWin, Key.LeftAlt, Key.Space, Key.None, Key.RightCtrl },
                    new[] { 1.25, 1.25, 1.25, 6.25, 1.26, 1.28 }, 0, 1, 2, 3, 4, 5);
            }
            Add("↑", Key.Up, 14.44, 4.39); Add("←", Key.Left, 13.40, 5.43);
            Add("↓", Key.Down, 14.44, 5.43); Add("→", Key.Right, 15.48, 5.43);
        }

        private void Row(double y, string labels, Key[] keys, double[] widths, params int[] indices)
        {
            double x = 0;
            string[] names = labels.Split('|');
            for (int i = 0; i < names.Length; i++)
            {
                int special = Array.IndexOf(indices, i);
                double w = special >= 0 ? widths[special] : 1;
                Add(names[i], keys[i], x, y, w);
                x += w;
            }
        }

        private void Add(string text, Key key, double x, double y, double units = 1)
        {
            const double pitch = 40.5;
            caps.Add(new Cap { Text = text, Key = key, Placement = new Rect(26 + pitch * x, 20 + 39 * y, pitch * units - 5.9, 33.5) });
        }

        protected override void OnRender(DrawingContext draw)
        {
            double scale = Math.Min(ActualWidth / widthUnits, ActualHeight / HeightUnits);
            if (scale <= 0) return;
            draw.PushTransform(new TranslateTransform((ActualWidth - widthUnits * scale) / 2, (ActualHeight - HeightUnits * scale) / 2));
            draw.PushTransform(new ScaleTransform(scale, scale));
            var outer = new Rect(9, 7, widthUnits - 18, 270);
            draw.DrawRoundedRectangle(ColorsUi.Brush("#3804050C"), null, new Rect(10, 27, widthUnits - 20, 258), 24, 24);
            var shadow = new RadialGradientBrush(ColorsUi.Color("#DD060713"), ColorsUi.Color("#00060713"));
            draw.DrawEllipse(shadow, null, new Point(widthUnits / 2, 274), widthUnits / 2 - 1, 21);
            var rim = new LinearGradientBrush();
            rim.StartPoint = new Point(0, 0); rim.EndPoint = new Point(1, 1);
            rim.GradientStops.Add(new GradientStop(ColorsUi.Color("#757393"), 0));
            rim.GradientStops.Add(new GradientStop(ColorsUi.Color("#34344C"), .38));
            rim.GradientStops.Add(new GradientStop(ColorsUi.Color("#242538"), .72));
            rim.GradientStops.Add(new GradientStop(ColorsUi.Color("#4C636D"), 1));
            draw.DrawRoundedRectangle(ColorsUi.Gradient("#2D2F43", "#10121F"), new Pen(rim, 1.6), outer, 19, 19);
            draw.DrawRoundedRectangle(ColorsUi.Gradient("#181A2A", "#111524"), new Pen(ColorsUi.Brush("#303448"), 1), new Rect(16, 14, widthUnits - 32, 251), 13, 13);
            if (!tester && look.EffectId != "off" && look.Brightness > 0)
            {
                var alpha = ColorsUi.Alpha(look.Color, 190);
                draw.DrawRoundedRectangle(new LinearGradientBrush(ColorsUi.Alpha(look.Color, 22), alpha, 0), null, new Rect(26, 269, widthUnits - 52, 2), 1, 1);
            }
            foreach (Cap cap in caps) DrawCap(draw, cap);
            DrawHardware(draw);
            draw.Pop(); draw.Pop();
        }

        private void DrawCap(DrawingContext draw, Cap cap)
        {
            Rect r = cap.Placement;
            bool down = tester && pressed.Contains(cap.Key);
            bool checkedKey = tester && passed.Contains(cap.Key);
            Color baseCap = ColorsUi.Color("#2A2C41");
            if (cap.Text == "Esc" || cap.Text == "Enter" || cap.Text == "Space") baseCap = ColorsUi.Color("#36334D");
            if (r.Y < 30) baseCap = ColorsUi.Mix(baseCap, ColorsUi.Color("#414559"), .22);
            Color pixel = tester ? ColorsUi.Color("#69E7CB") : PreviewColor(r);
            double power = tester ? (down ? 1 : checkedKey ? .56 : 0) : Power(r);
            bool selected = false;
            if (editorColor != null)
            {
                var hardware = HardwareKey(cap);
                Color? painted = hardware == null ? null : editorColor(hardware);
                selected = hardware != null && hardware.Code == SelectedEditorKey;
                pixel = painted ?? ColorsUi.Color("#34374B");
                power = !painted.HasValue || painted.Value == Colors.Black ? 0 : .9;
            }
            Color tint = ColorsUi.Mix(baseCap, pixel, power * (editorColor == null ? .22 : .45));
            if (down) r.Offset(0, 2);
            draw.DrawRoundedRectangle(ColorsUi.Brush("#0A0B14"), null, new Rect(r.X - 1, r.Y + 2, r.Width + 2, r.Height + 2), 5.5, 5.5);
            if (power > 0.08)
            {
                var shine = ColorsUi.Brush(ColorsUi.Alpha(pixel, (byte)(95 * power)));
                draw.DrawRoundedRectangle(shine, null, new Rect(r.X, r.Bottom - 3, r.Width, 7), 4, 4);
            }
            var border = ColorsUi.Brush(ColorsUi.Mix(ColorsUi.Color("#41445B"), pixel, .59 * power));
            draw.DrawRoundedRectangle(new LinearGradientBrush(tint, ColorsUi.Mix(tint, ColorsUi.Color("#101224"), .29), 90), new Pen(border, 1), r, 5, 5);
            if (selected) draw.DrawRoundedRectangle(null, new Pen(ColorsUi.Brush("#E5D7FF"), 1.5), r, 5, 5);
            draw.DrawLine(new Pen(ColorsUi.Brush(ColorsUi.Alpha(pixel, (byte)(150 * power + 10))), 1),
                new Point(r.Left + 5, r.Bottom - 2), new Point(r.Right - 5, r.Bottom - 2));
            string label = cap.Text == "Space" ? "▬" : cap.Text;
            Color labelColor = ColorsUi.Mix(ColorsUi.Color("#B7BBD1"), ColorsUi.Mix(pixel, Colors.White, .58), power);
            DrawText(draw, label, new Point(r.X + r.Width / 2, r.Y + r.Height / 2 - .8), label.Length > 5 ? 9 : 10.4, labelColor, true);
        }

        private Color PreviewColor(Rect key)
        {
            if (look.EffectId != "spectrum") return look.Color;
            double h = (key.X / widthUnits + phase * .09 + key.Y / HeightUnits * .14) % 1;
            Color[] stops = {
                ColorsUi.Color("#F273BC"), ColorsUi.Color("#FFBA7E"), ColorsUi.Color("#85EBA4"),
                ColorsUi.Color("#63DCEB"), ColorsUi.Color("#839AFF"), ColorsUi.Color("#CF83FB"), ColorsUi.Color("#F273BC")
            };
            double step = h * 6;
            int index = (int)step;
            return ColorsUi.Mix(stops[index], stops[index + 1], step - index);
        }

        private double Power(Rect r)
        {
            if (look.EffectId == "off") return 0;
            double pos = r.X / widthUnits, y = r.Y / HeightUnits;
            double loop = phase * (0.9 + look.Speed * .55);
            double amplitude;
            switch (look.EffectId)
            {
                case "breath": amplitude = .63 + .29 * Math.Sin(loop + 1); break;
                case "flow": amplitude = .67 + .30 * Math.Sin(pos * 10 - loop + y * 2); break;
                case "ripple": amplitude = .54 + .38 * Math.Sin(20 * Math.Sqrt((pos - .42) * (pos - .42) + (y - .58) * (y - .58)) - loop); break;
                case "twinkle": amplitude = .52 + .38 * Math.Sin(pos * 91 + y * 60 + loop); break;
                case "reactive": amplitude = .3 + .55 * Math.Max(0, Math.Sin(pos * 160 + y * 30 + loop)); break;
                default: amplitude = .94; break;
            }
            return amplitude * look.Brightness / 5.0;
        }

        private void DrawHardware(DrawingContext draw)
        {
            if (model == "l99")
            {
                var panel = new Rect(633, 75, 105, 170);
                draw.DrawRoundedRectangle(ColorsUi.Gradient("#172E43", "#231C36", 120), new Pen(ColorsUi.Brush("#566888"), 1.2), panel, 7, 7);
                DrawText(draw, "TFT", new Point(685, 158), 18, ColorsUi.Color("#8AE9E2"), true);
                return;
            }
            var center = new Point(model == "f99pro" ? 802 : 674, 36);
            draw.DrawEllipse(ColorsUi.Brush("#0B0E18"), new Pen(ColorsUi.Brush("#7A7B91"), 1), center, 17, 17);
            draw.DrawEllipse(ColorsUi.Gradient("#707386", "#232735", 124), new Pen(ColorsUi.Brush("#9190A5"), 1), center, 14, 14);
            draw.DrawEllipse(ColorsUi.Gradient("#414456", "#66677C", 35), new Pen(ColorsUi.Brush("#1D2030"), 1), center, 11, 11);
            draw.DrawLine(new Pen(ColorsUi.Brush("#C2BDD8"), 1.7), new Point(center.X, 27), new Point(center.X, 31));
            if (!KeyboardModelInfo.Find(model).HasScreen) return;
            var screen = new Rect(655, 145, 37, 41);
            draw.DrawRoundedRectangle(ColorsUi.Brush("#0A1021"), new Pen(ColorsUi.Brush("#333F57"), 1), screen, 4, 4);
            draw.DrawRoundedRectangle(ColorsUi.Gradient("#162942", "#292141", 122), null, new Rect(658, 148, 31, 35), 3, 3);
            draw.DrawEllipse(ColorsUi.Brush("#2777DBCE"), null, new Point(674, 163), 10, 9);
            var icon = new StreamGeometry();
            using (var g = icon.Open())
            {
                g.BeginFigure(new Point(665, 166), false, false);
                g.PolyLineTo(new[] { new Point(672, 156), new Point(675, 163), new Point(679, 159), new Point(683, 166) }, true, false);
            }
            draw.DrawGeometry(null, new Pen(ColorsUi.Brush("#8AE9E2"), 1.1), icon);
            draw.DrawRoundedRectangle(ColorsUi.Brush("#A67CCBEE"), null, new Rect(667, 173, 13, 2), 1, 1);
        }

        private void DrawText(DrawingContext draw, string text, Point center, double font, Color color, bool strong)
        {
            var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("en-US"), FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                font, ColorsUi.Brush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            draw.DrawText(formatted, new Point(center.X - formatted.Width / 2, center.Y - formatted.Height / 2));
        }
    }
}



