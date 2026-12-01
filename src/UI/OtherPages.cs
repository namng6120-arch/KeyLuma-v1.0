using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        private FrameworkElement ProfilesPage()
        {
            var column = new StackPanel();
            var editor = new StackPanel();
            editor.Children.Add(Text("Lưu cấu hình đang chỉnh", 17, Ink, FontWeights.SemiBold));
            string summary = LightEffect.Find(Draft.EffectId).Name + "  ·  " + Draft.Hex + "  ·  Độ sáng " + Draft.Brightness + "/5";
            var info = Text(summary, 12.5, Muted);
            info.Margin = new Thickness(0, 5, 0, 12); editor.Children.Add(info);
            var row = new DockPanel();
            var save = Named(ButtonOf(Text("Lưu hồ sơ", 12.5, Ink, FontWeights.Bold), SaveProfile, 36), "Lưu hồ sơ mới");
            save.Background = ColorsUi.Brush("#5B439E"); save.BorderBrush = ColorsUi.Brush("#8268C3");
            save.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(save, Dock.Right); row.Children.Add(save);
            profileName = Named(Entry("", 36, 36), "Tên hồ sơ");
            profileName.ToolTip = "Tên hồ sơ, tối đa 36 ký tự";
            profileName.KeyDown += (_, key) => { if (key.Key == Key.Enter) { key.Handled = true; SaveProfile(); } };
            row.Children.Add(profileName); editor.Children.Add(row);
            feedback = Text("Nhập tên cho hồ sơ mới.", 12, Muted, wrap: true);
            feedback.Margin = new Thickness(0, 9, 0, 0); editor.Children.Add(feedback);
            column.Children.Add(Surface(editor, 16));
            var header = Text("Hồ sơ của bạn", 17, Ink, FontWeights.SemiBold);
            header.Margin = new Thickness(0, 19, 0, 10); column.Children.Add(header);
            if (state.Profiles.Count == 0)
                column.Children.Add(Surface(Text("Hồ sơ đã lưu sẽ xuất hiện ở đây.", 13, Muted), 14));
            foreach (Look profile in state.Profiles)
            {
                var line = new DockPanel();
                var remove = Named(ButtonOf(IconDrawing("trash", 16, Muted), () =>
                {
                    if (MessageBox.Show(this, "Xóa hồ sơ “" + profile.Name + "”?", "KeyLuma", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    int position = state.Profiles.IndexOf(profile);
                    state.Profiles.RemoveAt(position);
                    if (Persist()) ShowPage(1);
                    else state.Profiles.Insert(position, profile);
                }, 33), "Xóa hồ sơ " + profile.Name);
                remove.ToolTip = "Xóa hồ sơ " + profile.Name;
                remove.Padding = new Thickness(9, 0, 9, 0); remove.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(remove, Dock.Right); line.Children.Add(remove);
                var load = Named(ButtonOf(Text("Nạp", 12.5, Ink, FontWeights.SemiBold), () => { ShowPage(0); LoadLook(profile); }, 33), "Nạp " + profile.Name);
                DockPanel.SetDock(load, Dock.Right); line.Children.Add(load);
                var tile = new Border { Background = PaletteGraphic(profile), CornerRadius = new CornerRadius(6), Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0) };
                line.Children.Add(tile);
                var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                details.Children.Add(Text(profile.Name, 13.5, Ink, FontWeights.SemiBold));
                details.Children.Add(Text(LightEffect.Find(profile.EffectId).Name + "  ·  " + profile.Hex, 11.5, Dim));
                line.Children.Add(details);
                var card = Surface(line, 10); card.Margin = new Thickness(0, 0, 0, 7); column.Children.Add(card);
            }
            return column;
        }

        private void SaveProfile()
        {
            string name = profileName.Text.Trim();
            if (name.Length == 0) { SetFeedback("Nhập tên hồ sơ trước khi lưu.", true); return; }
            if (state.Profiles.Any(item => item.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
            {
                SetFeedback("Bạn đã có hồ sơ tên này. Chọn một tên khác.", true); return;
            }
            if (state.Profiles.Count >= 50) { SetFeedback("Danh sách đã đủ 50 hồ sơ. Xóa một hồ sơ để lưu thêm.", true); return; }
            var copy = Draft.Copy(); copy.Name = name;
            state.Profiles.Insert(0, copy);
            if (!Persist()) { state.Profiles.Remove(copy); return; }
            ShowPage(1); SetFeedback("Đã lưu hồ sơ “" + name + "”.", false);
        }

        private FrameworkElement TestPage()
        {
            var column = new StackPanel();
            column.Children.Add(Hero(true));
            var bar = new DockPanel { Margin = new Thickness(0, 13, 0, 0) };
            var reset = Named(ButtonOf(GlyphLabel("refresh", Text("Xóa kết quả", 12.5, Ink, FontWeights.SemiBold)), () =>
            {
                board.Reset(); UpdateTestStats(null); testFocus.Focus();
            }, 37), "Xóa kết quả");
            reset.Margin = new Thickness(0, 9, 9, 9); DockPanel.SetDock(reset, Dock.Left); bar.Children.Add(reset);
            testFocus = Named(ButtonOf(Text("Bắt đầu kiểm tra", 12.5, Ink, FontWeights.SemiBold), StartTest, 37), "Bắt đầu kiểm tra");
            testFocus.Background = ColorsUi.Brush("#4F3A87"); testFocus.BorderBrush = ColorsUi.Brush("#745BB6");
            testFocus.Margin = new Thickness(0, 9, 0, 9);
            testFocus.LostKeyboardFocus += delegate { if (testing) StopTest(); };
            DockPanel.SetDock(testFocus, Dock.Left); bar.Children.Add(testFocus);
            var note = Text("Fn và núm xoay tùy thuộc tín hiệu bàn phím gửi cho Windows.", 12, Dim, wrap: true);
            note.Margin = new Thickness(12, 0, 0, 0); bar.Children.Add(note);
            column.Children.Add(bar);
            return column;
        }

        private void StartTest()
        {
            testing = true;
            testFocus.Content = Text("Đang nhận phím", 12.5, Green, FontWeights.SemiBold);
            testFocus.Focus();
        }

        private void StopTest()
        {
            testing = false;
            if (board != null) board.Release();
            if (testFocus != null) testFocus.Content = Text("Bắt đầu kiểm tra", 12.5, Ink, FontWeights.SemiBold);
        }

        private void TestKey(KeyEventArgs args, bool down)
        {
            if (!testing || page != 2 || board == null || !IsActive || !testFocus.IsKeyboardFocused) return;
            Key key = args.Key == Key.System ? args.SystemKey : args.Key;
            string label = board.SetPressed(key, down);
            if (label == null) return;
            if (down) UpdateTestStats(label);
            args.Handled = true;
        }

        private void UpdateTestStats(string label)
        {
            testerCount.Text = board.PressCount + " / " + board.TotalKeys + " phím đã nhận";
            testerLast.Text = "Phím gần nhất  ·  " + (label ?? "—");
        }

        private void SelectModel(int choice)
        {
            string model = KeyboardModelInfo.All[choice].Id;
            if (working || StudioBusy) return;
            if (IsLivePage) { live.SetTarget(model, true); return; }
            state.ManualModel = true;
            if (state.Model == model) { Persist(); Refresh(); return; }
            state.Model = model;
            status = "";
            device = new Device { Link = "checking", Detail = "Đang kiểm tra kết nối…" };
            modelLabel.Text = ModelName;
            ShowPage(page);
            Persist();
            Refresh();
        }

        private async void Refresh()
        {
            if (service == null || working || StudioBusy || (checking && device.Link != "checking")) return;
            int version = ++connectionVersion;
            checking = true;
            UpdateDevice();
            Device found;
            try
            {
                if (IsLivePage)
                {
                    try { await CheckStudioConnection(version); }
                    finally { if (version == connectionVersion) { checking = false; UpdateDevice(); } }
                    return;
                }
                found = await service.Check(state.Model, !state.ManualModel);
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is Win32Exception || error is InvalidOperationException)) throw;
                found = new Device { Link = "offline", Detail = "Kiểm tra kết nối thất bại. " + error.Message };
            }
            if (version != connectionVersion) return;
            checking = false;
            device = found;
            if (!string.IsNullOrEmpty(found.Model) && state.Model != found.Model)
            {
                state.Model = found.Model; modelLabel.Text = ModelName; status = ""; Persist(); ShowPage(page);
            }
            UpdateDevice();
        }

        private async void Apply()
        {
            if (service == null || working || !device.CanApply) return;
            working = true;
            status = "";
            Look value = Draft.Copy();
            UpdateDevice();
            try { status = await service.Apply(state.Model, value); statusError = false; }
            catch (Exception error)
            {
                if (!(error is IOException || error is Win32Exception || error is InvalidOperationException)) throw;
                status = error.Message; statusError = true;
            }
            finally { working = false; UpdateDevice(); Refresh(); }
        }

        private void UpdateDevice()
        {
            string label;
            switch (device.Link)
            {
                case "usb": label = "USB-C"; break;
                case "2.4g": label = "Đầu thu 2.4 GHz"; break;
                case "bluetooth": label = "Bluetooth"; break;
                case "usb-pending": label = "Phát hiện USB"; break;
                case "preview": label = "Xem trước"; break;
                case "receiver": label = "Phát hiện đầu thu"; break;
                case "checking": label = "Đang kiểm tra"; break;
                default: label = "Chưa kết nối"; break;
            }
            sidebarDot.Fill = device.CanApply || IsLivePage && (device.Link == "usb" || device.Link == "2.4g") ? Green : device.Link == "offline" || device.Link == "checking" ? Dim : ColorsUi.Brush("#F2CB82");
            deviceLabel.Text = label;
            sidebarHint.Text = device.Detail;
            refresh.IsEnabled = !checking && !working && !StudioBusy;
            modelPicker.IsEnabled = !working && !StudioBusy;
            UpdateS75Buttons();
            if (apply == null) return;
            apply.IsEnabled = device.CanApply && !working;
            if (working) { feedback.Text = "Đang gửi cấu hình RGB…"; feedback.Foreground = Muted; }
            else if (status.Length > 0) { feedback.Text = status; feedback.Foreground = statusError ? ColorsUi.Brush("#FFA6B3") : Green; }
            else
            {
                feedback.Text = device.CanApply ? "Ghi hiệu ứng hiện tại vào bàn phím." : Model.Id == "s75pro" ? "Cần kết nối USB-C hoặc 2.4 GHz." : "Cần kết nối USB-C.";
                feedback.Foreground = Muted;
            }
        }

        private void SetFeedback(string message, bool error)
        {
            if (page == 0) { status = message; statusError = error; }
            if (feedback == null) return;
            feedback.Text = message;
            feedback.Foreground = error ? ColorsUi.Brush("#FFA6B3") : Green;
        }

        private bool Persist()
        {
            try { state.Save(statePath); return true; }
            catch (IOException) { SetFeedback("Không lưu được hồ sơ trên máy này.", true); return false; }
            catch (UnauthorizedAccessException) { SetFeedback("Không có quyền lưu hồ sơ trên máy này.", true); return false; }
        }
    }
}





