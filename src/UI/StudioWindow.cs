using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace KeyLuma
{
    internal sealed partial class StudioWindow : Window
    {
        private static readonly SolidColorBrush Ink = ColorsUi.Brush("#F2EFFA"), Muted = ColorsUi.Brush("#ADB0C6"),
            Dim = ColorsUi.Brush("#9297B0"), Accent = ColorsUi.Brush("#C6B1FF"), Green = ColorsUi.Brush("#72E2C5"),
            Panel = ColorsUi.Brush("#191B2A"), Line = ColorsUi.Brush("#303349");
        private static readonly string[] Pages = { "Ánh sáng RGB", "Hồ sơ", "Kiểm tra phím", "Cấu hình S75 Pro", "LED theo GIF", "Tạo GIF LED", "LED theo nhạc", "Lớp màu từng phím", "LED theo LoL", "Đèn và thanh hông", "Màn hình và đồng hồ", "Bố cục bàn phím", "Thiết bị và hiệu chuẩn" };
        private static readonly string[] PageIcons = { "light", "layers", "keyboard", "sliders", "play", "layers", "audio", "light", "bolt", "light", "screen", "keyboard", "sliders" };
        private readonly Preferences state;
        private readonly string statePath;
        private readonly IKeyboardService service;
        private readonly Grid shell;
        private readonly ScrollViewer scroll;
        private readonly DispatcherTimer previewTimer, deviceTimer, saveTimer;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<Button> navigation = new List<Button>();
        private Device device = new Device { Link = "checking", Detail = "Đang kiểm tra kết nối…" };
        private TextBlock deviceLabel, sidebarHint, feedback, testerCount, testerLast, modelLabel;
        private Ellipse sidebarDot;
        private Button apply, refresh, modelPicker, testFocus;
        private TextBox profileName;
        private KeyboardArt board;
        private Look Draft
        {
            get
            {
                if (IsS75) return state.Draft;
                if (state.Model == "f75") return state.F75Draft;
                Look selected;
                if (!state.OtherDrafts.TryGetValue(state.Model, out selected))
                    state.OtherDrafts[state.Model] = selected = Look.Presets[0].Copy();
                return selected;
            }
            set
            {
                if (IsS75) state.Draft = value;
                else if (state.Model == "f75") state.F75Draft = value;
                else state.OtherDrafts[state.Model] = value;
            }
        }
        private bool IsS75 { get { return state.Model == "s75pro"; } }
        private KeyboardModelInfo Model { get { return KeyboardModelInfo.Find(state.Model); } }
        private string ModelName { get { return Model.Name; } }
        private bool working, checking, playing = true, testing;
        private double pausedAt;
        private int page, connectionVersion;
        private string status = "";
        private bool statusError;

        internal StudioWindow(IKeyboardService service, string path)
        {
            this.service = service;
            statePath = path;
            state = Preferences.Load(path);
            Title = "KeyLuma";
            Width = 1392; Height = 846; MinWidth = 900; MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            Background = ColorsUi.Brush("#121421");
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            using (Stream icon = GetType().Assembly.GetManifestResourceStream("Icon.ico"))
                if (icon != null) Icon = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0) });
            using (Stream theme = GetType().Assembly.GetManifestResourceStream("Theme.xaml"))
                Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(theme));
            shell = new Grid { Background = Background };
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });
            shell.RowDefinitions.Add(new RowDefinition());
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(207) });
            shell.ColumnDefinitions.Add(new ColumnDefinition());
            Content = shell;
            var titlebar = BuildTitlebar();
            Grid.SetColumnSpan(titlebar, 2); shell.Children.Add(titlebar);
            var sidebar = BuildSidebar();
            Grid.SetRow(sidebar, 1); shell.Children.Add(sidebar);
            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            Grid.SetRow(scroll, 1); Grid.SetColumn(scroll, 1); shell.Children.Add(scroll);
            InstallLiveArea();
            previewTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(65) };
            previewTimer.Tick += delegate { if (page == 0 && playing && board != null && Draft.Brightness > 0 && LightEffect.Find(Draft.EffectId).HasSpeed && WindowState != WindowState.Minimized) RenderPreview(); };
            deviceTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
            deviceTimer.Tick += delegate { if (!working && !checking) Refresh(); };
            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            saveTimer.Tick += delegate { saveTimer.Stop(); Persist(); };
            Loaded += delegate { if (service != null) { previewTimer.Start(); deviceTimer.Start(); Refresh(); } };
            Closing += (_, closing) => { if (working || StudioBusy) { closing.Cancel = true; return; } LeaveS75Page(); previewTimer.Stop(); deviceTimer.Stop(); if (saveTimer.IsEnabled) Persist(); CloseStudio(); };
            PreviewKeyDown += (_, key) => TestKey(key, true);
            PreviewKeyUp += (_, key) => TestKey(key, false);
            Deactivated += delegate { if (testing) StopTest(); };
            ShowPage(0);
        }

        private Grid BuildTitlebar()
        {
            var row = new Grid { Background = ColorsUi.Brush("#171927") };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(207) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var baseline = new Border { Height = 1, Background = Line, VerticalAlignment = VerticalAlignment.Bottom };
            Grid.SetColumnSpan(baseline, 3); row.Children.Add(baseline);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
            brand.Children.Add(IconTile("logo", 30, "#AD93FF", "#20163A"));
            var wordmark = Text("KeyLuma", 21, Ink, FontWeights.Bold);
            wordmark.Margin = new Thickness(10, 0, 0, 0); brand.Children.Add(wordmark);
            row.Children.Add(brand);
            var drag = new Border { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 1) };
            Grid.SetColumn(drag, 1); row.Children.Add(drag);
            MouseButtonEventHandler dragWindow = (_, args) =>
            {
                if (args.ClickCount == 2) ToggleMaximize();
                else if (args.LeftButton == MouseButtonState.Pressed && WindowState == WindowState.Normal) DragMove();
            };
            brand.MouseLeftButtonDown += dragWindow;
            drag.MouseLeftButtonDown += dragWindow;
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            modelLabel = Text(ModelName, 13, Ink, FontWeights.SemiBold);
            modelPicker = Named(ButtonOf(GlyphLabel("keyboard", modelLabel, "down"), null, 34), "Chọn bàn phím");
            modelPicker.Margin = new Thickness(0, 0, 16, 0);
            modelPicker.Click += delegate { Choose(modelPicker, new[] { "Tự nhận bàn phím" }.Concat(KeyboardModelInfo.All.Select(item => item.Name)).ToArray(), state.ManualModel ? Array.IndexOf(KeyboardModelInfo.All, Model) + 1 : 0, i => { if (i == 0) SetAutomatic(); else SelectModel(i - 1); }); };
            right.Children.Add(modelPicker);
            right.Children.Add(WindowButton("min", "Thu nhỏ", () => WindowState = WindowState.Minimized));
            right.Children.Add(WindowButton("max", "Đổi kích thước cửa sổ", ToggleMaximize));
            right.Children.Add(WindowButton("close", "Đóng", Close));
            Grid.SetColumn(right, 2); row.Children.Add(right);
            return row;
        }

        private void ToggleMaximize() { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }

        private Button WindowButton(string name, string tip, Action action)
        {
            Button button = Named(ButtonOf(IconDrawing(name, 14, Muted), action, 33), tip);
            button.Width = 37; button.Padding = new Thickness(0);
            button.Background = Brushes.Transparent; button.BorderBrush = Brushes.Transparent;
            button.ToolTip = tip;
            return button;
        }

        private Grid BuildSidebar()
        {
            var wrapper = new Grid { Background = ColorsUi.Brush("#171927") };
            wrapper.RowDefinitions.Add(new RowDefinition());
            wrapper.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var edge = new Border { Width = 1, Background = Line, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetRowSpan(edge, 2); wrapper.Children.Add(edge);
            var menu = new StackPanel { Margin = new Thickness(14, 23, 14, 8) };
            var caption = Text("BÀN PHÍM", 10, Dim, FontWeights.Bold);
            caption.Margin = new Thickness(11, 0, 0, 13); menu.Children.Add(caption);
            for (int index = 0; index < Pages.Length; index++)
            {
                if (index == FirstLivePage)
                {
                    var studioGroup = Text("STUDIO LIVE", 10, Dim, FontWeights.Bold);
                    studioGroup.Margin = new Thickness(11, 13, 0, 7);
                    menu.Children.Add(studioGroup);
                }
                int view = index;
                var label = Text(Pages[index], 13.5, Muted, FontWeights.SemiBold);
                var button = Named(ButtonOf(GlyphLabel(PageIcons[index], label), () => ShowPage(view), 35), Pages[index]);
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                button.Margin = new Thickness(0, 0, 0, 5);
                button.Tag = label;
                navigation.Add(button); menu.Children.Add(button);
            }
            wrapper.Children.Add(new ScrollViewer { Content = menu, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            var card = new StackPanel();
            var statusRow = new StackPanel { Orientation = Orientation.Horizontal };
            sidebarDot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            statusRow.Children.Add(sidebarDot);
            deviceLabel = Text("", 12.5, Ink, FontWeights.SemiBold); statusRow.Children.Add(deviceLabel);
            card.Children.Add(statusRow);
            sidebarHint = Text("", 11.5, Muted, wrap: true);
            sidebarHint.Margin = new Thickness(0, 7, 0, 12); sidebarHint.LineHeight = 17; card.Children.Add(sidebarHint);
            refresh = Named(ButtonOf(GlyphLabel("refresh", Text("Kết nối", 12, Ink, FontWeights.SemiBold)), () => { if (IsLivePage) liveSignature = null; Refresh(); }, 34), "Kết nối");
            refresh.Padding = new Thickness(8, 0, 8, 0); card.Children.Add(refresh);
            var outer = Surface(card, 12, "#1D2030");
            outer.Margin = new Thickness(13, 0, 14, 16);
            Grid.SetRow(outer, 1); wrapper.Children.Add(outer);
            return wrapper;
        }

        internal void ShowPage(int target)
        {
            if ((working || StudioBusy) && target != page) return;
            if (testing) StopTest();
            LeaveS75Page();
            if (IsLivePage && target < FirstLivePage && live != null) live.SuspendStudio();
            if (page != target) { connectionVersion++; checking = false; }
            page = target;
            PaintNavigation();
            apply = null; feedback = null; board = null;
            scroll.Visibility = IsLivePage ? Visibility.Collapsed : Visibility.Visible;
            liveArea.Visibility = IsLivePage ? Visibility.Visible : Visibility.Collapsed;
            if (IsLivePage) { OpenStudioPage(); return; }
            var column = new StackPanel { Margin = new Thickness(27, 23, 27, 22) };
            column.Children.Add(Heading(page));
            if (page == 0) column.Children.Add(LightingPage());
            else if (page == 1) column.Children.Add(ProfilesPage());
            else if (page == 2) column.Children.Add(TestPage());
            else column.Children.Add(S75Page());
            scroll.Content = column;
            scroll.ScrollToTop();
            UpdateDevice();
            if (live != null && !working) Refresh();
        }

        private void PaintNavigation()
        {
            for (int i = 0; i < navigation.Count; i++)
            {
                Button button = navigation[i];
                bool active = i == page;
                button.Background = active ? ColorsUi.Brush("#2C2545") : Brushes.Transparent;
                button.BorderBrush = active ? ColorsUi.Brush("#4C3D71") : Brushes.Transparent;
                ((TextBlock)button.Tag).Foreground = active ? Accent : Muted;
            }
        }

        private FrameworkElement Heading(int view)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 19) };
            if (view == 0)
            {
                var button = Named(ButtonOf(GlyphLabel("save", Text("Lưu hồ sơ", 12.5, Ink, FontWeights.SemiBold)), () =>
                {
                    ShowPage(1); profileName.Focus();
                }, 38), "Lưu hồ sơ");
                button.VerticalAlignment = VerticalAlignment.Center;
                button.Margin = new Thickness(8, 3, 0, 0);
                DockPanel.SetDock(button, Dock.Right); row.Children.Add(button);
                var gif = Named(ButtonOf(GlyphLabel("play", Text("LED theo GIF", 12.5, Accent, FontWeights.SemiBold)), () => ShowPage(FirstLivePage), 38), "LED theo GIF");
                gif.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(gif, Dock.Right); row.Children.Add(gif);
            }
            var left = new StackPanel();
            var heading = Text(Pages[view], 34, Ink, FontWeights.Bold);
            heading.Margin = new Thickness(0, 0, 0, 3); left.Children.Add(heading);
            string[] notes = {
                ModelName + "  ·  " + Model.Layout + (Model.HasScreen ? "  ·  Màn hình TFT" : ""),
                "Lưu và gọi lại cấu hình RGB trên máy này.",
                "Nhấn phím để xem Windows nhận được tín hiệu nào.",
                "LED từng phím, hai lớp phím, macro và màn hình TFT."
            };
            left.Children.Add(Text(notes[view], 13.5, Muted, wrap: true));
            row.Children.Add(left);
            return row;
        }

        private Border Hero(bool test)
        {
            var grid = new Grid { Height = test ? 410 : 407, ClipToBounds = true };
            var backdrop = new StudioBackdrop();
            Grid.SetRowSpan(backdrop, 3);
            grid.Children.Add(backdrop);
            if (!test)
                grid.SizeChanged += delegate
                {
                    double desiredHeight = Math.Min(407, Math.Max(235, grid.ActualWidth * .41 + 75));
                    if (Math.Abs(grid.Height - desiredHeight) > 1) grid.Height = desiredHeight;
                };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(62) });
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
            var top = new DockPanel { Margin = new Thickness(21, 16, 20, 0), VerticalAlignment = VerticalAlignment.Top };
            if (!test)
            {
                Button playback = ButtonOf(IconDrawing(playing ? "pause" : "play", 14, Accent), null, 33);
                playback.Width = 36; playback.Padding = new Thickness(0);
                Action setLabel = () => {
                    playback.ToolTip = playing ? "Tạm dừng xem trước" : "Chạy xem trước";
                    Named(playback, (string)playback.ToolTip);
                };
                setLabel();
                playback.Click += delegate
                {
                    if (playing) pausedAt = clock.Elapsed.TotalSeconds;
                    playing = !playing;
                    playback.Content = IconDrawing(playing ? "pause" : "play", 14, Accent);
                    setLabel(); RenderPreview();
                };
                DockPanel.SetDock(playback, Dock.Right); top.Children.Add(playback);
            }
            var label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(IconTile(test ? "keyboard" : "eye", 30, "#332A54", "#CEBEFF"));
            var hint = Text(test ? "Bố cục phím Windows" : "Xem trước trên bàn phím", 14, Ink, FontWeights.SemiBold);
            hint.Margin = new Thickness(10, 0, 0, 0); label.Children.Add(hint); top.Children.Add(label);
            grid.Children.Add(top);
            board = new KeyboardArt(state.Model, test) { Margin = new Thickness(15, 0, 15, 0), MaxWidth = test ? 880 : 800 };
            Grid.SetRow(board, 1); grid.Children.Add(board);
            var footer = new DockPanel { Margin = new Thickness(20, 0, 20, 3) };
            if (!test)
            {
                var swatch = new Ellipse { Width = 6, Height = 6, Fill = Accent, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(swatch, Dock.Left); footer.Children.Add(swatch);
                footer.Children.Add(Text("Mô phỏng hiệu ứng", 11.5, Muted));
            }
            else
            {
                testerLast = Text("Phím gần nhất  ·  —", 12, Muted);
                DockPanel.SetDock(testerLast, Dock.Right); footer.Children.Add(testerLast);
                testerCount = Text("0 / " + board.TotalKeys + " phím đã nhận", 12.5, Green, FontWeights.SemiBold);
                footer.Children.Add(testerCount);
            }
            Grid.SetRow(footer, 2); grid.Children.Add(footer);
            return new Border { CornerRadius = new CornerRadius(17), BorderBrush = ColorsUi.Brush("#393651"), BorderThickness = new Thickness(1), Child = grid };
        }
    }
}





