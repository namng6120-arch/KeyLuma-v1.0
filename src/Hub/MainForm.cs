using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AulaRgbStudio
{
    public enum StreamPipelineMode
    {
        AnimationsAndGif,
        AudioReactive,
        LeagueOfLegends,
        GifMakerPreview
    }

    public class MakerFrame
    {
        public RgbColor[] Colors;
        public int DelayMs;
        public MakerFrame(int keyCount, int delayMs = 120)
        {
            Colors = new RgbColor[keyCount];
            DelayMs = delayMs;
        }
    }

    internal partial class LivePanel : UserControl
    {
        private AppSettings _settings;
        private readonly RenderSettings _render = new RenderSettings();
        private readonly AudioSettings _audioCfg = new AudioSettings();
        private readonly Dictionary<int, KeyOverride> _keyOverrides = new Dictionary<int, KeyOverride>();
        private readonly object _stateLock = new object();

        private readonly WasapiLoopbackEngine _audioEngine = new WasapiLoopbackEngine();
        private readonly LeagueGameEngine _leagueEngine = new LeagueGameEngine();

        private List<HidDeviceInfo> _rawHids = new List<HidDeviceInfo>();
        private List<DiscoveredDevice> _devices = new List<DiscoveredDevice>();
        private IKeyboardDriver _driver;
        private KeyboardModel _activeModel;
        private LoadedAnimation _loadedGif;

        // Streaming state
        private volatile bool _isStreaming = false;
        private volatile StreamPipelineMode _streamMode = StreamPipelineMode.AnimationsAndGif;
        private volatile bool _closing = false;
        private volatile int _forcedFrame = -1;
        private Thread _streamThread;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _pausedElapsedMs = 0;
        private RgbColor[] _previewBuffer = new RgbColor[0];
        private RgbColor[] _hwBuffer = new RgbColor[0];
        private volatile int _currentGifFrameIndex = 0;
        private volatile float _actualHwFps = 0f;
        private string _lastDriverNote = "";

        // Navigation & Header

        private readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();
        private string _activePageId = "animations";

        private Label _lblPageTitle;
        private Label _lblPageDesc;
        private ComboBox _cbConnPref;
        private ComboBox _cbDevice;
        private Label _lblConnPill;
        private LumenSwitch _swLive;
        private Label _lblSidebarStatus;
        private Panel _pageHost;

        // Hero Keyboard Card
        private KeyboardCanvas _kbCanvas;
        private PictureBox _pbMiniPreview;
        private Label _lblMiniInfo;
        private LumenSlider _slScrub;
        private Label _lblStreamFps;

        // Page: Keyboards Gallery
        private readonly List<LumenModelCard> _modelCards = new List<LumenModelCard>();
        private Label _lblSelectedModelSpecs;

        // Page: Animations & GIF
        private readonly List<LumenEffectCard> _effectCards = new List<LumenEffectCard>();
        private ListBox _lstGifs;
        private readonly List<string> _gifPaths = new List<string>();
        private FlowLayoutPanel _pnlColorChips;
        private LumenButton[] _dirButtons, _fitButtons, _loopButtons;
        private LumenSwitch _swFlipX, _swFlipY, _swSmooth;
        private LumenButton _btnRotate;
        private LumenSlider _slSpeed, _slFps, _slBright, _slSat, _slGamma, _slHue, _slBlack, _slZoom, _slPanX, _slPanY;

        // Page: GIF Maker (Tạo GIF LED)
        private readonly List<MakerFrame> _makerFrames = new List<MakerFrame>();
        private int _makerFrameIdx = 0;
        private ListBox _lstMakerFrames;
        private Panel _pnlMakerBrush;
        private RgbColor _makerBrushColor = new RgbColor(0, 230, 255);
        private LumenSlider _slMakerDelay, _slBakeSec, _slBakeFps;
        private LumenSwitch _swMakerPlay, _swTextRainbow;
        private TextBox _txtGifName, _txtScrollText;
        private Panel _pnlTextCol, _pnlTextBg;
        private RgbColor _scrollTextColor = new RgbColor(0, 235, 255);
        private RgbColor _scrollBgColor = new RgbColor(0, 0, 0);
        private int _makerPlayCursor = 0;
        private long _makerLastStepMs = 0;

        // Page: Audio Reactive
        private LumenSwitch _swAudioActive, _swAudioColorful;
        private Label _lblAudioStatus;
        private AudioMeterControl _audioMeter;
        private LumenButton[] _audioModeButtons;
        private LumenSlider _slAudioGain, _slAudioSmooth, _slAudioBright;
        private FlowLayoutPanel _pnlAudioColorChips;

        // Page: Per-Key & Mask
        private LumenButton _btnBrushStatic, _btnBrushOff, _btnBrushAnim;
        private KeyMaskMode _activeBrushMode = KeyMaskMode.StaticColor;
        private Panel _pnlBrushSwatch;
        private RgbColor _brushColor = new RgbColor(0, 220, 255);

        // Page: Hardware Lighting
        private ComboBox _cbHwMode, _cbHwDir, _cbSideBar;
        private LumenSlider _slHwBright, _slHwSpeed;
        private LumenSwitch _swHwColorful;
        private Panel _pnlHwColor;
        private RgbColor _hwColor = new RgbColor(0, 190, 255);

        // Page: Screen (TFT)
        private PictureBox _pbScreenPreview;
        private Label _lblScreenInfo;
        private LumenSwitch _swScreenCover;
        private LumenSlider _slScreenZoom, _slScreenPanX, _slScreenPanY, _slScreenFrames;
        private ProgressBar _pbScreenUpload;
        private LumenButton _btnScreenUpload;
        private string _screenImagePath;
        private List<Bitmap> _screenPreviewFrames = new List<Bitmap>();
        private int _screenPreviewIdx = 0;

        // Page: Games (LoL)
        private LumenSwitch _swLeagueActive;
        private Label _lblLeagueStatus;

        // Page: Device & 2.4G / Nova 75
        private Label _lblConflictStatus;
        private LumenButton _btnKillConflicts;
        private LumenSwitch _swTurbo24G, _swCalibMode;
        private LumenSlider _slCalibR, _slCalibG, _slCalibB;
        private ListBox _lstRawHids;
        private ComboBox _cbBindModel, _cbBindProto, _cbBindRole;
        private Label _lblCalibKey;
        private NumericUpDown _numCalibLed;

        // Timers & Tray
        private System.Windows.Forms.Timer _uiTimer;

        private int _miniCardTick;

        private bool IsVi { get { return _settings == null || _settings.Language != "en"; } }
        private string T(string vi, string en) { return IsVi ? vi : en; }

        internal LivePanel(string modelId, bool manual)
        {
            _requestedModel = modelId;
            _manualModel = manual;
            _settings = AppSettings.Load();
            _render.CalibR = _settings.CalibR;
            _render.CalibG = _settings.CalibG;
            _render.CalibB = _settings.CalibB;

            AutoScaleMode = AutoScaleMode.None;
            BackColor = LumenTheme.Background;
            ForeColor = LumenTheme.Foreground;
            Font = new Font("Segoe UI", 9.2f);
            AllowDrop = true;

            BuildUi();

            RefreshGifLibrary();
            ScanAndConnect(true);

            if (!string.IsNullOrEmpty(_settings.LastGifPath) && File.Exists(_settings.LastGifPath))
                LoadGifFile(_settings.LastGifPath, false);

            else
                LoadGifFile(AuroraId, false);

            SelectPage("animations");

            _uiTimer = new System.Windows.Forms.Timer { Interval = 33 };
            _uiTimer.Tick += UiTimer_Tick;
            _uiTimer.Start();
            StartStreamingLoop();
        }

        private void BuildUi()
        {
            _lblSidebarStatus = new Label();
            // ===== RIGHT MAIN SHELL =====
            var mainShell = new Panel { Dock = DockStyle.Fill, BackColor = LumenTheme.Background };

            // Top Header Bar (Clean non-overlapping responsive FlowLayout on right)
            var header = new Panel { Dock = DockStyle.Top, Height = 60, BackColor = LumenTheme.Background };
            header.Paint += (s, e) => { using (var line = new Pen(LumenTheme.Border)) e.Graphics.DrawLine(line, 0, header.Height - 1, header.Width, header.Height - 1); };

            _lblPageTitle = new Label { Text = "Animations & GIF", Font = new Font("Segoe UI", 12.2f, FontStyle.Bold), ForeColor = LumenTheme.Foreground, Location = new Point(20, 9), AutoSize = true };
            _lblPageDesc = new Label { Text = "", Font = new Font("Segoe UI", 8.1f), ForeColor = LumenTheme.Muted, Location = new Point(20, 34), AutoSize = true };

            var headerRight = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 760,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 14, 18, 0),
                WrapContents = false,
                BackColor = LumenTheme.Background
            };

            var btnSaveStatic = new LumenButton { Text = T("Lưu tĩnh", "Save Static"), Style = LumenButtonStyle.Secondary, Size = new Size(88, 30), Margin = new Padding(6, 0, 0, 0) };
            btnSaveStatic.Click += (s, e) => SaveCurrentFrameStatic();

            var liveWrap = new Panel { Size = new Size(92, 30), BackColor = LumenTheme.Background, Margin = new Padding(6, 0, 0, 0) };
            _swLive = new LumenSwitch { AccessibleName = "Phát trực tiếp lên LED", Checked = false, Location = new Point(44, 3) };
            _swLive.CheckedChanged += (s, e) =>
            {
                _isStreaming = _swLive.Checked;
                if (_isStreaming) _forcedFrame = -1;
                else _pausedElapsedMs = _clock.Elapsed.TotalMilliseconds;
                UpdateSidebarBadges();
            };
            liveWrap.Controls.Add(new Label { Text = "Live", ForeColor = LumenTheme.Muted, Font = new Font("Segoe UI Semibold", 8.6f), Location = new Point(8, 6), AutoSize = true });
            liveWrap.Controls.Add(_swLive);

            _lblConnPill = new Label
            {
                Text = "Preview",
                AutoSize = false,
                Size = new Size(138, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = LumenTheme.Secondary,
                ForeColor = LumenTheme.Muted,
                Font = new Font("Segoe UI Semibold", 8f),
                Margin = new Padding(6, 1, 0, 0)
            };

            _cbConnPref = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = LumenTheme.Card,
                ForeColor = LumenTheme.Foreground,
                FlatStyle = FlatStyle.Flat,
                Width = 104,
                Margin = new Padding(6, 3, 0, 0)
            };
            _cbConnPref.Items.AddRange(new object[] { T("Tự động", "Auto"), "2.4 GHz", "USB-C" });
            _cbConnPref.SelectedIndex = _settings.ConnectionPref == "dongle" ? 1 : (_settings.ConnectionPref == "usb" ? 2 : 0);
            _cbConnPref.SelectedIndexChanged += (s, e) =>
            {
                _settings.ConnectionPref = _cbConnPref.SelectedIndex == 1 ? "dongle" : (_cbConnPref.SelectedIndex == 2 ? "usb" : "auto");
                _settings.Save();
                ScanAndConnect(true);
            };

            _cbDevice = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = LumenTheme.Card,
                ForeColor = LumenTheme.Foreground,
                FlatStyle = FlatStyle.Flat,
                Width = 248,
                Margin = new Padding(6, 3, 0, 0)
            };
            _cbDevice.SelectedIndexChanged += (s, e) => { if (!_rebuilding && _cbDevice.SelectedItem != null) { _manualModel = true; ConnectSelectedDevice(); } };

            headerRight.Dock = DockStyle.Fill;
            headerRight.AutoScroll = true;
            _cbDevice.Width = 190;
            _cbConnPref.Width = 86;
            var prefer = SelectorButton(_cbConnPref, T("Ưu tiên kết nối", "Connection preference"), 92);
            var deviceChoice = SelectorButton(_cbDevice, T("Bàn phím", "Keyboard"), 165);
            _lblConnPill.Width = 104;
            var openGif = new LumenButton { Text = T("Mở GIF", "Open GIF"), AccessibleName = "Mở GIF", Size = new Size(82, 30), Style = LumenButtonStyle.Primary };
            openGif.Click += (s, e) => { SelectPage("animations"); BrowseAndLoadGif(); };
            headerRight.FlowDirection = FlowDirection.LeftToRight;
            headerRight.Padding = new Padding(12, 9, 0, 0);
            headerRight.Controls.AddRange(new Control[] { openGif, liveWrap, btnSaveStatic, prefer, deviceChoice, _lblConnPill });
            header.Height = 50;
            header.Controls.Add(headerRight);

            // Hero Interactive Keyboard Card (Generous height & zero overlap!)
            var heroWrap = new Panel { Dock = DockStyle.Top, Height = 270, BackColor = LumenTheme.Background, Padding = new Padding(18, 12, 18, 8) };
            var heroCard = new LumenCard { Dock = DockStyle.Fill, Padding = new Padding(14) };

            _kbCanvas = new KeyboardCanvas { Dock = DockStyle.Fill };
            _kbCanvas.KeyInteracted += KbCanvas_KeyInteracted;
            _kbCanvas.FileDropped += path => { LoadGifFile(path); SelectPage("animations"); };

            var miniSide = new Panel { Dock = DockStyle.Right, Width = 222, BackColor = LumenTheme.Card, Padding = new Padding(10, 4, 2, 4) };
            _pbMiniPreview = new PictureBox { Location = new Point(12, 6), Size = new Size(202, 114), BackColor = LumenTheme.Background, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
            _lblMiniInfo = new Label { Text = T("Kéo thả .GIF vào bàn phím", "Drag & drop .GIF onto keyboard"), ForeColor = LumenTheme.Muted, Font = new Font("Segoe UI", 8f), Location = new Point(12, 126), Size = new Size(202, 30) };
            _slScrub = new LumenSlider { Caption = "Frame", Location = new Point(10, 158), Size = new Size(204, 40), Minimum = 0, Maximum = 1, Value = 0 };
            _slScrub.ValueChanged += (s, e) =>
            {
                if (_loadedGif != null && _loadedGif.Frames.Count > 1 && _slScrub.Capture)
                {
                    _swLive.Checked = false;
                    _forcedFrame = _slScrub.Value;
                }
            };
            _lblStreamFps = new Label { Text = "0.0 FPS · Ready", ForeColor = LumenTheme.Emerald, Font = new Font("Consolas", 8.2f), Location = new Point(12, 202), Size = new Size(202, 20) };
            miniSide.Controls.AddRange(new Control[] { _pbMiniPreview, _lblMiniInfo, _slScrub, _lblStreamFps });

            heroCard.Controls.Add(_kbCanvas);
            heroCard.Controls.Add(miniSide);
            heroWrap.Controls.Add(heroCard);

            // Swappable Page Host
            _pageHost = new Panel { Dock = DockStyle.Fill, BackColor = LumenTheme.Background, Padding = new Padding(18, 4, 18, 14) };

            _pages["keyboards"] = BuildKeyboardsPage();
            _pages["animations"] = BuildAnimationsPage();
            _pages["gifmaker"] = BuildGifMakerPage();
            _pages["audio"] = BuildAudioPage();
            _pages["perkey"] = BuildPerKeyPage();
            _pages["lighting"] = BuildLightingPage();
            _pages["screen"] = BuildScreenPage();
            _pages["games"] = BuildGamesPage();
            _pages["device"] = BuildDevicePage();

            foreach (var kv in _pages)
            {
                kv.Value.Dock = DockStyle.Fill;
                kv.Value.Visible = false;
                _pageHost.Controls.Add(kv.Value);
            }

            mainShell.Controls.Add(_pageHost);
            mainShell.Controls.Add(heroWrap);
            mainShell.Controls.Add(header);

            Controls.Add(mainShell);
            mainShell.SizeChanged += delegate { heroWrap.Height = Math.Max(176, Math.Min(286, mainShell.Height * 2 / 5)); miniSide.Visible = mainShell.Width >= 800; };
            miniSide.Resize += delegate {
                int imageHeight = Math.Max(28, Math.Min(112, miniSide.ClientSize.Height - 106));
                _pbMiniPreview.Height = imageHeight;
                _lblMiniInfo.Top = imageHeight + 10;
                _slScrub.Top = _lblMiniInfo.Bottom + 1;
                _lblStreamFps.Top = _slScrub.Bottom;
            };
        }

        internal void SelectPage(string id)
        {
            if (_activePageId == "audio" && id != "audio" && !_swAudioActive.Checked) _audioEngine.Stop();
            _activePageId = id;
            foreach (var kv in _pages) kv.Value.Visible = (kv.Key == id);

            _kbCanvas.ShowOverrideBadges = (id == "perkey");
            _kbCanvas.ShowLedIndices = (id == "device" && _swCalibMode != null && _swCalibMode.Checked);
            _kbCanvas.Invalidate();

            switch (id)
            {
                case "keyboards":
                    _lblPageTitle.Text = T("Bàn phím AULA & Xem trước Layout", "AULA Keyboards & Layout Preview");
                    _lblPageDesc.Text = T("Chọn mẫu bàn phím để xem trước layout chi tiết hoặc gán chạy LED qua Dongle 2.4GHz / USB-C", "Preview flagship AULA keyboard layouts and switch active 2.4GHz / USB-C lighting targets");
                    RefreshModelCardsState();
                    break;
                case "animations":
                    _lblPageTitle.Text = T("Animations & GIF", "Animations & GIF");
                    _lblPageDesc.Text = T("12 hiệu ứng Lumen 75 + phát GIF trực tiếp qua 2.4GHz Dongle & USB-C", "12 Lumen 75 animations + custom GIF streaming over 2.4GHz Dongle & USB-C");
                    break;
                case "gifmaker":
                    _lblPageTitle.Text = T("Tạo file GIF LED (GIF Maker)", "LED GIF Maker Studio");
                    _lblPageDesc.Text = T("Tự vẽ từng khung hình, chèn chuyển mượt Tween, xuất hiệu ứng hoặc chữ chạy ra file .GIF thật", "Paint keyframes, auto-tween transitions, bake effects or scrolling text to real looping .GIF files");
                    if (_makerFrames.Count == 0) InitMakerFrames();
                    break;
                case "audio":
                    _lblPageTitle.Text = T("Audio Reactive (WASAPI)", "Audio Reactive (WASAPI)");
                    _lblPageDesc.Text = T("Nháy đèn theo nhạc máy tính trực tiếp qua USB-C hoặc 2.4GHz Dongle — không cần micro", "Reacts directly to PC system audio over USB-C or 2.4GHz Dongle — no mic needed");
                    if (!_audioEngine.IsRunning) _audioEngine.Start();
                    break;
                case "perkey":
                    _lblPageTitle.Text = T("Per-Key & Mask Layer", "Per-Key & Mask Layer");
                    _lblPageDesc.Text = T("Tô màu tĩnh từng phím hoặc trộn lớp tĩnh đè lên GIF đang chạy (chuột phải để xoá)", "Paint individual keys or mix static overrides over live GIF animation");
                    break;
                case "lighting":
                    _lblPageTitle.Text = T("Hardware Lighting", "Hardware Lighting");
                    _lblPageDesc.Text = T("Chế độ đèn tích hợp sẵn trong firmware bàn phím + thanh LED bên hông S75 Pro", "On-board firmware effects & S75 Pro side light bar");
                    break;
                case "screen":
                    _lblPageTitle.Text = T("Screen (TFT Display)", "Screen (TFT Display)");
                    _lblPageDesc.Text = T("Tải GIF/Ảnh lên màn hình TFT (S75 Pro / Nova 75 / F75 Max / L99) & Đồng bộ giờ", "Upload GIF/Images to the built-in TFT display & sync clock");
                    break;
                case "games":
                    _lblPageTitle.Text = T("Games (League of Legends)", "Games (League of Legends)");
                    _lblPageDesc.Text = T("Thanh Máu (1–0), Mana (F1–F12) & hiệu ứng Kill/Baron chạy được qua cả 2.4GHz & USB-C", "Live HP/Mana bars & Kill/Objective effects over both 2.4GHz & USB-C");
                    break;
                case "device":
                    _lblPageTitle.Text = T("Thiết bị, 2.4GHz Dongle & Calibrator", "Device, 2.4GHz Dongle & Calibrator");
                    _lblPageDesc.Text = T("Tối ưu tốc độ truyền LED 2.4GHz, chống xung đột app AULA, cân chỉnh màu & hiệu chuẩn LED Index", "Turbo 2.4GHz wireless LED streaming, Conflict Guard, RGB calibration & Nova 75 LED mapper");
                    RefreshConflictStatus();
                    break;
            }
            if (PageChanged != null) PageChanged(id);
        }

        // ===== PAGE 0: KEYBOARDS & LAYOUT PREVIEW GALLERY (6 FLAGSHIP AULA MODELS!) =====
        private Panel BuildKeyboardsPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };

            var galleryCard = new LumenCard { Dock = DockStyle.Top, Height = 340, Padding = new Padding(14) };
            galleryCard.Controls.Add(new Label
            {
                Text = T("Các dòng bàn phím nổi bật của nhà AULA — Click để xem trước Layout & áp dụng ngay", "Flagship AULA Keyboard Lineup — Click any card to preview its exact layout"),
                Font = new Font("Segoe UI Semibold", 9.5f),
                ForeColor = LumenTheme.Foreground,
                Dock = DockStyle.Top,
                Height = 26
            });

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = LumenTheme.Card,
                AutoScroll = true,
                WrapContents = true,
                Padding = new Padding(2, 6, 2, 2)
            };

            foreach (var mdl in KeyboardCatalog.AllBuiltIn())
            {
                var mCopy = mdl;
                var mc = new LumenModelCard(mCopy) { Margin = new Padding(6) };
                mc.Click += (s, e) => SwitchActiveLayoutModel(mCopy.Id);
                _modelCards.Add(mc);
                flow.Controls.Add(mc);
            }
            galleryCard.Controls.Add(flow);
            flow.BringToFront();

            var infoCard = new LumenCard { Dock = DockStyle.Top, Height = 128, Margin = new Padding(0, 12, 0, 0), Padding = new Padding(16) };
            _lblSelectedModelSpecs = new Label
            {
                Text = "",
                ForeColor = LumenTheme.Muted,
                Font = new Font("Segoe UI", 9f),
                Location = new Point(16, 16),
                Size = new Size(960, 88)
            };
            infoCard.Controls.Add(_lblSelectedModelSpecs);

            var spacer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = LumenTheme.Background };
            root.Controls.Add(infoCard);
            root.Controls.Add(spacer);
            root.Controls.Add(galleryCard);
            return root;
        }

        private void SwitchActiveLayoutModel(string modelId)
        {
            SetTarget(modelId, true);
            RefreshModelCardsState();
        }

        private void RefreshModelCardsState()
        {
            foreach (var mc in _modelCards)
            {
                mc.Selected = (_activeModel != null && mc.Model.Id == _activeModel.Id);
                mc.IsLiveConnected = (_driver != null && _driver.Link != ConnectionLink.Simulated && _activeModel != null && mc.Model.Id == _activeModel.Id);
                mc.Invalidate();
            }
            if (_activeModel != null && _lblSelectedModelSpecs != null)
            {
                string connStr = _driver != null && _driver.Link != ConnectionLink.Simulated
                    ? _driver.StatusText
                    : T("Đang xem trước Layout (cắm USB-C hoặc 2.4G Dongle để truyền LED thật)", "Previewing Layout (plug in USB-C or 2.4G Dongle to stream live RGB)");
                _lblSelectedModelSpecs.Text = string.Format(
                    "{0}  ·  {1}\r\n{2}\r\n{3}: {4}\r\n{5}: {6}",
                    _activeModel.Name, _activeModel.FormFactor, _activeModel.Tagline,
                    T("Trạng thái kết nối", "Connection"), connStr,
                    T("Hỗ trợ truyền LED 2.4GHz không dây", "2.4GHz Wireless LED Streaming"),
                    T("Bật sẵn (S75 Pro / Nova 75 / F75 Max: 05AC:024F · F75 / F99 Pro: 3554:FA09)", "Supported (S75 Pro / Nova 75 / F75 Max: 05AC:024F · F75 / F99 Pro: 3554:FA09)"));
            }
        }

        // ===== PAGE 1: ANIMATIONS & GIF =====
        private Panel BuildAnimationsPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };

            // Clean stacked responsive container (ZERO clipping!)
            var stack = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = LumenTheme.Background
            };

            // Card 1: 12 Live Mini-Keyboard Effect Cards
            var cardGrid = new LumenCard { Size = new Size(1040, 196), Margin = new Padding(0, 0, 0, 12) };
            var flowEffects = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = LumenTheme.Card, WrapContents = true, Padding = new Padding(2) };
            var defs = new[]
            {
                Tuple.Create(EffectSourceKind.GifAnimation, "Image / GIF", T("Phát file GIF", "Play GIF/Image")),
                Tuple.Create(EffectSourceKind.Stream, "Stream", T("Dòng chảy màu", "Flowing colours")),
                Tuple.Create(EffectSourceKind.Breathing, "Breathing", T("Hơi thở chuyển màu", "Fades each breath")),
                Tuple.Create(EffectSourceKind.Wave, "Wave", T("Sóng sáng quét", "Bright crest wave")),
                Tuple.Create(EffectSourceKind.Sparkle, "Sparkle", T("Sao lấp lánh", "Twinkling keys")),
                Tuple.Create(EffectSourceKind.Gradient, "Gradient", T("Dải màu tĩnh", "Static gradient")),
                Tuple.Create(EffectSourceKind.Fire, "Fire", T("Ngọn lửa bốc", "Rising flames")),
                Tuple.Create(EffectSourceKind.Aurora, "Aurora", T("Cực quang", "Drifting curtains")),
                Tuple.Create(EffectSourceKind.Ripple, "Ripple", T("Sóng vòng tròn", "Outward rings")),
                Tuple.Create(EffectSourceKind.Comet, "Comet", T("Sao chổi viền", "Perimeter comet")),
                Tuple.Create(EffectSourceKind.MatrixRain, "Matrix Rain", T("Mưa ma trận", "Cyber rain")),
                Tuple.Create(EffectSourceKind.HeartbeatPulse, "Heartbeat", T("Nhịp tim ECG", "ECG pulse"))
            };
            foreach (var d in defs)
            {
                var kindCopy = d.Item1;
                var ec = new LumenEffectCard { EffectKind = kindCopy, Title = d.Item2, Subtitle = d.Item3, Size = new Size(156, 78), Margin = new Padding(4) };
                ec.Click += (s, e) => { if (kindCopy == EffectSourceKind.GifAnimation && _loadedGif == null) BrowseAndLoadGif(); else SelectEffectKind(kindCopy); };
                _effectCards.Add(ec);
                flowEffects.Controls.Add(ec);
            }
            cardGrid.Controls.Add(flowEffects);

            // Row 2: Two side-by-side cards with generous spacing
            var row2 = new Panel { Size = new Size(1040, 354), BackColor = LumenTheme.Background, Margin = new Padding(0) };

            var leftCard = new LumenCard { Location = new Point(0, 0), Size = new Size(430, 350) };
            leftCard.Controls.Add(new Label { Text = T("Thư viện GIF (Downloads & AULA_GIFs)", "GIF Library (Downloads & AULA_GIFs)"), Font = new Font("Segoe UI Semibold", 9.2f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 12), AutoSize = true });

            var btnImport = new LumenButton { Text = T("+ Mở GIF", "+ Import GIF"), Style = LumenButtonStyle.Primary, Location = new Point(16, 38), Size = new Size(104, 28) };
            btnImport.Click += (s, e) => BrowseAndLoadGif();
            var btnDirPick = new LumenButton { Text = T("Thư mục...", "Folder..."), Style = LumenButtonStyle.Outline, Location = new Point(126, 38), Size = new Size(88, 28) };
            btnDirPick.Click += (s, e) => { using (var fbd = new FolderBrowserDialog()) { if (fbd.ShowDialog() == DialogResult.OK) { _settings.CustomGifFolder = fbd.SelectedPath; _settings.Save(); RefreshGifLibrary(); } } };
            var btnRef = new LumenButton { Text = "↻", Style = LumenButtonStyle.Outline, Location = new Point(220, 38), Size = new Size(34, 28) };
            btnRef.Click += (s, e) => RefreshGifLibrary();
            var btnGoMaker = new LumenButton { Text = T("✎ Tự tạo GIF", "✎ GIF Maker"), Style = LumenButtonStyle.ActivePill, Location = new Point(262, 38), Size = new Size(150, 28) };
            btnGoMaker.Click += (s, e) => SelectPage("gifmaker");

            _lstGifs = new ListBox { Location = new Point(16, 74), Size = new Size(396, 114), BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
            _lstGifs.SelectedIndexChanged += (s, e) => { if (_lstGifs.SelectedIndex >= 0 && _lstGifs.SelectedIndex < _gifPaths.Count) LoadGifFile(_gifPaths[_lstGifs.SelectedIndex]); };

            leftCard.Controls.Add(new Label { Text = T("Bảng màu hiệu ứng (1–7 màu · Chuột phải xoá)", "Animation Colours (1–7 · Right-click remove)"), Font = new Font("Segoe UI Semibold", 8.5f), ForeColor = LumenTheme.Muted, Location = new Point(16, 196), AutoSize = true });
            _pnlColorChips = new FlowLayoutPanel { Location = new Point(16, 218), Size = new Size(396, 32), BackColor = LumenTheme.Card };
            RebuildPaletteChips(_pnlColorChips, _render.Palette, () => { });

            var presetFlow = new FlowLayoutPanel { Location = new Point(14, 254), Size = new Size(400, 30), BackColor = LumenTheme.Card };
            foreach (var pr in RgbEngine.ColorPresets)
            {
                var pCopy = pr;
                var pb = new LumenButton { Text = pCopy.Key, Style = LumenButtonStyle.Outline, Size = new Size(64, 24), Font = new Font("Segoe UI", 7.6f), Margin = new Padding(2) };
                pb.Click += (s, e) => { lock (_stateLock) { _render.Palette.Clear(); _render.Palette.AddRange(pCopy.Value); } RebuildPaletteChips(_pnlColorChips, _render.Palette, () => { }); };
                presetFlow.Controls.Add(pb);
            }

            leftCard.Controls.Add(new Label { Text = T("Hướng:", "Dir:"), ForeColor = LumenTheme.Muted, Font = new Font("Segoe UI", 8.5f), Location = new Point(16, 304), AutoSize = true });
            string[] dirLabels = new[] { "→ Right", "← Left", "↑ Up", "↓ Down" };
            _dirButtons = new LumenButton[4];
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var b = new LumenButton { Text = dirLabels[i], Style = idx == 0 ? LumenButtonStyle.Primary : LumenButtonStyle.Outline, Location = new Point(72 + i * 84, 298), Size = new Size(78, 28), Font = new Font("Segoe UI Semibold", 8f) };
                b.Click += (s, e) => { lock (_stateLock) _render.Direction = (AnimDirection)idx; for (int j = 0; j < 4; j++) { _dirButtons[j].Style = (j == idx) ? LumenButtonStyle.Primary : LumenButtonStyle.Outline; _dirButtons[j].Invalidate(); } };
                _dirButtons[i] = b;
                leftCard.Controls.Add(b);
            }
            leftCard.Controls.AddRange(new Control[] { btnImport, btnDirPick, btnRef, btnGoMaker, _lstGifs, _pnlColorChips, presetFlow });

            // Right Card: Live Tuning Sliders (2 clean columns, zero collisions!)
            var rightCard = new LumenCard { Location = new Point(442, 0), Size = new Size(598, 350) };
            rightCard.Controls.Add(new Label { Text = T("Tuỳ chỉnh trực tiếp (Speed, FPS, Màu sắc, Crop & Xoay)", "Live Tuning (Speed, FPS, Colour, Crop & Flip)"), Font = new Font("Segoe UI Semibold", 9.2f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 12), AutoSize = true });

            int col1 = 16, col2 = 306, sy = 38, step = 44;
            _slSpeed = AddLumenSlider(rightCard, T("Tốc độ (Speed)", "Speed"), col1, sy, 10, 400, 100, v => string.Format("{0:0.00}x", v / 100f), v => { lock (_stateLock) _render.Speed = v / 100f; });
            _slFps = AddLumenSlider(rightCard, T("Giới hạn FPS", "Target FPS"), col2, sy, 5, 21, 20, v => v + " FPS", v => { lock (_stateLock) _render.TargetFps = v; });
            sy += step;
            _slBright = AddLumenSlider(rightCard, T("Độ sáng", "Brightness"), col1, sy, 0, 100, 100, v => v + "%", v => { lock (_stateLock) _render.Brightness = v / 100f; });
            _slSat = AddLumenSlider(rightCard, T("Độ bão hoà", "Saturation"), col2, sy, 0, 200, 115, v => v + "%", v => { lock (_stateLock) _render.Saturation = v / 100f; });
            sy += step;
            _slGamma = AddLumenSlider(rightCard, "Gamma", col1, sy, 40, 250, 100, v => string.Format("{0:0.00}", v / 100f), v => { lock (_stateLock) _render.Gamma = v / 100f; });
            _slHue = AddLumenSlider(rightCard, T("Đổi tông màu (Hue)", "Hue Shift"), col2, sy, -180, 180, 0, v => v + "°", v => { lock (_stateLock) _render.HueShiftDeg = v; });
            sy += step;
            _slZoom = AddLumenSlider(rightCard, "Zoom GIF", col1, sy, 50, 300, 100, v => string.Format("{0:0.00}x", v / 100f), v => { lock (_stateLock) _render.Zoom = v / 100f; });
            _slBlack = AddLumenSlider(rightCard, T("Cắt nền đen", "Black Floor"), col2, sy, 0, 60, 8, v => v.ToString(), v => { lock (_stateLock) _render.BlackFloor = v; });
            sy += step;
            _slPanX = AddLumenSlider(rightCard, "Pan X", col1, sy, -100, 100, 0, v => v + "%", v => { lock (_stateLock) _render.PanX = v / 100f; });
            _slPanY = AddLumenSlider(rightCard, "Pan Y", col2, sy, -100, 100, 0, v => v + "%", v => { lock (_stateLock) _render.PanY = v / 100f; });
            sy += step + 4;

            _fitButtons = new LumenButton[3];
            string[] fits = new[] { "Stretch", "Cover", "Fit" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var b = new LumenButton { Text = fits[i], Style = idx == 0 ? LumenButtonStyle.Primary : LumenButtonStyle.Outline, Location = new Point(16 + i * 62, sy), Size = new Size(58, 26), Font = new Font("Segoe UI Semibold", 7.8f) };
                b.Click += (s, e) => { lock (_stateLock) _render.FitMode = (SampleFitMode)idx; for (int j = 0; j < 3; j++) { _fitButtons[j].Style = (j == idx) ? LumenButtonStyle.Primary : LumenButtonStyle.Outline; _fitButtons[j].Invalidate(); } };
                _fitButtons[i] = b; rightCard.Controls.Add(b);
            }

            _loopButtons = new LumenButton[3];
            string[] loops = new[] { "Fwd", "Rev", "PingPong" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var b = new LumenButton { Text = loops[i], Style = idx == 0 ? LumenButtonStyle.Primary : LumenButtonStyle.Outline, Location = new Point(214 + i * 66, sy), Size = new Size(62, 26), Font = new Font("Segoe UI Semibold", 7.8f) };
                b.Click += (s, e) => { lock (_stateLock) _render.LoopMode = (LoopMode)idx; for (int j = 0; j < 3; j++) { _loopButtons[j].Style = (j == idx) ? LumenButtonStyle.Primary : LumenButtonStyle.Outline; _loopButtons[j].Invalidate(); } };
                _loopButtons[i] = b; rightCard.Controls.Add(b);
            }

            _btnRotate = new LumenButton { Text = "↻ 0°", Style = LumenButtonStyle.Outline, Location = new Point(422, sy), Size = new Size(60, 26), Font = new Font("Segoe UI Semibold", 8f) };
            _btnRotate.Click += (s, e) => { int r; lock (_stateLock) { _render.RotateSteps = (_render.RotateSteps + 1) % 4; r = _render.RotateSteps; } _btnRotate.Text = "↻ " + (r * 90) + "°"; };
            var btnReset = new LumenButton { Text = T("Đặt lại", "Reset"), Style = LumenButtonStyle.Outline, Location = new Point(488, sy), Size = new Size(92, 26), Font = new Font("Segoe UI Semibold", 8f) };
            btnReset.Click += (s, e) => ResetTuning();
            rightCard.Controls.AddRange(new Control[] { _btnRotate, btnReset });

            sy += 36;
            _swFlipX = AddLabeledSwitch(rightCard, T("Lật ngang", "Flip X"), 16, sy, false, on => { lock (_stateLock) _render.FlipX = on; });
            _swFlipY = AddLabeledSwitch(rightCard, T("Lật dọc", "Flip Y"), 165, sy, false, on => { lock (_stateLock) _render.FlipY = on; });
            _swSmooth = AddLabeledSwitch(rightCard, T("Lấy mẫu mịn 3×3", "Smooth 3×3"), 315, sy, true, on => { lock (_stateLock) _render.AreaAverageSampling = on; });

            row2.Controls.AddRange(new Control[] { leftCard, rightCard });
            stack.Controls.Add(cardGrid);
            stack.Controls.Add(row2);
            root.Controls.Add(stack);
            return root;
        }

        // ===== PAGE 2: BUILT-IN LED GIF MAKER STUDIO =====
        private Panel BuildGifMakerPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };
            var stack = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = LumenTheme.Background };

            // Row 1: Keyframe Timeline Painter
            var painterCard = new LumenCard { Size = new Size(1040, 260), Margin = new Padding(0, 0, 0, 12) };
            painterCard.Controls.Add(new Label { Text = T("Cách 1: Tự vẽ từng khung hình (Click/kéo trên bàn phím phía trên để tô LED · Chuột phải để tẩy)", "Method 1: Keyframe Painter (Paint directly on the keyboard above · Right-click erases)"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 12), AutoSize = true });

            _lstMakerFrames = new ListBox { Location = new Point(16, 40), Size = new Size(210, 168), BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, BorderStyle = BorderStyle.FixedSingle };
            _lstMakerFrames.SelectedIndexChanged += (s, e) =>
            {
                if (_lstMakerFrames.SelectedIndex >= 0 && _lstMakerFrames.SelectedIndex < _makerFrames.Count)
                {
                    _makerFrameIdx = _lstMakerFrames.SelectedIndex;
                    _slMakerDelay.Value = Math.Max(40, Math.Min(1000, _makerFrames[_makerFrameIdx].DelayMs));
                    ShowMakerFrameOnCanvas();
                }
            };

            var btnAddF = new LumenButton { Text = T("+ Thêm Frame", "+ Add Frame"), Style = LumenButtonStyle.Primary, Location = new Point(238, 40), Size = new Size(122, 30) };
            btnAddF.Click += (s, e) =>
            {
                int count = _activeModel != null ? _activeModel.Keys.Count : 80;
                _makerFrames.Insert(_makerFrameIdx + 1, new MakerFrame(count, _slMakerDelay.Value));
                _makerFrameIdx++;
                RefreshMakerList();
                ShowMakerFrameOnCanvas();
            };

            var btnDupF = new LumenButton { Text = T("Nhân bản", "Duplicate"), Style = LumenButtonStyle.Secondary, Location = new Point(368, 40), Size = new Size(104, 30) };
            btnDupF.Click += (s, e) =>
            {
                if (_makerFrames.Count == 0) return;
                var src = _makerFrames[_makerFrameIdx];
                var copy = new MakerFrame(src.Colors.Length, src.DelayMs);
                Array.Copy(src.Colors, copy.Colors, src.Colors.Length);
                _makerFrames.Insert(_makerFrameIdx + 1, copy);
                _makerFrameIdx++;
                RefreshMakerList();
                ShowMakerFrameOnCanvas();
            };

            var btnTween = new LumenButton { Text = T("✦ Chèn mượt (+3 Tween)", "✦ Auto-Tween (+3)"), Style = LumenButtonStyle.ActivePill, Location = new Point(480, 40), Size = new Size(176, 30) };
            btnTween.Click += (s, e) => InsertTweenFrames();

            var btnDelF = new LumenButton { Text = T("Xoá Frame", "Delete"), Style = LumenButtonStyle.Destructive, Location = new Point(664, 40), Size = new Size(96, 30) };
            btnDelF.Click += (s, e) =>
            {
                if (_makerFrames.Count <= 1) return;
                _makerFrames.RemoveAt(_makerFrameIdx);
                _makerFrameIdx = Math.Max(0, Math.Min(_makerFrames.Count - 1, _makerFrameIdx));
                RefreshMakerList();
                ShowMakerFrameOnCanvas();
            };

            var btnClearF = new LumenButton { Text = T("Xoá màu frame", "Clear Frame"), Style = LumenButtonStyle.Outline, Location = new Point(768, 40), Size = new Size(118, 30) };
            btnClearF.Click += (s, e) =>
            {
                if (_makerFrameIdx < _makerFrames.Count) Array.Clear(_makerFrames[_makerFrameIdx].Colors, 0, _makerFrames[_makerFrameIdx].Colors.Length);
                ShowMakerFrameOnCanvas();
            };

            // Maker brush swatches
            painterCard.Controls.Add(new Label { Text = T("Màu cọ vẽ:", "Brush:"), ForeColor = LumenTheme.Muted, Location = new Point(238, 88), AutoSize = true });
            _pnlMakerBrush = new Panel { Location = new Point(308, 82), Size = new Size(36, 26), BackColor = _makerBrushColor.ToDrawingColor(), BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
            _pnlMakerBrush.Click += (s, e) => PickColor(c => { _makerBrushColor = c; _pnlMakerBrush.BackColor = c.ToDrawingColor(); }, _makerBrushColor);

            Color[] quickCols = new[] { Color.White, Color.Red, Color.Orange, Color.Yellow, Color.Lime, Color.Cyan, Color.DodgerBlue, Color.Magenta, Color.HotPink, Color.MediumPurple };
            for (int i = 0; i < quickCols.Length; i++)
            {
                Color qc = quickCols[i];
                var p = new Panel { Location = new Point(354 + i * 30, 84), Size = new Size(22, 22), BackColor = qc, BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
                p.Click += (s, e) => { _makerBrushColor = RgbColor.FromDrawingColor(qc); _pnlMakerBrush.BackColor = qc; };
                painterCard.Controls.Add(p);
            }

            _slMakerDelay = AddLumenSlider(painterCard, T("Thời lượng frame (ms)", "Frame Delay (ms)"), 238, 122, 40, 1000, 120, v => v + " ms", v =>
            {
                if (_makerFrameIdx >= 0 && _makerFrameIdx < _makerFrames.Count)
                {
                    _makerFrames[_makerFrameIdx].DelayMs = v;
                    RefreshMakerList();
                }
            });

            _swMakerPlay = AddLabeledSwitch(painterCard, T("Chạy thử các frame đã vẽ lên phím", "Live Preview Timeline on Keyboard"), 534, 134, false, on =>
            {
                if (on)
                {
                    _streamMode = StreamPipelineMode.GifMakerPreview;
                    _swLive.Checked = true;
                }
                else if (_streamMode == StreamPipelineMode.GifMakerPreview)
                {
                    _streamMode = StreamPipelineMode.AnimationsAndGif;
                }
            });

            painterCard.Controls.Add(new Label { Text = T("Tên file:", "Filename:"), ForeColor = LumenTheme.Muted, Location = new Point(238, 184), AutoSize = true });
            _txtGifName = new TextBox { Text = "my_aula_led", Location = new Point(306, 180), Width = 200, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, BorderStyle = BorderStyle.FixedSingle };

            var btnExportPainted = new LumenButton { Text = T("⬇ Xuất thành file .GIF & Chạy ngay", "⬇ Export .GIF & Play"), Style = LumenButtonStyle.Primary, Location = new Point(522, 176), Size = new Size(245, 34) };
            btnExportPainted.Click += (s, e) => ExportPaintedGif();

            var btnOpenOutDir = new LumenButton { Text = T("Mở thư mục GIF", "Open GIF Folder"), Style = LumenButtonStyle.Outline, Location = new Point(776, 176), Size = new Size(146, 34) };
            btnOpenOutDir.Click += (s, e) =>
            {
                string dir = GetCreatedGifsDir();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", dir);
            };

            painterCard.Controls.AddRange(new Control[] { _lstMakerFrames, btnAddF, btnDupF, btnTween, btnDelF, btnClearF, _pnlMakerBrush, _txtGifName, btnExportPainted, btnOpenOutDir });

            // Row 2: Two side-by-side 1-Click Generators (Bake Effect to GIF + Scrolling Text LED GIF!)
            var row2 = new Panel { Size = new Size(1040, 210), BackColor = LumenTheme.Background };

            var bakeCard = new LumenCard { Location = new Point(0, 0), Size = new Size(514, 200) };
            bakeCard.Controls.Add(new Label { Text = T("Cách 2: Xuất hiệu ứng hiện tại thành file .GIF", "Method 2: Bake Current Effect to .GIF"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 12), AutoSize = true });
            bakeCard.Controls.Add(new Label { Text = T("Chọn 1 hiệu ứng ở trang Animations (Stream, Wave, Fire, Aurora...) cùng bảng màu bạn thích rồi bấm Xuất:", "Pick any animation + your 1–7 colours on the Animations page, then bake it into a shareable looping .GIF:"), ForeColor = LumenTheme.Muted, Location = new Point(16, 36), Size = new Size(480, 34) });
            _slBakeSec = AddLumenSlider(bakeCard, T("Độ dài GIF (giây)", "Duration (sec)"), 16, 76, 1, 6, 3, v => v + "s", _ => { });
            _slBakeFps = AddLumenSlider(bakeCard, "FPS", 260, 76, 10, 20, 18, v => v + " FPS", _ => { });
            _slBakeSec.Width = 230;
            _slBakeFps.Width = 230;
            var btnBake = new LumenButton { Text = T("✦ Tạo file .GIF từ hiệu ứng hiện tại", "✦ Bake Effect to .GIF"), Style = LumenButtonStyle.Primary, Location = new Point(16, 144), Size = new Size(265, 34) };
            btnBake.Click += (s, e) => BakeCurrentEffectToGif();
            bakeCard.Controls.Add(btnBake);

            var textCard = new LumenCard { Location = new Point(526, 0), Size = new Size(514, 200) };
            textCard.Controls.Add(new Label { Text = T("Cách 3: Tạo GIF Chữ Chạy LED (Scrolling Text)", "Method 3: Scrolling Text LED GIF"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 12), AutoSize = true });
            textCard.Controls.Add(new Label { Text = T("Nội dung chữ:", "Text:"), ForeColor = LumenTheme.Muted, Location = new Point(16, 46), AutoSize = true });
            _txtScrollText = new TextBox { Text = "AULA HUB", Location = new Point(112, 42), Width = 240, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI Semibold", 9.5f) };

            textCard.Controls.Add(new Label { Text = T("Màu chữ:", "Text:"), ForeColor = LumenTheme.Muted, Location = new Point(16, 86), AutoSize = true });
            _pnlTextCol = new Panel { Location = new Point(84, 82), Size = new Size(34, 24), BackColor = _scrollTextColor.ToDrawingColor(), BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
            _pnlTextCol.Click += (s, e) => PickColor(c => { _scrollTextColor = c; _pnlTextCol.BackColor = c.ToDrawingColor(); _swTextRainbow.Checked = false; }, _scrollTextColor);

            textCard.Controls.Add(new Label { Text = T("Nền:", "Bg:"), ForeColor = LumenTheme.Muted, Location = new Point(132, 86), AutoSize = true });
            _pnlTextBg = new Panel { Location = new Point(172, 82), Size = new Size(34, 24), BackColor = _scrollBgColor.ToDrawingColor(), BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
            _pnlTextBg.Click += (s, e) => PickColor(c => { _scrollBgColor = c; _pnlTextBg.BackColor = c.ToDrawingColor(); }, _scrollBgColor);

            _swTextRainbow = AddLabeledSwitch(textCard, T("Chữ cầu vồng", "Rainbow Text"), 226, 82, true, _ => { });

            var btnMakeText = new LumenButton { Text = T("✦ Tạo & Chạy GIF chữ chạy", "✦ Generate & Play Text GIF"), Style = LumenButtonStyle.ActivePill, Location = new Point(16, 144), Size = new Size(245, 34) };
            btnMakeText.Click += (s, e) => GenerateScrollingTextGif();
            textCard.Controls.AddRange(new Control[] { _txtScrollText, _pnlTextCol, _pnlTextBg, btnMakeText });

            row2.Controls.AddRange(new Control[] { bakeCard, textCard });
            stack.Controls.Add(painterCard);
            stack.Controls.Add(row2);
            root.Controls.Add(stack);
            return root;
        }

        private string GetCreatedGifsDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "AULA_GIFs");
        }

        private void InitMakerFrames()
        {
            int count = _activeModel != null ? _activeModel.Keys.Count : 80;
            _makerFrames.Clear();
            _makerFrames.Add(new MakerFrame(count, 140));
            _makerFrameIdx = 0;
            RefreshMakerList();
        }

        private void RefreshMakerList()
        {
            PublishTimeline();
            if (_lstMakerFrames == null) return;
            int sel = _makerFrameIdx;
            _lstMakerFrames.Items.Clear();
            for (int i = 0; i < _makerFrames.Count; i++)
                _lstMakerFrames.Items.Add(string.Format("Frame #{0}  ({1} ms)", i + 1, _makerFrames[i].DelayMs));
            if (sel >= 0 && sel < _lstMakerFrames.Items.Count) _lstMakerFrames.SelectedIndex = sel;
        }

        private void ShowMakerFrameOnCanvas()
        {
            if (_makerFrameIdx < 0 || _makerFrameIdx >= _makerFrames.Count || _activeModel == null) return;
            var f = _makerFrames[_makerFrameIdx];
            if (f.Colors.Length != _activeModel.Keys.Count) Array.Resize(ref f.Colors, _activeModel.Keys.Count);
            PublishTimeline();
            lock (_stateLock) { _previewBuffer = (RgbColor[])f.Colors.Clone(); }
            _kbCanvas.KeyColors = f.Colors;
            _kbCanvas.Invalidate();
            if (_isStreaming && _activePageId == "gifmaker" && _driver != null && _driver.Link != ConnectionLink.Simulated && !_swMakerPlay.Checked)
                HardwareAction(() => _driver.SendLiveFrame(f.Colors, true));
        }

        private void InsertTweenFrames()
        {
            if (_makerFrames.Count < 2)
            {
                MessageBox.Show(T("Cần ít nhất 2 frame để chèn hiệu ứng chuyển mượt (Tween).", "Need at least 2 frames to insert smooth tween frames."), "KeyLuma");
                return;
            }
            int nextIdx = (_makerFrameIdx + 1) % _makerFrames.Count;
            var a = _makerFrames[_makerFrameIdx];
            var b = _makerFrames[nextIdx];
            int steps = 3;
            int insertAt = _makerFrameIdx + 1;
            for (int s = 1; s <= steps; s++)
            {
                float t = (float)s / (steps + 1);
                var mid = new MakerFrame(a.Colors.Length, Math.Max(50, a.DelayMs / 2));
                for (int k = 0; k < a.Colors.Length && k < b.Colors.Length; k++)
                    mid.Colors[k] = RgbEngine.LerpColor(a.Colors[k], b.Colors[k], t);
                _makerFrames.Insert(insertAt++, mid);
            }
            RefreshMakerList();
        }

        private void ExportPaintedGif()
        {
            if (_activeModel == null || _makerFrames.Count == 0) return;
            try
            {
                string safeName = SanitizeFileName(_txtGifName.Text, "custom_led");
                string outPath = Path.Combine(GetCreatedGifsDir(), safeName + ".gif");
                var frames = new List<Tuple<byte[], int>>();
                foreach (var f in _makerFrames)
                {
                    byte[] rgb = AnimatedGifExporter.RenderKeysToRgb24(_activeModel, f.Colors, 160, 64);
                    frames.Add(Tuple.Create(rgb, f.DelayMs));
                }
                AnimatedGifExporter.SaveGif(outPath, 160, 64, frames);
                _swMakerPlay.Checked = false;
                RefreshGifLibrary();
                LoadGifFile(outPath);
                MessageBox.Show(T("Đã xuất file GIF LED thành công!\nĐường dẫn: ", "Exported LED GIF successfully!\nPath: ") + outPath, "KeyLuma");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Export GIF error: " + ex.Message, "KeyLuma");
            }
        }

        private void BakeCurrentEffectToGif()
        {
            if (_activeModel == null) return;
            try
            {
                int sec = _slBakeSec.Value;
                int fps = _slBakeFps.Value;
                int totalFrames = Math.Max(10, sec * fps);
                int delayMs = Math.Max(40, 1000 / fps);
                var cfgCopy = new RenderSettings
                {
                    Source = _render.Source == EffectSourceKind.GifAnimation ? EffectSourceKind.Stream : _render.Source,
                    Speed = _render.Speed, Brightness = _render.Brightness, Saturation = _render.Saturation,
                    Gamma = _render.Gamma, HueShiftDeg = _render.HueShiftDeg, Direction = _render.Direction,
                    FlipX = _render.FlipX, FlipY = _render.FlipY, Palette = new List<RgbColor>(_render.Palette)
                };
                var frames = new List<Tuple<byte[], int>>(totalFrames);
                var prev = new RgbColor[_activeModel.Keys.Count];
                var hw = new RgbColor[_activeModel.Keys.Count];
                int dummy;
                for (int i = 0; i < totalFrames; i++)
                {
                    RgbEngine.RenderFrame(_activeModel, null, cfgCopy, null, i * delayMs, -1, prev, hw, out dummy);
                    frames.Add(Tuple.Create(AnimatedGifExporter.RenderKeysToRgb24(_activeModel, prev, 160, 64), delayMs));
                }

                string outPath = Path.Combine(GetCreatedGifsDir(), string.Format("aula_{0}_{1:HHmmss}.gif", cfgCopy.Source.ToString().ToLower(), DateTime.Now));
                AnimatedGifExporter.SaveGif(outPath, 160, 64, frames);
                RefreshGifLibrary();
                LoadGifFile(outPath);
                MessageBox.Show(T("Đã tạo & phát file GIF hiệu ứng!\n", "Baked & playing effect GIF!\n") + outPath, "KeyLuma");
            }
            catch (Exception ex) { MessageBox.Show("Bake GIF error: " + ex.Message, "KeyLuma"); }
        }

        private void GenerateScrollingTextGif()
        {
            try
            {
                string txt = string.IsNullOrWhiteSpace(_txtScrollText.Text) ? "AULA HUB" : _txtScrollText.Text.Trim();
                var frames = AnimatedGifExporter.GenerateScrollingTextFrames(txt, _scrollTextColor, _scrollBgColor, _swTextRainbow.Checked, 160, 64, 18);
                string safe = SanitizeFileName("text_" + txt, "text_led");
                string outPath = Path.Combine(GetCreatedGifsDir(), safe + ".gif");
                AnimatedGifExporter.SaveGif(outPath, 160, 64, frames);
                RefreshGifLibrary();
                LoadGifFile(outPath);
                MessageBox.Show(T("Đã tạo & chạy GIF chữ chạy!\n", "Created & playing scrolling text GIF!\n") + outPath, "KeyLuma");
            }
            catch (Exception ex) { MessageBox.Show("Text GIF error: " + ex.Message, "KeyLuma"); }
        }

        private static string SanitizeFileName(string name, string fallback)
        {
            string s = (name ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            s = s.Replace(' ', '_');
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        // ===== PAGE 3: AUDIO REACTIVE =====
        private Panel BuildAudioPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };
            var topCard = new LumenCard { Location = new Point(0, 0), Size = new Size(1040, 128) };
            topCard.Controls.Add(new Label { Text = T("Nháy đèn theo nhạc máy tính (WASAPI Loopback · Hỗ trợ USB & 2.4GHz)", "System Audio Reactive (WASAPI Loopback · USB & 2.4GHz)"), Font = new Font("Segoe UI Semibold", 9.8f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 12), AutoSize = true });
            _lblAudioStatus = new Label { Text = "Initializing...", ForeColor = LumenTheme.Muted, Font = new Font("Consolas", 8.4f), Location = new Point(16, 38), Size = new Size(460, 20) };

            _swAudioActive = new LumenSwitch { Location = new Point(16, 74) };
            _swAudioActive.CheckedChanged += (s, e) =>
            {
                if (_swAudioActive.Checked)
                {
                    _audioEngine.Start();
                    _streamMode = StreamPipelineMode.AudioReactive;
                    if (_swLeagueActive != null) _swLeagueActive.Checked = false;
                    if (_swMakerPlay != null) _swMakerPlay.Checked = false;
                    _swLive.Checked = true;
                }
                else if (_streamMode == StreamPipelineMode.AudioReactive) _streamMode = StreamPipelineMode.AnimationsAndGif;
                UpdateSidebarBadges();
            };
            topCard.Controls.Add(new Label { Text = T("Bật phát Audio lên bàn phím", "Stream Audio to Keyboard"), ForeColor = LumenTheme.Foreground, Font = new Font("Segoe UI Semibold", 9f), Location = new Point(68, 77), AutoSize = true });
            _audioMeter = new AudioMeterControl { Location = new Point(496, 14), Size = new Size(526, 98) };
            topCard.Controls.AddRange(new Control[] { _lblAudioStatus, _swAudioActive, _audioMeter });

            var ctrlCard = new LumenCard { Location = new Point(0, 140), Size = new Size(1040, 266) };
            ctrlCard.Controls.Add(new Label { Text = T("Chế độ hiển thị (Lumen 75 Audio Modes)", "Audio Visualizer Mode"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 14), AutoSize = true });
            string[] modeNames = new[] { "Spectrum (Cột tần số)", "Mirror (Đối xứng giữa)", "Ripple (Sóng tâm)", "Pulse (Đập theo bass)" };
            _audioModeButtons = new LumenButton[4];
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var b = new LumenButton { Text = modeNames[i], Style = idx == 0 ? LumenButtonStyle.Primary : LumenButtonStyle.Outline, Location = new Point(16 + i * 248, 42), Size = new Size(238, 34) };
                b.Click += (s, e) => { lock (_stateLock) _audioCfg.Mode = (AudioVisualMode)idx; for (int j = 0; j < 4; j++) { _audioModeButtons[j].Style = (j == idx) ? LumenButtonStyle.Primary : LumenButtonStyle.Outline; _audioModeButtons[j].Invalidate(); } };
                _audioModeButtons[i] = b; ctrlCard.Controls.Add(b);
            }

            _slAudioGain = AddLumenSlider(ctrlCard, T("Độ nhạy (Gain)", "Gain"), 16, 94, 20, 400, 140, v => string.Format("{0:0.0}x", v / 100f), v => { lock (_stateLock) _audioCfg.Gain = v / 100f; });
            _slAudioSmooth = AddLumenSlider(ctrlCard, T("Độ mượt (Smoothness)", "Smoothness"), 326, 94, 1, 10, 4, v => v.ToString(), v => { lock (_stateLock) _audioCfg.Smoothness = v; });
            _slAudioBright = AddLumenSlider(ctrlCard, T("Độ sáng", "Brightness"), 636, 94, 10, 100, 100, v => v + "%", v => { lock (_stateLock) _audioCfg.Brightness = v / 100f; });

            _swAudioColorful = AddLabeledSwitch(ctrlCard, T("Chế độ cầu vồng (Colorful)", "Rainbow Colours"), 16, 158, true, on => { lock (_stateLock) _audioCfg.Colorful = on; _audioMeter.Colorful = on; });
            ctrlCard.Controls.Add(new Label { Text = T("Hoặc chọn bảng màu riêng (khi tắt cầu vồng):", "Custom Audio Colours (when Rainbow is off):"), ForeColor = LumenTheme.Muted, Font = new Font("Segoe UI", 8.5f), Location = new Point(16, 194), AutoSize = true });
            _pnlAudioColorChips = new FlowLayoutPanel { Location = new Point(16, 216), Size = new Size(500, 34), BackColor = LumenTheme.Card };
            RebuildPaletteChips(_pnlAudioColorChips, _audioCfg.Colors, () => { _audioMeter.Palette = _audioCfg.Colors; });
            ctrlCard.Controls.Add(_pnlAudioColorChips);

            root.Controls.AddRange(new Control[] { topCard, ctrlCard });
            return root;
        }

        // ===== PAGE 4: PER-KEY & MASK =====
        private Panel BuildPerKeyPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };
            var card = new LumenCard { Location = new Point(0, 0), Size = new Size(1040, 290) };

            card.Controls.Add(new Label { Text = T("Click hoặc kéo chuột trên bàn phím phía trên để tô màu tĩnh (đè lên GIF), tắt phím, hoặc xoá về GIF. Chuột phải để xoá nhanh.", "Click or drag on the keyboard above to paint static keys, turn keys off, or erase back to live GIF."), ForeColor = LumenTheme.Muted, Location = new Point(16, 14), Size = new Size(980, 24) });
            _btnBrushStatic = new LumenButton { Text = T("✎ Tô màu tĩnh (Đè GIF)", "✎ Paint Static"), Style = LumenButtonStyle.Primary, Location = new Point(16, 48), Size = new Size(176, 32) };
            _btnBrushOff = new LumenButton { Text = T("⊘ Tắt LED phím", "⊘ Turn Key Off"), Style = LumenButtonStyle.Outline, Location = new Point(200, 48), Size = new Size(146, 32) };
            _btnBrushAnim = new LumenButton { Text = T("✦ Xoá về GIF", "✦ Erase to GIF"), Style = LumenButtonStyle.Outline, Location = new Point(354, 48), Size = new Size(140, 32) };

            Action<KeyMaskMode> setBrush = m =>
            {
                _activeBrushMode = m;
                _btnBrushStatic.Style = m == KeyMaskMode.StaticColor ? LumenButtonStyle.Primary : LumenButtonStyle.Outline;
                _btnBrushOff.Style = m == KeyMaskMode.Off ? LumenButtonStyle.Primary : LumenButtonStyle.Outline;
                _btnBrushAnim.Style = m == KeyMaskMode.Animated ? LumenButtonStyle.Primary : LumenButtonStyle.Outline;
                _btnBrushStatic.Invalidate(); _btnBrushOff.Invalidate(); _btnBrushAnim.Invalidate();
            };
            _btnBrushStatic.Click += (s, e) => setBrush(KeyMaskMode.StaticColor);
            _btnBrushOff.Click += (s, e) => setBrush(KeyMaskMode.Off);
            _btnBrushAnim.Click += (s, e) => setBrush(KeyMaskMode.Animated);

            card.Controls.Add(new Label { Text = T("Màu cọ:", "Brush:"), ForeColor = LumenTheme.Muted, Location = new Point(16, 102), AutoSize = true });
            _pnlBrushSwatch = new Panel { Location = new Point(78, 96), Size = new Size(42, 28), BackColor = _brushColor.ToDrawingColor(), BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
            _pnlBrushSwatch.Click += (s, e) => PickColor(c => { _brushColor = c; _pnlBrushSwatch.BackColor = c.ToDrawingColor(); setBrush(KeyMaskMode.StaticColor); }, _brushColor);

            Color[] swatches = new[] { Color.White, Color.FromArgb(255, 45, 85), Color.FromArgb(255, 110, 0), Color.FromArgb(255, 215, 0), Color.FromArgb(34, 197, 94), Color.FromArgb(0, 225, 255), Color.FromArgb(59, 130, 246), Color.FromArgb(139, 92, 246), Color.FromArgb(236, 72, 153), Color.FromArgb(255, 175, 205) };
            for (int i = 0; i < swatches.Length; i++)
            {
                Color sc = swatches[i];
                var sw = new Panel { Location = new Point(132 + i * 32, 98), Size = new Size(24, 24), BackColor = sc, BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
                sw.Click += (s, e) => { _brushColor = RgbColor.FromDrawingColor(sc); _pnlBrushSwatch.BackColor = sc; setBrush(KeyMaskMode.StaticColor); };
                card.Controls.Add(sw);
            }

            card.Controls.Add(new Label { Text = T("Tô nhanh theo cụm phím:", "Quick Paint Key Groups:"), ForeColor = LumenTheme.Muted, Location = new Point(16, 144), AutoSize = true });
            var grpFlow = new FlowLayoutPanel { Location = new Point(14, 168), Size = new Size(1000, 40), BackColor = LumenTheme.Card };
            AddGroupBtn(grpFlow, "WASD", new[] { 26, 4, 22, 7 });
            AddGroupBtn(grpFlow, T("Mũi tên", "Arrows"), new[] { 82, 80, 81, 79 });
            AddGroupBtn(grpFlow, "F1–F12", Enumerable.Range(58, 12).ToArray());
            AddGroupBtn(grpFlow, "1–0", Enumerable.Range(30, 10).ToArray());
            AddGroupBtn(grpFlow, "QWER + DF", new[] { 20, 26, 8, 21, 7, 9 });
            AddGroupBtn(grpFlow, "Modifiers", new[] { 41, 43, 57, 225, 224, 227, 226, 44, 230, 175, 228, 229, 40, 42 });

            var btnFill = new LumenButton { Text = T("Tô toàn bộ phím", "Fill All Keys"), Style = LumenButtonStyle.Secondary, Location = new Point(16, 224), Size = new Size(148, 34) };
            btnFill.Click += (s, e) => { if (_activeModel == null) return; lock (_stateLock) foreach (var k in _activeModel.Keys) _keyOverrides[k.Code] = new KeyOverride { Mode = KeyMaskMode.StaticColor, StaticRgb = _brushColor }; _kbCanvas.Invalidate(); };
            var btnClear = new LumenButton { Text = T("Xoá hết Mask (100% GIF)", "Clear All Masks"), Style = LumenButtonStyle.Destructive, Location = new Point(174, 224), Size = new Size(188, 34) };
            btnClear.Click += (s, e) => { lock (_stateLock) _keyOverrides.Clear(); _kbCanvas.Invalidate(); };
            var btnSavePerm = new LumenButton { Text = T("Lưu vĩnh viễn lên phím", "Save Static to Keyboard"), Style = LumenButtonStyle.Primary, Location = new Point(372, 224), Size = new Size(206, 34) };
            btnSavePerm.Click += (s, e) => SaveCurrentFrameStatic();

            card.Controls.AddRange(new Control[] { _btnBrushStatic, _btnBrushOff, _btnBrushAnim, _pnlBrushSwatch, grpFlow, btnFill, btnClear, btnSavePerm });
            root.Controls.Add(card);
            return root;
        }

        private void AddGroupBtn(FlowLayoutPanel host, string label, int[] codes)
        {
            var b = new LumenButton { Text = label, Style = LumenButtonStyle.Outline, Size = new Size(94, 30), Margin = new Padding(3) };
            b.Click += (s, e) => { lock (_stateLock) foreach (int c in codes) _keyOverrides[c] = new KeyOverride { Mode = _activeBrushMode, StaticRgb = _brushColor }; _kbCanvas.Invalidate(); };
            host.Controls.Add(b);
        }

        // ===== PAGE 5: HARDWARE LIGHTING =====
        private Panel BuildLightingPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };
            var card = new LumenCard { Location = new Point(0, 0), Size = new Size(1040, 290) };
            card.Controls.Add(new Label { Text = T("Hiệu ứng gốc trong chip bàn phím (hỗ trợ cả USB-C & 2.4GHz Dongle)", "On-Board Hardware Firmware Effects (USB-C & 2.4GHz Dongle)"), Font = new Font("Segoe UI Semibold", 9.6f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 14), AutoSize = true });

            card.Controls.Add(new Label { Text = T("Chế độ:", "Effect:"), ForeColor = LumenTheme.Muted, Location = new Point(16, 54), AutoSize = true });
            _cbHwMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, FlatStyle = FlatStyle.Flat, Location = new Point(84, 50), Width = 230 };
            card.Controls.Add(new Label { Text = T("Hướng:", "Dir:"), ForeColor = LumenTheme.Muted, Location = new Point(332, 54), AutoSize = true });
            _cbHwDir = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, FlatStyle = FlatStyle.Flat, Location = new Point(386, 50), Width = 110 };
            _cbHwDir.Items.AddRange(new object[] { "Left", "Right", "Up", "Down" }); _cbHwDir.SelectedIndex = 0;

            _swHwColorful = AddLabeledSwitch(card, T("Cầu vồng", "Colorful"), 520, 50, true, _ => { });
            card.Controls.Add(new Label { Text = T("Màu đơn:", "Color:"), ForeColor = LumenTheme.Muted, Location = new Point(680, 54), AutoSize = true });
            _pnlHwColor = new Panel { Location = new Point(748, 49), Size = new Size(44, 26), BackColor = _hwColor.ToDrawingColor(), BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand };
            _pnlHwColor.Click += (s, e) => PickColor(c => { _hwColor = c; _pnlHwColor.BackColor = c.ToDrawingColor(); _swHwColorful.Checked = false; }, _hwColor);

            _slHwBright = AddLumenSlider(card, T("Độ sáng gốc", "Hardware Brightness"), 16, 98, 0, 5, 5, v => v.ToString(), _ => { });
            _slHwSpeed = AddLumenSlider(card, T("Tốc độ gốc", "Hardware Speed"), 320, 98, 0, 5, 3, v => v.ToString(), _ => { });

            var btnApplyHw = new LumenButton { Text = T("Áp dụng hiệu ứng gốc (Dừng Live)", "Apply Hardware Effect"), Style = LumenButtonStyle.Primary, Location = new Point(16, 158), Size = new Size(248, 34) };
            btnApplyHw.Click += (s, e) =>
            {
                if (_driver == null || _cbHwMode.SelectedItem == null) return;
                _swLive.Checked = false;
                var m = (BuiltInModeDef)_cbHwMode.SelectedItem;
                bool ok = HardwareAction(() => _driver.SetBuiltInMode(m.Mode, _hwColor, _swHwColorful.Checked, _slHwBright.Value, _slHwSpeed.Value, _cbHwDir.SelectedIndex));
                _lastDriverNote = ok ? m.Name : T("Chưa ghi được hiệu ứng. Kiểm tra kết nối.", "Could not apply hardware effect.");
                if (ConnectionChanged != null) ConnectionChanged();
            };

            card.Controls.Add(new Label { Text = T("Thanh LED bên hông (S75 Pro):", "Side Light Bar (S75 Pro):"), ForeColor = LumenTheme.Foreground, Font = new Font("Segoe UI Semibold", 9.2f), Location = new Point(16, 222), AutoSize = true });
            _cbSideBar = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, FlatStyle = FlatStyle.Flat, Location = new Point(228, 218), Width = 175 };
            _cbSideBar.Items.AddRange(new object[] { "32 - Flowing", "33 - Red", "34 - Blue", "35 - Neon", "36 - Off" }); _cbSideBar.SelectedIndex = 0;

            var btnBar = new LumenButton { Text = T("Áp dụng thanh LED", "Apply Side Bar"), Style = LumenButtonStyle.Secondary, Location = new Point(416, 216), Size = new Size(156, 30) };
            btnBar.Click += (s, e) => { if (_driver == null || !_driver.SupportsSideBar) { MessageBox.Show(T("Phím hiện tại không hỗ trợ thanh LED.", "Side bar not supported."), "KeyLuma"); return; } if (!HardwareAction(() => _driver.SetSideBar(32 + _cbSideBar.SelectedIndex))) MessageBox.Show("Chưa ghi được thanh LED. Kiểm tra kết nối.", "KeyLuma"); };

            card.Controls.AddRange(new Control[] { _cbHwMode, _cbHwDir, _pnlHwColor, btnApplyHw, _cbSideBar, btnBar });
            root.Controls.Add(card);
            return root;
        }

        // ===== PAGE 6: SCREEN (TFT) =====
        private Panel BuildScreenPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };
            var card = new LumenCard { Location = new Point(0, 0), Size = new Size(1040, 320) };
            _pbScreenPreview = new PictureBox { Location = new Point(18, 18), Size = new Size(158, 280), BackColor = Color.Black, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
            int x = 200;
            _lblScreenInfo = new Label { Text = T("Chọn GIF/Ảnh cho màn hình TFT (S75 Pro / Nova 75 / F75 Max / L99 — tải màn hình cần USB-C).", "Select a GIF/image for the TFT display (screen upload requires USB-C)."), ForeColor = LumenTheme.Muted, Location = new Point(x, 18), Size = new Size(760, 24) };

            var btnPick = new LumenButton { Text = T("Chọn GIF / Ảnh màn hình...", "Select Screen GIF..."), Style = LumenButtonStyle.Primary, Location = new Point(x, 48), Size = new Size(205, 32) };
            btnPick.Click += (s, e) => { using (var ofd = new OpenFileDialog { Filter = "GIF / Images|*.gif;*.png;*.jpg;*.jpeg;*.bmp" }) { if (ofd.ShowDialog() == DialogResult.OK) { _screenImagePath = ofd.FileName; RebuildScreenPreview(); } } };

            var btnClock = new LumenButton { Text = T("Đồng bộ đồng hồ (USB & 2.4G)", "Sync Clock (USB & 2.4G)"), Style = LumenButtonStyle.Outline, Location = new Point(x + 216, 48), Size = new Size(216, 32) };
            btnClock.Click += (s, e) => { if (_driver == null || !_driver.SupportsClockSync) { MessageBox.Show(T("Thiết bị chưa hỗ trợ Sync Clock.", "Not supported."), "KeyLuma"); return; } bool ok = HardwareAction(() => _driver.SyncClock(1)); MessageBox.Show(ok ? T("Đã đồng bộ giờ thành công!", "Clock synced!") : T("Lỗi đồng bộ giờ.", "Sync failed."), "KeyLuma"); };

            _swScreenCover = AddLabeledSwitch(card, T("Lấp đầy khung hình (Cover)", "Cover Fill"), x, 94, true, _ => RebuildScreenPreview());
            _slScreenZoom = AddLumenSlider(card, "Zoom", x, 130, 50, 250, 100, v => v + "%", _ => RebuildScreenPreview());
            _slScreenFrames = AddLumenSlider(card, T("Số khung tối đa", "Max Frames"), x + 310, 130, 1, 141, 80, v => v + " f", _ => RebuildScreenPreview());
            _slScreenPanX = AddLumenSlider(card, "Pan X", x, 180, -100, 100, 0, v => v + "%", _ => RebuildScreenPreview());
            _slScreenPanY = AddLumenSlider(card, "Pan Y", x + 310, 180, -100, 100, 0, v => v + "%", _ => RebuildScreenPreview());

            _btnScreenUpload = new LumenButton { Text = T("Tải GIF lên màn hình TFT", "Upload to TFT Screen"), Style = LumenButtonStyle.ActivePill, Location = new Point(x, 248), Size = new Size(220, 36) };
            _btnScreenUpload.Click += (s, e) => UploadScreenGifAsync();
            _pbScreenUpload = new ProgressBar { Location = new Point(x + 234, 254), Size = new Size(340, 24), Minimum = 0, Maximum = 100 };

            card.Controls.AddRange(new Control[] { _pbScreenPreview, _lblScreenInfo, btnPick, btnClock, _btnScreenUpload, _pbScreenUpload });
            root.Controls.Add(card);
            return root;
        }

        // ===== PAGE 7: GAMES (LOL) =====
        private Panel BuildGamesPage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };
            var card = new LumenCard { Location = new Point(0, 0), Size = new Size(1040, 270) };
            card.Controls.Add(new Label { Text = T("League of Legends — Live Client RGB (Hỗ trợ USB-C & 2.4GHz trên S75 Pro, F75, Nova 75)", "League of Legends — Live Client RGB (USB-C & 2.4GHz on S75 Pro, F75, Nova 75)"), Font = new Font("Segoe UI Semibold", 9.8f), ForeColor = LumenTheme.Foreground, Location = new Point(16, 14), AutoSize = true });

            _swLeagueActive = AddLabeledSwitch(card, T("Bật đồng bộ League of Legends (127.0.0.1:2999)", "Enable League of Legends Live Sync"), 16, 48, false, on =>
            {
                if (on) { _leagueEngine.Start(); _streamMode = StreamPipelineMode.LeagueOfLegends; _swAudioActive.Checked = false; if (_swMakerPlay != null) _swMakerPlay.Checked = false; _swLive.Checked = true; }
                else { _leagueEngine.Stop(); if (_streamMode == StreamPipelineMode.LeagueOfLegends) _streamMode = StreamPipelineMode.AnimationsAndGif; }
                UpdateSidebarBadges();
            });
            _lblLeagueStatus = new Label { Text = "Waiting for match...", ForeColor = LumenTheme.Amber, Font = new Font("Consolas", 8.8f), Location = new Point(16, 86), Size = new Size(760, 22) };
            card.Controls.Add(new Label { Text = T("• Hàng phím 1–0: Thanh Máu (Xanh lá → Đỏ)\r\n• Hàng phím F1–F12: Thanh Mana / Nội năng (Xanh dương)\r\n• Q W E R: Kỹ năng (Vàng) · D F: Phép bổ trợ (Cam)\r\n• Sự kiện Kill / Multikill / Ace / Dragon / Baron: Hiệu ứng chớp & sóng!", "• Keys 1–0: Health bar · F1–F12: Resource bar · QWER/DF: Abilities\r\n• Kill / Multikill / Ace / Dragon / Baron trigger flash & wave effects!"), ForeColor = LumenTheme.Muted, Location = new Point(16, 116), Size = new Size(960, 76) });

            var b1 = new LumenButton { Text = "Test Kill (Gold)", Style = LumenButtonStyle.Outline, Location = new Point(16, 206), Size = new Size(150, 32) };
            b1.Click += (s, e) => { _swLeagueActive.Checked = true; _leagueEngine.TriggerDemoEvent("kill"); };
            var b2 = new LumenButton { Text = "Test Death (Red)", Style = LumenButtonStyle.Outline, Location = new Point(176, 206), Size = new Size(150, 32) };
            b2.Click += (s, e) => { _swLeagueActive.Checked = true; _leagueEngine.TriggerDemoEvent("death"); };
            var b3 = new LumenButton { Text = "Test Baron (Wave)", Style = LumenButtonStyle.Outline, Location = new Point(336, 206), Size = new Size(160, 32) };
            b3.Click += (s, e) => { _swLeagueActive.Checked = true; _leagueEngine.TriggerDemoEvent("baron"); };

            card.Controls.AddRange(new Control[] { _lblLeagueStatus, b1, b2, b3 });
            root.Controls.Add(card);
            return root;
        }

        // ===== PAGE 8: DEVICE, 2.4G WIRELESS & CALIBRATOR =====
        private Panel BuildDevicePage()
        {
            var root = new Panel { BackColor = LumenTheme.Background, AutoScroll = true };

            var left = new LumenCard { Location = new Point(0, 0), Size = new Size(504, 468) };
            left.Controls.Add(new Label { Text = T("1. Chế độ truyền LED 2.4GHz không dây (Không cần dây)", "1. 2.4GHz Wireless Dongle LED Streaming"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(14, 12), AutoSize = true });
            _swTurbo24G = AddLabeledSwitch(left, T("Turbo 2.4GHz (F75 ~18 FPS · S75 Pro / Nova 75 ~14 FPS)", "Turbo 2.4GHz (F75 ~18 FPS · S75 Pro / Nova 75 ~14 FPS)"), 14, 38, _settings.TurboWireless24G, on =>
            {
                _settings.TurboWireless24G = on;
                _settings.Save();
                if (_driver != null) _driver.TurboWireless = on;
            });

            left.Controls.Add(new Label { Text = T("2. Chống xung đột App AULA (Conflict Guard)", "2. Competing App Conflict Guard"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(14, 76), AutoSize = true });
            _lblConflictStatus = new Label { Text = "...", ForeColor = LumenTheme.Emerald, Location = new Point(14, 100), Size = new Size(326, 22) };
            _btnKillConflicts = new LumenButton { Text = T("Tắt app xung đột", "Stop Competing"), Style = LumenButtonStyle.Destructive, Location = new Point(348, 94), Size = new Size(140, 30) };
            _btnKillConflicts.Click += (s, e) => { int k = VendorConflictGuard.RequestCloseCompetingApps(); RefreshConflictStatus(); if (k > 0) ScanAndConnect(false); };

            left.Controls.Add(new Label { Text = T("3. Cân chỉnh màu RGB (Chỉnh lệch màu switch)", "3. RGB Color Calibration (Switch Tint)"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(14, 138), AutoSize = true });
            _slCalibR = AddLumenSlider(left, "Red (R)", 14, 160, 10, 100, (int)Math.Round(_settings.CalibR * 100), v => v + "%", v => { _settings.CalibR = v / 100f; lock (_stateLock) _render.CalibR = _settings.CalibR; _settings.Save(); });
            _slCalibG = AddLumenSlider(left, "Green (G)", 14, 204, 10, 100, (int)Math.Round(_settings.CalibG * 100), v => v + "%", v => { _settings.CalibG = v / 100f; lock (_stateLock) _render.CalibG = _settings.CalibG; _settings.Save(); });
            _slCalibB = AddLumenSlider(left, "Blue (B)", 14, 248, 10, 100, (int)Math.Round(_settings.CalibB * 100), v => v + "%", v => { _settings.CalibB = v / 100f; lock (_stateLock) _render.CalibB = _settings.CalibB; _settings.Save(); });

            left.Controls.Add(new Label { Text = T("4. Hiệu chuẩn LED Index (Nova 75 / F75 Max / F99 Pro)", "4. Interactive LED Index Calibrator"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(14, 304), AutoSize = true });
            _swCalibMode = AddLabeledSwitch(left, T("Hiện số LED Index trên bàn phím phía trên", "Show LED Indices on Keyboard"), 14, 330, false, on => { _kbCanvas.ShowLedIndices = on; _kbCanvas.Invalidate(); });
            _lblCalibKey = new Label { Text = T("Click 1 phím phía trên để chỉnh LED Index...", "Click any key above to remap its LED index..."), ForeColor = LumenTheme.Muted, Location = new Point(14, 364), Size = new Size(468, 20) };
            _numCalibLed = new NumericUpDown { Location = new Point(14, 392), Width = 78, Minimum = 0, Maximum = 140, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground };
            var btnTest = new LumenButton { Text = T("Test sáng phím", "Test LED"), Style = LumenButtonStyle.Primary, Location = new Point(102, 390), Size = new Size(124, 30) };
            btnTest.Click += (s, e) => TestCalibratedKey();
            var btnSaveLed = new LumenButton { Text = T("Lưu LED Index", "Save LED"), Style = LumenButtonStyle.ActivePill, Location = new Point(234, 390), Size = new Size(118, 30) };
            btnSaveLed.Click += (s, e) => SaveCalibratedKey();
            var btnResetLed = new LumenButton { Text = T("Mặc định", "Reset"), Style = LumenButtonStyle.Outline, Location = new Point(360, 390), Size = new Size(110, 30) };
            btnResetLed.Click += (s, e) => { if (_activeModel == null) return; _settings.ModelLightOverrides.Remove(_activeModel.Id); _settings.Save(); ScanAndConnect(false); };

            left.Controls.AddRange(new Control[] { _lblConflictStatus, _btnKillConflicts, _lblCalibKey, _numCalibLed, btnTest, btnSaveLed, btnResetLed });

            var right = new LumenCard { Location = new Point(516, 0), Size = new Size(524, 468) };
            right.Controls.Add(new Label { Text = T("5. Gán VID:PID tuỳ chỉnh (Nova 75 / Phím AULA 2.4G khác)", "5. Custom HID Binder (Nova 75 / Other AULA Boards)"), Font = new Font("Segoe UI Semibold", 9.4f), ForeColor = LumenTheme.Foreground, Location = new Point(14, 12), AutoSize = true });
            right.Controls.Add(new Label { Text = T("Chọn thiết bị Vendor HID bên dưới rồi gán giao thức Aula04 (Sonix) hoặc G5kb (Sinowealth) và chọn usb hoặc dongle:", "Select a Vendor HID device below and bind it to Aula04 or G5kb (usb or dongle):"), ForeColor = LumenTheme.Muted, Location = new Point(14, 36), Size = new Size(494, 34) });

            _lstRawHids = new ListBox { Location = new Point(14, 74), Size = new Size(494, 286), BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, Font = new Font("Consolas", 8.2f), BorderStyle = BorderStyle.FixedSingle };
            _cbBindModel = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, FlatStyle = FlatStyle.Flat, Location = new Point(14, 372), Width = 112 };
            _cbBindModel.Items.AddRange(new object[] { "nova75", "s75pro", "f75", "f75max", "f99pro", "l99" }); _cbBindModel.SelectedIndex = 0;
            _cbBindProto = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, FlatStyle = FlatStyle.Flat, Location = new Point(134, 372), Width = 104 };
            _cbBindProto.Items.AddRange(new object[] { "Aula04", "G5kb" }); _cbBindProto.SelectedIndex = 0;
            _cbBindRole = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = LumenTheme.Background, ForeColor = LumenTheme.Foreground, FlatStyle = FlatStyle.Flat, Location = new Point(246, 372), Width = 84 };
            _cbBindRole.Items.AddRange(new object[] { "dongle", "usb" }); _cbBindRole.SelectedIndex = 0;

            var btnBind = new LumenButton { Text = T("Gán & Kết nối", "Bind"), Style = LumenButtonStyle.Primary, Location = new Point(338, 370), Size = new Size(102, 30) };
            btnBind.Click += (s, e) => BindSelectedHid();
            var btnClearBinds = new LumenButton { Text = T("Xoá", "Clear"), Style = LumenButtonStyle.Outline, Location = new Point(446, 370), Size = new Size(62, 30) };
            btnClearBinds.Click += (s, e) => { _settings.CustomBindings.Clear(); _settings.Save(); ScanAndConnect(false); };

            right.Controls.AddRange(new Control[] { _lstRawHids, _cbBindModel, _cbBindProto, _cbBindRole, btnBind, btnClearBinds });
            var lang = new LumenButton { Text = IsVi ? "Studio · Tiếng Việt" : "Studio · English", Location = new Point(14, 422), Size = new Size(180, 30), Style = LumenButtonStyle.Outline };
            lang.Click += (s, e) => { _settings.Language = IsVi ? "en" : "vi"; _settings.Save(); lang.Text = IsVi ? "Studio · Tiếng Việt" : "Studio · English"; MessageBox.Show(T("Mở lại KeyLuma để áp dụng ngôn ngữ Studio.", "Restart KeyLuma to apply the Studio language."), "KeyLuma"); };
            right.Controls.Add(lang);
            root.Controls.AddRange(new Control[] { left, right });
            return root;
        }

        // ===== SHARED ACTIONS =====

        private void SelectEffectKind(EffectSourceKind kind)
        {
            lock (_stateLock) { _render.Source = kind; _forcedFrame = -1; }
            _streamMode = StreamPipelineMode.AnimationsAndGif;
            if (!_isStreaming) _forcedFrame = 0;
            if (_swAudioActive != null) _swAudioActive.Checked = false;
            if (_swLeagueActive != null) _swLeagueActive.Checked = false;
            if (_swMakerPlay != null) _swMakerPlay.Checked = false;
            foreach (var ec in _effectCards) { ec.Selected = (ec.EffectKind == kind); ec.Invalidate(); }
            UpdateSidebarBadges();
        }

        private void RebuildPaletteChips(FlowLayoutPanel host, List<RgbColor> palette, Action onChanged)
        {
            host.Controls.Clear();
            for (int i = 0; i < palette.Count; i++)
            {
                int idx = i;
                var chip = new Panel { Size = new Size(28, 24), BackColor = palette[i].ToDrawingColor(), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(2), Cursor = Cursors.Hand };
                chip.MouseClick += (s, e) =>
                {
                    if (e.Button == MouseButtons.Right && palette.Count > 1) { lock (_stateLock) palette.RemoveAt(idx); RebuildPaletteChips(host, palette, onChanged); onChanged(); }
                    else if (e.Button == MouseButtons.Left) PickColor(c => { lock (_stateLock) palette[idx] = c; chip.BackColor = c.ToDrawingColor(); onChanged(); }, palette[idx]);
                };
                host.Controls.Add(chip);
            }
            if (palette.Count < 7)
            {
                var addBtn = new LumenButton { Text = "+", Style = LumenButtonStyle.Outline, Size = new Size(28, 24), Margin = new Padding(2) };
                addBtn.Click += (s, e) => PickColor(c => { lock (_stateLock) palette.Add(c); RebuildPaletteChips(host, palette, onChanged); onChanged(); }, new RgbColor(0, 210, 255));
                host.Controls.Add(addBtn);
            }
        }

        private void UpdateSidebarBadges()
        {
            if (_swLive != null) _swLive.AccessibleDescription = _isStreaming ? "Bật" : "Tắt";
        }

        private void ScanAndConnect(bool preferModel)
        {
            if (Uploading) return;
            bool unsupported;
            _devices = DeviceScanner.ScanConnected(_settings, out _rawHids, out unsupported);
            _rebuilding = true;
            try
            {
                _cbDevice.Items.Clear();
                _cbDevice.Items.AddRange(_devices.Cast<object>().ToArray());
                _lstRawHids.Items.Clear();
                _lstRawHids.Items.AddRange(_rawHids.Where(h => h.UsagePage >= 0xff00).Cast<object>().ToArray());
                _cbDevice.SelectedItem = DeviceScanner.Pick(_devices, _requestedModel, _manualModel, _settings.ConnectionPref);
            }
            finally { _rebuilding = false; }
            RefreshConflictStatus();
            ConnectSelectedDevice();
        }

        private void ConnectSelectedDevice()
        {
            var chosen = _cbDevice.SelectedItem as DiscoveredDevice;
            if (chosen == null) return;

            IKeyboardDriver oldDrv;
            lock (_stateLock) { oldDrv = _driver; _driver = null; }
            if (oldDrv != null) { try { oldDrv.Dispose(); } catch { } }

            bool differentModel = _activeModel == null || _activeModel.Id != chosen.Model.Id;
            if (differentModel) _swLive.Checked = false;
            string conflict = KeyLuma.KeyboardService.RunningWriter();
            IKeyboardDriver next = conflict == null || chosen.Link == ConnectionLink.Simulated ? DeviceScanner.Connect(chosen, _rawHids, _settings) : null;
            if (next == null)
            {
                next = new SimulatedDriver(chosen.Model);
                _lastDriverNote = conflict == null ? T("Không mở được cổng. Kiểm tra cáp hoặc đánh thức bàn phím.", "Cannot open keyboard port.") : "Hãy thoát " + conflict + " để kết nối.";
            }
            else if (next.Link == ConnectionLink.Simulated)
                _lastDriverNote = KeyLuma.NativeLighting.HasBluetoothModel(chosen.Model.Id)
                    ? T("Windows thấy Bluetooth. Cắm USB-C hoặc bật đầu thu 2.4 GHz để phát LED.", "Bluetooth detected. Use USB-C or the receiver to stream LEDs.")
                    : T("Cắm USB-C hoặc đầu thu 2.4 GHz. KeyLuma sẽ tự nhận lại.", "Connect USB-C or a receiver to reconnect automatically.");
            else _lastDriverNote = next.StatusText;
            _sendFailures = 0;

            lock (_stateLock)
            {
                _driver = next;
                _activeModel = next.Model;
                _previewBuffer = new RgbColor[_activeModel.Keys.Count];
                _hwBuffer = new RgbColor[_activeModel.Keys.Count];
            }

            _kbCanvas.SetModel(_activeModel);
            _kbCanvas.KeyOverrides = _keyOverrides;
            if (differentModel) SetMakerModel(chosen.Model.Id);
            _requestedModel = chosen.Model.Id;

            _cbHwMode.Items.Clear();
            foreach (var m in _activeModel.BuiltInModes) _cbHwMode.Items.Add(m);
            if (_cbHwMode.Items.Count > 0) _cbHwMode.SelectedIndex = 0;
            _slHwBright.Maximum = _activeModel.MaxBrightness; _slHwBright.Value = _activeModel.MaxBrightness;
            _slHwSpeed.Maximum = _activeModel.MaxSpeed; _slHwSpeed.Value = Math.Min(3, _activeModel.MaxSpeed);

            if (next.Link == ConnectionLink.Dongle24G && _slFps.Value > next.RecommendedMaxFps)
                _slFps.Value = next.RecommendedMaxFps;

            UpdateConnectionPill();
            RefreshModelCardsState();
            if (ConnectionChanged != null) ConnectionChanged();
        }

        private void UpdateConnectionPill()
        {
            if (_driver == null) return;
            if (_driver.Link == ConnectionLink.Usb)
            {
                _lblConnPill.BackColor = Color.FromArgb(20, 83, 45);
                _lblConnPill.ForeColor = Color.FromArgb(134, 239, 172);
                _lblConnPill.Text = "USB-C · " + _driver.RecommendedMaxFps + " FPS";
            }
            else if (_driver.Link == ConnectionLink.Dongle24G)
            {
                int? bat = null;
                HardwareAction(() => { bat = _driver.ReadBattery(); return bat.HasValue; });
                _lblConnPill.BackColor = Color.FromArgb(113, 63, 18);
                _lblConnPill.ForeColor = Color.FromArgb(253, 224, 71);
                _lblConnPill.Text = bat.HasValue ? string.Format("2.4G · {0}% · {1} FPS", bat.Value, _driver.RecommendedMaxFps) : ("2.4G · " + _driver.RecommendedMaxFps + " FPS");
            }
            else
            {
                _lblConnPill.BackColor = LumenTheme.Secondary;
                _lblConnPill.ForeColor = LumenTheme.Muted;
                _lblConnPill.Text = T("Xem trước", "Preview");
            }
        }

        private void RefreshConflictStatus()
        {
            if (_lblConflictStatus == null) return;
            var comps = VendorConflictGuard.FindCompetingApps();
            if (comps.Count == 0)
            {
                _lblConflictStatus.ForeColor = LumenTheme.Emerald;
                _lblConflictStatus.Text = T("Sạch sẽ: Không có app AULA nào tranh chấp HID.", "Clean: No competing AULA apps running.");
                _btnKillConflicts.Enabled = false;
            }
            else
            {
                _lblConflictStatus.ForeColor = LumenTheme.Amber;
                _lblConflictStatus.Text = T("Đang chạy: ", "Running: ") + string.Join(", ", comps.Select(p => p.ProcessName).Distinct().ToArray());
                _btnKillConflicts.Enabled = true;
            }
            foreach (var process in comps) process.Dispose();
        }

        private void RefreshGifLibrary()
        {
            _gifPaths.Clear();
            _lstGifs.Items.Clear();
            _gifPaths.Add(AuroraId);
            _lstGifs.Items.Add(T("Sóng cực quang · GIF mẫu", "Aurora waves · sample GIF"));

            var dirs = new List<string>
            {
                GetCreatedGifsDir(),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                @"C:\Program Files (x86)\S75Pro\gif\S75Pro"
            };
            if (!string.IsNullOrEmpty(_settings.CustomGifFolder) && Directory.Exists(_settings.CustomGifFolder))
                dirs.Insert(0, _settings.CustomGifFolder);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in dirs)
            {
                if (_gifPaths.Count >= 140 || !Directory.Exists(dir)) continue;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*.gif", String.Equals(dir, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), StringComparison.OrdinalIgnoreCase) ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories))
                    {
                        if (seen.Add(f)) { _gifPaths.Add(f); _lstGifs.Items.Add(Path.GetFileName(f)); }
                        if (_gifPaths.Count >= 140) break;
                    }
                }
                catch { }
            }
        }

        private void BrowseAndLoadGif()
        {
            using (var ofd = new OpenFileDialog { Filter = "Animated GIF / Images|*.gif;*.png;*.jpg;*.jpeg;*.bmp" })
            {
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    int idx = _gifPaths.FindIndex(path => string.Equals(path, ofd.FileName, StringComparison.OrdinalIgnoreCase));
                    if (idx < 0) { _gifPaths.Insert(0, ofd.FileName); _lstGifs.Items.Insert(0, Path.GetFileName(ofd.FileName)); idx = 0; }
                    if (_lstGifs.SelectedIndex == idx) LoadGifFile(ofd.FileName);
                    else _lstGifs.SelectedIndex = idx;
                }
            }
        }

        private void LoadGifFile(string path, bool play = true)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                LoadedAnimation loaded;
                if (path == AuroraId)
                {
                    using (var sample = GetType().Assembly.GetManifestResourceStream("Aurora.gif"))
                        loaded = LoadedAnimation.Load(sample, AuroraId, T("Sóng cực quang", "Aurora waves"), 360);
                }
                else loaded = LoadedAnimation.LoadFromFile(path, 360);
                LoadedAnimation old;
                lock (_stateLock) { old = _loadedGif; _loadedGif = loaded; _forcedFrame = -1; if (old != null) old.Dispose(); }

                SelectEffectKind(EffectSourceKind.GifAnimation);
                _pbMiniPreview.Image = loaded.Thumbnail;
                _lblMiniInfo.Text = string.Format("{0}\r\n{1}×{2} · {3} frames · {4:0.0}s", loaded.Name, loaded.Width, loaded.Height, loaded.Frames.Count, loaded.TotalDurationMs / 1000.0);
                _slScrub.Maximum = Math.Max(1, loaded.Frames.Count - 1);
                _slScrub.Value = 0;
                if (play) { _settings.LastGifPath = path; _settings.Save(); }
                _swLive.Checked = play;
                if (!play) _forcedFrame = 0;
            }
            catch (Exception ex) { MessageBox.Show(T("Không đọc được GIF: ", "Failed to load GIF: ") + ex.Message, "KeyLuma", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { Cursor = Cursors.Default; }
        }

        private void SaveCurrentFrameStatic()
        {
            if (_driver == null || _driver.Link == ConnectionLink.Simulated) { MessageBox.Show(T("Kết nối bàn phím để lưu khung hình.", "Connect a keyboard to save the frame."), "KeyLuma"); return; }
            if (_hwBuffer == null || _hwBuffer.Length == 0) return;
            RgbColor[] snap;
            lock (_stateLock) snap = (RgbColor[])_hwBuffer.Clone();
            _swLive.Checked = false;
            bool ok = HardwareAction(() => _driver.ApplyStaticPerKey(snap, _activeModel != null ? _activeModel.MaxBrightness : 5));
            MessageBox.Show(ok ? T("Đã lưu khung hình hiện tại vĩnh viễn lên bàn phím!", "Saved frame permanently to keyboard!") : T("Lưu thất bại — kiểm tra kết nối.", "Save failed — check connection."), "KeyLuma");
        }

        private void KbCanvas_KeyInteracted(int keyIdx, MouseButtons btn)
        {
            if (_activeModel == null || keyIdx < 0 || keyIdx >= _activeModel.Keys.Count) return;
            var k = _activeModel.Keys[keyIdx];
            if (_activePageId == "gifmaker" && _makerFrameIdx >= 0 && _makerFrameIdx < _makerFrames.Count)
            {
                var f = _makerFrames[_makerFrameIdx];
                if (f.Colors.Length != _activeModel.Keys.Count) Array.Resize(ref f.Colors, _activeModel.Keys.Count);
                f.Colors[keyIdx] = (btn == MouseButtons.Right) ? RgbColor.Black : _makerBrushColor;
                ShowMakerFrameOnCanvas();
            }
            else if (_activePageId == "perkey")
            {
                lock (_stateLock)
                {
                    if (btn == MouseButtons.Right || _activeBrushMode == KeyMaskMode.Animated) _keyOverrides.Remove(k.Code);
                    else _keyOverrides[k.Code] = new KeyOverride { Mode = _activeBrushMode, StaticRgb = _brushColor };
                }
                _kbCanvas.Invalidate();
            }
            else if (_activePageId == "device")
            {
                _lblCalibKey.Text = string.Format("Key [{0}] (HID 0x{1:X2}) · LED Index = {2}", k.Name, k.Code, k.LightIndex);
                _numCalibLed.Value = Math.Max(0, Math.Min(140, k.LightIndex));
            }
        }

        private void TestCalibratedKey()
        {
            if (_activeModel == null || _driver == null || _kbCanvas.SelectedKeyIndex < 0) return;
            int idx = _kbCanvas.SelectedKeyIndex;
            _activeModel.Keys[idx].LightIndex = (int)_numCalibLed.Value;
            _swLive.Checked = false;
            var testColors = new RgbColor[_activeModel.Keys.Count];
            testColors[idx] = new RgbColor(0, 255, 255);
            if (!HardwareAction(() => _driver.SendLiveFrame(testColors, true))) return;
            lock (_stateLock) { Array.Copy(testColors, _previewBuffer, testColors.Length); }
            _kbCanvas.KeyColors = testColors;
            _kbCanvas.Invalidate();
        }

        private void SaveCalibratedKey()
        {
            if (_activeModel == null || _kbCanvas.SelectedKeyIndex < 0) return;
            var k = _activeModel.Keys[_kbCanvas.SelectedKeyIndex];
            k.LightIndex = (int)_numCalibLed.Value;
            Dictionary<string, int> map;
            if (!_settings.ModelLightOverrides.TryGetValue(_activeModel.Id, out map) || map == null)
            {
                map = new Dictionary<string, int>();
                _settings.ModelLightOverrides[_activeModel.Id] = map;
            }
            map[k.Code.ToString()] = k.LightIndex;
            _settings.Save();
            _kbCanvas.Invalidate();
            MessageBox.Show(string.Format("Saved LED Index {0} for [{1}] ({2}).", k.LightIndex, k.Name, _activeModel.Name), "KeyLuma");
        }

        private void BindSelectedHid()
        {
            var hid = _lstRawHids.SelectedItem as HidDeviceInfo;
            if (hid == null) return;
            var bind = new CustomDeviceBinding
            {
                ModelId = _cbBindModel.SelectedItem.ToString(),
                ProtocolName = _cbBindProto.SelectedItem.ToString(),
                Role = _cbBindRole.SelectedItem.ToString(),
                VidHex = hid.VendorId.ToString("X4"),
                PidHex = hid.ProductId.ToString("X4")
            };
            _settings.CustomBindings.RemoveAll(b => b.VidHex == bind.VidHex && b.PidHex == bind.PidHex);
            _settings.CustomBindings.Add(bind);
            _settings.Save();
            ScanAndConnect(true);
        }

        private void RebuildScreenPreview()
        {
            if (string.IsNullOrEmpty(_screenImagePath) || !File.Exists(_screenImagePath)) return;
            var spec = (_activeModel != null && _activeModel.Screen != null) ? _activeModel.Screen : new ScreenSpec { Width = 135, Height = 240, HeadLength = 256, MaxFrames = 141, ChunkSize = 4096 };
            try
            {
                foreach (var b in _screenPreviewFrames) b.Dispose();
                _screenPreviewFrames.Clear();
                List<Bitmap> previews;
                var enc = ScreenGifEncoder.EncodeForScreen(_screenImagePath, spec, _swScreenCover.Checked, _slScreenPanX.Value / 100f, _slScreenPanY.Value / 100f, _slScreenZoom.Value / 100f, _slScreenFrames.Value, out previews);
                _screenPreviewFrames = previews;
                _screenPreviewIdx = 0;
                if (previews.Count > 0) _pbScreenPreview.Image = previews[0];
                _lblScreenInfo.Text = string.Format("{0} · {1} frames · {2}×{3} RGB565", Path.GetFileName(_screenImagePath), enc.Count, spec.Width, spec.Height);
            }
            catch (Exception ex) { _lblScreenInfo.Text = "Error: " + ex.Message; }
        }

        private void UploadScreenGifAsync()
        {
            if (string.IsNullOrEmpty(_screenImagePath) || !File.Exists(_screenImagePath)) { MessageBox.Show(T("Hãy chọn GIF/Ảnh trước.", "Pick a GIF/image first."), "KeyLuma"); return; }
            if (_driver == null || !_driver.SupportsScreenUpload) { MessageBox.Show(T("Tải lên màn hình TFT cần cắm dây USB-C.", "TFT upload requires USB-C."), "KeyLuma"); return; }

            Enabled = false;
            _btnScreenUpload.Enabled = false; _pbScreenUpload.Value = 0;
            Uploading = true;
            if (ConnectionChanged != null) ConnectionChanged();
            bool wasLive = _swLive.Checked; _swLive.Checked = false;
            var spec = _driver.Model.Screen;
            bool cover = _swScreenCover.Checked;
            float px = _slScreenPanX.Value / 100f, py = _slScreenPanY.Value / 100f, z = _slScreenZoom.Value / 100f;
            int maxF = _slScreenFrames.Value;

            var uploadDriver = _driver;
            var uploadPath = _screenImagePath;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    List<Bitmap> tmp;
                    var frames = ScreenGifEncoder.EncodeForScreen(uploadPath, spec, cover, px, py, z, maxF, out tmp);
                    foreach (var b in tmp) b.Dispose();
                    bool ok = uploadDriver.UploadScreenFrames(frames, 1, (done, total) => { int pct = total > 0 ? Math.Min(100, done * 100 / total) : 0; BeginInvoke(new Action(() => _pbScreenUpload.Value = pct)); });
                    BeginInvoke(new Action(() => { Enabled = true; Uploading = false; if (ConnectionChanged != null) ConnectionChanged(); _btnScreenUpload.Enabled = true; MessageBox.Show(ok ? T("Đã tải GIF lên màn hình TFT!", "Uploaded to TFT screen!") : T("Tải thất bại.", "Upload failed."), "KeyLuma"); if (wasLive) _swLive.Checked = true; }));
                }
                catch (Exception ex) { BeginInvoke(new Action(() => { Enabled = true; Uploading = false; if (ConnectionChanged != null) ConnectionChanged(); _btnScreenUpload.Enabled = true; MessageBox.Show("TFT Error: " + ex.Message, "KeyLuma"); })); }
            });
        }

        private void ResetTuning()
        {
            _slSpeed.Value = 100;
            _slFps.Value = _driver != null ? _driver.RecommendedMaxFps : 20;
            _slBright.Value = 100; _slSat.Value = 115; _slGamma.Value = 100; _slHue.Value = 0;
            _slBlack.Value = 8; _slZoom.Value = 100; _slPanX.Value = 0; _slPanY.Value = 0;
            _swFlipX.Checked = false; _swFlipY.Checked = false; _swSmooth.Checked = true;
            lock (_stateLock) _render.RotateSteps = 0;
            _btnRotate.Text = "↻ 0°";
        }

        // ===== STREAMING WORKER =====
        private void StartStreamingLoop()
        {
            _streamThread = new Thread(() =>
            {
                NativeHid.timeBeginPeriod(1);
                var sw = Stopwatch.StartNew();
                int sentFrames = 0;
                long fpsStart = sw.ElapsedMilliseconds;

                try
                {
                    while (!_closing)
                    {
                        long t0 = sw.ElapsedMilliseconds;
                        KeyboardModel model; IKeyboardDriver drv; int targetFps;
                        lock (_stateLock) { model = _activeModel; drv = _driver; targetFps = _render.TargetFps; }
                        if (model == null || drv == null) { Thread.Sleep(60); continue; }

                        if (_isStreaming || _forcedFrame >= 0)
                        {
                            double elapsed = _isStreaming ? _clock.Elapsed.TotalMilliseconds : _pausedElapsedMs;
                            RgbColor[] prev = new RgbColor[model.Keys.Count];
                            RgbColor[] hw = new RgbColor[model.Keys.Count];
                            int gifIdx = 0;

                            var timeline = _timeline;
                            if (_streamMode == StreamPipelineMode.GifMakerPreview && timeline.Length > 0)
                            {
                                var cur = timeline[_makerPlayCursor % timeline.Length];
                                if (sw.ElapsedMilliseconds - _makerLastStepMs >= cur.DelayMs)
                                {
                                    _makerPlayCursor = (_makerPlayCursor + 1) % timeline.Length;
                                    _makerLastStepMs = sw.ElapsedMilliseconds;
                                    cur = timeline[_makerPlayCursor];
                                }
                                for (int i = 0; i < prev.Length && i < cur.Colors.Length; i++)
                                {
                                    prev[i] = cur.Colors[i];
                                    hw[i] = RgbEngine.ApplyCalibration(cur.Colors[i], _render.CalibR, _render.CalibG, _render.CalibB);
                                }
                            }
                            else if (_streamMode == StreamPipelineMode.AudioReactive)
                            {
                                lock (_stateLock) _audioEngine.RenderAudioFrame(model, _audioCfg, _render, prev, hw);
                            }
                            else if (_streamMode == StreamPipelineMode.LeagueOfLegends)
                            {
                                lock (_stateLock) _leagueEngine.RenderGameFrame(model, _render, elapsed, prev, hw);
                            }
                            else
                            {
                                lock (_stateLock) RgbEngine.RenderFrame(model, _loadedGif, _render, _keyOverrides, elapsed, _forcedFrame, prev, hw, out gifIdx);
                            }

                            lock (_stateLock) { _previewBuffer = prev; _hwBuffer = hw; _currentGifFrameIndex = gifIdx; }

                            try
                            {
                                if (_isStreaming && drv == _driver && drv.Link != ConnectionLink.Simulated)
                                {
                                    if (drv.SendLiveFrame(hw, false)) { sentFrames++; _sendFailures = 0; }
                                    else _sendFailures++;
                                }
                            }
                            catch (Exception ex) { _lastDriverNote = ex.Message; _sendFailures++; Thread.Sleep(110); }

                            if (_forcedFrame >= 0 && !_isStreaming) _forcedFrame = -1;
                        }
                        else
                        {
                            if (_activePageId == "audio" && _audioEngine.IsRunning)
                            {
                                RgbColor[] prev = new RgbColor[model.Keys.Count];
                                RgbColor[] hw = new RgbColor[model.Keys.Count];
                                lock (_stateLock) { _audioEngine.RenderAudioFrame(model, _audioCfg, _render, prev, hw); _previewBuffer = prev; }
                            }
                            Thread.Sleep(50);
                        }

                        long now = sw.ElapsedMilliseconds;
                        if (now - fpsStart >= 1000) { _actualHwFps = sentFrames * 1000f / Math.Max(1, now - fpsStart); sentFrames = 0; fpsStart = now; }

                        int clampedFps = Math.Max(2, Math.Min(targetFps, drv.RecommendedMaxFps));
                        int desiredMs = Math.Max(drv.MinFrameIntervalMs, 1000 / clampedFps);
                        int sleepMs = desiredMs - (int)(sw.ElapsedMilliseconds - t0);
                        if (sleepMs > 0) Thread.Sleep(sleepMs);
                    }
                }
                finally { NativeHid.timeEndPeriod(1); }
            })
            { IsBackground = true, Name = "AulaToolkitHubStream" };
            _streamThread.Start();
        }

        private void UiTimer_Tick(object sender, EventArgs e)
        {
            if (!Visible) return;
            RgbColor[] snap; int gifIdx;
            lock (_stateLock) { snap = _previewBuffer; gifIdx = _currentGifFrameIndex; }
            if (snap != null && snap.Length > 0 && !(_activePageId == "gifmaker" && !_swMakerPlay.Checked))
            {
                _kbCanvas.KeyColors = snap;
                _kbCanvas.Invalidate();
            }

            if (_loadedGif != null && _loadedGif.Frames.Count > 1 && _isStreaming && !_slScrub.Capture)
                _slScrub.Value = Math.Max(_slScrub.Minimum, Math.Min(_slScrub.Maximum, gifIdx));

            if (_activePageId == "animations" && (++_miniCardTick % 3 == 0)) UpdateMiniEffectCards();

            if (_activePageId == "audio")
            {
                float[] bands = new float[16]; float bass, ov;
                _audioEngine.GetSpectrum(bands, out bass, out ov);
                _audioMeter.Bands = bands; _audioMeter.Invalidate();
                _lblAudioStatus.Text = _audioEngine.Status;
            }
            else if (_activePageId == "screen" && _screenPreviewFrames.Count > 1)
            {
                _screenPreviewIdx = (_screenPreviewIdx + 1) % _screenPreviewFrames.Count;
                _pbScreenPreview.Image = _screenPreviewFrames[_screenPreviewIdx];
            }
            else if (_activePageId == "games")
            {
                _lblLeagueStatus.Text = _leagueEngine.StatusText;
                _lblLeagueStatus.ForeColor = _leagueEngine.InGame ? LumenTheme.Emerald : LumenTheme.Amber;
            }

            string tag = !_isStreaming ? "PAUSED" : (_streamMode == StreamPipelineMode.AudioReactive ? "AUDIO" : (_streamMode == StreamPipelineMode.LeagueOfLegends ? "LOL" : (_streamMode == StreamPipelineMode.GifMakerPreview ? "MAKER" : (_render.Source == EffectSourceKind.GifAnimation ? "GIF" : "ANIM"))));
            _lblStreamFps.Text = ActiveLink == ConnectionLink.Simulated ? T("Xem trước", "Preview") + " · " + tag : _sendFailures >= 3 ? T("Đang kết nối lại…", "Reconnecting…") : string.Format("{0:0.0} FPS · {1}", _actualHwFps, tag);
            _lblSidebarStatus.Text = string.Format("● {0} · {1:0.0} FPS", tag, _actualHwFps);
            _lblSidebarStatus.ForeColor = _isStreaming ? LumenTheme.Emerald : LumenTheme.Muted;
        }

        private void UpdateMiniEffectCards()
        {
            var miniModel = GetMiniGridModel();
            double nowMs = _clock.Elapsed.TotalMilliseconds;
            var tmpCfg = new RenderSettings { Speed = _render.Speed, Brightness = 1f, Saturation = 1.15f, Direction = _render.Direction, Palette = new List<RgbColor>(_render.Palette), FitMode = _render.FitMode };
            var prev = new RgbColor[48]; var hw = new RgbColor[48]; int dummy;
            foreach (var card in _effectCards)
            {
                tmpCfg.Source = card.EffectKind;
                RgbEngine.RenderFrame(miniModel, _loadedGif, tmpCfg, null, nowMs, -1, prev, hw, out dummy);
                card.MiniColors = (RgbColor[])prev.Clone();
                card.Invalidate();
            }
        }

        private KeyboardModel _miniGridModel;
        private KeyboardModel GetMiniGridModel()
        {
            if (_miniGridModel != null) return _miniGridModel;
            var m = new KeyboardModel { Keys = new List<KeyDef>(48) };
            for (int r = 0; r < 4; r++) for (int c = 0; c < 12; c++) m.Keys.Add(new KeyDef(r * 12 + c, "", r * 12 + c, r * 12 + c, c * 10, r * 10, 9, 9));
            m.ComputeBounds(); _miniGridModel = m; return m;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closing)
            {
                _closing = true;
                if (_uiTimer != null) { _uiTimer.Stop(); _uiTimer.Dispose(); }
                if (_streamThread != null) _streamThread.Join();
                _audioEngine.Dispose(); _leagueEngine.Dispose();
                ReleasePort();
                _pbMiniPreview.Image = null;
                if (_loadedGif != null) _loadedGif.Dispose();
                _pbScreenPreview.Image = null;
                foreach (var frame in _screenPreviewFrames) frame.Dispose();
                _lblSidebarStatus.Dispose(); _lblPageTitle.Dispose(); _lblPageDesc.Dispose();
            }
            base.Dispose(disposing);
        }

        private LumenSlider AddLumenSlider(Control parent, string caption, int x, int y, int min, int max, int val, Func<int, string> fmt, Action<int> onChange)
        {
            var sl = new LumenSlider { Caption = caption, Location = new Point(x, y), Size = new Size(274, 40), Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, val)), ValueFormatter = fmt };
            sl.ValueChanged += (s, e) => onChange(sl.Value);
            parent.Controls.Add(sl);
            return sl;
        }

        private LumenSwitch AddLabeledSwitch(Control parent, string caption, int x, int y, bool initial, Action<bool> onChange)
        {
            var sw = new LumenSwitch { Location = new Point(x, y), Checked = initial };
            sw.CheckedChanged += (s, e) => onChange(sw.Checked);
            parent.Controls.Add(sw);
            parent.Controls.Add(new Label { Text = caption, ForeColor = LumenTheme.Foreground, Font = new Font("Segoe UI", 8.6f), Location = new Point(x + 52, y + 3), AutoSize = true });
            return sw;
        }

        private void PickColor(Action<RgbColor> apply, RgbColor current)
        {
            using (var cd = new ColorDialog { Color = current.ToDrawingColor(), FullOpen = true })
                if (cd.ShowDialog() == DialogResult.OK) apply(RgbColor.FromDrawingColor(cd.Color));
        }
    }
}
