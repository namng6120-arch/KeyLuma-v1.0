using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        private static readonly string[] Swatches = { "#A78BFA", "#7AA7FF", "#43DED1", "#7EEB96", "#FFDB7E", "#FF946D", "#F681B7", "#F4F2FF" };
        private readonly List<Button> presetButtons = new List<Button>();
        private readonly List<Button> swatchButtons = new List<Button>();
        private TextBlock effectHelp, effectLabel, brightnessValue, speedValue;
        private Slider brightnessSlider, speedSlider;
        private TextBox hex;
        private StackPanel colorArea;
        private bool updating;

        private Grid LightingPage()
        {
            presetButtons.Clear(); swatchButtons.Clear();
            var area = new Grid();
            area.ColumnDefinitions.Add(new ColumnDefinition());
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(17) });
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(293) });
            var left = new StackPanel();
            left.Children.Add(Hero(false));
            left.Children.Add(PresetsPanel());
            area.Children.Add(left);
            var settings = LightingSettings();
            Grid.SetColumn(settings, 2); area.Children.Add(settings);
            UpdateDraftControls();
            return area;
        }

        private FrameworkElement PresetsPanel()
        {
            var column = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            var title = Text("Mẫu có sẵn", 17, Ink, FontWeights.SemiBold);
            title.Margin = new Thickness(0, 0, 0, 10); column.Children.Add(title);
            var grid = new UniformGrid { Rows = 1, Columns = Look.Presets.Length, Margin = new Thickness(0, 0, -8, 0) };
            foreach (Look palette in Look.Presets)
            {
                var card = new StackPanel();
                card.Children.Add(new Border { Background = PaletteGraphic(palette), Height = 28, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 0, 7) });
                var label = Text(palette.Name, 11.8, Ink, FontWeights.SemiBold);
                label.TextTrimming = TextTrimming.CharacterEllipsis; card.Children.Add(label);
                var button = Named(ButtonOf(card, () => LoadLook(palette), 70), palette.Name);
                button.Padding = new Thickness(8, 6, 8, 6); button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.Margin = new Thickness(0, 0, 8, 0);
                grid.Children.Add(button); presetButtons.Add(button);
            }
            column.Children.Add(grid);
            return column;
        }

        private static Brush PaletteGraphic(Look palette)
        {
            if (palette.EffectId != "spectrum")
                return new LinearGradientBrush(ColorsUi.Mix(palette.Color, ColorsUi.Color("#22193E"), .70), palette.Color, 0);
            var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            rainbow.GradientStops.Add(new GradientStop(ColorsUi.Color("#6E47C9"), 0));
            rainbow.GradientStops.Add(new GradientStop(ColorsUi.Color("#789BFF"), .34));
            rainbow.GradientStops.Add(new GradientStop(ColorsUi.Color("#63DED2"), .70));
            rainbow.GradientStops.Add(new GradientStop(ColorsUi.Color("#A0F2B8"), 1));
            return rainbow;
        }

        private Border LightingSettings()
        {
            var column = new StackPanel();
            var heading = GlyphLabel("sliders", Text("Điều chỉnh đèn", 17, Ink, FontWeights.Bold));
            heading.Margin = new Thickness(0, 0, 0, 19); column.Children.Add(heading);
            column.Children.Add(Text("Hiệu ứng", 12, Muted, FontWeights.SemiBold));
            effectLabel = Text("", 13, Ink, FontWeights.SemiBold);
            var effectRow = new DockPanel();
            var chevron = IconDrawing("down", 15, Dim);
            DockPanel.SetDock(chevron, Dock.Right); effectRow.Children.Add(chevron); effectRow.Children.Add(effectLabel);
            Button effectPicker = Named(ButtonOf(effectRow, null, 40), "Hiệu ứng RGB");
            effectPicker.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            effectPicker.Margin = new Thickness(0, 6, 0, 5);
            effectPicker.Click += delegate
            {
                Choose(effectPicker, LightEffect.All.Select(a => a.Name).ToArray(), Array.IndexOf(LightEffect.All, LightEffect.Find(Draft.EffectId)), selected =>
                {
                    Draft.EffectId = LightEffect.All[selected].Id;
                    DraftChanged(true);
                });
            };
            column.Children.Add(effectPicker);
            effectHelp = Text("", 11.5, Dim, wrap: true);
            effectHelp.MinHeight = 17; effectHelp.Margin = new Thickness(0, 0, 0, 15); column.Children.Add(effectHelp);
            colorArea = new StackPanel();
            var colorTitle = Text("Màu đèn", 12, Muted, FontWeights.SemiBold);
            colorTitle.Margin = new Thickness(0, 0, 0, 7); colorArea.Children.Add(colorTitle);
            var swatches = new UniformGrid { Rows = 1, Columns = Swatches.Length, Margin = new Thickness(0, 0, -4, 6) };
            foreach (string shade in Swatches)
            {
                var dot = new Ellipse { Width = 16, Height = 16, Fill = ColorsUi.Brush(shade) };
                Button swatch = Named(ButtonOf(dot, () => { Draft.Hex = shade; DraftChanged(true); }, 29), "Chọn màu " + shade);
                swatch.Padding = new Thickness(0); swatch.Margin = new Thickness(0, 0, 4, 0);
                swatch.ToolTip = shade;
                swatches.Children.Add(swatch); swatchButtons.Add(swatch);
            }
            colorArea.Children.Add(swatches);
            hex = Named(Entry("", 34, 7), "Mã màu hex");
            hex.FontFamily = new FontFamily("Consolas");
            hex.TextChanged += delegate
            {
                if (updating) return;
                string value = hex.Text.ToUpperInvariant();
                if (!Look.IsHex(value)) { hex.BorderBrush = ColorsUi.Brush("#D2778D"); return; }
                hex.BorderBrush = Line;
                Draft.Hex = value; DraftChanged(false);
            };
            hex.LostKeyboardFocus += delegate { if (page == 0 && !Look.IsHex(hex.Text)) UpdateDraftControls(); };
            colorArea.Children.Add(hex); column.Children.Add(colorArea);
            column.Children.Add(BuildLevel("Độ sáng", true, out brightnessSlider, out brightnessValue));
            column.Children.Add(BuildLevel("Tốc độ", false, out speedSlider, out speedValue));
            column.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 11, 0, 14) });
            apply = Named(ButtonOf(GlyphLabel("bolt", Text("Áp dụng lên bàn phím", 13, ColorsUi.Brush("#1A1330"), FontWeights.Bold)), Apply, 42), "Áp dụng lên bàn phím");
            apply.Background = ColorsUi.Gradient("#C4A9FF", "#9D88F8", 0);
            apply.BorderBrush = ColorsUi.Brush("#D5C2FF"); column.Children.Add(apply);
            feedback = Text("", 11.5, Muted, wrap: true);
            feedback.Margin = new Thickness(0, 9, 0, 0); feedback.LineHeight = 16; column.Children.Add(feedback);
            var panel = Surface(column, 17);
            panel.VerticalAlignment = VerticalAlignment.Top;
            return panel;
        }

        private FrameworkElement BuildLevel(string label, bool brightness, out Slider field, out TextBlock reading)
        {
            var group = new StackPanel { Margin = new Thickness(0, 11, 0, 0) };
            var row = new DockPanel();
            reading = Text("", 11.5, Accent, FontWeights.SemiBold);
            DockPanel.SetDock(reading, Dock.Right); row.Children.Add(reading);
            row.Children.Add(Text(label, 12, Muted, FontWeights.SemiBold)); group.Children.Add(row);
            field = Named(new Slider { Style = (Style)Resources["LevelSlider"], Minimum = 0, Maximum = 5, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 1, Height = 23 }, label);
            field.ValueChanged += (_, change) =>
            {
                if (updating) return;
                if (brightness) Draft.Brightness = (int)change.NewValue;
                else Draft.Speed = (int)change.NewValue;
                DraftChanged(false);
            };
            group.Children.Add(field);
            return group;
        }

        private void LoadLook(Look selected) { Draft = selected.Copy(); DraftChanged(true); }

        private void DraftChanged(bool full)
        {
            status = "";
            statusError = false;
            if (full) UpdateDraftControls();
            else UpdateLookLabels();
            saveTimer.Stop(); saveTimer.Start();
        }

        private void UpdateDraftControls()
        {
            if (effectLabel == null || page != 0) return;
            updating = true;
            LightEffect effect = LightEffect.Find(Draft.EffectId);
            effectLabel.Text = effect.Name; effectHelp.Text = effect.Description;
            brightnessSlider.Value = Draft.Brightness; speedSlider.Value = Draft.Speed;
            speedSlider.IsEnabled = effect.HasSpeed;
            brightnessSlider.IsEnabled = effect.Id != "off";
            colorArea.IsEnabled = effect.HasColor; colorArea.Opacity = effect.HasColor ? 1 : .53;
            hex.Text = Draft.Hex; hex.BorderBrush = Line;
            updating = false;
            UpdateLookLabels();
        }

        private void UpdateLookLabels()
        {
            brightnessValue.Text = Draft.Brightness * 20 + "%";
            speedValue.Text = Draft.Speed + "/5";
            for (int i = 0; i < presetButtons.Count; i++)
            {
                bool active = Draft.Matches(Look.Presets[i]);
                presetButtons[i].Background = active ? ColorsUi.Brush("#2B2442") : Panel;
                presetButtons[i].BorderBrush = active ? ColorsUi.Brush("#765AA8") : Line;
            }
            for (int i = 0; i < swatchButtons.Count; i++)
            {
                bool selected = Swatches[i] == Draft.Hex;
                swatchButtons[i].Background = ColorsUi.Brush(selected ? "#554571" : "#222538");
                swatchButtons[i].BorderBrush = ColorsUi.Brush(selected ? "#B79CFF" : "#303348");
            }
            RenderPreview(); UpdateDevice();
        }

        private void RenderPreview() { if (board != null) board.Show(Draft, playing ? clock.Elapsed.TotalSeconds : pausedAt); }
    }
}

