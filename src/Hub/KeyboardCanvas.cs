using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AulaRgbStudio
{
    /// <summary>
    /// Exact Lumen 75 visual keyboard canvas:
    /// - Clean rounded dark neutral-950 chassis (rx=16) with 1px subtle border
    /// - Zero-overlap unit-grid rounded keycaps (rx=6.5) with soft LED bleed + crisp outlined legends
    /// - Dedicated physical Knob & TFT Screen visual bays that NEVER cover any keycap!
    /// </summary>
    public class KeyboardCanvas : Control
    {
        public KeyboardModel Model { get; set; }
        public RgbColor[] KeyColors { get; set; }
        public Dictionary<int, KeyOverride> KeyOverrides { get; set; }
        public bool ShowLedIndices { get; set; }
        public bool ShowOverrideBadges { get; set; }
        public int SelectedKeyIndex { get; set; }

        public event Action<int, MouseButtons> KeyInteracted;
        public event Action<string> FileDropped;

        private int _hoverKey = -1;
        private bool _dragging;
        private MouseButtons _dragButton;
        private RectangleF[] _keyRects = new RectangleF[0];

        public KeyboardCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = LumenTheme.Card;
            AllowDrop = true;
            SelectedKeyIndex = -1;
        }

        public void SetModel(KeyboardModel model)
        {
            Model = model;
            if (model != null)
            {
                KeyColors = new RgbColor[model.Keys.Count];
                _keyRects = new RectangleF[model.Keys.Count];
            }
            SelectedKeyIndex = -1;
            Invalidate();
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0 && FileDropped != null)
                FileDropped(files[0]);
        }

        private int HitTest(Point pt)
        {
            for (int i = 0; i < _keyRects.Length; i++)
                if (_keyRects[i].Contains(pt.X, pt.Y)) return i;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int idx = HitTest(e.Location);
            if (idx >= 0)
            {
                _dragging = true;
                _dragButton = e.Button;
                SelectedKeyIndex = idx;
                if (KeyInteracted != null) KeyInteracted(idx, e.Button);
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTest(e.Location);
            if (idx != _hoverKey)
            {
                _hoverKey = idx;
                Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            if (_dragging && idx >= 0)
            {
                SelectedKeyIndex = idx;
                if (KeyInteracted != null) KeyInteracted(idx, _dragButton);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragging = false; }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverKey = -1; _dragging = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            if (Model == null || Model.Keys == null || Model.Keys.Count == 0) return;

            int pad = 5;
            float bw = Math.Max(1f, Model.MaxX - Model.MinX);
            float bh = Math.Max(1f, Model.MaxY - Model.MinY);

            float availW = Math.Max(120f, Width - pad * 2 - 28);
            float availH = Math.Max(80f, Height - pad * 2 - 28);
            float scale = Math.Min(availW / bw, availH / bh);

            float drawW = bw * scale;
            float drawH = bh * scale;
            float ox = (Width - drawW) * 0.5f;
            float oy = (Height - drawH) * 0.5f;

            // Lumen 75 sleek dark neutral-950 rounded chassis
            RectangleF chassis = new RectangleF(ox - 16, oy - 14, drawW + 32, drawH + 28);
            using (var path = LumenTheme.RoundedRect(chassis, 16f))
            using (var grad = new LinearGradientBrush(chassis, Color.FromArgb(18, 18, 21), Color.FromArgb(11, 11, 13), 90f))
            using (var border = new Pen(Color.FromArgb(46, 46, 52), 1.4f))
            {
                g.FillPath(grad, path);
                g.DrawPath(border, path);
            }

            // Draw rotary knob if model has one (cleanly outside all keycaps)
            if (Model.HasKnob)
            {
                float kx = ox + (Model.KnobX - Model.MinX) * scale;
                float ky = oy + (Model.KnobY - Model.MinY) * scale;
                float kr = Math.Max(8f, 16f * scale);
                using (var kb = new SolidBrush(Color.FromArgb(30, 30, 36)))
                using (var kpen = new Pen(Color.FromArgb(90, 90, 102), 1.5f))
                using (var innerPen = new Pen(Color.FromArgb(62, 62, 72), 1f))
                {
                    g.FillEllipse(kb, kx - kr, ky - kr, kr * 2, kr * 2);
                    g.DrawEllipse(kpen, kx - kr, ky - kr, kr * 2, kr * 2);
                    g.DrawEllipse(innerPen, kx - kr * 0.65f, ky - kr * 0.65f, kr * 1.3f, kr * 1.3f);
                }
            }

            // Draw TFT Screen bay if model has one
            if (Model.Screen != null && Model.ScreenW > 0)
            {
                RectangleF scrRect = new RectangleF(
                    ox + (Model.ScreenX - Model.MinX) * scale,
                    oy + (Model.ScreenY - Model.MinY) * scale,
                    Model.ScreenW * scale,
                    Model.ScreenH * scale);
                using (var sp = LumenTheme.RoundedRect(scrRect, 6f))
                using (var sb = new SolidBrush(Color.FromArgb(14, 18, 26)))
                using (var spen = new Pen(Color.FromArgb(88, 155, 255), 1.3f))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var fnt = new Font("Segoe UI", Math.Max(6.5f, 8.2f * scale), FontStyle.Bold))
                {
                    g.FillPath(sb, sp);
                    g.DrawPath(spen, sp);
                    g.DrawString("TFT\n" + Model.Screen.Width + "×" + Model.Screen.Height, fnt, Brushes.SkyBlue, scrRect, sf);
                }
            }

            if (_keyRects.Length != Model.Keys.Count)
                _keyRects = new RectangleF[Model.Keys.Count];

            float fontSize = Math.Max(6.4f, Math.Min(9.4f, 9.2f * scale));
            using (var font = new Font("Segoe UI Semibold", fontSize, FontStyle.Regular))
            using (var smallFont = new Font("Consolas", Math.Max(6f, fontSize - 1f), FontStyle.Bold))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.None })
            {
                for (int i = 0; i < Model.Keys.Count; i++)
                {
                    var k = Model.Keys[i];
                    float x = ox + (k.X - Model.MinX) * scale;
                    float y = oy + (k.Y - Model.MinY) * scale;
                    float w = Math.Max(10f, k.W * scale);
                    float h = Math.Max(10f, k.H * scale);
                    var rect = new RectangleF(x, y, w, h);
                    _keyRects[i] = rect;

                    RgbColor c = (KeyColors != null && i < KeyColors.Length) ? KeyColors[i] : RgbColor.Black;
                    int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;

                    // Soft underglow bleed
                    if (lum > 14)
                    {
                        RectangleF glowRect = RectangleF.Inflate(rect, 2.5f, 2.5f);
                        int glowAlpha = Math.Min(110, 22 + lum / 2);
                        using (var gp = LumenTheme.RoundedRect(glowRect, 7.5f))
                        using (var gb = new SolidBrush(Color.FromArgb(glowAlpha, c.R, c.G, c.B)))
                            g.FillPath(gb, gp);
                    }

                    // Keycap body (Lumen 75 rounded neutral-800 base blended with live RGB)
                    Color fill = Color.FromArgb(
                        Math.Max(32, (int)c.R),
                        Math.Max(32, (int)c.G),
                        Math.Max(36, (int)c.B));

                    Color borderCol = (i == SelectedKeyIndex)
                        ? Color.White
                        : (i == _hoverKey ? Color.FromArgb(180, 180, 195) : Color.FromArgb(
                            Math.Min(255, Math.Max(62, c.R + 24)),
                            Math.Min(255, Math.Max(62, c.G + 24)),
                            Math.Min(255, Math.Max(70, c.B + 24))));

                    using (var kp = LumenTheme.RoundedRect(rect, 6.2f))
                    using (var kb = new SolidBrush(fill))
                    using (var kpen = new Pen(borderCol, i == SelectedKeyIndex ? 2f : 1.15f))
                    {
                        g.FillPath(kb, kp);
                        g.DrawPath(kpen, kp);
                    }

                    // Override badge in Per-Key mode
                    if (ShowOverrideBadges && KeyOverrides != null)
                    {
                        KeyOverride ov;
                        if (KeyOverrides.TryGetValue(k.Code, out ov) && ov.Mode != KeyMaskMode.Animated)
                        {
                            Color dotCol = ov.Mode == KeyMaskMode.Off ? Color.FromArgb(239, 68, 68) : Color.FromArgb(250, 204, 21);
                            using (var db = new SolidBrush(dotCol))
                                g.FillEllipse(db, rect.Right - 7, rect.Top + 2.5f, 4.5f, 4.5f);
                        }
                    }

                    // Crisp key legend (Lumen 75 style dark halo behind white text for instant readability!)
                    string label = ShowLedIndices ? k.LightIndex.ToString() : (k.Name ?? "");
                    Font useFont = ShowLedIndices ? smallFont : font;
                    if (lum > 140)
                    {
                        using (var shadow = new SolidBrush(Color.FromArgb(145, 0, 0, 0)))
                            g.DrawString(label, useFont, shadow, new RectangleF(rect.X + 0.8f, rect.Y + 0.8f, rect.Width, rect.Height), sf);
                    }
                    Color textColor = lum > 175 ? Color.FromArgb(18, 18, 22) : Color.FromArgb(244, 244, 248);
                    using (var tb = new SolidBrush(textColor))
                        g.DrawString(label, useFont, tb, rect, sf);
                }
            }
        }
    }
}
