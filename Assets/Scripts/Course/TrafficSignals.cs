using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DrivingClass
{
    public enum Lamp { Red, Yellow, Green }

    /// <summary>
    /// 08 交岔路口的號誌控制:四組號誌(08_Signal_0~3)分成兩個方向輪流通行,
    /// 紅/黃/綠燈面各用自己的材質實例切換亮暗;玩家車頭在紅燈時越過停止線就回報「未遵守號誌指示」。
    /// 同時在 TrafficSpawn_North / TrafficSpawn_West 兩個預留點產生會依號誌停等的交通車。
    ///
    /// 方向對應:Signal_0、Signal_2 在 Blender 的 Y 軸道路(玩家起點的方向),Signal_1、Signal_3 在 X 軸道路。
    /// 若你改過地圖,玩家方向不是偶數號誌,把 PlayerOnEvenSignals 改成 false。
    /// </summary>
    public class TrafficSignals : MonoBehaviour
    {
        public float GreenTime = 10f;
        public float YellowTime = 3f;
        public float AllRedTime = 2f;
        public bool PlayerOnEvenSignals = true;
        public bool SpawnTraffic = true;
        [Tooltip("玩家合法進入路口後,黃燈最多延長幾秒,等車子通過路口才轉紅燈")]
        public float ClearMaxHold = 8f;
        [Tooltip("車頭越過停止線超過這個距離(公尺),視為已通過路口")]
        public float ClearDistance = 22f;

        class Lens
        {
            public Material Mat;
            public Color Off, On;
            public Transform Body;
            int _state = -1;

            public Lens(Renderer r, Color on)
            {
                Body = r.transform;
                Mat = r.material;                       // 取得此燈專屬的材質實例
                Off = Glow.ReadColor(Mat) * 0.30f;
                On = on;
                Set(false);
            }

            public void Set(bool lit)
            {
                int s = lit ? 1 : 0;
                if (s == _state) return;
                _state = s;
                Glow.Apply(Mat, lit ? On : Off, lit ? On * 2.2f : Color.black);
            }
        }

        class Head
        {
            public int Index;
            public Lens[] Lenses = new Lens[3];   // 0 紅 1 黃 2 綠
            public int Axis { get { return Index % 2; } }
        }

        class Lane
        {
            public Vector3 Pos, Dir;
            public int Axis;
            public Vector3 StopPoint;
            public bool HasStop;
            public float Timer;
            public int Alive;
        }

        static readonly Color[] OnColors =
        {
            new Color(1f, 0.10f, 0.06f), new Color(1f, 0.72f, 0.08f), new Color(0.12f, 1f, 0.42f)
        };

        readonly List<Head> _heads = new List<Head>();
        readonly List<Lane> _lanes = new List<Lane>();
        LineCrossing _line;
        // 階段:0 A 向綠、1 A 向黃、2 全紅、3 B 向綠、4 B 向黃、5 全紅(A = 偶數號誌)
        int _phase = 3;
        float _t;
        bool _started, _fined;
        // 玩家在綠燈/黃燈時合法越線後,號誌先不要轉紅燈,等車子開出路口
        bool _clearing;
        float _holdT;

        int PlayerAxis { get { return PlayerOnEvenSignals ? 0 : 1; } }

        float Dur(int phase)
        {
            if (phase == 0 || phase == 3) return GreenTime;
            if (phase == 1 || phase == 4) return YellowTime;
            return AllRedTime;
        }

        public Lamp LampOf(int axis)
        {
            int green = axis == 0 ? 0 : 3;
            if (_phase == green) return Lamp.Green;
            if (_phase == green + 1) return Lamp.Yellow;
            return Lamp.Red;
        }

        void Awake()
        {
            bool exam = MapUtil.Find("Exam_junction_StopLine") != null;
            FindHeads(exam ? "Exam_Signal_" : "08_Signal_");
            _line = new LineCrossing(exam ? "Exam_junction_StopLine" : "08_StopLine");
            Debug.Log("[號誌] 找到 " + _heads.Count + " 組號誌");
            if (SpawnTraffic && !exam) FindLanes();
            // 燈面原本被遮光罩擋住,往來車方向移到遮光罩前面
            if (exam && _line.Valid)
                foreach (var h in _heads)
                    foreach (var lens in h.Lenses)
                        if (lens != null) lens.Body.position -= _line.Forward * 0.1f;
            Refresh();
            CourseHooks.Reset += OnReset;
        }

        void OnDestroy()
        {
            CourseHooks.Reset -= OnReset;
        }

        void OnReset()
        {
            _clearing = false;
            _holdT = 0f;
            if (_line != null) _line.Reset();
        }

        void FindHeads(string prefix)
        {
            var map = new Dictionary<int, Head>();
            foreach (var r in FindObjectsOfType<MeshRenderer>())
            {
                string n = r.gameObject.name;
                if (!n.StartsWith(prefix) || !n.Contains("鏡面")) continue;
                Match m = Regex.Match(n.Substring(prefix.Length), @"^(\d+)_");
                if (!m.Success) continue;
                int kind = n.Contains("紅燈") ? 0 : (n.Contains("黃燈") ? 1 : (n.Contains("綠燈") ? 2 : -1));
                if (kind < 0) continue;
                int idx = int.Parse(m.Groups[1].Value);
                Head h;
                if (!map.TryGetValue(idx, out h))
                {
                    h = new Head { Index = idx };
                    map[idx] = h;
                    _heads.Add(h);
                }
                h.Lenses[kind] = new Lens(r, OnColors[kind]);
            }
        }

        void FindLanes()
        {
            var stopLines = new List<Vector3>();
            foreach (var r in FindObjectsOfType<MeshRenderer>())
                if (r.gameObject.name.StartsWith("08_Signal_StopLine")) stopLines.Add(r.bounds.center);

            string[] spawns = { "08_TrafficSpawn_North", "08_TrafficSpawn_West" };
            foreach (var s in spawns)
            {
                Vector3 pos, dir;
                if (!MapUtil.Marker(s, out pos, out dir)) continue;
                var lane = new Lane { Pos = pos, Dir = dir, Timer = 2f };
                lane.Axis = _line.Valid && Mathf.Abs(Vector3.Dot(dir, _line.Forward)) > 0.7f ? PlayerAxis : 1 - PlayerAxis;

                Vector3 right = Vector3.Cross(Vector3.up, dir);
                float best = float.MaxValue;
                foreach (var c in stopLines)
                {
                    Vector3 d = c - pos;
                    d.y = 0f;
                    float ahead = Vector3.Dot(d, dir);
                    float lat = Mathf.Abs(Vector3.Dot(d, right));
                    if (ahead > 1f && lat < 2.2f && ahead < best)
                    {
                        best = ahead;
                        lane.StopPoint = c;
                        lane.HasStop = true;
                    }
                }
                _lanes.Add(lane);
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // 還沒輪到路口關卡時,號誌也照常變換
            if (!_started) { _t += dt; while (_t >= Dur(_phase)) { _t -= Dur(_phase); _phase = (_phase + 1) % 6; } }

            if (!_started && CourseHooks.DrivingStage("junction"))
            {
                // 開始駕駛時,玩家這個方向剛好是紅燈,逼你練習「紅燈停車」
                _started = true;
                _phase = PlayerOnEvenSignals ? 3 : 0;
                _t = GreenTime * 0.2f;
            }
            else if (_started)
            {
                _t += dt;
                int playerYellow = PlayerOnEvenSignals ? 1 : 4;
                while (_t >= Dur(_phase))
                {
                    // 玩家還在路口內:黃燈維持住,不要突然跳紅燈(有上限,避免車子停在路口中央時卡死)
                    if (_clearing && _phase == playerYellow)
                    {
                        _holdT += dt;
                        if (_holdT < ClearMaxHold) { _t = Dur(_phase); break; }
                        _clearing = false;
                    }
                    _t -= Dur(_phase);
                    _phase = (_phase + 1) % 6;
                }
            }
            Refresh();
            UpdateTraffic(dt);
        }

        void LateUpdate()
        {
            DrivableCar car = CourseHooks.Car;
            if (car == null || !CourseHooks.DrivingStage("junction") || _line == null) return;

            if (_line.Crossed(car))
            {
                if (LampOf(PlayerAxis) == Lamp.Red)
                {
                    if (!_fined)
                    {
                        _fined = true;
                        CourseHooks.Violation("未遵守號誌");
                    }
                }
                else
                {
                    _clearing = true;   // 綠燈或黃燈越線:保護到車子開出路口
                    _holdT = 0f;
                }
            }

            if (_clearing)
            {
                float lat;
                if (_line.Front(car, out lat) > ClearDistance) _clearing = false;
            }
            CourseHooks.Status = StatusText();
        }

        void Refresh()
        {
            foreach (var h in _heads)
            {
                Lamp l = LampOf(h.Axis);
                SetLens(h, 0, l == Lamp.Red);
                SetLens(h, 1, l == Lamp.Yellow);
                SetLens(h, 2, l == Lamp.Green);
            }
        }

        static void SetLens(Head h, int kind, bool lit)
        {
            if (h.Lenses[kind] != null) h.Lenses[kind].Set(lit);
        }

        float TimeUntil(int target)
        {
            if (_phase == target) return 0f;
            float r = Dur(_phase) - _t;
            int p = (_phase + 1) % 6;
            while (p != target)
            {
                r += Dur(p);
                p = (p + 1) % 6;
            }
            return r;
        }

        string StatusText()
        {
            int axis = PlayerAxis;
            int green = axis == 0 ? 0 : 3;
            switch (LampOf(axis))
            {
                case Lamp.Green: return "號誌:綠燈(剩 " + Mathf.CeilToInt(Dur(_phase) - _t) + " 秒)";
                case Lamp.Yellow: return "號誌:黃燈,不要搶黃燈";
                default: return "號誌:紅燈,請在停止線前停車(約 " + Mathf.CeilToInt(TimeUntil(green)) + " 秒後綠燈)";
            }
        }

        // ------------------------------------------------------------------ 交通車
        void UpdateTraffic(float dt)
        {
            foreach (var lane in _lanes)
            {
                lane.Timer -= dt;
                if (lane.Timer > 0f || lane.Alive >= 2 || !_started) continue;
                lane.Timer = Random.Range(7f, 11f);
                if (!SpawnPointFree(lane)) continue;
                Spawn(lane);
            }
        }

        bool SpawnPointFree(Lane lane)
        {
            foreach (var c in TrafficCar.All)
                if (c != null && (c.transform.position - lane.Pos).sqrMagnitude < 12f * 12f) return false;
            return true;
        }

        void Spawn(Lane lane)
        {
            var go = new GameObject("TrafficCar");
            Color[] colors = { new Color(0.85f, 0.85f, 0.88f), new Color(0.15f, 0.35f, 0.7f), new Color(0.9f, 0.7f, 0.1f), new Color(0.25f, 0.25f, 0.3f) };
            CarModel.Build(go.transform, colors[Random.Range(0, colors.Length)], true);
            var car = go.AddComponent<TrafficCar>();
            car.Setup(lane.Pos + Vector3.up * 0.03f, lane.Dir);
            if (lane.HasStop)
            {
                car.StopPoint = lane.StopPoint;
                car.HasStop = true;
                Lane l = lane;
                car.MustStop = () => LampOf(l.Axis) != Lamp.Green;
            }
            lane.Alive++;
            Lane owner = lane;
            car.OnGone = () => owner.Alive--;
        }
    }
}
