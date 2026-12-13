using System;
using System.Reflection;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 掛在 VPP 車輛上(由 <see cref="VppCar"/> 自動加入)。
    /// Arduino 模式時,每個物理步進把 <see cref="DriveInput"/> 的方向 / 油門 / 煞車 / 檔位
    /// 寫進 VPP 的資料匯流排,等同原本 drivingclass-p1view 專案的 ArduinoVehicleInput 做法:
    ///     vehicle.data.Set(Channel.Input, InputData.Steer, -10000~10000)
    ///     vehicle.data.Set(Channel.Input, InputData.Throttle / Brake, 0~10000)
    ///     vehicle.data.Set(Channel.Input, InputData.AutomaticGear, R 或 D)
    ///
    /// 為了「沒匯入 VPP 也能編譯」,這裡全部用反射,不直接引用 VehiclePhysics 命名空間。
    /// VPP 的鍵盤輸入元件(VPStandardInput)則由 VppCar 在 Arduino 模式時停用,避免互相覆蓋。
    /// </summary>
    [DisallowMultipleComponent]
    public class VppInputBridge : MonoBehaviour
    {
        // VPP 資料匯流排常數(已對照 VehiclePhysics.dll 確認),找得到型別時會改用 VPP 自己的值
        int _chInput = 0;
        int _kSteer = 0, _kThrottle = 1, _kBrake = 2, _kAutoGear = 6;
        int _gearR = 2, _gearD = 4;

        DrivableCar _car;
        object _data;               // VPP 的 DataBus
        MethodInfo _set;            // DataBus.Set(int channel, int key, int value)
        readonly object[] _args = new object[3];
        bool _ready;
        float _nextBind;
        bool _warned;
        float _bindStart = -1f;

        // 引擎啟動(若車上有 VPVehicleToolkit)
        Component _toolkit;
        MethodInfo _startEngine;
        PropertyInfo _isStarted, _isStarting;
        float _nextEngineCheck;

        void Awake()
        {
            _car = GetComponent<DrivableCar>();
        }

        void FixedUpdate()
        {
            if (!DriveInput.UseArduino) return;
            if (!_ready)
            {
                if (Time.unscaledTime < _nextBind) return;
                _nextBind = Time.unscaledTime + 0.5f;
                if (!TryBind()) return;
            }

            bool on = _car == null || _car.InputEnabled;
            float steer = on ? DriveInput.Steer : 0f;
            float throttle = on ? DriveInput.Throttle : 0f;
            float brake = on ? DriveInput.BrakeAmount : 1f;

            try
            {
                Set(_kSteer, Mathf.RoundToInt(Mathf.Clamp(steer, -1f, 1f) * 10000f));
                Set(_kThrottle, Mathf.RoundToInt(Mathf.Clamp01(throttle) * 10000f));
                Set(_kBrake, Mathf.RoundToInt(Mathf.Clamp01(brake) * 10000f));
                Set(_kAutoGear, DriveInput.Reverse ? _gearR : _gearD);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VppInputBridge] 寫入 VPP 輸入失敗:" + e.Message);
                _ready = false;
                return;
            }

            if (on) EnsureEngine();
        }

        void Set(int key, int value)
        {
            _args[0] = _chInput; _args[1] = key; _args[2] = value;
            _set.Invoke(_data, _args);
        }

        // ------------------------------------------------------------ 綁定 VPP

        bool TryBind()
        {
            if (_bindStart < 0f) _bindStart = Time.unscaledTime;

            foreach (var mb in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                Type t = mb.GetType();
                if (t.Namespace != "VehiclePhysics") continue;

                FieldInfo f = t.GetField("data", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                if (f == null) continue;
                object d = f.GetValue(mb);
                if (d == null) continue;
                MethodInfo m = d.GetType().GetMethod("Set", new[] { typeof(int), typeof(int), typeof(int) });
                if (m == null) continue;

                _data = d;
                _set = m;
                ReadConstants(t.Assembly);
                FindToolkit(t.Assembly);
                _ready = true;
                Debug.Log("[VppInputBridge] 已綁定 VPP 資料匯流排(" + t.Name + "),Arduino 輸入生效。");
                return true;
            }

            if (!_warned && Time.unscaledTime - _bindStart > 3f)
            {
                _warned = true;
                Debug.LogWarning("[VppInputBridge] 3 秒內找不到 VPP 車輛控制器(VPVehicleController),車子不會收到 Arduino 輸入。");
            }
            return false;
        }

        void ReadConstants(Assembly asm)
        {
            _chInput = ReadConst(asm, "VehiclePhysics.Channel", "Input", _chInput);
            _kSteer = ReadConst(asm, "VehiclePhysics.InputData", "Steer", _kSteer);
            _kThrottle = ReadConst(asm, "VehiclePhysics.InputData", "Throttle", _kThrottle);
            _kBrake = ReadConst(asm, "VehiclePhysics.InputData", "Brake", _kBrake);
            _kAutoGear = ReadConst(asm, "VehiclePhysics.InputData", "AutomaticGear", _kAutoGear);

            Type gears = asm.GetType("VehiclePhysics.Gearbox+AutomaticGear");
            if (gears != null && gears.IsEnum)
            {
                try
                {
                    _gearR = Convert.ToInt32(Enum.Parse(gears, "R"));
                    _gearD = Convert.ToInt32(Enum.Parse(gears, "D"));
                }
                catch { }
            }
        }

        static int ReadConst(Assembly asm, string typeName, string field, int fallback)
        {
            try
            {
                Type t = asm.GetType(typeName);
                if (t == null) return fallback;
                FieldInfo f = t.GetField(field, BindingFlags.Public | BindingFlags.Static);
                if (f == null) return fallback;
                object v = f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null);
                return Convert.ToInt32(v);
            }
            catch { return fallback; }
        }

        // ------------------------------------------------------------ 引擎

        void FindToolkit(Assembly asm)
        {
            Type tk = asm.GetType("VehiclePhysics.VPVehicleToolkit");
            if (tk == null) return;
            _toolkit = GetComponentInChildren(tk, true);
            if (_toolkit == null) return;
            _startEngine = tk.GetMethod("StartEngine", Type.EmptyTypes);
            _isStarted = tk.GetProperty("isEngineStarted");
            _isStarting = tk.GetProperty("isEngineStarting");
        }

        /// <summary>
        /// 鍵盤輸入元件停用後,沒人按點火鍵。車上有 VPVehicleToolkit 時,引擎沒在運轉就幫忙啟動
        /// (也會在熄火後自動重新發動,考試用的簡化)。沒有 Toolkit 就什麼都不做。
        /// </summary>
        void EnsureEngine()
        {
            if (_toolkit == null || _startEngine == null || _isStarted == null) return;
            if (Time.unscaledTime < _nextEngineCheck) return;
            _nextEngineCheck = Time.unscaledTime + 0.5f;
            try
            {
                bool started = (bool)_isStarted.GetValue(_toolkit, null);
                bool starting = _isStarting != null && (bool)_isStarting.GetValue(_toolkit, null);
                if (!started && !starting) _startEngine.Invoke(_toolkit, null);
            }
            catch { }
        }
    }
}
