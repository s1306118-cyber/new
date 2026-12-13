using System;
using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 簡易交通車:沿直線行駛,遇紅/黃燈在停止線前停下,前方有車(含玩家)就保持車距。
    /// 以 kinematic Rigidbody 移動,所以實體物理的 VPP 玩家車也能正確被它擋住。
    /// </summary>
    public class TrafficCar : MonoBehaviour
    {
        public static readonly List<TrafficCar> All = new List<TrafficCar>();

        public float CruiseSpeed = 6f;       // m/s,約 22 km/h
        public float MaxDistance = 80f;
        public bool HasStop;
        public Vector3 StopPoint;
        public Func<bool> MustStop;          // 回傳 true = 該方向現在是紅燈或黃燈
        public Action OnGone;

        Vector3 _dir;
        Rigidbody _rb;
        float _speed, _traveled;

        public void Setup(Vector3 pos, Vector3 dir)
        {
            _dir = dir;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, Vector3.up));
            _rb = gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = true;
            _rb.useGravity = false;
            _speed = CruiseSpeed;
            All.Add(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (OnGone != null) { OnGone(); OnGone = null; }
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            float target = CruiseSpeed;
            Vector3 right = Vector3.Cross(Vector3.up, _dir);

            // 號誌:紅/黃燈時在停止線前停下。已經快衝過線的(離線很近、速度快)就不煞了
            if (HasStop && MustStop != null && MustStop())
            {
                float d = Vector3.Dot(StopPoint - _rb.position, _dir) - 2.4f;   // 車頭到停止線
                if (d > -0.5f && (d > 3f || _speed < 2f))
                    target = d < 0.3f ? 0f : Mathf.Min(target, d * 1.2f);
            }

            // 前車(含玩家)
            target = Mathf.Min(target, GapLimit(_rb.position, _dir, right, CruiseSpeed));

            _speed = Mathf.MoveTowards(_speed, target, (target < _speed ? 6f : 2.5f) * dt);
            float step = _speed * dt;
            _rb.MovePosition(_rb.position + _dir * step);
            _traveled += step;
            if (_traveled > MaxDistance) Destroy(gameObject);
        }

        float GapLimit(Vector3 pos, Vector3 dir, Vector3 right, float cruise)
        {
            float limit = cruise;
            foreach (var o in All)
            {
                if (o == null || o == this) continue;
                limit = Mathf.Min(limit, LimitFor(o.transform.position, pos, dir, right, cruise));
            }
            DrivableCar player = CourseHooks.Car;
            if (player != null) limit = Mathf.Min(limit, LimitFor(player.transform.position, pos, dir, right, cruise));
            return limit;
        }

        static float LimitFor(Vector3 other, Vector3 pos, Vector3 dir, Vector3 right, float cruise)
        {
            Vector3 rel = other - pos;
            rel.y = 0f;
            float ahead = Vector3.Dot(rel, dir);
            if (ahead <= 0f || ahead > 14f || Mathf.Abs(Vector3.Dot(rel, right)) > 1.7f) return cruise;
            float gap = ahead - 4.8f;                 // 兩車中心距離扣掉車長
            return gap < 0.5f ? 0f : Mathf.Min(cruise, gap * 1.2f);
        }
    }
}
