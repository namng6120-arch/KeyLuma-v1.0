using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        private int macroSlot = -1;
        private TextBox macroTitle, macroScript;
        private Button recordButton;
        private Stopwatch recordingClock;
        private long lastRecordTime;
        private readonly Dictionary<int, string> heldMacroKeys = new Dictionary<int, string>();
        private readonly List<string> recordedLines = new List<string>();
        private string gifPath;
        private bool gifCover = true, loadingGif;
        private S75Animation animation;
        private Image gifPreview;
        private TextBlock gifDetails;
        private ProgressBar gifProgress;
        private DispatcherTimer gifTimer;
        private int gifIndex;

        private FrameworkElement S75MacrosPage()
        {
            var list = new StackPanel();
            var heading = new DockPanel();
            var add = ButtonOf("Macro mới", () => { if (!working) { macroSlot = -1; ShowPage(S75PageIndex); macroTitle.Focus(); } }, 33);
            DockPanel.SetDock(add, Dock.Right); heading.Children.Add(add);
            heading.Children.Add(Text("Kho macro", 17, Ink, FontWeights.SemiBold));
            list.Children.Add(heading);
            var items = new StackPanel { Margin = new Thickness(0, 11, 0, 0) };
            if (state.S75.Macros.Count == 0) items.Children.Add(Text("Chưa lưu macro nào.", 12.5, Muted));
            foreach (var macro in state.S75.Macros.OrderBy(item => item.Slot))
            {
                var label = Text((macro.Slot + 1).ToString("00") + "  ·  " + macro.Name, 13, Ink, FontWeights.SemiBold);
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                var item = Named(ButtonOf(label, () => { if (!working) { macroSlot = macro.Slot; ShowPage(S75PageIndex); } }, 36), "Sửa " + macro.Name);
                item.HorizontalContentAlignment = HorizontalAlignment.Left;
                item.Margin = new Thickness(0, 0, 0, 5);
                if (macro.Slot == macroSlot) { item.Background = ColorsUi.Brush("#3E315F"); item.BorderBrush = ColorsUi.Brush("#755BAC"); }
                items.Children.Add(item);
            }
            list.Children.Add(new ScrollViewer { MaxHeight = 303, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = items });
            var storage = Text(state.S75.Macros.Count + " / 100 vị trí  ·  Dùng trong tab Gán phím", 11.5, Dim, wrap: true);
            storage.Margin = new Thickness(0, 12, 0, 0); list.Children.Add(storage);
            var left = Surface(list, 16); left.VerticalAlignment = VerticalAlignment.Top;

            var panel = new StackPanel();
            var selected = state.S75.Macros.FirstOrDefault(item => item.Slot == macroSlot);
            panel.Children.Add(Text(selected == null ? "Tạo macro" : "Sửa macro", 17, Ink, FontWeights.SemiBold));
            var nameLabel = Text("Tên macro", 12, Muted, FontWeights.SemiBold);
            nameLabel.Margin = new Thickness(0, 10, 0, 5); panel.Children.Add(nameLabel);
            macroTitle = Named(Entry(selected == null ? "" : selected.Name, 35, 36), "Tên macro");
            panel.Children.Add(macroTitle);
            var scriptLabel = Text("Các bước", 12, Muted, FontWeights.SemiBold);
            scriptLabel.Margin = new Thickness(0, 11, 0, 5); panel.Children.Add(scriptLabel);
            macroScript = Named(Entry(selected == null ? "" : selected.Script, 125, 10000), "Các bước macro");
            macroScript.FontFamily = new FontFamily("Consolas");
            macroScript.AcceptsReturn = true; macroScript.TextWrapping = TextWrapping.Wrap;
            macroScript.VerticalContentAlignment = VerticalAlignment.Top;
            macroScript.Padding = new Thickness(11, 8, 11, 8);
            macroScript.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            panel.Children.Add(macroScript);
            var example = Text("Mỗi dòng một bước. Ví dụ Ctrl+C, wait 150, Ctrl+V.", 11.5, Dim, wrap: true);
            example.Margin = new Thickness(0, 5, 0, 0); panel.Children.Add(example);

            var buttons = new UniformGrid { Rows = 1, Columns = 3, Margin = new Thickness(0, 9, -5, 0) };
            recordButton = Named(ButtonOf("Ghi phím", ToggleRecording, 34), "Ghi phím cho macro");
            recordButton.PreviewKeyDown += (_, args) => RecordKey(args, true);
            recordButton.PreviewKeyUp += (_, args) => RecordKey(args, false);
            recordButton.LostKeyboardFocus += delegate { StopRecording(); };
            var save = Named(ButtonOf("Lưu macro", SaveMacro, 34), "Lưu macro");
            var remove = Named(ButtonOf("Xóa", DeleteMacro, 34), "Xóa macro đã chọn");
            remove.IsEnabled = selected != null;
            foreach (var b in new[] { recordButton, save, remove }) { b.Padding = new Thickness(2, 0, 2, 0); b.Margin = new Thickness(0, 0, 5, 0); buttons.Children.Add(b); }
            panel.Children.Add(buttons);
            FinalizeS75Card(panel, "Ghi kho macro", "bolt", ApplyMacros);
            var right = Surface(panel, 16); right.VerticalAlignment = VerticalAlignment.Top;
            return AdvancedColumns(left, right, 461);
        }

        private void SaveMacro()
        {
            if (working) return;
            StopRecording();
            string title = macroTitle.Text.Trim();
            if (title.Length == 0) { SetFeedback("Nhập tên macro.", true); return; }
            var macros = state.S75.Macros;
            if (macros.Any(item => item.Slot != macroSlot && item.Name.Equals(title, StringComparison.CurrentCultureIgnoreCase)))
            { SetFeedback("Tên macro này đã được dùng.", true); return; }
            int slot = macroSlot >= 0 ? macroSlot : Enumerable.Range(0, 100).FirstOrDefault(index => macros.All(item => item.Slot != index));
            if (macroSlot < 0 && macros.Count >= 100) { SetFeedback("Đã hết vị trí macro.", true); return; }
            var itemToSave = new S75Macro { Name = title, Script = macroScript.Text, Slot = slot };
            var proposed = macros.Where(item => item.Slot != slot).Concat(new[] { itemToSave }).OrderBy(item => item.Slot).ToList();
            try { S75Job.Macros(proposed); }
            catch (FormatException error) { SetFeedback(error.Message, true); return; }
            state.S75.Macros = proposed;
            if (!Persist()) { state.S75.Macros = macros; return; }
            macroSlot = slot; ShowPage(S75PageIndex); SetFeedback("Đã lưu macro “" + title + "”.", false);
        }

        private void DeleteMacro()
        {
            if (working || macroSlot < 0) return;
            if (state.S75.Base.Values.Concat(state.S75.Fn.Values).Any(binding => binding.Kind == "macro" && binding.Value == macroSlot))
            { SetFeedback("Hãy bỏ các gán phím trỏ tới macro này trước.", true); return; }
            var old = state.S75.Macros;
            state.S75.Macros = old.Where(item => item.Slot != macroSlot).ToList();
            if (!Persist()) { state.S75.Macros = old; return; }
            macroSlot = -1; ShowPage(S75PageIndex); SetFeedback("Đã xóa khỏi danh sách trên máy.", false);
        }

        private void ApplyMacros()
        {
            if (MessageBox.Show(this, "Thao tác sẽ thay toàn bộ kho macro trên S75 Pro bằng danh sách đã lưu trong KeyLuma.", "Ghi macro", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            try { WriteS75(new[] { S75Job.Macros(state.S75.Macros) }, "Đã gửi kho macro. Gán macro vào phím ở tab Gán phím."); }
            catch (FormatException error) { SetFeedback(error.Message, true); }
        }

        private void ToggleRecording()
        {
            if (working) return;
            if (recordingClock != null) { StopRecording(); return; }
            heldMacroKeys.Clear(); recordedLines.Clear(); lastRecordTime = 0;
            recordingClock = Stopwatch.StartNew();
            recordButton.Content = "Dừng ghi"; recordButton.Focus();
            SetFeedback("Đang ghi phím. Nhấp Dừng ghi để kết thúc.", false);
        }

        private void RecordKey(KeyEventArgs args, bool down)
        {
            if (recordingClock == null) return;
            Key key = args.Key == Key.System ? args.SystemKey : args.Key;
            int code = S75Keys.Usage(key);
            args.Handled = true;
            if (code == 0 || (down ? heldMacroKeys.ContainsKey(code) : !heldMacroKeys.ContainsKey(code))) return;
            long elapsed = recordingClock.ElapsedMilliseconds;
            long wait = elapsed - lastRecordTime;
            if (recordedLines.Count > 0 && wait >= 10) recordedLines.Add("wait " + Math.Min(65535L, wait));
            lastRecordTime = elapsed;
            string name = key.ToString();
            if (down) heldMacroKeys[code] = name;
            else { name = heldMacroKeys[code]; heldMacroKeys.Remove(code); }
            recordedLines.Add((down ? "down " : "up ") + name);
            if (recordedLines.Count >= 200) StopRecording();
        }

        private void StopRecording()
        {
            if (recordingClock == null) return;
            recordingClock = null;
            foreach (string key in heldMacroKeys.Values) recordedLines.Add("up " + key);
            heldMacroKeys.Clear();
            if (recordedLines.Count > 0 && macroScript != null)
            {
                string prefix = String.IsNullOrWhiteSpace(macroScript.Text) ? "" : macroScript.Text.TrimEnd() + Environment.NewLine;
                string updated = prefix + String.Join(Environment.NewLine, recordedLines);
                if (updated.Length <= macroScript.MaxLength)
                {
                    macroScript.Text = updated;
                    macroScript.CaretIndex = macroScript.Text.Length;
                    SetFeedback("Đã thêm " + recordedLines.Count + " bước ghi.", false);
                }
                else SetFeedback("Danh sách đã quá dài. Xóa bớt bước trước khi ghi tiếp.", true);
            }
            recordButton.Content = "Ghi phím";
            recordedLines.Clear();
        }

        private FrameworkElement S75ScreenPage()
        {
            var preview = new Grid { Height = 388 };
            var backdrop = new StudioBackdrop(); preview.Children.Add(backdrop);
            gifPreview = new Image { Width = 135, Height = 240, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(gifPreview, BitmapScalingMode.HighQuality);
            var display = new Border { Background = Brushes.Black, Width = 151, Height = 256, BorderBrush = ColorsUi.Brush("#6F628D"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(13), Child = gifPreview };
            var frameBody = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            frameBody.Children.Add(display);
            var spec = Text("135 × 240", 12, Accent, FontWeights.SemiBold);
            spec.HorizontalAlignment = HorizontalAlignment.Center; spec.Margin = new Thickness(0, 12, 0, 0);
            frameBody.Children.Add(spec); preview.Children.Add(frameBody);
            var left = new Border { Child = preview, BorderThickness = new Thickness(1), BorderBrush = Line, CornerRadius = new CornerRadius(16), VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true };
            var panel = new StackPanel();
            panel.Children.Add(Text("Ảnh cho màn hình TFT", 17, Ink, FontWeights.SemiBold));
            var pick = ButtonOf(GlyphLabel("screen", Text("Chọn GIF hoặc ảnh", 12.5, Ink, FontWeights.SemiBold)), PickGif, 37);
            pick.Margin = new Thickness(0, 11, 0, 0); panel.Children.Add(pick);
            gifDetails = Text("", 12, Muted, wrap: true);
            gifDetails.Margin = new Thickness(0, 9, 0, 8); panel.Children.Add(gifDetails);
            var fits = new[] { "Lấp đầy màn hình", "Vừa khung màn hình" };
            AddChoice(panel, fits, gifCover ? 0 : 1, choice =>
            {
                if (working || loadingGif) { ShowPage(S75PageIndex); return; }
                if (gifPath == null) gifCover = choice == 0;
                else if (gifCover != (choice == 0)) LoadGif(gifPath, choice == 0);
            });
            gifProgress = Named(new ProgressBar { Height = 5, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 13, 0, 0), Foreground = Accent, Background = Line }, "Tiến độ gửi GIF");
            panel.Children.Add(gifProgress);
            FinalizeS75Card(panel, "Tải lên màn hình TFT", "bolt", () =>
            {
                if (animation == null || loadingGif) return;
                var targetProgress = gifProgress;
                targetProgress.Value = 0;
                var progress = new Progress<int>(value => targetProgress.Value = value);
                WriteS75(new[] { S75Job.Screen(animation.DeviceImage) }, "Đã gửi ảnh lên TFT. Kiểm tra màn hình bàn phím.", progress);
            });
            var card = Surface(panel, 16); card.VerticalAlignment = VerticalAlignment.Top;
            UpdateGifPreview();
            return AdvancedColumns(left, card, 329);
        }

        private void PickGif()
        {
            if (working || loadingGif) return;
            var picker = new OpenFileDialog { Title = "Chọn ảnh màn hình S75 Pro", Filter = "GIF và ảnh (*.gif;*.png;*.jpg;*.jpeg;*.bmp)|*.gif;*.png;*.jpg;*.jpeg;*.bmp", CheckFileExists = true };
            if (picker.ShowDialog(this) == true) LoadGif(picker.FileName, gifCover);
        }

        private async void LoadGif(string source, bool cover)
        {
            loadingGif = true;
            UpdateS75Buttons(); UpdateGifPreview();
            string failure = null;
            try
            {
                var decoded = await Task.Run(() => S75Animation.Load(source, cover));
                animation = decoded; gifPath = source; gifCover = cover;
            }
            catch (Exception error)
            {
                failure = "Không đọc được ảnh. " + error.Message;
            }
            finally
            {
                loadingGif = false;
                if (page == S75PageIndex && s75Tab == 3 && IsS75)
                {
                    UpdateGifPreview(); UpdateS75Buttons();
                    if (failure != null) SetFeedback(failure, true);
                }
            }
        }

        private void UpdateGifPreview()
        {
            if (gifPreview == null || page != S75PageIndex || s75Tab != 3) return;
            if (gifTimer != null) gifTimer.Stop();
            if (loadingGif) { gifDetails.Text = "Đang giải mã ảnh…"; return; }
            if (animation == null) { gifDetails.Text = "Chọn GIF động hoặc ảnh tĩnh."; return; }
            string frames = animation.Preview.Length + " khung hình";
            if (animation.SourceFrames > animation.Preview.Length) frames += " · rút từ " + animation.SourceFrames;
            if (animation.ShortenedDelays) frames += " · một số khoảng dừng đã rút ngắn";
            gifDetails.Text = Path.GetFileName(gifPath) + Environment.NewLine + frames;
            gifIndex = 0; gifPreview.Source = animation.Preview[0];
            if (animation.Preview.Length < 2) return;
            if (gifTimer == null)
            {
                gifTimer = new DispatcherTimer(DispatcherPriority.Background);
                gifTimer.Tick += delegate {
                    gifIndex = (gifIndex + 1) % animation.Preview.Length;
                    gifPreview.Source = animation.Preview[gifIndex];
                    gifTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(16, animation.Delays[gifIndex]));
                };
            }
            gifTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(16, animation.Delays[0]));
            gifTimer.Start();
        }
    }
}

