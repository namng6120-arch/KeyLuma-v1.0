using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        private void Choose(Button owner, string[] choices, int current, Action<int> choose)
        {
            var menu = new ContextMenu {
                PlacementTarget = owner, Placement = PlacementMode.Bottom, MinWidth = Math.Max(170, owner.ActualWidth),
                Background = Panel, BorderBrush = Line, Foreground = Ink, FontFamily = FontFamily, FontSize = 13, MaxHeight = 490
            };
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                var item = new MenuItem { Header = choices[i], IsCheckable = true, IsChecked = current == i, Foreground = current == i ? Accent : Ink };
                item.Click += delegate { choose(index); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private TextBox Entry(string initial, double height, int max)
        {
            return new TextBox { Text = initial, Height = height, FontSize = 13, MaxLength = max, Style = (Style)Resources["Editor"] };
        }

        private Button ButtonOf(object content, Action handler, double height)
        {
            var button = new Button { Content = content, Height = height, Style = (Style)Resources["BaseButton"], VerticalContentAlignment = VerticalAlignment.Center };
            if (handler != null) button.Click += delegate { handler(); };
            return button;
        }

        private static T Named<T>(T control, string name) where T : DependencyObject
        {
            AutomationProperties.SetName(control, name); return control;
        }

        private static Border Surface(UIElement child, double padding, string background = "#191B2A")
        {
            return new Border { Child = child, Padding = new Thickness(padding), BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13), Background = ColorsUi.Brush(background) };
        }

        private static TextBlock Text(string value, double size, Brush brush, FontWeight? weight = null, bool wrap = false)
        {
            return new TextBlock {
                Text = value, FontSize = size, Foreground = brush, FontWeight = weight ?? FontWeights.Normal,
                FontFamily = new FontFamily("Segoe UI"), VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
            };
        }

        private static FrameworkElement GlyphLabel(string glyph, TextBlock label, string tail = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var icon = IconDrawing(glyph, 16, label.Foreground);
            icon.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(icon);
            row.Children.Add(label);
            if (tail != null)
            {
                var last = IconDrawing(tail, 13, Dim);
                last.Margin = new Thickness(7, 0, 0, 0); row.Children.Add(last);
            }
            return row;
        }

        private static Border IconTile(string glyph, double size, string background, string foreground)
        {
            return new Border { Width = size, Height = size, Child = IconDrawing(glyph, size * .54, ColorsUi.Brush(foreground)), CornerRadius = new CornerRadius(8), Background = ColorsUi.Brush(background) };
        }

        private static FrameworkElement IconDrawing(string type, double size, Brush brush)
        {
            string data;
            switch (type)
            {
                case "logo": data = "M3,15 L8,7 L12,13 L16,7 L21,15 M3,19 H21"; break;
                case "light": data = "M12,2 V5 M12,19 V22 M2,12 H5 M19,12 H22 M5,5 L7,7 M17,17 L19,19 M5,19 L7,17 M17,7 L19,5 M12,7 A5,5 0 1 1 11.99,7"; break;
                case "layers": data = "M12,3 L22,8 L12,13 L2,8 Z M2,12 L12,17 L22,12 M2,16 L12,21 L22,16"; break;
                case "keyboard": data = "M2,5 H22 V19 H2 Z M6,9 H7 M11,9 H12 M16,9 H17 M6,13 H7 M11,13 H12 M16,13 H17 M8,16 H16"; break;
                case "apps": data = "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z"; break;
                case "sliders": data = "M3,6 H9 M13,6 H21 M3,12 H15 M19,12 H21 M3,18 H6 M10,18 H21 M11,4 V8 M17,10 V14 M8,16 V20"; break;
                case "eye": data = "M2,12 Q12,1 22,12 Q12,23 2,12 Z M12,9 A3,3 0 1 1 11.99,9"; break;
                case "pause": data = "M8,5 V19 M16,5 V19"; break;
                case "play": data = "M8,4 L19,12 L8,20 Z"; break;
                case "refresh": data = "M20,5 V10 H15 M20,10 A8,8 0 1 0 19,17"; break;
                case "down": data = "M6,9 L12,15 L18,9"; break;
                case "save": data = "M4,3 H17 L21,7 V21 H3 V3 Z M7,3 V9 H16 V3 M7,21 V14 H17 V21"; break;
                case "bolt": data = "M13,2 L4,13 H11 L10,22 L20,10 H13 Z"; break;
                case "audio": data = "M3,10 V14 M7,6 V18 M12,2 V22 M17,7 V17 M21,10 V14"; break;
                case "trash": data = "M4,7 H20 M9,6 V3 H15 V6 M6,7 L7,21 H17 L18,7 M10,11 V17 M14,11 V17"; break;
                case "external": data = "M14,4 H20 V10 M20,4 L10,14 M10,5 H4 V20 H19 V14"; break;
                case "screen": data = "M3,4 H21 V17 H3 Z M8,21 H16 M12,17 V21"; break;
                case "min": data = "M5,12 H19"; break;
                case "max": data = "M5,5 H19 V19 H5 Z"; break;
                case "close": data = "M5,5 L19,19 M19,5 L5,19"; break;
                default: data = "M4,6 H20 V18 H4 Z"; break;
            }
            return new System.Windows.Shapes.Path {
                Width = size, Height = size, Stretch = Stretch.Uniform, Data = Geometry.Parse(data), Stroke = brush, StrokeThickness = 1.45,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }

#if KEYLUMA_QA
        internal void ExportPreview(string path, int target, int width, int height, bool connected)
        {
            if (target == 13)
            {
                ShowPage(FirstLivePage);
                shell.Measure(new Size(width, height)); shell.Arrange(new Rect(0, 0, width, height)); shell.UpdateLayout();
                live.LoadPreview(AulaRgbStudio.LivePanel.AuroraId);
                var origin = liveHost.TranslatePoint(new Point(), shell);
                int w = (int)liveHost.ActualWidth, h = (int)liveHost.ActualHeight;
                live.Size = new System.Drawing.Size(w, h); live.CreateControl(); live.PerformLayout();
                var scene = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                scene.Render(shell);
                using (var control = new System.Drawing.Bitmap(w, h))
                using (var shellImage = new MemoryStream())
                {
                    live.DrawToBitmap(control, new System.Drawing.Rectangle(0, 0, w, h));
                    var layout = new PngBitmapEncoder(); layout.Frames.Add(BitmapFrame.Create(scene)); layout.Save(shellImage); shellImage.Position = 0;
                    using (var screenshot = new System.Drawing.Bitmap(shellImage))
                    using (var graphic = System.Drawing.Graphics.FromImage(screenshot))
                    {
                        graphic.DrawImageUnscaled(control, (int)origin.X, (int)origin.Y);
                        screenshot.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                CloseStudio();
                return;
            }
            device = connected
                ? new Device { Link = "usb", Backend = "hid", Detail = "Đã kết nối trực tiếp qua USB." }
                : new Device { Link = "bluetooth", Detail = "Cắm USB-C hoặc dùng đầu thu 2.4 GHz để ghi đèn." };
            if (target >= 7)
            {
                state.Model = KeyboardModelInfo.All[target - 5].Id;
                modelLabel.Text = ModelName;
                target = 0;
            }
            if (target >= 3)
            {
                s75Tab = target - 3;
                if (s75Tab == 0)
                {
                    foreach (var key in S75Keys.All)
                        state.S75.Colors[key.Id] = "#382B65";
                    foreach (int code in new[] { 26, 4, 22, 7, 79, 80, 81, 82 }) state.S75.Colors[code.ToString()] = "#43DED1";
                    foreach (int code in new[] { 41, 40, 44, 76 }) state.S75.Colors[code.ToString()] = "#F681B7";
                    foreach (var key in S75Keys.All.Where(key => key.Code >= 58 && key.Code <= 69)) state.S75.Colors[key.Id] = "#81A8FF";
                }
                if (s75Tab == 1)
                {
                    selectedBindingKey = S75Keys.Find(9);
                    state.S75.Base["9"] = new S75Binding { Kind = "key", Shortcut = "Ctrl+F" };
                }
                if (s75Tab == 2)
                {
                    macroSlot = 0;
                    state.S75.Macros.Add(new S75Macro { Slot = 0, Name = "Dán có độ trễ", Script = "Ctrl+C\r\nwait 150\r\nCtrl+V" });
                }
                if (s75Tab == 3)
                {
                    gifPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), "tft-check.gif");
                    if (File.Exists(gifPath)) animation = S75Animation.Load(gifPath, true);
                }
                ShowPage(S75PageIndex);
            }
            else ShowPage(target);
            if (target == 0) board.Show(Draft, 1.25);
            if (target == 2)
            {
                foreach (Key key in new[] { Key.W, Key.A, Key.S, Key.D, Key.Space }) board.SetPressed(key, true);
                board.Release(); board.SetPressed(Key.D, true); UpdateTestStats("D");
            }
            shell.Measure(new Size(width, height));
            shell.Arrange(new Rect(0, 0, width, height));
            shell.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(shell);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(path)) encoder.Save(file);
        }
#endif
    }
}


