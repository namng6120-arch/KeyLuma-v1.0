using System;
using System.Collections.Generic;
using System.Linq;

namespace AulaRgbStudio
{
    internal partial class LivePanel
    {
        internal const string AuroraId = "keyluma:aurora";
        internal event Action ConnectionChanged;
        internal event Action<string> PageChanged;
        internal bool Uploading { get; private set; }
        internal bool Manual { get { return _manualModel; } }
        internal bool NeedsReconnect { get { var item = _cbDevice.SelectedItem as DiscoveredDevice; return (_sendFailures >= 3 || ActiveLink == ConnectionLink.Simulated) && item != null && item.Link != ConnectionLink.Simulated && KeyLuma.KeyboardService.RunningWriter() == null; } }
        internal string ModelId { get { return _requestedModel; } }
        internal ConnectionLink ActiveLink { get { return _driver == null ? ConnectionLink.Simulated : _driver.Link; } }
        internal string ConnectionText { get { return _lastDriverNote; } }
        internal bool TrayEnabled { get { return _settings.MinimizeToTray; } }
        internal string PageTitle { get { return _lblPageTitle.Text; } }
        private string _requestedModel;
        private bool _manualModel, _rebuilding, _suspended;
        private string _makerModel;
        private volatile int _sendFailures;
        private readonly Dictionary<string, List<MakerFrame>> _timelines = new Dictionary<string, List<MakerFrame>>();
        private volatile MakerFrame[] _timeline = new MakerFrame[0];

        internal void SetTarget(string model, bool manual)
        {
            if (Uploading) return;
            _requestedModel = model;
            _manualModel = manual;
            ScanAndConnect(true);
        }

        private void SetMakerModel(string model)
        {
            if (_makerModel != null) _timelines[_makerModel] = new List<MakerFrame>(_makerFrames);
            _makerModel = model;
            List<MakerFrame> frames;
            if (!_timelines.TryGetValue(model, out frames)) { InitMakerFrames(); return; }
            _makerFrames.Clear();
            _makerFrames.AddRange(frames);
            _makerFrameIdx = 0;
            RefreshMakerList();
        }

        private void PublishTimeline()
        {
            _timeline = _makerFrames.Select(f => new MakerFrame(0, f.DelayMs) { Colors = (RgbColor[])f.Colors.Clone() }).ToArray();
        }

        private void ReleasePort()
        {
            IKeyboardDriver old;
            lock (_stateLock) { old = _driver; _driver = null; }
            if (old != null) old.Dispose();
        }

        internal void SuspendStudio()
        {
            if (_suspended || Uploading) return;
            _suspended = true;
            _swMakerPlay.Checked = false;
            _swLeagueActive.Checked = false;
            _swAudioActive.Checked = false;
            _swLive.Checked = false;
            _audioEngine.Stop();
            _uiTimer.Stop();
            ReleasePort();
        }

        internal void ResumeStudio(string model, bool manual)
        {
            if (!_suspended) return;
            _suspended = false;
            SetTarget(model, manual);
            _uiTimer.Start();
        }

        internal void ToggleLive() { if (!_suspended && !Uploading) _swLive.Checked = !_swLive.Checked; }

        private static LumenButton SelectorButton(System.Windows.Forms.ComboBox box, string name, int width)
        {
            var button = new LumenButton { Size = new System.Drawing.Size(width, 30), AccessibleName = name, Style = LumenButtonStyle.Outline };
            Action update = delegate {
                var device = box.SelectedItem as DiscoveredDevice;
                string value = device == null ? Convert.ToString(box.SelectedItem) : device.Model.Name + (device.Link == ConnectionLink.Simulated ? "" : device.Link == ConnectionLink.Usb ? " · USB-C" : " · 2.4G");
                button.Text = (String.IsNullOrEmpty(value) ? name : value) + "  ▾";
                button.AccessibleDescription = value; button.Invalidate();
            };
            box.SelectedIndexChanged += delegate { update(); };
            update();
            button.Click += delegate {
                var menu = new System.Windows.Forms.ContextMenuStrip { ShowImageMargin = false, BackColor = LumenTheme.Card, ForeColor = LumenTheme.Foreground };
                for (int i = 0; i < box.Items.Count; i++)
                {
                    int choice = i;
                    var item = new System.Windows.Forms.ToolStripMenuItem(box.Items[i].ToString()) { Checked = box.SelectedIndex == i, ForeColor = LumenTheme.Foreground };
                    item.Click += delegate { box.SelectedIndex = choice; };
                    menu.Items.Add(item);
                }
                menu.Closed += delegate { menu.Dispose(); };
                menu.Show(button, new System.Drawing.Point(0, button.Height));
            };
            button.Disposed += delegate { box.Dispose(); };
            return button;
        }

        private bool HardwareAction(Func<bool> action)
        {
            if (_driver == null || _driver.Link == ConnectionLink.Simulated || Uploading) return false;
            try { return action(); }
            catch (System.IO.IOException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
            catch (ObjectDisposedException) { return false; }
        }
    }
}
