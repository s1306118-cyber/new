using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// Vehicle Physics Pro 車輛的外掛包裝:掛在 VPP 車輛 prefab 的根物件上(Tools → 台灣場考 → 車輛 會自動加)。
    /// 本程式不直接引用 VPP 的型別,所以沒有匯入 VPP 專案也能編譯;
    /// 速度取自 Rigidbody,輸入開關則是找 VehiclePhysics 命名空間裡名稱含 Input 的元件。
    /// </summary>
    [DisallowMultipleComponent]
    public class VppCar : DrivableCar
    {
        [Tooltip("放車時,車輛原點離路面的高度(公尺)。車子陷進路面或掉落太高時調整這個值。")]
        public float PlaceHeight = 0.45f;

        Rigidbody _rb;
        readonly List<MonoBehaviour> _inputs = new List<MonoBehaviour>();
        Vector3[] _wheels;
        float _front = 2.2f;
        Vector3 _eye = new Vector3(-0.4f, 1.28f, 0.25f);
        bool _enabled = true;
        int _inputsApplied = -1;      // -1 = 尚未套用;0 = 輸入元件關;1 = 輸入元件開

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb == null) _rb = GetComponentInChildren<Rigidbody>();
            foreach (var mb in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var t = mb.GetType();
                if (t.Namespace == "VehiclePhysics" && t.Name.Contains("Input")) _inputs.Add(mb);
            }
            if (_inputs.Count == 0)
                Debug.LogWarning("[VppCar] 找不到 VPP 的輸入元件(例如 VPStandardInput),車子可能無法被鍵盤操作。");
            if (_rb != null) _rb.gameObject.AddComponent<VehicleObstacleContacts>().Report = ReportObstacleContact;
            // Arduino 輸入:把 DriveInput 寫進 VPP 資料匯流排(沒有 Arduino 時這個元件什麼都不做)
            if (GetComponent<VppInputBridge>() == null) gameObject.AddComponent<VppInputBridge>();
            Measure();
        }

        void Update()
        {
            // Arduino 一連上就把 VPP 內建的鍵盤輸入元件關掉,否則它會每個物理步進把方向 / 油門 / 煞車蓋回去
            ApplyInputComponents();
        }

        void ApplyInputComponents()
        {
            bool want = _enabled && !DriveInput.UseArduino;
            int state = want ? 1 : 0;
            if (state == _inputsApplied) return;
            _inputsApplied = state;
            foreach (var mb in _inputs) if (mb != null) mb.enabled = want;
        }

        void Measure()
        {
            bool has = false;
            Bounds b = new Bounds();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                Bounds wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = wb.center + Vector3.Scale(wb.extents, new Vector3(
                        (i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 l = transform.InverseTransformPoint(corner);
                    if (!has) { b = new Bounds(l, Vector3.zero); has = true; }
                    else b.Encapsulate(l);
                }
            }

            if (!has) { _wheels = SimpleCar.WheelLocal; return; }

            float x = b.size.x * 0.42f, z = b.size.z * 0.30f, y = b.min.y + 0.1f;
            _wheels = new[]
            {
                new Vector3(b.center.x - x, y, b.center.z + z), new Vector3(b.center.x + x, y, b.center.z + z),
                new Vector3(b.center.x - x, y, b.center.z - z), new Vector3(b.center.x + x, y, b.center.z - z)
            };
            _front = b.max.z;
            // 台灣靠右行駛,駕駛座在車內左側
            _eye = new Vector3(b.center.x - 0.35f, Mathf.Min(b.max.y - 0.2f, b.min.y + 1.3f), b.center.z + 0.1f);
        }

        public override bool InputEnabled
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                ApplyInputComponents();
                // 不能駕駛的時候(開場橫幅、過關轉場、不合格)直接凍結,避免坡道上溜車
                if (_rb != null) _rb.constraints = value ? RigidbodyConstraints.None : RigidbodyConstraints.FreezeAll;
            }
        }

        public override float ForwardSpeed
        {
            get { return _rb != null ? Vector3.Dot(_rb.velocity, transform.forward) : 0f; }
        }

        public override Vector3[] Wheels { get { return _wheels ?? SimpleCar.WheelLocal; } }
        public override float FrontOffset { get { return _front; } }
        public override Vector3 DriverEye { get { return _eye; } }

        public override void Place(Vector3 pos, Quaternion rot)
        {
            pos += Vector3.up * PlaceHeight;
            transform.SetPositionAndRotation(pos, rot);
            if (_rb != null)
            {
                _rb.position = pos;
                _rb.rotation = rot;
                if (!_rb.isKinematic)
                {
                    _rb.velocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
            }
            Physics.SyncTransforms();
        }

        public override void SetIgnoredColliders(HashSet<Collider> ignore)
        {
            if (ignore == null) return;
            var mine = GetComponentsInChildren<Collider>();
            foreach (var other in ignore)
            {
                if (other == null) continue;
                foreach (var c in mine)
                    if (c != null && c.enabled) Physics.IgnoreCollision(c, other, true);
            }
        }
    }
}
