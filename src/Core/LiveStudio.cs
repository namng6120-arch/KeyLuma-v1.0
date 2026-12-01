using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using System.Windows.Threading;
using AulaRgbStudio;
using Forms = System.Windows.Forms;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        private const int FirstLivePage = 4;
        private static readonly string[] LivePages = { "animations", "gifmaker", "audio", "perkey", "games", "lighting", "screen", "keyboards", "device" };
        private Grid liveArea;
        private TextBlock liveHeading;
        private WindowsFormsHost liveHost;
        private LivePanel live;
        private string liveSignature;
        private Forms.NotifyIcon tray;
        private System.Drawing.Icon trayIcon;
        private DispatcherTimer hotplug;
        private bool IsLivePage { get { return page >= FirstLivePage; } }
        private bool StudioBusy { get { return live != null && live.Uploading; } }

        private void InstallLiveArea()
        {
            liveArea = new Grid { Visibility = Visibility.Collapsed };
            liveArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            liveArea.RowDefinitions.Add(new RowDefinition());
            liveHeading = Text("", 28, Ink, FontWeights.Bold);
            liveHeading.Margin = new Thickness(23, 10, 15, 4);
            liveArea.Children.Add(liveHeading);
            liveHost = new WindowsFormsHost();
            Grid.SetRow(liveHost, 1); liveArea.Children.Add(liveHost);
            Grid.SetRow(liveArea, 1); Grid.SetColumn(liveArea, 1); shell.Children.Add(liveArea);
            if (service == null) return;
            hotplug = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(480) };
            hotplug.Tick += delegate { hotplug.Stop(); if (!working && !StudioBusy) Refresh(); };
            SourceInitialized += delegate {
                HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(DeviceChangeMessage);
            };
            StateChanged += delegate {
                if (WindowState == WindowState.Minimized && live != null && live.TrayEnabled)
                {
                    EnsureTray();
                    tray.Visible = true;
                    Hide();
                }
            };
        }

        private IntPtr DeviceChangeMessage(IntPtr window, int message, IntPtr change, IntPtr parameter, ref bool handled)
        {
            if (message == 0x219 && (change.ToInt64() == 7 || change.ToInt64() == 0x8000 || change.ToInt64() == 0x8004))
            {
                hotplug.Stop(); hotplug.Start();
            }
            return IntPtr.Zero;
        }

        private void EnsureTray()
        {
            if (tray != null) return;
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Mở KeyLuma", null, delegate { RestoreFromTray(); });
            menu.Items.Add("Bật / tắt LED trực tiếp", null, delegate { if (IsLivePage) live.ToggleLive(); else { RestoreFromTray(); ShowPage(FirstLivePage); live.ToggleLive(); } });
            menu.Items.Add("Thoát KeyLuma", null, delegate { if (StudioBusy) RestoreFromTray(); else Close(); });
            trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(GetType().Assembly.Location);
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "KeyLuma", ContextMenuStrip = menu };
            tray.DoubleClick += delegate { RestoreFromTray(); };
        }

        private void RestoreFromTray()
        {
            Show(); WindowState = WindowState.Normal; Activate();
            if (tray != null) tray.Visible = false;
        }

        private void OpenStudioPage()
        {
            if (live == null)
            {
                live = new LivePanel(state.Model, state.ManualModel);
                liveHost.Child = live;
                live.ConnectionChanged += ShowStudioConnection;
                live.PageChanged += id => {
                    int index = Array.IndexOf(LivePages, id);
                    if (index >= 0) { page = FirstLivePage + index; PaintNavigation(); liveHeading.Text = Pages[page]; }
                };
            }
            else live.ResumeStudio(state.Model, state.ManualModel);
            live.SelectPage(LivePages[page - FirstLivePage]);
            ShowStudioConnection();
        }

        private void ShowStudioConnection()
        {
            if (!IsLivePage) return;
            if (state.Model != live.ModelId || state.ManualModel != live.Manual)
            {
                state.Model = live.ModelId;
                state.ManualModel = live.Manual;
                modelLabel.Text = ModelName; Persist();
            }
            device = new Device { Model = live.ModelId, Detail = live.ConnectionText, Link = live.ActiveLink == ConnectionLink.Usb ? "usb" : live.ActiveLink == ConnectionLink.Dongle24G ? "2.4g" : "preview" };
            UpdateDevice();
        }

        private async Task CheckStudioConnection(int version)
        {
            var signature = await Task.Run(() => NativeLighting.Topology());
            if (version != connectionVersion || !IsLivePage || StudioBusy) return;
            bool retry = live.NeedsReconnect;
            if (liveSignature != signature || retry)
                live.SetTarget(state.Model, state.ManualModel);
            liveSignature = signature;
        }

        private void SetAutomatic()
        {
            if (working || StudioBusy) return;
            state.ManualModel = false;
            Persist();
            if (IsLivePage) live.SetTarget(state.Model, false);
            else { connectionVersion++; checking = false; Refresh(); }
        }

        private void CloseStudio()
        {
            connectionVersion++;
            if (hotplug != null) hotplug.Stop();
            if (live != null) { liveHost.Child = null; live.Dispose(); }
            if (tray != null) { tray.Visible = false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
            if (trayIcon != null) trayIcon.Dispose();
        }
    }
}
