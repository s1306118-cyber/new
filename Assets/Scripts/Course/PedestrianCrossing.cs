using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 07 斑馬線停讓:行人(07_Person* 這些占位網格)沿 07_PedestrianPath_00~03 走過斑馬線並擺動手腳。
    /// 玩家接近時行人開始過馬路;走到對面停一會兒再走回來。
    /// 行人在路上時,玩家車頭越過停止線 = 「行人穿越道線未停讓行人」。
    ///
    /// 手腳擺動:每隻手/腳在上端(肩/髖)建一個轉軸,繞「垂直於前進方向」的世界軸擺動,
    /// 不依賴 FBX 的本地軸。
    /// </summary>
    public class PedestrianCrossing : MonoBehaviour
    {
        public float WalkSpeed = 1.25f;
        public float TriggerDistance = 24f;    // 玩家離斑馬線多近時,行人開始過馬路
        public float EndWait = 9f;             // 走到對面後停多久再走回來

        enum S { WaitFirst, Walking, Pause }

        class Limb
        {
            public Transform Pivot;
            public float Sign, Amp;
        }

        readonly Transform[] _path = new Transform[4];
        readonly List<Limb> _limbs = new List<Limb>();
        Transform _ped;
        Vector3 _heading;          // 路徑 00 → 03 的水平方向
        Vector3 _axisLocal;        // 手腳擺動軸(行人本地座標)
        Vector3 _center;           // 斑馬線中心
        float _dangerHalf;         // 行人在這個範圍內(沿行走方向、距中心)就算「在馬路上」
        LineCrossing _line;

        S _s = S.WaitFirst;
        int _idx, _target, _dir = 1;
        float _t, _phase, _swing;
        bool _fined;

        void Awake()
        {
            bool exam = MapUtil.Find("Exam_zebra_StopLine") != null;
            string prefix = exam ? "Exam_zebra_" : "07_";
            for (int i = 0; i < 4; i++) _path[i] = MapUtil.Find(prefix + "PedestrianPath_0" + i);
            for (int i = 0; i < 4; i++)
                if (_path[i] == null)
                {
                    Debug.LogWarning("[斑馬線] 找不到 " + prefix + "PedestrianPath_0" + i + ",行人不會移動。");
                    enabled = false;
                    return;
                }

            _heading = _path[3].position - _path[0].position;
            _heading.y = 0f;
            _heading.Normalize();
            _center = (_path[1].position + _path[2].position) * 0.5f;
            _dangerHalf = Vector3.Distance(_path[1].position, _path[2].position) * 0.5f + 1.5f;

            BuildPedestrian(exam ? "Exam_Person" : "07_Person");
            _line = new LineCrossing(prefix + "StopLine");
            CourseHooks.Reset += OnReset;
        }

        void OnDestroy()
        {
            CourseHooks.Reset -= OnReset;
        }

        void OnReset()
        {
            if (_line != null) _line.Reset();
        }

        void BuildPedestrian(string meshPrefix)
        {
            _ped = new GameObject("Pedestrian").transform;
            _ped.position = _path[0].position;
            _ped.rotation = Quaternion.identity;
            _axisLocal = Vector3.Cross(Vector3.up, _heading);

            var persons = new List<Renderer>();
            foreach (var r in FindObjectsOfType<MeshRenderer>())
                if (r.gameObject.name.StartsWith(meshPrefix)) persons.Add(r);

            var legPivots = new Dictionary<string, Transform>();
            // 第一輪:手與腳 → 各自的轉軸;身體與頭直接掛在行人底下
            foreach (var r in persons)
            {
                string n = r.gameObject.name;
                bool leg = n.Contains("PersonLeg"), arm = n.Contains("PersonArm");
                if (!leg && !arm)
                {
                    if (!n.Contains("PersonShoe")) r.transform.SetParent(_ped, true);
                    continue;
                }
                Bounds b = r.bounds;
                var pivot = new GameObject(n + "_Pivot").transform;
                pivot.SetParent(_ped, true);
                pivot.position = new Vector3(b.center.x, b.max.y, b.center.z);
                pivot.rotation = Quaternion.identity;
                r.transform.SetParent(pivot, true);

                string suffix = n.EndsWith("-1") ? "-1" : "1";
                float sign = suffix == "-1" ? -1f : 1f;
                if (leg) legPivots[suffix] = pivot;
                _limbs.Add(new Limb { Pivot = pivot, Sign = arm ? -sign : sign, Amp = leg ? 26f : 22f });
            }
            // 第二輪:鞋子跟著同側的腳
            foreach (var r in persons)
            {
                string n = r.gameObject.name;
                if (!n.Contains("PersonShoe")) continue;
                Transform leg;
                r.transform.SetParent(legPivots.TryGetValue(n.EndsWith("-1") ? "-1" : "1", out leg) ? leg : _ped, true);
            }

            // 碰撞體:玩家撞上去會被擋住(行人是 kinematic)
            var cap = _ped.gameObject.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 0.95f, 0f);
            cap.height = 1.8f;
            cap.radius = 0.3f;
            var rb = _ped.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            switch (_s)
            {
                case S.WaitFirst:
                    if (CourseHooks.DrivingStage("zebra") && CarNear()) StartWalk();
                    break;
                case S.Pause:
                    _t += dt;
                    if (_t >= EndWait) StartWalk();
                    break;
                case S.Walking:
                    Walk(dt);
                    break;
            }
            Animate(dt);
        }

        void LateUpdate() { CheckPlayer(); }

        bool CarNear()
        {
            DrivableCar car = CourseHooks.Car;
            if (car == null) return false;
            Vector3 d = car.transform.position - _center;
            d.y = 0f;
            return d.magnitude <= TriggerDistance;
        }

        void StartWalk()
        {
            _s = S.Walking;
            _target = _idx + _dir;
        }

        void Walk(float dt)
        {
            Vector3 goal = _path[_target].position;
            Vector3 flat = goal - _ped.position;
            flat.y = 0f;
            _ped.position = Vector3.MoveTowards(_ped.position, goal, WalkSpeed * dt);

            if (flat.sqrMagnitude > 1e-4f)
            {
                float yaw = Vector3.SignedAngle(_heading, flat.normalized, Vector3.up);
                _ped.rotation = Quaternion.Slerp(_ped.rotation, Quaternion.AngleAxis(yaw, Vector3.up), Mathf.Clamp01(8f * dt));
            }

            if ((goal - _ped.position).sqrMagnitude > 1e-4f) return;
            _idx = _target;
            _target += _dir;
            if (_target < 0 || _target > 3)
            {
                _s = S.Pause;
                _t = 0f;
                _dir = -_dir;
            }
        }

        void Animate(float dt)
        {
            float target = _s == S.Walking ? 1f : 0f;
            _swing = Mathf.MoveTowards(_swing, target, 4f * dt);
            if (_s == S.Walking) _phase += WalkSpeed * 5f * dt;
            foreach (var l in _limbs)
                l.Pivot.localRotation = Quaternion.AngleAxis(Mathf.Sin(_phase) * l.Amp * l.Sign * _swing, _axisLocal);
        }

        // ------------------------------------------------------------------ 玩家規則
        bool PedestrianOnRoad
        {
            get
            {
                if (_s != S.Walking) return false;
                float a = Vector3.Dot(_ped.position - _center, _heading);
                return Mathf.Abs(a) <= _dangerHalf;
            }
        }

        void CheckPlayer()
        {
            DrivableCar car = CourseHooks.Car;
            if (car == null || !CourseHooks.DrivingStage("zebra") || _line == null || !_line.Valid) return;

            if (_line.Crossed(car) && !_fined && PedestrianOnRoad)
            {
                _fined = true;
                CourseHooks.Violation("未停讓");
            }

            if (PedestrianOnRoad) CourseHooks.Status = "行人穿越中,請在停止線前停讓,等行人通過";
            else if (_s == S.Walking) CourseHooks.Status = "行人即將穿越,請減速注意";
            else CourseHooks.Status = "接近斑馬線請減速,注意行人";
        }
    }
}
