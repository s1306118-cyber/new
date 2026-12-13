// 只有在「Editor / 桌面版」且 Api Compatibility Level = .NET Framework 時才有 System.IO.Ports。
// 設成 .NET Standard 2.1 時會自動退回「只警告、不編譯失敗」,遊戲仍可用鍵盤玩。
#if (UNITY_EDITOR || UNITY_STANDALONE) && !(NET_STANDARD || NET_STANDARD_2_0 || NET_STANDARD_2_1)
#define ARDUINO_SERIAL
#endif

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
#if ARDUINO_SERIAL
using System.IO.Ports;
#endif

namespace DrivingClass
{
    /// <summary>
    /// 設定檔 Assets/StreamingAssets/arduino_input.json 的內容(改完存檔、重新 Play 即可)。
    /// </summary>
    [Serializable]
    public class ArduinoInputConfig
    {
        public bool enabled = true;

        [Tooltip("序列埠名稱。Windows 例:COM6;macOS 例:/dev/cu.usbmodem1101;Linux 例:/dev/ttyACM0")]
        public string portName = "COM6";
        [Tooltip("指定的埠打不開或沒資料時,自動嘗試其他看起來像 Arduino 的埠")]
        public bool autoDetect = true;
        public int baudRate = 115200;

        public bool invertSteer = false;
        public bool invertThrottle = false;
        public bool invertBrake = false;

        public float steerDeadzone = 0.02f;
        public float pedalDeadzone = 0.02f;
        public float steerSmoothing = 0.3f;      // 0 = 不平滑
        public float timeoutSeconds = 0.5f;      // 超過這個時間沒資料 → 放油門並全力煞車

        public bool gearSwitch = true;           // 使用 A3 檔位開關(Arduino 有送第 4 個值才會生效)
        public bool invertGearSwitch = false;    // 開關方向相反時改成 true(預設:導通 ON = D,斷開 OFF = R)

        // 按鍵(Unity KeyCode 名稱)
        public string driveKey = "Q";            // 切到 D 前進檔
        public string reverseKey = "E";          // 切到 R 倒車檔
        public string calibrateKey = "F2";       // 第一次:開始掃描範圍;第二次:結束並儲存
        public string centerKey = "F3";          // 把目前方向盤位置設為中心
        public string overlayKey = "F4";         // 顯示 / 隱藏除錯面板
        public string toggleKey = "F5";          // Arduino ⇄ 鍵盤
    }

    /// <summary>
    /// 以 Arduino + 電阻(方向盤旋轉電阻 A0、油門滑桿 A1、煞車滑桿 A2)操控遊戲。
    /// 遊戲一啟動就自動建立(DontDestroyOnLoad),不需要掛在任何場景物件上。
    /// 讀到的值寫入 <see cref="DriveInput"/>,SimpleCar / VppCar / 儀表板 / 引擎聲都從那裡取值。
    ///
    /// Arduino 每行送出一筆:  方向,油門,煞車\n   (三個 0~1023 的整數,115200 baud)
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class ArduinoInput : MonoBehaviour
    {
        const string ConfigFile = "arduino_input.json";

        static ArduinoInput _inst;
        public static ArduinoInput Instance { get { return _inst; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("ArduinoInput");
            DontDestroyOnLoad(go);
            _inst = go.AddComponent<ArduinoInput>();
        }

        // ------------------------------------------------------------ 設定 / 狀態

        ArduinoInputConfig _cfg = new ArduinoInputConfig();
        KeyCode _kDrive, _kReverse, _kCal, _kCenter, _kOverlay, _kToggle;

        // 校正(原始 ADC 值 0~1023)
        int steerMin = 0, steerCenter = 512, steerMax = 1023;
        int throttleMin = 0, throttleMax = 1023;
        int brakeMin = 0, brakeMax = 1023;

        // 執行緒共用(用 _lock 保護)
        readonly object _lock = new object();
        int _rawS, _rawT, _rawB, _rawG = -1, _packetCount;   // _rawG:檔位開關 1 = 導通(ON),0 = 斷開(OFF),-1 = 沒有送
        volatile string _status = "初始化中";
        volatile string _portInUse = "";

        // 主執行緒
        int _lastPacketCount;
        float _lastDataTime = -999f;
        bool _everReceived;
        bool _forceKeyboard;
        float _steerFiltered;
        bool _overlay;
        string _toast;
        float _toastUntil;
        int _rs, _rt, _rb, _rg;          // 最近一次原始值(給除錯面板)
        bool _gearPendingWarned;
        bool _gearSwitchActive;
        float _pps, _ppsTimer;
        int _ppsCount;

        bool _calibrating;
        readonly int[] _capMin = new int[3];
        readonly int[] _capMax = new int[3];

        GUIStyle _box, _label;

        // ------------------------------------------------------------ 生命週期

        void Awake()
        {
            if (_inst != null && _inst != this) { Destroy(gameObject); return; }
            _inst = this;
            LoadConfig();
            LoadCalibration();
            _kDrive = Key(_cfg.driveKey, KeyCode.Q);
            _kReverse = Key(_cfg.reverseKey, KeyCode.E);
            _kCal = Key(_cfg.calibrateKey, KeyCode.F2);
            _kCenter = Key(_cfg.centerKey, KeyCode.F3);
            _kOverlay = Key(_cfg.overlayKey, KeyCode.F4);
            _kToggle = Key(_cfg.toggleKey, KeyCode.F5);
        }

        void OnEnable()
        {
            if (_inst != this) return;
            if (!_cfg.enabled) { _status = "已在設定檔停用"; return; }
            StartWorker();
        }

        void OnDisable() { StopWorker(); }
        void OnApplicationQuit() { StopWorker(); ResetShared(); }

        void OnDestroy()
        {
            if (_inst == this) { StopWorker(); ResetShared(); _inst = null; }
        }

        static void ResetShared()
        {
            DriveInput.UseArduino = false;
            DriveInput.LinkLost = false;
            DriveInput.Steer = DriveInput.Throttle = DriveInput.Brake = 0f;
            DriveInput.Reverse = false;
        }

        // ------------------------------------------------------------ 每個畫格

        void Update()
        {
            if (!_cfg.enabled) { DriveInput.UseArduino = false; return; }

            int s, t, b, g, pc;
            lock (_lock) { s = _rawS; t = _rawT; b = _rawB; g = _rawG; pc = _packetCount; }
            _rs = s; _rt = t; _rb = b; _rg = g;

            if (pc != _lastPacketCount)
            {
                _ppsCount += pc - _lastPacketCount;
                _lastPacketCount = pc;
                _lastDataTime = Time.unscaledTime;
                if (!_everReceived)
                {
                    _everReceived = true;
                    Debug.Log("[Arduino] 已收到第一筆資料,切換為硬體操控 (F5 可切回鍵盤)。");
                    Toast("Arduino 已連線!  F4 除錯面板 / F2 校正 / F5 切回鍵盤 / " +
                          (_cfg.gearSwitch && g >= 0 ? "檔位:A3 開關 ON=D OFF=R" : _kDrive + "=D前進 " + _kReverse + "=R倒車"));
                }
            }

            _ppsTimer += Time.unscaledDeltaTime;
            if (_ppsTimer >= 1f) { _pps = _ppsCount / _ppsTimer; _ppsCount = 0; _ppsTimer = 0f; }

            bool alive = _everReceived && Time.unscaledTime - _lastDataTime < _cfg.timeoutSeconds;

            if (_calibrating && alive)
            {
                int[] raw = { s, t, b };
                for (int i = 0; i < 3; i++)
                {
                    _capMin[i] = Mathf.Min(_capMin[i], raw[i]);
                    _capMax[i] = Mathf.Max(_capMax[i], raw[i]);
                }
            }

            _gearSwitchActive = _cfg.gearSwitch && g >= 0;
            HandleKeys(s);

            // 還沒收過資料,或被切到鍵盤:完全交給鍵盤
            if (!_everReceived || _forceKeyboard)
            {
                DriveInput.UseArduino = false;
                DriveInput.LinkLost = false;
                _steerFiltered = 0f;
                return;
            }

            DriveInput.UseArduino = true;
            if (_gearSwitchActive && alive) SyncGearSwitch(g);

            float steer, throttle, brake;
            if (alive)
            {
                DriveInput.LinkLost = false;
                steer = NormalizeSteer(s);
                throttle = NormalizePedal(t, throttleMin, throttleMax, _cfg.invertThrottle);
                brake = NormalizePedal(b, brakeMin, brakeMax, _cfg.invertBrake);
            }
            else
            {
                // 斷線保護
                DriveInput.LinkLost = true;
                steer = 0f; throttle = 0f; brake = 1f;
            }

            // 與畫格率無關的平滑(steerSmoothing 以 50 Hz 為基準)
            float k = Mathf.Pow(Mathf.Clamp01(_cfg.steerSmoothing), Time.unscaledDeltaTime * 50f);
            _steerFiltered = _steerFiltered * k + steer * (1f - k);

            DriveInput.Steer = _steerFiltered;
            DriveInput.Throttle = throttle;
            DriveInput.Brake = brake;
        }

        void HandleKeys(int rawSteer)
        {
            if (Input.GetKeyDown(_kOverlay)) _overlay = !_overlay;

            if (Input.GetKeyDown(_kToggle))
            {
                _forceKeyboard = !_forceKeyboard;
                Toast(_forceKeyboard ? "輸入:鍵盤 (F5 切回 Arduino)" : "輸入:Arduino 硬體");
            }

            if (Input.GetKeyDown(_kCal))
            {
                if (!_everReceived) Toast("還沒收到 Arduino 資料,無法校正");
                else if (!_calibrating) BeginCalibration();
                else EndCalibration();
            }

            if (Input.GetKeyDown(_kCenter))
            {
                if (!_everReceived) Toast("還沒收到 Arduino 資料");
                else
                {
                    steerCenter = rawSteer;
                    SaveCalibration();
                    Toast("方向盤中心 = " + steerCenter);
                    Debug.Log("[Arduino] 方向盤中心 = " + steerCenter);
                }
            }

            if (_everReceived && !_forceKeyboard)
            {
                bool dKey = Input.GetKeyDown(_kDrive), rKey = Input.GetKeyDown(_kReverse);
                if (_gearSwitchActive)
                {
                    if (dKey || rKey) Toast("檔位由 A3 開關控制(ON = D,OFF = R)");
                }
                else
                {
                    if (dKey) TrySetReverse(false);
                    if (rKey) TrySetReverse(true);
                }
            }
        }

        /// <summary>檔位開關(A3):ON(導通)= D,OFF(斷開)= R。車輛還在移動時先不換,停妥後自動同步。</summary>
        void SyncGearSwitch(int raw)
        {
            bool wantReverse = _cfg.invertGearSwitch ? (raw == 1) : (raw == 0);
            if (DriveInput.Reverse == wantReverse) { _gearPendingWarned = false; return; }

            DrivableCar car = CourseHooks.Car;
            float kmh = car != null ? car.SpeedKmh : 0f;
            if (kmh > 3f)
            {
                if (!_gearPendingWarned)
                {
                    _gearPendingWarned = true;
                    Toast("車輛還在移動,停妥後才會切到 " + (wantReverse ? "R 倒車" : "D 前進"));
                }
                return;
            }
            _gearPendingWarned = false;
            DriveInput.Reverse = wantReverse;
            Toast(wantReverse ? "檔位 R 倒車" : "檔位 D 前進");
        }

        void TrySetReverse(bool reverse)
        {
            if (DriveInput.Reverse == reverse) return;
            DrivableCar car = CourseHooks.Car;
            float kmh = car != null ? car.SpeedKmh : 0f;
            if (kmh > 3f) { Toast("車輛還在移動,停妥後才能換檔"); return; }
            DriveInput.Reverse = reverse;
            Toast(reverse ? "檔位 R 倒車" : "檔位 D 前進");
        }

        // ------------------------------------------------------------ 數值換算

        float NormalizeSteer(int raw)
        {
            float v = raw >= steerCenter
                ? (raw - steerCenter) / (float)Mathf.Max(1, steerMax - steerCenter)
                : (raw - steerCenter) / (float)Mathf.Max(1, steerCenter - steerMin);
            v = Mathf.Clamp(v, -1f, 1f);
            if (_cfg.invertSteer) v = -v;
            return Deadzone(v, _cfg.steerDeadzone);
        }

        float NormalizePedal(int raw, int min, int max, bool invert)
        {
            float v = Mathf.Clamp01((raw - min) / (float)Mathf.Max(1, max - min));
            if (invert) v = 1f - v;
            return Deadzone(v, _cfg.pedalDeadzone);
        }

        static float Deadzone(float v, float dz)
        {
            float a = Mathf.Abs(v);
            if (a < dz) return 0f;
            return Mathf.Sign(v) * (a - dz) / (1f - dz);
        }

        // ------------------------------------------------------------ 校正

        void BeginCalibration()
        {
            _calibrating = true;
            for (int i = 0; i < 3; i++) { _capMin[i] = int.MaxValue; _capMax[i] = int.MinValue; }
            Toast("校正中:方向盤轉到左右極限、油門與煞車各推到底再放開,然後再按 F2");
            Debug.Log("[Arduino] 校正開始:方向盤轉到左右極限、油門與煞車各推到底再放開,然後再按一次校正鍵");
        }

        void EndCalibration()
        {
            _calibrating = false;
            // 範圍太小(沒動到)的軸維持原值,避免把校正壞掉
            if (_capMax[0] - _capMin[0] >= 50)
            {
                steerMin = _capMin[0]; steerMax = _capMax[0];
                steerCenter = (steerMin + steerMax) / 2;
            }
            if (_capMax[1] - _capMin[1] >= 50) { throttleMin = _capMin[1]; throttleMax = _capMax[1]; }
            if (_capMax[2] - _capMin[2] >= 50) { brakeMin = _capMin[2]; brakeMax = _capMax[2]; }
            SaveCalibration();
            string msg = "校正完成  方向 " + steerMin + "/" + steerCenter + "/" + steerMax +
                         "  油門 " + throttleMin + "-" + throttleMax + "  煞車 " + brakeMin + "-" + brakeMax;
            Toast(msg);
            Debug.Log("[Arduino] " + msg);
        }

        void SaveCalibration()
        {
            PlayerPrefs.SetInt("DC_AVI_steerMin", steerMin);
            PlayerPrefs.SetInt("DC_AVI_steerCenter", steerCenter);
            PlayerPrefs.SetInt("DC_AVI_steerMax", steerMax);
            PlayerPrefs.SetInt("DC_AVI_throttleMin", throttleMin);
            PlayerPrefs.SetInt("DC_AVI_throttleMax", throttleMax);
            PlayerPrefs.SetInt("DC_AVI_brakeMin", brakeMin);
            PlayerPrefs.SetInt("DC_AVI_brakeMax", brakeMax);
            PlayerPrefs.Save();
        }

        void LoadCalibration()
        {
            steerMin = PlayerPrefs.GetInt("DC_AVI_steerMin", steerMin);
            steerCenter = PlayerPrefs.GetInt("DC_AVI_steerCenter", steerCenter);
            steerMax = PlayerPrefs.GetInt("DC_AVI_steerMax", steerMax);
            throttleMin = PlayerPrefs.GetInt("DC_AVI_throttleMin", throttleMin);
            throttleMax = PlayerPrefs.GetInt("DC_AVI_throttleMax", throttleMax);
            brakeMin = PlayerPrefs.GetInt("DC_AVI_brakeMin", brakeMin);
            brakeMax = PlayerPrefs.GetInt("DC_AVI_brakeMax", brakeMax);
        }

        // ------------------------------------------------------------ 設定檔

        static string ConfigPath { get { return Path.Combine(Application.streamingAssetsPath, ConfigFile); } }

        void LoadConfig()
        {
            _cfg = new ArduinoInputConfig();
            try
            {
                string p = ConfigPath;
                if (File.Exists(p))
                {
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(p, Encoding.UTF8), _cfg);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.WriteAllText(p, JsonUtility.ToJson(_cfg, true), new UTF8Encoding(false));
                    Debug.Log("[Arduino] 已建立預設設定檔:" + p);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Arduino] 讀取設定檔失敗,改用預設值:" + e.Message);
            }
            _cfg.baudRate = Mathf.Max(300, _cfg.baudRate);
            _cfg.timeoutSeconds = Mathf.Max(0.1f, _cfg.timeoutSeconds);
        }

        static KeyCode Key(string name, KeyCode fallback)
        {
            KeyCode k;
            if (!string.IsNullOrEmpty(name) && Enum.TryParse(name.Trim(), true, out k)) return k;
            return fallback;
        }

        // ------------------------------------------------------------ 提示 / 除錯面板

        void Toast(string msg)
        {
            _toast = msg;
            _toastUntil = Time.unscaledTime + 4f;
        }

        void OnGUI()
        {
            bool toast = !string.IsNullOrEmpty(_toast) && Time.unscaledTime < _toastUntil;
            if (!toast && !_overlay) return;

            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = false };
                Font f = UIKit.UIFont;
                if (f != null) { _box.font = f; _label.font = f; }
                _box.normal.textColor = Color.white;
                _label.normal.textColor = Color.white;
            }

            if (toast)
            {
                float w = Mathf.Min(760f, Screen.width - 40f);
                GUI.Box(new Rect((Screen.width - w) * 0.5f, 14f, w, 44f), _toast, _box);
            }

            if (_overlay)
            {
                string link = _forceKeyboard ? "鍵盤模式 (F5 切回 Arduino)"
                    : DriveInput.UseArduino ? (DriveInput.LinkLost ? "斷線!已全力煞車" : "Arduino 已連線") : "等待 Arduino 資料...";
                var sb = new StringBuilder();
                sb.Append("Arduino 輸入  (F4 關閉)\n");
                sb.Append("狀態:").Append(link).Append('\n');
                sb.Append("連線:").Append(string.IsNullOrEmpty(_portInUse) ? _status : _portInUse + "  " + _pps.ToString("0") + " 筆/秒").Append('\n');
                sb.Append("原始值  方向 ").Append(_rs).Append("  油門 ").Append(_rt).Append("  煞車 ").Append(_rb).Append('\n');
                sb.Append("輸出  方向 ").Append(DriveInput.Steer.ToString("+0.00;-0.00;0.00"))
                  .Append("  油門 ").Append(DriveInput.Throttle.ToString("0.00"))
                  .Append("  煞車 ").Append(DriveInput.Brake.ToString("0.00"))
                  .Append("  檔位 ").Append(DriveInput.Reverse ? "R" : "D")
                  .Append(_gearSwitchActive ? (_rg == 1 ? "  (A3 開關 ON)" : "  (A3 開關 OFF)") : "").Append('\n');
                sb.Append("校正 ").Append(_calibrating ? "[掃描中]" : "").Append(" 方向 ").Append(steerMin).Append('/').Append(steerCenter).Append('/').Append(steerMax)
                  .Append("  油門 ").Append(throttleMin).Append('-').Append(throttleMax)
                  .Append("  煞車 ").Append(brakeMin).Append('-').Append(brakeMax).Append('\n');
                sb.Append("F2 校正  F3 方向中心  F5 鍵盤/硬體  ");
                if (_gearSwitchActive) sb.Append("檔位:A3 開關 (ON=D, OFF=R)");
                else sb.Append(_kDrive).Append("=D  ").Append(_kReverse).Append("=R");
                GUI.Box(new Rect(12f, 70f, 620f, 150f), GUIContent.none);
                GUI.Label(new Rect(22f, 74f, 600f, 144f), sb.ToString(), _label);
            }
        }

        // ============================================================ 序列埠(背景執行緒)

#if ARDUINO_SERIAL
        Thread _thread;
        volatile bool _running;
        readonly byte[] _buf = new byte[512];
        readonly StringBuilder _line = new StringBuilder(64);

        void StartWorker()
        {
            if (_thread != null) return;
            _running = true;
            _thread = new Thread(WorkerLoop) { IsBackground = true, Name = "ArduinoInputReader" };
            _thread.Start();
        }

        void StopWorker()
        {
            _running = false;
            if (_thread != null)
            {
                // 讀取迴圈每 ~2 ms 檢查一次 _running,埠由工作執行緒自己關閉
                if (!_thread.Join(1200)) { try { _thread.Interrupt(); } catch { } }
                _thread = null;
            }
        }

        void WorkerLoop()
        {
            while (_running)
            {
                SerialPort sp = null;
                try
                {
                    sp = ConnectAny();
                    if (sp == null)
                    {
                        _portInUse = "";
                        _status = "找不到 Arduino(確認接線、埠名,並關閉 Arduino IDE 的序列埠監控視窗)";
                        SleepWhileRunning(1500);
                        continue;
                    }
                    _portInUse = sp.PortName;
                    _status = "已連線 " + sp.PortName;
                    Debug.Log("[Arduino] 已連線 " + sp.PortName + " @ " + _cfg.baudRate);
                    ReadLoop(sp);
                }
                catch (ThreadInterruptedException) { break; }
                catch (Exception e)
                {
                    _status = "序列埠錯誤:" + e.Message;
                }
                finally
                {
                    CloseQuiet(sp);
                    _portInUse = "";
                }
                SleepWhileRunning(600);   // 拔線後重連的間隔
            }
        }

        SerialPort ConnectAny()
        {
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(_cfg.portName)) candidates.Add(_cfg.portName.Trim());
            if (_cfg.autoDetect)
            {
                string[] names = null;
                try { names = SerialPort.GetPortNames(); } catch { }
                if (names != null)
                    foreach (string n in names)
                        if (!candidates.Contains(n) && LooksLikeArduino(n)) candidates.Add(n);
            }

            foreach (string name in candidates)
            {
                if (!_running) return null;
                _status = "嘗試 " + name + " ...";
                SerialPort sp = TryOpen(name);
                if (sp == null) continue;

                // 確認真的有 "數字,數字,數字" 的資料才算數(最多等 3 秒)
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    while (_running && sw.ElapsedMilliseconds < 3000)
                    {
                        if (Pump(sp)) return sp;
                        Thread.Sleep(5);
                    }
                }
                catch (ThreadInterruptedException) { CloseQuiet(sp); throw; }
                catch (Exception) { }
                CloseQuiet(sp);
            }
            return null;
        }

        SerialPort TryOpen(string name)
        {
            try
            {
                var sp = new SerialPort(name, _cfg.baudRate, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 100,
                    WriteTimeout = 100,
                    DtrEnable = true,    // Leonardo / Micro (ATmega32U4) 需要 DTR 才會開始送資料
                    NewLine = "\n"
                };
                sp.Open();
                try { sp.DiscardInBuffer(); } catch { }
                _line.Length = 0;
                return sp;
            }
            catch (Exception)
            {
                return null;
            }
        }

        static bool LooksLikeArduino(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer)
                return name.StartsWith("COM", StringComparison.OrdinalIgnoreCase);
            return name.IndexOf("usbmodem", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("ttyACM", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("ttyUSB", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("usbserial", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void ReadLoop(SerialPort sp)
        {
            var idle = System.Diagnostics.Stopwatch.StartNew();
            while (_running)
            {
                if (Pump(sp)) idle.Restart();
                else if (idle.ElapsedMilliseconds > 3000) { _status = "3 秒沒有資料,重新連線"; return; }
                Thread.Sleep(2);
            }
        }

        /// <summary>讀出目前緩衝區內所有位元組並解析成行。回傳這次是否解析到至少一筆有效資料。</summary>
        bool Pump(SerialPort sp)
        {
            int n = sp.BytesToRead;
            if (n <= 0) return false;
            if (n > _buf.Length) n = _buf.Length;
            int r = sp.Read(_buf, 0, n);
            return FeedBytes(_buf, r);
        }

        /// <summary>把收到的位元組組成一行一行並解析。回傳是否解析到至少一筆有效資料。</summary>
        bool FeedBytes(byte[] buf, int count)
        {
            bool got = false;
            for (int i = 0; i < count; i++)
            {
                byte c = buf[i];
                if (c == (byte)'\n')
                {
                    if (ParseLine(_line.ToString())) got = true;
                    _line.Length = 0;
                }
                else if (c != (byte)'\r')
                {
                    if (_line.Length < 64) _line.Append((char)c);
                    else _line.Length = 0;      // 沒有換行字元的垃圾資料
                }
            }
            return got;
        }

        bool ParseLine(string line)
        {
            string[] p = line.Trim().Split(',');
            int s, t, b, g = -1;
            if (p.Length != 3 && p.Length != 4) return false;      // 方向,油門,煞車[,檔位開關]
            if (!int.TryParse(p[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out s)) return false;
            if (!int.TryParse(p[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) return false;
            if (!int.TryParse(p[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out b)) return false;
            if (p.Length == 4)
            {
                if (!int.TryParse(p[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out g)) return false;
                g = g != 0 ? 1 : 0;
            }
            if (s < 0 || t < 0 || b < 0) return false;
            lock (_lock)
            {
                _rawS = s; _rawT = t; _rawB = b; _rawG = g;
                _packetCount++;
            }
            return true;
        }

        static void CloseQuiet(SerialPort sp)
        {
            if (sp == null) return;
            try { if (sp.IsOpen) sp.Close(); } catch { }
            try { sp.Dispose(); } catch { }
        }

        void SleepWhileRunning(int ms)
        {
            int waited = 0;
            while (_running && waited < ms) { Thread.Sleep(20); waited += 20; }
        }
#else
        void StartWorker()
        {
            _status = "此平台 / 設定不支援序列埠";
            Debug.LogWarning("[Arduino] 目前的 Api Compatibility Level 不是 .NET Framework,沒有 System.IO.Ports,Arduino 輸入停用(鍵盤仍可玩)。\n" +
                             "請到 Edit > Project Settings > Player > Other Settings > Api Compatibility Level 改成「.NET Framework」。");
        }

        void StopWorker() { }
#endif
    }
}
