using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AulaRgbStudio
{
    /// <summary>
    /// Exact shadcn/ui dark theme palette used by Lumen 75 (oklch neutral dark).
    /// </summary>
    public static class LumenTheme
    {
        public static readonly Color Background = Color.FromArgb(18, 20, 33);       // #0A0A0B
        public static readonly Color Sidebar = Color.FromArgb(16, 16, 18);          // #101012
        public static readonly Color Card = Color.FromArgb(25, 27, 42);             // #141417
        public static readonly Color Secondary = Color.FromArgb(39, 39, 59);        // #202025
        public static readonly Color SecondaryHover = Color.FromArgb(44, 44, 51);   // #2C2C33
        public static readonly Color Border = Color.FromArgb(48, 51, 73);           // #27272C
        public static readonly Color BorderActive = Color.FromArgb(113, 113, 122);  // #71717A
        public static readonly Color Foreground = Color.FromArgb(250, 250, 250);    // #FAFAFA
        public static readonly Color Muted = Color.FromArgb(173, 176, 198);         // #A1A1AA
        public static readonly Color PrimaryBg = Color.FromArgb(198, 177, 255);
        public static readonly Color PrimaryFg = Color.FromArgb(15, 15, 18);
        public static readonly Color Accent = Color.FromArgb(168, 139, 250);         // Indigo-500 (sidebar-primary)
        public static readonly Color Emerald = Color.FromArgb(34, 197, 94);
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);
        public static readonly Color Destructive = Color.FromArgb(220, 38, 38);

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    public class LumenCard : Panel
    {
        public int Radius { get; set; }
        public Color BorderColor { get; set; }

        public LumenCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = LumenTheme.Card;
            ForeColor = LumenTheme.Foreground;
            Radius = 14;
            BorderColor = LumenTheme.Border;
            Padding = new Padding(14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : LumenTheme.Background);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = LumenTheme.RoundedRect(rect, Radius))
            using (var bg = new SolidBrush(BackColor))
            using (var pen = new Pen(BorderColor, 1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }
        }
    }

    public enum LumenButtonStyle { Primary, Secondary, Outline, Destructive, ActivePill }

    public class LumenButton : Control
    {
        private bool _hover;
        private bool _down;
        public LumenButtonStyle Style { get; set; }
        public int Radius { get; set; }

        public LumenButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Style = LumenButtonStyle.Secondary;
            Radius = 10;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 8.8f);
            Size = new Size(110, 32);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : LumenTheme.Card);

            Color fill, fg, border;
            if (!Enabled)
            {
                fill = LumenTheme.Secondary; fg = Color.FromArgb(90, 90, 100); border = LumenTheme.Border;
            }
            else if (Style == LumenButtonStyle.Primary)
            {
                fill = _down ? Color.FromArgb(215, 215, 220) : (_hover ? Color.FromArgb(232, 232, 236) : LumenTheme.PrimaryBg);
                fg = LumenTheme.PrimaryFg;
                border = fill;
            }
            else if (Style == LumenButtonStyle.Destructive)
            {
                fill = _hover ? Color.FromArgb(239, 68, 68) : LumenTheme.Destructive;
                fg = LumenTheme.Foreground;
                border = fill;
            }
            else if (Style == LumenButtonStyle.ActivePill)
            {
                fill = _hover ? Color.FromArgb(115, 118, 250) : LumenTheme.Accent;
                fg = LumenTheme.Foreground;
                border = fill;
            }
            else if (Style == LumenButtonStyle.Outline)
            {
                fill = _hover ? LumenTheme.Secondary : LumenTheme.Card;
                fg = LumenTheme.Foreground;
                border = _hover ? LumenTheme.BorderActive : LumenTheme.Border;
            }
            else
            {
                fill = _down ? LumenTheme.Border : (_hover ? LumenTheme.SecondaryHover : LumenTheme.Secondary);
                fg = LumenTheme.Foreground;
                border = LumenTheme.Border;
            }

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = LumenTheme.RoundedRect(rect, Radius))
            using (var br = new SolidBrush(fill))
            using (var pen = new Pen(border, 1f))
            using (var tb = new SolidBrush(fg))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
                g.DrawString(Text, Font, tb, rect, sf);
            }
        }
    }

    public class LumenNavItem : Control
    {
        private bool _hover;
        private bool _active;
        public string IconGlyph { get; set; }
        public string BadgeText { get; set; }

        public bool Active
        {
            get { return _active; }
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        public LumenNavItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 9.2f);
            Size = new Size(192, 38);
            IconGlyph = "✦";
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : LumenTheme.Sidebar);

            var rect = new RectangleF(4, 2, Width - 8, Height - 4);
            if (_active || _hover)
            {
                using (var path = LumenTheme.RoundedRect(rect, 7f))
                using (var br = new SolidBrush(_active ? LumenTheme.Secondary : Color.FromArgb(24, 24, 28)))
                {
                    g.FillPath(br, path);
                }
            }

            if (_active)
            {
                using (var bar = new SolidBrush(LumenTheme.Foreground))
                    g.FillRectangle(bar, 5, 10, 3, Height - 20);
            }

            Color fg = _active ? LumenTheme.Foreground : (_hover ? Color.FromArgb(228, 228, 231) : LumenTheme.Muted);
            using (var iconFont = new Font("Segoe UI Symbol", 10.5f))
            using (var tb = new SolidBrush(fg))
            using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(IconGlyph, iconFont, tb, new RectangleF(16, 0, 26, Height), sf);
                g.DrawString(Text, Font, tb, new RectangleF(42, 0, Width - 52, Height), sf);
            }

            if (!string.IsNullOrEmpty(BadgeText))
            {
                var brRect = new RectangleF(Width - 46, 10, 36, 18);
                using (var bp = LumenTheme.RoundedRect(brRect, 9f))
                using (var bb = new SolidBrush(Color.FromArgb(20, 83, 45)))
                using (var bf = new Font("Segoe UI", 7.2f, FontStyle.Bold))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(bb, bp);
                    g.DrawString(BadgeText, bf, Brushes.LightGreen, brRect, sf);
                }
            }
        }
    }

    public class LumenSwitch : Control
    {
        private bool _checked;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public LumenSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = new Size(44, 24);
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : LumenTheme.Card);

            var track = new RectangleF(1, 2, Width - 2, Height - 4);
            using (var path = LumenTheme.RoundedRect(track, (Height - 4) / 2f))
            using (var br = new SolidBrush(_checked ? LumenTheme.Foreground : LumenTheme.Secondary))
            using (var pen = new Pen(_checked ? LumenTheme.Foreground : LumenTheme.BorderActive, 1f))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            float thumbD = Height - 8;
            float tx = _checked ? (Width - thumbD - 4) : 4;
            using (var tb = new SolidBrush(_checked ? LumenTheme.PrimaryFg : LumenTheme.Foreground))
            {
                g.FillEllipse(tb, tx, 4, thumbD, thumbD);
            }
        }
    }

    public class LumenSlider : Control
    {
        private int _min = 0;
        private int _max = 100;
        private int _value = 50;
        private bool _dragging;

        public string Caption { get; set; }
        public Func<int, string> ValueFormatter { get; set; }
        public event EventHandler ValueChanged;

        public int Minimum { get { return _min; } set { _min = value; if (_value < _min) _value = _min; Invalidate(); } }
        public int Maximum { get { return _max; } set { _max = value; if (_value > _max) _value = _max; Invalidate(); } }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(_min, Math.Min(_max, value));
                if (v != _value)
                {
                    _value = v;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public LumenSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(260, 42);
            Font = new Font("Segoe UI", 8.6f);
            Cursor = Cursors.Hand;
        }

        private void SetFromMouseX(int x)
        {
            float pad = 8f;
            float w = Math.Max(1f, Width - pad * 2f);
            float t = Math.Max(0f, Math.Min(1f, (x - pad) / w));
            Value = (int)Math.Round(_min + t * (_max - _min));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _dragging = true; SetFromMouseX(e.X); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) SetFromMouseX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : LumenTheme.Card);

            string valStr = ValueFormatter != null ? ValueFormatter(_value) : _value.ToString();
            using (var capBrush = new SolidBrush(LumenTheme.Muted))
            using (var valBrush = new SolidBrush(LumenTheme.Foreground))
            using (var valFont = new Font("Consolas", 8.6f, FontStyle.Bold))
            using (var sfR = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString(Caption ?? "", Font, capBrush, new RectangleF(2, 1, Width - 64, 18));
                g.DrawString(valStr, valFont, valBrush, new RectangleF(Width - 76, 1, 74, 18), sfR);
            }

            float pad = 8f;
            float trackY = 28f;
            float trackH = 5f;
            float trackW = Math.Max(10f, Width - pad * 2f);
            float ratio = (_max > _min) ? ((float)(_value - _min) / (_max - _min)) : 0f;
            float fillW = trackW * ratio;

            using (var bgPath = LumenTheme.RoundedRect(new RectangleF(pad, trackY, trackW, trackH), 2.5f))
            using (var bgBr = new SolidBrush(LumenTheme.Secondary))
            {
                g.FillPath(bgBr, bgPath);
            }

            if (fillW > 1f)
            {
                using (var fgPath = LumenTheme.RoundedRect(new RectangleF(pad, trackY, fillW, trackH), 2.5f))
                using (var fgBr = new SolidBrush(LumenTheme.Foreground))
                {
                    g.FillPath(fgBr, fgPath);
                }
            }

            float thumbX = pad + fillW;
            float thumbR = 7f;
            using (var tb = new SolidBrush(LumenTheme.Foreground))
            using (var pen = new Pen(LumenTheme.Background, 2f))
            {
                g.FillEllipse(tb, thumbX - thumbR, trackY + trackH * 0.5f - thumbR, thumbR * 2f, thumbR * 2f);
                g.DrawEllipse(pen, thumbX - thumbR, trackY + trackH * 0.5f - thumbR, thumbR * 2f, thumbR * 2f);
            }
        }
    }

    /// <summary>
    /// Lumen 75 Mini-Keyboard animated effect card.
    /// </summary>
    public class LumenEffectCard : Control
    {
        public EffectSourceKind EffectKind { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public bool Selected { get; set; }
        public RgbColor[] MiniColors { get; set; }
        private bool _hover;

        public LumenEffectCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = new Size(148, 78);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 8.6f);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : LumenTheme.Card);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = LumenTheme.RoundedRect(rect, 8f))
            using (var bg = new SolidBrush(Selected ? LumenTheme.Secondary : (_hover ? Color.FromArgb(26, 26, 30) : LumenTheme.Background)))
            using (var pen = new Pen(Selected ? LumenTheme.Foreground : (_hover ? LumenTheme.BorderActive : LumenTheme.Border), Selected ? 1.5f : 1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }

            // Draw mini 12x4 glowing key matrix preview
            int cols = 12, rows = 4;
            float ox = 10, oy = 8, kw = (Width - 20f) / cols, kh = 7.5f;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c;
                    RgbColor rgb = (MiniColors != null && idx < MiniColors.Length) ? MiniColors[idx] : new RgbColor(45, 45, 55);
                    using (var kb = new SolidBrush(Color.FromArgb(Math.Max(26, (int)rgb.R), Math.Max(26, (int)rgb.G), Math.Max(30, (int)rgb.B))))
                    {
                        g.FillRectangle(kb, ox + c * kw + 0.8f, oy + r * (kh + 1.5f), kw - 1.8f, kh - 1f);
                    }
                }
            }

            using (var tb = new SolidBrush(Selected ? LumenTheme.Foreground : Color.FromArgb(220, 220, 226)))
            using (var sb = new SolidBrush(LumenTheme.Muted))
            using (var subFont = new Font("Segoe UI", 7.2f))
            {
                g.DrawString(Title ?? "", Font, tb, new PointF(9, 44));
                g.DrawString(Subtitle ?? "", subFont, sb, new PointF(9, 60));
            }
        }
    }

    /// <summary>
    /// Live 16-band audio spectrum visualizer for the Audio Reactive page.
    /// </summary>
    public class AudioMeterControl : Control
    {
        public float[] Bands { get; set; }
        public bool Colorful { get; set; }
        public List<RgbColor> Palette { get; set; }

        public AudioMeterControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Bands = new float[16];
            Colorful = true;
            BackColor = LumenTheme.Background;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(LumenTheme.Background);

            var frame = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = LumenTheme.RoundedRect(frame, 8f))
            using (var pen = new Pen(LumenTheme.Border, 1f))
                g.DrawPath(pen, path);

            int n = Bands != null ? Bands.Length : 16;
            float pad = 10f;
            float bw = (Width - pad * 2f) / n;
            float maxH = Height - 16f;

            for (int i = 0; i < n; i++)
            {
                float v = (Bands != null && i < Bands.Length) ? Math.Max(0.03f, Math.Min(1f, Bands[i])) : 0.03f;
                float h = v * maxH;
                float x = pad + i * bw + 2f;
                float y = Height - 8f - h;

                RgbColor c = Colorful
                    ? RgbEngine.HsvToRgb((i / (float)n) * 300f, 1f, 1f)
                    : RgbEngine.SamplePalette(Palette, i / (float)n);

                using (var bp = LumenTheme.RoundedRect(new RectangleF(x, y, Math.Max(4f, bw - 5f), h), 3f))
                using (var br = new SolidBrush(c.ToDrawingColor()))
                    g.FillPath(br, bp);
            }
        }
    }

    /// <summary>
    /// Visual keyboard layout preview card for the AULA Keyboard Gallery (S75 Pro, F75, Nova 75, F75 Max, F99 Pro, L99).
    /// Renders an actual miniature rounded silhouette of the board's physical layout + badges!
    /// </summary>
    public class LumenModelCard : Control
    {
        public KeyboardModel Model { get; set; }
        public bool Selected { get; set; }
        public bool IsLiveConnected { get; set; }
        private bool _hover;

        public LumenModelCard(KeyboardModel model)
        {
            Model = model;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = new Size(242, 146);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 9.5f);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : LumenTheme.Background);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = LumenTheme.RoundedRect(rect, 14f))
            using (var bg = new SolidBrush(Selected ? Color.FromArgb(28, 28, 34) : (_hover ? Color.FromArgb(23, 23, 27) : LumenTheme.Card)))
            using (var pen = new Pen(Selected ? LumenTheme.Foreground : (_hover ? LumenTheme.BorderActive : LumenTheme.Border), Selected ? 1.6f : 1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }

            if (Model == null) return;

            // Mini silhouette of the actual keyboard layout!
            var prevBox = new RectangleF(12, 10, Width - 24, 66);
            using (var pp = LumenTheme.RoundedRect(prevBox, 9f))
            using (var pb = new SolidBrush(LumenTheme.Background))
            using (var ppen = new Pen(LumenTheme.Border, 1f))
            {
                g.FillPath(pb, pp);
                g.DrawPath(ppen, pp);
            }

            float bw = Math.Max(1f, Model.MaxX - Model.MinX);
            float bh = Math.Max(1f, Model.MaxY - Model.MinY);
            float sc = Math.Min((prevBox.Width - 14f) / bw, (prevBox.Height - 12f) / bh);
            float ox = prevBox.X + (prevBox.Width - bw * sc) * 0.5f;
            float oy = prevBox.Y + (prevBox.Height - bh * sc) * 0.5f;

            for (int i = 0; i < Model.Keys.Count; i++)
            {
                var k = Model.Keys[i];
                float kx = ox + (k.X - Model.MinX) * sc;
                float ky = oy + (k.Y - Model.MinY) * sc;
                float kw = Math.Max(2f, k.W * sc);
                float kh = Math.Max(2f, k.H * sc);
                float hue = ((k.X - Model.MinX) / bw * 260f + 190f) % 360f;
                Color kc = Selected ? RgbEngine.HsvToRgb(hue, 0.78f, 0.92f).ToDrawingColor() : Color.FromArgb(58, 58, 68);
                using (var br = new SolidBrush(kc))
                    g.FillRectangle(br, kx, ky, kw, kh);
            }
            if (Model.Screen != null && Model.ScreenW > 0)
            {
                using (var sb = new SolidBrush(Color.FromArgb(56, 189, 248)))
                    g.FillRectangle(sb, ox + (Model.ScreenX - Model.MinX) * sc, oy + (Model.ScreenY - Model.MinY) * sc, Math.Max(4f, Model.ScreenW * sc), Math.Max(4f, Model.ScreenH * sc));
            }
            if (Model.HasKnob)
            {
                float kr = Math.Max(2.5f, 14f * sc);
                using (var kb = new SolidBrush(Color.FromArgb(173, 176, 198)))
                    g.FillEllipse(kb, ox + (Model.KnobX - Model.MinX) * sc - kr, oy + (Model.KnobY - Model.MinY) * sc - kr, kr * 2, kr * 2);
            }

            using (var titleBr = new SolidBrush(LumenTheme.Foreground))
            using (var subBr = new SolidBrush(LumenTheme.Muted))
            using (var subFont = new Font("Segoe UI", 7.8f))
            {
                g.DrawString(Model.Name, Font, titleBr, new PointF(12, 84));
                g.DrawString(Model.FormFactor + " · " + (Model.Screen != null ? "TFT" : "RGB"), subFont, subBr, new PointF(12, 105));
                g.DrawString(Model.Tagline, subFont, subBr, new RectangleF(12, 121, Width - 24, 20));
            }

            if (IsLiveConnected)
            {
                var badge = new RectangleF(Width - 56, 84, 44, 18);
                using (var bp = LumenTheme.RoundedRect(badge, 9f))
                using (var bb = new SolidBrush(Color.FromArgb(20, 83, 45)))
                using (var bf = new Font("Segoe UI", 7.2f, FontStyle.Bold))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(bb, bp);
                    g.DrawString("LIVE", bf, Brushes.LightGreen, badge, sf);
                }
            }
        }
    }
}
