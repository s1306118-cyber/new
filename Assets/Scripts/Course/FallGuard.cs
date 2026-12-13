using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>防墜保險:記住最後一個安全位置,車子掉落、懸空或翻覆時放回去。</summary>
    public class FallGuard : MonoBehaviour
    {
        DrivableCar _car;
        HashSet<Collider> _ignore;
        Vector3 _safePos;
        Quaternion _safeRot;
        bool _hasSafe;

        public void Init(DrivableCar car, HashSet<Collider> ignore) { _car = car; _ignore = ignore; }

        /// <summary>p 的下方(上 1.5 m 起、往下 6 m)是否有地面。</summary>
        public static bool Ground(Vector3 p, Transform self, HashSet<Collider> ignore, out Vector3 point)
        {
            point = p;
            float best = float.MaxValue;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 1.5f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(self) || h.normal.y < 0.5f) continue;
                if (ignore != null && ignore.Contains(h.collider)) continue;
                if (h.distance < best) { best = h.distance; point = h.point; }
            }
            return best < float.MaxValue;
        }

        void LateUpdate()
        {
            if (_car == null) return;
            Transform t = _car.transform;
            Vector3 under;
            bool center = Ground(t.position, t, _ignore, out under);

            bool safe = center && t.up.y > 0.8f;
            foreach (var w in _car.Wheels)
            {
                if (!safe) break;
                Vector3 wheelGround;
                safe = Ground(t.TransformPoint(w), t, _ignore, out wheelGround);
            }

            if (safe)
            {
                _safePos = under + Vector3.up * 0.05f;
                _safeRot = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
                _hasSafe = true;
            }
            else if (_hasSafe && (!center || t.position.y < _safePos.y - 3f || t.up.y < 0.2f))
            {
                _car.Place(_safePos, _safeRot);
            }
        }
    }
}
