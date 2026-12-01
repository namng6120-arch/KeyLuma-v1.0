using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;

namespace AulaRgbStudio
{
    /// <summary>
    /// Lumen 75-inspired League of Legends Live Client Data integration (https://127.0.0.1:2999/liveclientdata/allgamedata)
    /// Works across ALL supported boards (S75 Pro, F75, Nova 75)!
    /// </summary>
    public sealed class LeagueGameEngine : IDisposable
    {
        private Thread _pollThread;
        private volatile bool _running;
        private readonly object _lock = new object();

        public bool InGame { get; private set; }
        public string ChampionName { get; private set; }
        public float HealthRatio { get; private set; }
        public float ResourceRatio { get; private set; }
        public bool IsDead { get; private set; }
        public float RespawnTimer { get; private set; }
        public string Team { get; private set; }
        public string StatusText { get; private set; }

        // Event flash overlay
        private long _flashUntilMs;
        private RgbColor _flashColor;
        private string _flashStyle = "flash";
        private int _lastEventCount = -1;

        public RgbColor HealthFullColor { get; set; }
        public RgbColor HealthLowColor { get; set; }
        public RgbColor ResourceColor { get; set; }
        public RgbColor TeamBlueColor { get; set; }
        public RgbColor TeamRedColor { get; set; }
        public bool EnableEventFlash { get; set; }

        public LeagueGameEngine()
        {
            HealthFullColor = new RgbColor(0, 240, 90);
            HealthLowColor = new RgbColor(255, 25, 25);
            ResourceColor = new RgbColor(40, 150, 255);
            TeamBlueColor = new RgbColor(18, 52, 110);
            TeamRedColor = new RgbColor(100, 24, 34);
            EnableEventFlash = true;
            StatusText = "Waiting for League of Legends match...";
            HealthRatio = 1f;
            ResourceRatio = 1f;
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _pollThread = new Thread(PollLoop) { IsBackground = true, Name = "LeaguePollThread" };
            _pollThread.Start();
        }

        public void Stop()
        {
            _running = false;
            if (_pollThread != null)
            {
                try { _pollThread.Join(400); } catch { }
                _pollThread = null;
            }
            InGame = false;
            StatusText = "Stopped";
        }

        public void TriggerDemoEvent(string kind)
        {
            lock (_lock)
            {
                if (kind == "kill") { _flashColor = new RgbColor(255, 215, 0); _flashStyle = "flash"; _flashUntilMs = Environment.TickCount + 900; }
                else if (kind == "death") { _flashColor = new RgbColor(255, 0, 0); _flashStyle = "pulse"; _flashUntilMs = Environment.TickCount + 1200; }
                else if (kind == "baron") { _flashColor = new RgbColor(175, 40, 255); _flashStyle = "wave"; _flashUntilMs = Environment.TickCount + 1400; }
                else { _flashColor = new RgbColor(0, 255, 160); _flashStyle = "wave"; _flashUntilMs = Environment.TickCount + 1200; }
            }
        }

        private void PollLoop()
        {
            // League Live Client uses a local self-signed certificate on 127.0.0.1:2999
            var js = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };

            while (_running)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create("https://127.0.0.1:2999/liveclientdata/allgamedata");
                    req.Proxy = null;
                    req.AllowAutoRedirect = false;
                    req.ServerCertificateValidationCallback = (sender, cert, chain, errors) => req.RequestUri.IsLoopback;
                    req.Timeout = 700;
                    req.ReadWriteTimeout = 700;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var sr = new System.IO.StreamReader(resp.GetResponseStream()))
                    {
                        string json = sr.ReadToEnd();
                        var root = js.Deserialize<Dictionary<string, object>>(json);
                        ParseLiveData(root);
                    }
                }
                catch
                {
                    lock (_lock)
                    {
                        InGame = false;
                        _lastEventCount = -1;
                        StatusText = "Waiting for League of Legends (127.0.0.1:2999)...";
                    }
                }
                Thread.Sleep(350);
            }
        }

        private void ParseLiveData(Dictionary<string, object> root)
        {
            if (root == null) return;
            lock (_lock)
            {
                InGame = true;
                object apObj;
                if (root.TryGetValue("activePlayer", out apObj) && apObj is Dictionary<string, object>)
                {
                    var ap = (Dictionary<string, object>)apObj;
                    ChampionName = ap.ContainsKey("summonerName") ? Convert.ToString(ap["summonerName"]) : "Player";
                    object statsObj;
                    if (ap.TryGetValue("championStats", out statsObj) && statsObj is Dictionary<string, object>)
                    {
                        var st = (Dictionary<string, object>)statsObj;
                        float curHp = GetFloat(st, "currentHealth");
                        float maxHp = Math.Max(1f, GetFloat(st, "maxHealth"));
                        float curRes = GetFloat(st, "resourceValue");
                        float maxRes = Math.Max(1f, GetFloat(st, "resourceMax"));
                        HealthRatio = Math.Max(0f, Math.Min(1f, curHp / maxHp));
                        ResourceRatio = Math.Max(0f, Math.Min(1f, curRes / maxRes));
                        IsDead = curHp <= 0.5f;
                    }
                }

                // Events for kill/dragon/baron/ace flash
                object evWrap;
                if (EnableEventFlash && root.TryGetValue("events", out evWrap) && evWrap is Dictionary<string, object>)
                {
                    var ew = (Dictionary<string, object>)evWrap;
                    object evListObj;
                    if (ew.TryGetValue("Events", out evListObj) && evListObj is object[])
                    {
                        var evs = (object[])evListObj;
                        if (_lastEventCount >= 0 && evs.Length > _lastEventCount)
                        {
                            for (int i = _lastEventCount; i < evs.Length; i++)
                            {
                                var e = evs[i] as Dictionary<string, object>;
                                if (e == null) continue;
                                string name = e.ContainsKey("EventName") ? Convert.ToString(e["EventName"]) : "";
                                if (name == "ChampionKill") { _flashColor = new RgbColor(255, 215, 0); _flashStyle = "flash"; _flashUntilMs = Environment.TickCount + 800; }
                                else if (name == "Multikill") { _flashColor = new RgbColor(255, 110, 0); _flashStyle = "flash"; _flashUntilMs = Environment.TickCount + 900; }
                                else if (name == "Ace") { _flashColor = new RgbColor(255, 255, 255); _flashStyle = "wave"; _flashUntilMs = Environment.TickCount + 1300; }
                                else if (name == "DragonKill") { _flashColor = new RgbColor(0, 230, 170); _flashStyle = "wave"; _flashUntilMs = Environment.TickCount + 1300; }
                                else if (name == "BaronKill" || name == "HeraldKill") { _flashColor = new RgbColor(170, 0, 255); _flashStyle = "wave"; _flashUntilMs = Environment.TickCount + 1400; }
                            }
                        }
                        _lastEventCount = evs.Length;
                    }
                }

                StatusText = string.Format("In Match · HP {0}% · MP {1}%{2}",
                    (int)(HealthRatio * 100), (int)(ResourceRatio * 100), IsDead ? " [DEAD]" : "");
            }
        }

        private static float GetFloat(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToSingle(v); } catch { }
            }
            return 0f;
        }

        // Standard HID key codes for Number row (1..0 = 30..39) and F-row (F1..F12 = 58..69)
        public void RenderGameFrame(KeyboardModel model, RenderSettings globalCfg, double elapsedMs, RgbColor[] previewOut, RgbColor[] hwOut)
        {
            float hp, mp;
            bool dead, inGame;
            long flashRem;
            RgbColor flashCol;
            string flashStyle;

            lock (_lock)
            {
                inGame = InGame;
                hp = inGame ? HealthRatio : (float)(0.5 + 0.5 * Math.Sin(elapsedMs * 0.0012));
                mp = inGame ? ResourceRatio : (float)(0.5 + 0.5 * Math.Cos(elapsedMs * 0.0009));
                dead = inGame && IsDead;
                flashRem = _flashUntilMs - Environment.TickCount;
                flashCol = _flashColor;
                flashStyle = _flashStyle;
            }

            float bw = Math.Max(1f, model.MaxX - model.MinX);
            float br = Math.Max(0f, Math.Min(1f, globalCfg.Brightness));

            for (int i = 0; i < model.Keys.Count; i++)
            {
                var k = model.Keys[i];
                float nx = ((k.X + k.W * 0.5f) - model.MinX) / bw;
                RgbColor col = dead ? new RgbColor(30, 30, 35) : TeamBlueColor;

                // Health bar on 1..0 keys (codes 30..39)
                if (k.Code >= 30 && k.Code <= 39)
                {
                    float slot = (k.Code - 30) / 10f;
                    if (!dead && hp > slot)
                        col = RgbEngine.LerpColor(HealthLowColor, HealthFullColor, hp);
                    else
                        col = new RgbColor(22, 10, 10);
                }
                // Resource/Mana bar on F1..F12 (codes 58..69)
                else if (k.Code >= 58 && k.Code <= 69)
                {
                    float slot = (k.Code - 58) / 12f;
                    if (!dead && mp > slot)
                        col = ResourceColor;
                    else
                        col = new RgbColor(10, 14, 24);
                }
                // Q W E R ability keys highlight
                else if (k.Code == 20 || k.Code == 26 || k.Code == 8 || k.Code == 21)
                {
                    col = dead ? new RgbColor(45, 20, 20) : new RgbColor(255, 225, 110);
                }
                // D F summoner spells
                else if (k.Code == 7 || k.Code == 9)
                {
                    col = dead ? new RgbColor(45, 20, 20) : new RgbColor(255, 140, 40);
                }

                // Event flash overlay
                if (flashRem > 0)
                {
                    float f = Math.Min(1f, flashRem / 700f);
                    if (flashStyle == "wave")
                    {
                        float front = 1f - f;
                        float band = Math.Max(0f, 1f - Math.Abs(nx - front) * 4.5f);
                        col = RgbEngine.LerpColor(col, flashCol, band);
                    }
                    else
                    {
                        float pulse = (float)(0.5 + 0.5 * Math.Sin(elapsedMs * 0.025));
                        col = RgbEngine.LerpColor(col, flashCol, f * (0.4f + 0.6f * pulse));
                    }
                }

                col = new RgbColor((byte)(col.R * br), (byte)(col.G * br), (byte)(col.B * br));
                previewOut[i] = col;
                hwOut[i] = RgbEngine.ApplyCalibration(col, globalCfg.CalibR, globalCfg.CalibG, globalCfg.CalibB);
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
