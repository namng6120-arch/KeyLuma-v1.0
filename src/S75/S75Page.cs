using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        private const int S75PageIndex = 3;
        private readonly string[] s75Tabs = { "LED từng phím", "Gán phím", "Macro", "Màn hình GIF" };
        private readonly string[] s75Icons = { "light", "keyboard", "layers", "screen" };
        private readonly List<Button> s75WriteButtons = new List<Button>();
        private int s75Tab;
        private KeyboardArt editorBoard;
        private TextBlock advancedLink;
        private bool fnLayer;
        private S75Key selectedBindingKey;
        private StackPanel bindingEditor;
        private Dictionary<string, S75Binding> Bindings { get { return fnLayer ? state.S75.Fn : state.S75.Base; } }

        private FrameworkElement S75Page()
        {
            var stack = new StackPanel();
            s75WriteButtons.Clear(); advancedLink = null; editorBoard = null;
            if (!IsS75)
            {
                var select = new StackPanel();
                select.Children.Add(Text("Chọn AULA S75 Pro để mở các công cụ này.", 14, Muted, wrap: true));
                var model = Named(ButtonOf(Text("Chọn AULA S75 Pro", 12.5, Ink, FontWeights.SemiBold), () => SelectModel(0), 36), "Chọn AULA S75 Pro");
                model.HorizontalAlignment = HorizontalAlignment.Left;
                model.Margin = new Thickness(0, 12, 0, 0);
                select.Children.Add(model);
                stack.Children.Add(Surface(select, 16));
                return stack;
            }
            var tabs = new UniformGrid { Rows = 1, Columns = 4, Margin = new Thickness(0, 0, -8, 14) };
            for (int i = 0; i < s75Tabs.Length; i++)
            {
                int index = i;
                var label = Text(s75Tabs[i], 13, s75Tab == i ? Accent : Muted, FontWeights.SemiBold);
                var tab = Named(ButtonOf(GlyphLabel(s75Icons[i], label), () => { if (!working && s75Tab != index) { s75Tab = index; ShowPage(S75PageIndex); } }, 41), s75Tabs[i]);
                tab.Margin = new Thickness(0, 0, 8, 0); tab.Padding = new Thickness(7, 0, 7, 0);
                tab.Background = ColorsUi.Brush(s75Tab == i ? "#2C2545" : "#191B2A");
                tab.BorderBrush = ColorsUi.Brush(s75Tab == i ? "#614F8B" : "#31344A");
                tabs.Children.Add(tab);
            }
            stack.Children.Add(tabs);
            switch (s75Tab)
            {
                case 0: stack.Children.Add(S75ColorsPage()); break;
                case 1: stack.Children.Add(S75BindingsPage()); break;
                case 2: stack.Children.Add(S75MacrosPage()); break;
                case 3: stack.Children.Add(S75ScreenPage()); break;
            }
            UpdateS75Buttons();
            return stack;
        }

        private void LeaveS75Page()
        {
            StopRecording();
            if (gifTimer != null) gifTimer.Stop();
            s75WriteButtons.Clear();
        }

        private Grid AdvancedColumns(UIElement left, UIElement right, double width)
        {
            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            columns.Children.Add(left); Grid.SetColumn(right, 2); columns.Children.Add(right);
            columns.SizeChanged += delegate
            {
                double adjusted = Math.Min(width, Math.Max(265, columns.ActualWidth * .61));
                if (Math.Abs(columns.ColumnDefinitions[2].Width.Value - adjusted) > 1)
                    columns.ColumnDefinitions[2].Width = new GridLength(adjusted);
            };
            return columns;
        }

        private Border S75Board(string title, string hint)
        {
            var canvas = new Grid { Height = 358, ClipToBounds = true };
            var bg = new StudioBackdrop(); Grid.SetRowSpan(bg, 3); canvas.Children.Add(bg);
            canvas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(47) });
            canvas.RowDefinitions.Add(new RowDefinition());
            canvas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
            var heading = GlyphLabel("keyboard", Text(title, 15, Ink, FontWeights.SemiBold));
            heading.Margin = new Thickness(17, 8, 17, 0); canvas.Children.Add(heading);
            editorBoard = new KeyboardArt(true, false) { Margin = new Thickness(10, 0, 10, 0) };
            Grid.SetRow(editorBoard, 1); canvas.Children.Add(editorBoard);
            var note = Text(hint, 11.5, Muted, wrap: true); note.Margin = new Thickness(17, 0, 17, 6);
            Grid.SetRow(note, 2); canvas.Children.Add(note);
            canvas.SizeChanged += delegate
            {
                double h = Math.Min(358, Math.Max(240, canvas.ActualWidth * .42 + 66));
                if (Math.Abs(canvas.Height - h) > 1) canvas.Height = h;
            };
            return new Border { Child = canvas, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), BorderBrush = ColorsUi.Brush("#393651"), VerticalAlignment = VerticalAlignment.Top };
        }

        private Button AccentButton(string label, string icon, Action callback)
        {
            var button = Named(ButtonOf(GlyphLabel(icon, Text(label, 12.5, ColorsUi.Brush("#1A1330"), FontWeights.Bold)), callback, 40), label);
            button.Background = ColorsUi.Gradient("#C4A9FF", "#9D88F8", 0);
            button.BorderBrush = ColorsUi.Brush("#CDB8FF");
            return button;
        }

        private void FinalizeS75Card(StackPanel stack, string label, string icon, Action callback)
        {
            var button = AccentButton(label, icon, callback);
            button.Margin = new Thickness(0, 13, 0, 0);
            stack.Children.Add(button); s75WriteButtons.Add(button);
            advancedLink = Text("", 11.5, Dim, wrap: true);
            advancedLink.Margin = new Thickness(0, 8, 0, 0); stack.Children.Add(advancedLink);
            feedback = Text("", 12, Muted, wrap: true);
            feedback.Margin = new Thickness(0, 5, 0, 0); stack.Children.Add(feedback);
        }

        private void UpdateS75Buttons()
        {
            if (page != S75PageIndex || !IsS75 || advancedLink == null) return;
            bool usable = device.Backend == "hid" || (s75Tab != 3 && device.Backend == "radio");
            bool mediaReady = s75Tab != 3 || (animation != null && !loadingGif);
            foreach (Button button in s75WriteButtons) button.IsEnabled = usable && mediaReady && !working && !checking;
            advancedLink.Text = working ? "Đang truyền dữ liệu tới S75 Pro…" :
                usable ? "Sẵn sàng ghi vào S75 Pro." :
                s75Tab == 3 ? "Cắm USB-C để tải lên màn hình TFT." : "Kết nối S75 Pro bằng USB-C hoặc đầu thu 2.4 GHz.";
        }

        private async void WriteS75(S75Job[] jobs, string done, IProgress<int> progress = null)
        {
            if (working || !IsS75 || (device.Backend != "hid" && (device.Backend != "radio" || s75Tab == 3))) return;
            StopRecording();
            working = true;
            foreach (Button item in navigation) item.IsEnabled = false;
            UpdateDevice();
            SetFeedback("Đang ghi cấu hình…", false);
            try { await NativeLighting.WriteS75(jobs, progress); SetFeedback(done, false); }
            catch (Exception error) { SetFeedback(error.Message, true); }
            finally
            {
                working = false;
                foreach (Button item in navigation) item.IsEnabled = true;
                UpdateDevice(); Refresh();
            }
        }

        private FrameworkElement S75ColorsPage()
        {
            var left = S75Board("Bản đồ màu S75 Pro", "Nhấp hoặc kéo để tô. Chuột phải tắt LED của phím.");
            var settings = state.S75;
            var panel = new StackPanel();
            panel.Children.Add(Text("Cọ màu", 17, Ink, FontWeights.SemiBold));
            var colorCount = Text(settings.Colors.Count + " / 80 phím đã chỉnh", 12, Muted);
            colorCount.Margin = new Thickness(0, 7, 0, 10); panel.Children.Add(colorCount);
            var entry = Named(Entry(settings.Brush, 35, 7), "Mã màu cọ");
            entry.FontFamily = new FontFamily("Consolas");
            var preview = new Ellipse { Width = 15, Height = 15, Fill = ColorsUi.Brush(settings.Brush), Margin = new Thickness(10, 0, 3, 0) };
            var row = new DockPanel(); DockPanel.SetDock(preview, Dock.Right); row.Children.Add(preview); row.Children.Add(entry); panel.Children.Add(row);
            Action saveSoon = () => { saveTimer.Stop(); saveTimer.Start(); };
            Action redraw = () => {
                colorCount.Text = settings.Colors.Count + " / 80 phím đã chỉnh";
                editorBoard.InvalidateVisual();
                saveSoon();
            };
            entry.TextChanged += delegate
            {
                if (!Look.IsHex(entry.Text)) { entry.BorderBrush = ColorsUi.Brush("#D2778D"); return; }
                entry.BorderBrush = Line; settings.Brush = entry.Text.ToUpperInvariant();
                preview.Fill = ColorsUi.Brush(settings.Brush); saveSoon();
            };
            entry.LostKeyboardFocus += delegate { if (!Look.IsHex(entry.Text)) entry.Text = settings.Brush; };
            var palette = new UniformGrid { Rows = 1, Columns = Swatches.Length, Margin = new Thickness(0, 8, -4, 10) };
            foreach (string shade in Swatches)
            {
                var swatch = Named(ButtonOf(new Ellipse { Width = 15, Height = 15, Fill = ColorsUi.Brush(shade) }, () => entry.Text = shade, 28), "Chọn màu " + shade);
                swatch.Padding = new Thickness(0); swatch.Margin = new Thickness(0, 0, 4, 0);
                palette.Children.Add(swatch);
            }
            panel.Children.Add(palette);
            var fill = new UniformGrid { Rows = 1, Columns = 2, Margin = new Thickness(0, 0, -5, 10) };
            var all = ButtonOf("Tô tất cả", () => { foreach (var key in S75Keys.All) settings.Colors[key.Id] = settings.Brush; redraw(); }, 34);
            var clear = ButtonOf("Xóa bản màu", () => { settings.Colors.Clear(); redraw(); }, 34);
            foreach (var button in new[] { all, clear }) { button.Margin = new Thickness(0, 0, 5, 0); button.Padding = new Thickness(3, 0, 3, 0); fill.Children.Add(button); }
            panel.Children.Add(fill);
            var brightness = Text("Độ sáng  ·  " + settings.Brightness * 20 + "%", 12, Muted, FontWeights.SemiBold);
            panel.Children.Add(brightness);
            var slider = Named(new Slider { Style = (Style)Resources["LevelSlider"], Minimum = 0, Maximum = 5, Value = settings.Brightness, TickFrequency = 1, IsSnapToTickEnabled = true, Height = 26 }, "Độ sáng LED từng phím");
            slider.ValueChanged += (_, change) => { settings.Brightness = (int)change.NewValue; brightness.Text = "Độ sáng  ·  " + settings.Brightness * 20 + "%"; saveSoon(); };
            panel.Children.Add(slider);
            var help = Text("Khi ghi, toàn bộ bàn phím chuyển sang chế độ màu từng phím. Các ô chưa tô sẽ tắt.", 11.5, Dim, wrap: true);
            help.Margin = new Thickness(0, 5, 0, 0); panel.Children.Add(help);
            editorBoard.Edit(key =>
            {
                string value;
                return settings.Colors.TryGetValue(key.Id, out value) ? (Color?)ColorsUi.Color(value) : null;
            }, (key, secondary) =>
            {
                settings.Colors[key.Id] = secondary ? "#000000" : settings.Brush;
                editorBoard.SelectedEditorKey = key.Code; redraw();
            });
            FinalizeS75Card(panel, "Ghi màu lên bàn phím", "bolt", () =>
                WriteS75(new[] { S75Job.Colors(settings.Colors, settings.Brightness) }, "Đã gửi bảng màu từng phím."));
            var card = Surface(panel, 16); card.VerticalAlignment = VerticalAlignment.Top;
            return AdvancedColumns(left, card, 296);
        }

        private FrameworkElement S75BindingsPage()
        {
            var left = S75Board("Chọn phím cần gán", "Chọn phím trên hình, rồi chọn hành động và lưu vào lớp đang chỉnh.");
            var panel = new StackPanel();
            panel.Children.Add(Text("Lớp phím", 17, Ink, FontWeights.SemiBold));
            var layer = new UniformGrid { Rows = 1, Columns = 2, Margin = new Thickness(0, 9, -5, 11) };
            foreach (bool fn in new[] { false, true })
            {
                var button = ButtonOf(fn ? "Fn" : "Cơ bản", () => { if (!working) { fnLayer = fn; ShowPage(S75PageIndex); } }, 33);
                button.Margin = new Thickness(0, 0, 5, 0);
                if (fn == fnLayer) { button.Background = ColorsUi.Brush("#3E315F"); button.BorderBrush = ColorsUi.Brush("#755BAC"); }
                layer.Children.Add(button);
            }
            panel.Children.Add(layer);
            bindingEditor = new StackPanel(); panel.Children.Add(bindingEditor);
            editorBoard.SelectedEditorKey = selectedBindingKey == null ? 0 : selectedBindingKey.Code;
            editorBoard.Edit(key => Bindings.ContainsKey(key.Id) ? (Color?)ColorsUi.Color("#75E4CC") : null, (key, ignored) =>
            {
                if (key.Code == 175) { SetFeedback("Phím Fn dùng để chuyển lớp.", true); return; }
                selectedBindingKey = key; editorBoard.SelectedEditorKey = key.Code; BuildBindingEditor();
            });
            BuildBindingEditor();
            FinalizeS75Card(panel, "Ghi lớp phím", "bolt", ApplyBindings);
            var card = Surface(panel, 16); card.VerticalAlignment = VerticalAlignment.Top;
            return AdvancedColumns(left, card, 306);
        }

        private static readonly string[] mediaLabels = { "Phát / Tạm dừng", "Tắt tiếng", "Tăng âm lượng", "Giảm âm lượng", "Bài tiếp theo", "Bài trước" };
        private static readonly int[] mediaCodes = { 0xCD, 0xE2, 0xE9, 0xEA, 0xB5, 0xB6 };

        private void BuildBindingEditor()
        {
            bindingEditor.Children.Clear();
            var key = selectedBindingKey;
            if (key == null)
            {
                bindingEditor.Children.Add(Text("Chưa chọn phím.", 12.5, Muted));
                return;
            }
            S75Binding original;
            Bindings.TryGetValue(key.Id, out original);
            var current = original ?? new S75Binding { Kind = "key", Shortcut = "" };
            bindingEditor.Children.Add(Text("Phím " + key.Label, 14, Accent, FontWeights.SemiBold));
            var kinds = new[] { "key", "media", "macro", "disabled" };
            var labels = new[] { "Phím / tổ hợp", "Điều khiển media", "Chạy macro", "Vô hiệu hóa phím" };
            var editor = new StackPanel();
            Button picker = Named(ButtonOf(labels[Math.Max(0, Array.IndexOf(kinds, current.Kind))], null, 35), "Loại hành động");
            picker.Margin = new Thickness(0, 8, 0, 6);
            bindingEditor.Children.Add(picker); bindingEditor.Children.Add(editor);
            string kind = current.Kind, shortcut = current.Shortcut;
            int value = current.Value;
            Action render = () =>
            {
                editor.Children.Clear();
                if (kind == "key")
                {
                    var field = Named(Entry(shortcut ?? "", 34, 64), "Phím hoặc tổ hợp mới");
                    field.ToolTip = "Ví dụ Ctrl+C hoặc F12";
                    field.TextChanged += delegate { shortcut = field.Text; };
                    editor.Children.Add(field);
                    editor.Children.Add(Text("Ví dụ Ctrl+C, F12 hoặc Left.", 11.5, Dim));
                }
                else if (kind == "media")
                {
                    int index = Math.Max(0, Array.IndexOf(mediaCodes, value)); value = mediaCodes[index];
                    AddChoice(editor, mediaLabels, index, selected => value = mediaCodes[selected]);
                }
                else if (kind == "macro")
                {
                    var options = state.S75.Macros.ToArray();
                    if (options.Length == 0)
                    {
                        value = -1;
                        editor.Children.Add(Text("Tạo macro ở tab Macro trước.", 12, Muted, wrap: true));
                    }
                    else
                    {
                        int index = Math.Max(0, Array.FindIndex(options, item => item.Slot == value));
                        value = options[index].Slot;
                        AddChoice(editor, options.Select(item => item.Name).ToArray(), index, selected => value = options[selected].Slot);
                    }
                }
                else editor.Children.Add(Text("Phím này sẽ không gửi tín hiệu.", 12, Dim, wrap: true));
            };
            picker.Click += delegate {
                Choose(picker, labels, Array.IndexOf(kinds, kind), selected => { kind = kinds[selected]; picker.Content = labels[selected]; render(); });
            };
            render();
            var actions = new UniformGrid { Rows = 1, Columns = 2, Margin = new Thickness(0, 8, -5, 0) };
            var save = ButtonOf("Lưu gán", () =>
            {
                var binding = new S75Binding { Kind = kind, Shortcut = shortcut, Value = value };
                try { binding.Encode(); }
                catch (FormatException error) { SetFeedback(error.Message, true); return; }
                Bindings[key.Id] = binding;
                Persist(); editorBoard.InvalidateVisual(); SetFeedback("Đã lưu gán cho phím " + key.Label + ".", false);
            }, 33);
            var reset = ButtonOf("Mặc định", () =>
            {
                Bindings.Remove(key.Id); Persist(); editorBoard.InvalidateVisual(); BuildBindingEditor();
                SetFeedback("Đã đưa phím " + key.Label + " về mặc định trong bản chỉnh.", false);
            }, 33);
            foreach (var button in new[] { save, reset }) { button.Margin = new Thickness(0, 0, 5, 0); actions.Children.Add(button); }
            bindingEditor.Children.Add(actions);
        }

        private void AddChoice(StackPanel panel, string[] choices, int initial, Action<int> change)
        {
            int selected = initial;
            var option = ButtonOf(choices[initial], null, 35);
            option.Click += delegate { Choose(option, choices, selected, index => { selected = index; option.Content = choices[index]; change(index); }); };
            panel.Children.Add(option);
        }

        private void ApplyBindings()
        {
            bool usesMacro = Bindings.Values.Any(binding => binding.Kind == "macro");
            string layer = fnLayer ? "Fn" : "Cơ bản";
            string prompt = "Thao tác sẽ thay toàn bộ lớp " + layer + ". Các phím chưa gán trong KeyLuma sẽ về mặc định.";
            if (usesMacro) prompt += "\n\nKho macro cũng sẽ được thay bằng danh sách trong KeyLuma để các phím trỏ đúng macro.";
            if (MessageBox.Show(this, prompt, "Ghi lớp phím S75 Pro", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            try
            {
                var map = S75Job.Keymap(fnLayer, Bindings);
                var jobs = usesMacro ? new[] { S75Job.Macros(state.S75.Macros), map } : new[] { map };
                WriteS75(jobs, "Đã gửi lớp " + layer + " lên bàn phím.");
            }
            catch (FormatException error) { SetFeedback(error.Message, true); }
        }
    }
}



