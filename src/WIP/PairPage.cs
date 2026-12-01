using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using AulaRgbStudio;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        private const int PairPage = 13;
        private static readonly string[] PairEffects = { "GIF", "Dòng màu", "Nhịp thở", "Sóng", "Lấp lánh", "Chuyển màu", "Lửa", "Cực quang", "Gợn sóng", "Sao chổi", "Mưa Matrix", "Nhịp tim" };
        private readonly PairSlot[] pair = { new PairSlot(), new PairSlot() };
        private List<DiscoveredDevice> pairInventory = new List<DiscoveredDevice>();
        private readonly AppSettings pairSettings = AppSettings.Load();
        private DispatcherTimer pairDisplayTimer;
        private Button pairMode, pairPlay;
        private string pairConflict;
        private bool sharedPair = true;
        private int pairScan;

        private sealed class PairSlot
        {
            internal string Key, Name, GifName = "Sóng cực quang";
            internal EffectSourceKind Effect;
            internal int Brightness = 75, LoadVersion;
            internal LoadedAnimation Gif;
            internal Stopwatch Playing;
            internal PairPort Port;
            internal DiscoveredDevice Selected;
            internal Button Select, Source, Play;
            internal TextBlock Status, Filename;
            internal StackPanel Editor;
            internal PairDiagram Diagram;
        }

        private FrameworkElement BuildPairPage()
        {
            if (pair[0].Gif == null)
            {
                using (var stream = GetType().Assembly.GetManifestResourceStream("Aurora.gif"))
                    pair[0].Gif = PairGif(LoadedAnimation.Load(stream, "sample", "Sóng cực quang", 360));
                pair[1].Gif = pair[0].Gif;
            }
            var body = new StackPanel();
            body.Children.Add(Text("Hai bàn phím", 34, Ink, FontWeights.Bold));
            var controls = new WrapPanel { Margin = new Thickness(0, 15, 0, 17) };
            pairMode = Named(ButtonOf(null, () => {
                sharedPair = !sharedPair;
                pair[0].Playing = pair[1].Playing = null;
                ApplyPairPlayback(); UpdatePairDisplay();
            }, 38), "Chế độ phát hai bàn phím");
            pairPlay = Named(ButtonOf(null, () => TogglePair(0), 38), "Phát hoặc dừng cả hai");
            pairPlay.Margin = new Thickness(9, 0, 0, 0);
            controls.Children.Add(pairMode); controls.Children.Add(pairPlay); body.Children.Add(controls);
            var cards = new Grid();
            cards.ColumnDefinitions.Add(new ColumnDefinition()); cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); cards.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 2; i++)
            {
                var card = BuildPairCard(i); Grid.SetColumn(card, i * 2); cards.Children.Add(card);
            }
            body.Children.Add(cards);
            var help = Text("Kết nối mỗi bàn phím bằng cáp USB-C hoặc đầu thu 2.4 GHz tương thích. Chọn tên thiết bị ở từng ô để đổi bàn phím.", 12, Dim, wrap: true);
            help.Margin = new Thickness(2, 16, 2, 0); body.Children.Add(help);
            if (pairDisplayTimer == null)
            {
                pairDisplayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                pairDisplayTimer.Tick += delegate { UpdatePairDisplay(); };
            }
            pairDisplayTimer.Start(); UpdatePairDisplay();
            return body;
        }

        private FrameworkElement BuildPairCard(int i)
        {
            var slot = pair[i];
            var card = new StackPanel();
            card.Children.Add(Text("Bàn phím " + (i + 1), 20, Ink, FontWeights.SemiBold));
            slot.Select = Named(ButtonOf(null, () => ChoosePairDevice(i), 38), "Chọn bàn phím " + (i + 1));
            slot.Select.Margin = new Thickness(0, 13, 0, 7); card.Children.Add(slot.Select);
            slot.Status = Text("", 12.5, Muted, wrap: true); card.Children.Add(slot.Status);
            slot.Diagram = new PairDiagram { Height = 140, Margin = new Thickness(0, 12, 0, 12) };
            card.Children.Add(Surface(slot.Diagram, 5, "#151624"));
            slot.Editor = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            slot.Editor.Children.Add(Text("Hiệu ứng", 12, Muted, FontWeights.SemiBold));
            slot.Source = Named(ButtonOf(null, () => Choose(slot.Source, PairEffects, (int)slot.Effect, j => {
                slot.LoadVersion++; slot.Effect = (EffectSourceKind)j; ApplyPairPlayback(); UpdatePairDisplay();
            }), 34), "Hiệu ứng bàn phím " + (i + 1));
            slot.Source.Margin = new Thickness(0, 5, 0, 8); slot.Editor.Children.Add(slot.Source);
            var gif = new DockPanel();
            var browse = ButtonOf("Mở GIF…", () => OpenPairGif(i), 31);
            DockPanel.SetDock(browse, Dock.Left); gif.Children.Add(browse);
            slot.Filename = Text("", 12, Muted, wrap: true); slot.Filename.Margin = new Thickness(9, 0, 0, 0);
            gif.Children.Add(slot.Filename); slot.Editor.Children.Add(gif);
            var level = Text("Độ sáng  ·  " + slot.Brightness + "%", 12, Muted);
            level.Margin = new Thickness(0, 12, 0, 0); slot.Editor.Children.Add(level);
            var slider = Named(new Slider { Minimum = 0, Maximum = 100, TickFrequency = 5, IsSnapToTickEnabled = true, Value = slot.Brightness, Style = (Style)Resources["LevelSlider"] }, "Độ sáng bàn phím " + (i + 1));
            slider.ValueChanged += delegate { slot.Brightness = (int)slider.Value; level.Text = "Độ sáng  ·  " + slot.Brightness + "%"; ApplyPairPlayback(); };
            slot.Editor.Children.Add(slider);
            slot.Play = Named(ButtonOf(null, () => TogglePair(i), 35), "Phát hoặc dừng bàn phím " + (i + 1));
            slot.Play.Margin = new Thickness(0, 9, 0, 0); slot.Editor.Children.Add(slot.Play);
            card.Children.Add(slot.Editor);
            return Surface(card, 17);
        }

        private static LoadedAnimation PairGif(LoadedAnimation loaded)
        {
            // The renderer uses the managed frame buffers. A thumbnail is only needed in Studio.
            if (loaded.Thumbnail != null) { loaded.Thumbnail.Dispose(); loaded.Thumbnail = null; }
            return loaded;
        }

        private async void OpenPairGif(int i)
        {
            var slot = pair[i];
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "GIF và ảnh|*.gif;*.png;*.jpg;*.jpeg;*.bmp" };
            if (dialog.ShowDialog(this) != true) return;
            int version = ++slot.LoadVersion;
            var file = dialog.FileName;
            try
            {
                var gif = await Task.Run(() => PairGif(LoadedAnimation.LoadFromFile(file)));
                if (page != PairPage || slot.LoadVersion != version) return;
                slot.Gif = gif; slot.GifName = Path.GetFileName(file); slot.Effect = EffectSourceKind.GifAnimation;
                ApplyPairPlayback(); UpdatePairDisplay();
            }
            catch (Exception e)
            {
                if (page == PairPage && slot.LoadVersion == version) MessageBox.Show(this, "Không đọc được ảnh. " + e.Message, "KeyLuma");
            }
        }

        private void TogglePair(int i)
        {
            var slot = pair[i];
            slot.Playing = slot.Playing == null ? Stopwatch.StartNew() : null;
            ApplyPairPlayback(); UpdatePairDisplay();
        }

        private void ApplyPairPlayback()
        {
            PairScene first = null;
            for (int i = 0; i < 2; i++)
            {
                var slot = pair[i];
                var scene = sharedPair && i == 1 ? first : new PairScene(slot.Effect, slot.Gif, slot.Brightness, slot.Playing);
                if (i == 0) first = scene;
                bool on = (sharedPair ? pair[0] : slot).Playing != null;
                if (slot.Port != null) slot.Port.Play(on ? scene : null);
                if (slot.Diagram != null) { slot.Diagram.Scene = scene; slot.Diagram.Playing = on; slot.Diagram.InvalidateVisual(); }
            }
        }

        private string PairLabel(DiscoveredDevice dev)
        {
            var same = pairInventory.Where(d => d.DisplayName == dev.DisplayName).ToList();
            int index = same.FindIndex(d => PairDevices.Key(d) == PairDevices.Key(dev));
            return dev.DisplayName + (same.Count > 1 && index >= 0 ? "  ·  #" + (index + 1) : "");
        }

        private void ChoosePairDevice(int i)
        {
            var slot = pair[i];
            var choices = pairInventory.Where(d => PairDevices.Key(d) != pair[1 - i].Key).ToArray();
            var labels = new[] { "Tự nhận thiết bị" }.Concat(choices.Select(PairLabel)).ToArray();
            Choose(slot.Select, labels, Array.FindIndex(choices, d => PairDevices.Key(d) == slot.Key) + 1, j => {
                slot.Key = j == 0 ? null : PairDevices.Key(choices[j - 1]); slot.Name = j == 0 ? null : PairLabel(choices[j - 1]);
                state.PairPins[i] = slot.Key; state.PairNames[i] = slot.Name; Persist();
                slot.Playing = null;
                if (sharedPair) pair[0].Playing = null;
                ApplyPairPlayback(); ReconcilePair();
            });
        }

        private async void ScanPair()
        {
            int version = ++pairScan;
            try
            {
                string conflict = KeyboardService.RunningWriter();
                var devices = await Task.Run(() => PairDevices.List(pairSettings));
                if (page != PairPage || version != pairScan) return;
                pairInventory = devices; pairConflict = conflict == null ? null : "Hãy thoát " + conflict + " để kết nối.";
            }
            catch (Exception e)
            {
                if (page != PairPage || version != pairScan) return;
                pairConflict = "Lỗi khi tìm thiết bị. " + e.Message; pairInventory.Clear();
            }
            ReconcilePair();
        }

        private void ReconcilePair()
        {
            var devices = PairDevices.Pick(pairInventory, pair.Select(s => s.Key).ToArray());
            bool changed = false;
            for (int i = 0; i < 2; i++)
            {
                var slot = pair[i];
                var d = devices[i];
                slot.Selected = d;
                if (d != null) { slot.Key = PairDevices.Key(d); slot.Name = PairLabel(d); }
                var next = pairConflict == null ? d : null;
                if (slot.Port != null && (next == null || slot.Port.Device.PrimaryHid.DevicePath != next.PrimaryHid.DevicePath))
                {
                    slot.Port.Dispose(); slot.Port = null; changed = true;
                }
                if (slot.Port == null && next != null) { slot.Port = new PairPort(next, pairSettings); changed = true; }
                slot.Diagram.Model = d == null ? null : d.Model;
            }
            if (changed || pair[0].Diagram.Scene == null) ApplyPairPlayback();
            UpdatePairDisplay();
        }

        private void UpdatePairDisplay()
        {
            if (page != PairPage || pair[1].Status == null) return;
            int count = pair.Count(s => s.Port != null && s.Port.Connected);
            deviceLabel.Text = count + " / 2 đã kết nối";
            sidebarDot.Fill = count == 2 ? Green : count == 1 ? Accent : Dim;
            sidebarHint.Text = pairConflict ?? (count == 2 ? "Hai bàn phím đã sẵn sàng." : "Đang tìm bàn phím USB-C hoặc đầu thu 2.4 GHz.");
            pairMode.Content = sharedPair ? "Chế độ  ·  Phát chung  ▾" : "Chế độ  ·  Phát riêng  ▾";
            pairPlay.Visibility = sharedPair ? Visibility.Visible : Visibility.Collapsed;
            pairPlay.IsEnabled = count > 0 || pair[0].Playing != null;
            pairPlay.Content = pair[0].Playing == null ? "Phát trên cả hai" : "Dừng phát chung";
            for (int i = 0; i < 2; i++)
            {
                var slot = pair[i];
                slot.Select.Content = (slot.Name ?? "Chọn bàn phím") + "  ▾";
                slot.Status.Text = pairConflict ?? (slot.Port != null ? slot.Port.Status : slot.Name == null ? "Chờ thiết bị" : "Chờ kết nối lại");
                slot.Status.Foreground = slot.Port != null && slot.Port.Connected ? Green : Muted;
                slot.Editor.Visibility = sharedPair && i == 1 ? Visibility.Collapsed : Visibility.Visible;
                slot.Filename.Text = slot.GifName;
                slot.Source.Content = PairEffects[(int)slot.Effect] + "  ▾";
                slot.Play.Visibility = sharedPair ? Visibility.Collapsed : Visibility.Visible;
                slot.Play.IsEnabled = slot.Playing != null || slot.Port != null && slot.Port.Connected;
                slot.Play.Content = slot.Playing == null ? "Phát trên phím " + (i + 1) : "Dừng phát";
                if (slot.Diagram.Playing) slot.Diagram.InvalidateVisual();
            }
        }

        private void LeavePair()
        {
            pairScan++;
            if (pairDisplayTimer != null) pairDisplayTimer.Stop();
            foreach (var slot in pair)
            {
                slot.LoadVersion++; slot.Playing = null;
                if (slot.Port != null) { slot.Port.Dispose(); slot.Port = null; }
            }
        }
    }

    internal sealed class PairDiagram : FrameworkElement
    {
        internal KeyboardModel Model;
        internal PairScene Scene;
        internal bool Playing;
        protected override void OnRender(DrawingContext g)
        {
            if (Model == null || Scene == null) return;
            double w = Math.Max(1, Model.MaxX - Model.MinX), h = Math.Max(1, Model.MaxY - Model.MinY);
            double scale = Math.Min((ActualWidth - 12) / w, (ActualHeight - 10) / h);
            if (scale <= 0) return;
            var preview = new RgbColor[Model.Keys.Count]; var colors = new RgbColor[preview.Length];
            int frame;
            RgbEngine.RenderFrame(Model, Scene.Gif, Scene.Settings, null, Playing ? Scene.Clock.Elapsed.TotalMilliseconds : 0, -1, preview, colors, out frame);
            for (int k = 0; k < colors.Length; k++)
            {
                var key = Model.Keys[k]; var c = preview[k];
                var r = new Rect((ActualWidth - w * scale) / 2 + (key.X - Model.MinX) * scale, (ActualHeight - h * scale) / 2 + (key.Y - Model.MinY) * scale,
                    Math.Max(1, key.W * scale - 1), Math.Max(1, key.H * scale - 1));
                g.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(c.R,c.G,c.B)), null, r, 2.5, 2.5);
            }
        }
    }
}
