using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 暫時用的簡易小客車:不使用剛體物理,而是自己計算移動,行為穩定、好除錯。
    ///   W/S 或 ↑/↓ = 油門 / 煞車與倒車    A/D 或 ←/→ = 轉向    Space = 手煞車
    /// 之後要換成 Vehicle Physics Pro 的車,只需保留 ForwardSpeed、SpeedKmh、Place、InputEnabled 這幾個成員。
    /// </summary>
    public class SimpleCar : DrivableCar
    {
        public const float Size = 0.68f;     // 車身縮放比例
        public override float FrontOffset { get { return 2.2f * Size; } }
        public float MaxSpeed = 8f;          // m/s,約 29 km/h(場考低速)
        public float MaxReverse = 3.5f;
        public float Accel = 3.5f;
        public float Brake = 8f;
        public float Drag = 2.5f;
        public float WheelBase = 2.6f;
        public float MaxSteerDeg = 36f;
        public override Vector3 DriverEye { get { return new Vector3(-0.35f, 1.38f, 0.25f); } }

        bool _inputEnabled = true;
        public HashSet<Collider> IgnoreColliders;   // 感應管等不應擋車的物件

        public override bool InputEnabled
        {
            get { return _inputEnabled; }
            set { _inputEnabled = value; }
        }

        public override void SetIgnoredColliders(HashSet<Collider> ignore) { IgnoreColliders = ignore; }
        public override Vector3[] Wheels { get { return WheelLocal; } }

        /// <summary>車輪位置(本地座標),用來偵測壓線。</summary>
        public static readonly Vector3[] WheelLocal =
        {
            new Vector3(-0.8f, 0.1f,  1.4f), new Vector3(0.8f, 0.1f,  1.4f),
            new Vector3(-0.8f, 0.1f, -1.4f), new Vector3(0.8f, 0.1f, -1.4f)
        };

        float _speed, _yaw, _vy, _steerSmooth;
        float _pedal;                 // 油門踏板漸進量
        CarVisual _visual;
        Vector3 _normal = Vector3.up;

        public override float ForwardSpeed { get { return _speed; } }

        void Awake()
        {
            BuildVisuals();
            transform.localScale = Vector3.one * Size;
        }

        public override void Place(Vector3 pos, Quaternion rot)
        {
            transform.SetPositionAndRotation(pos, rot);
            _yaw = rot.eulerAngles.y;
            _speed = 0f;
            _vy = 0f;
            _steerSmooth = 0f;
            _pedal = 0f;
            _normal = Vector3.up;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float throttle = 0f, steer = 0f, brakeAmt = 0f;
            if (InputEnabled)
            {
                // 鍵盤 (W/S/A/D/Space) 或 Arduino (油門滑桿 / 煞車滑桿 / 方向盤電阻),由 DriveInput 統一提供
                throttle = DriveInput.Vertical;
                steer = DriveInput.Horizontal;
                brakeAmt = DriveInput.BrakeAmount;
            }

            // ---- 速度 ----
            float target = throttle > 0f ? MaxSpeed * throttle : (throttle < 0f ? MaxReverse * throttle : 0f);
            float rate;
            if (Mathf.Abs(throttle) < 0.01f) rate = Drag;
            else if (Mathf.Abs(_speed) > 0.1f && Mathf.Sign(target) != Mathf.Sign(_speed)) rate = Brake;
            else
            {
                // 起步漸進給力,車速越高加速越弱
                rate = Accel * _pedal * Mathf.Lerp(1f, 0.45f, Mathf.Abs(_speed) / MaxSpeed);
            }
            _pedal = Mathf.Abs(throttle) < 0.01f ? 0f : Mathf.MoveTowards(Mathf.Max(_pedal, 0.35f), 1f, 1.5f * dt);
            // 煞車(Space 或煞車滑桿):踩得越深減速越快,優先於油門
            if (InputEnabled && brakeAmt > 0.02f) { target = 0f; rate = Mathf.Max(Drag, Brake * 1.5f * brakeAmt); }
            if (!InputEnabled) { target = 0f; rate = Brake; }
            float oldSpeed = _speed;
            _speed = Mathf.MoveTowards(_speed, target, rate * dt);
            float accel = dt > 0f ? (_speed - oldSpeed) / dt : 0f;

            // ---- 轉向(自行車模型:倒車時轉向方向自然相反)----
            // 鍵盤要漸進轉向;實體方向盤已在 ArduinoInput 平滑過,直接快速跟隨
            _steerSmooth = Mathf.MoveTowards(_steerSmooth, steer, (DriveInput.UseArduino ? 14f : 2.2f) * dt);
            float steerAngle = _steerSmooth * MaxSteerDeg * Mathf.Deg2Rad;
            float oldYaw = _yaw;
            _yaw += (_speed / (WheelBase * Size)) * Mathf.Tan(steerAngle) * Mathf.Rad2Deg * dt;

            Quaternion yawRot = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 fwd = yawRot * Vector3.forward;
            Vector3 pos = transform.position;

            // ---- 移動(前方有牆/桿就停)----
            float dist = _speed * dt;
            if (Mathf.Abs(dist) > 1e-5f)
            {
                Vector3 dir = dist > 0f ? fwd : -fwd;
                if (Blocked(pos, dir, Mathf.Abs(dist))) { _speed = 0f; dist = 0f; }
            }
            pos += fwd * dist;

            // ---- 地圖邊緣:不讓車身任何一角開出去 ----
            if ((Mathf.Abs(dist) > 1e-5f) &&
                OffMap(pos, yawRot) > OffMap(transform.position, Quaternion.Euler(0f, oldYaw, 0f)))
            {
                pos = transform.position;
                _yaw = oldYaw;
                yawRot = Quaternion.Euler(0f, _yaw, 0f);
                fwd = yawRot * Vector3.forward;
                _speed = 0f;
                if (InputEnabled) ReportEdgeBlocked();
            }

            // ---- 貼地 ----
            float gy; Vector3 gn;
            if (GroundAt(pos, out gy, out gn))
            {
                if (pos.y < gy) pos.y = gy;
                else pos.y = Mathf.MoveTowards(pos.y, gy, 8f * dt);
                _vy = 0f;
                _normal = Vector3.Slerp(_normal, gn, Mathf.Clamp01(10f * dt));
            }
            else
            {
                _vy -= 9.81f * dt;
                pos.y += _vy * dt;
                _normal = Vector3.Slerp(_normal, Vector3.up, Mathf.Clamp01(4f * dt));
            }

            Vector3 flat = Vector3.ProjectOnPlane(fwd, _normal);
            if (flat.sqrMagnitude < 1e-6f) flat = fwd;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(flat.normalized, _normal));

            if (_visual != null)
                _visual.Animate(_speed, accel, _steerSmooth * MaxSteerDeg,
                    InputEnabled && (brakeAmt > 0.05f || throttle * oldSpeed < -0.05f), dt);
        }

        /// <summary>車身四角中,超出可行駛範圍或底下沒有地面的數量。</summary>
        int OffMap(Vector3 pos, Quaternion rot)
        {
            int count = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = pos + rot * new Vector3((i & 1) == 0 ? -0.9f : 0.9f, 0f, (i & 2) == 0 ? -2.2f : 2.2f) * Size;
                bool outside = HasLimit && (p.x < Limit.min.x || p.x > Limit.max.x || p.z < Limit.min.z || p.z > Limit.max.z);
                if (outside || !FallGuard.Ground(p, transform, IgnoreColliders, out _)) count++;
            }
            return count;
        }

        bool Blocked(Vector3 pos, Vector3 dir, float dist)
        {
            // 從車頭(或車尾)往移動方向掃一顆球,朝上的面視為路面,不算障礙
            Vector3 origin = pos + (Vector3.up * 1.1f + dir * 1.6f) * Size;
            var hits = Physics.SphereCastAll(origin, 0.6f * Size, dir, dist + 0.15f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.distance <= 0f) continue;                       // 原本就重疊的不算
                if (IgnoreColliders != null && IgnoreColliders.Contains(h.collider)) continue;
                if (h.normal.y > 0.7f) continue;
                if (InputEnabled) ReportObstacleContact(h.collider);
                return true;
            }
            return false;
        }

        bool GroundAt(Vector3 pos, out float y, out Vector3 normal)
        {
            y = 0f;
            normal = Vector3.up;
            var hits = Physics.RaycastAll(pos + Vector3.up * 1.0f, Vector3.down, 2.0f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            foreach (var h in hits)
            {
                if (IgnoreColliders != null && IgnoreColliders.Contains(h.collider)) continue;
                if (h.normal.y < 0.5f) continue;
                if (h.distance < best) { best = h.distance; y = h.point.y; normal = h.normal; found = true; }
            }
            return found;
        }

        // ------------------------------------------------------------------ 外觀(白色警車,用基本幾何組成)
        void BuildVisuals()
        {
            _visual = CarModel.Build(transform, new Color(0.94f, 0.95f, 0.97f), false, true);   // 白色警車外觀
        }
    }
}
