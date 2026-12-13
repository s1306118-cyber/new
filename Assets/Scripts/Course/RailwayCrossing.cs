using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 06 鐵路平交道:警示燈交替閃爍 + 警報鈴聲 → 兩組柵欄放下 → 火車通過 → 柵欄升起。
    /// 玩家車頭在警示中越過停止線 = 闖越平交道;沒有先停車就越線 = 未停車查看。
    ///
    /// 柵欄的轉軸與旋轉軸不依賴 FBX 的本地軸:程式在 NearGateClosedReference / FarGateClosedReference
    /// 定位點建一個轉軸物件,把 Arm 與紅色 Stripe 掛上去,再用「開啟方向 → 關閉方向」算出旋轉軸。
    /// </summary>
    public class RailwayCrossing : MonoBehaviour
    {
        public float FirstDelay = 2f;      // 開始駕駛後幾秒第一次警示
        public float Interval = 45f;       // 兩次火車之間的間隔
        public float WarnTime = 3f;        // 警示燈響起到柵欄開始下降
        public float LowerTime = 3f;
        public float RaiseTime = 3f;
        public float TrainSpeed = 13f;     // m/s

        enum S { Idle, Warning, Lowering, Closed, Raising }

        class Gate
        {
            public Transform Pivot;
            public Quaternion Open, Closed;
        }

        S _s = S.Idle;
        float _t, _wait, _gateT;
        bool _armed, _finedForWarning, _finedForNoStop, _stopped;
        float _stopT;

        readonly List<Gate> _gates = new List<Gate>();
        readonly List<Material> _lamps = new List<Material>();
        readonly List<Color> _lampBase = new List<Color>();

        LineCrossing _line;
        AudioSource _bell;

        // 火車
        Transform _train;
        Rigidbody _trainRb;
        Vector3 _trackCenter, _trackDir;
        float _trackTop, _trainHalf, _trainS;
        bool _trainRunning, _exam;

        void Awake()
        {
            _exam = MapUtil.Find("Exam_railway_StopLine") != null;
            if (!_exam)
            {
                SetupGate("06_NearGate");
                SetupGate("06_FarGate");
                SetupTrain();
            }
            SetupLamps();
            _line = new LineCrossing(_exam ? "Exam_railway_StopLine" : "06_StopLine");
            if (_exam) StopLinePaint.Create("Exam_railway_StopLine", 5.5f);   // 完整考場的平交道原本沒有畫停止線
            SetupBell();
            SetLamps(false, false);
            CourseHooks.Reset += OnReset;
        }

        void OnDestroy()
        {
            CourseHooks.Reset -= OnReset;
        }

        void OnReset()
        {
            if (_line != null) _line.Reset();
            _stopT = 0f;
            _stopped = false;
        }

        // ------------------------------------------------------------------ 初始化
        void SetupGate(string prefix)
        {
            Transform arm = MapUtil.Find(prefix + "_Arm");
            Vector3 hinge, closedDir;
            if (arm == null || !MapUtil.Marker(prefix + "ClosedReference", out hinge, out closedDir))
            {
                Debug.LogWarning("[平交道] 找不到 " + prefix + " 的柵欄或定位點,略過。");
                return;
            }
            var rend = arm.GetComponent<Renderer>();
            if (rend == null) return;

            Vector3 openDir = rend.bounds.center - hinge;       // 轉軸 → 柵欄中心 = 目前(開啟)的柵欄方向
            if (openDir.sqrMagnitude < 1e-4f) return;
            openDir.Normalize();

            Vector3 axis = Vector3.Cross(openDir, closedDir);
            if (axis.sqrMagnitude < 1e-4f) return;
            axis.Normalize();
            float angle = Vector3.SignedAngle(openDir, closedDir, axis);

            var pivot = new GameObject(prefix + "_RuntimePivot").transform;
            pivot.SetParent(arm.parent, true);
            pivot.position = hinge;
            pivot.rotation = Quaternion.identity;

            arm.SetParent(pivot, true);
            foreach (var r in FindObjectsOfType<MeshRenderer>())
                if (r.gameObject.name.StartsWith(prefix + "_Stripe_")) r.transform.SetParent(pivot, true);

            var g = new Gate { Pivot = pivot, Open = pivot.rotation };
            g.Closed = Quaternion.AngleAxis(angle, axis) * g.Open;
            // 保險:確認旋轉後柵欄真的轉到水平方向,方向反了就取負
            Vector3 test = g.Closed * Quaternion.Inverse(g.Open) * openDir;
            if (Vector3.Dot(test, closedDir) < 0.95f) g.Closed = Quaternion.AngleAxis(-angle, axis) * g.Open;
            _gates.Add(g);
        }

        void SetupLamps()
        {
            foreach (var r in FindObjectsOfType<MeshRenderer>())
            {
                string n = r.gameObject.name;
                bool isLamp = _exam ? n.StartsWith("Exam_railway_Lamp")
                    : n.StartsWith("06_Sign_平交道_") && n.Contains("紅燈") && !n.Contains("橫桿");
                if (!isLamp) continue;
                Material m = r.material;
                _lamps.Add(m);
                _lampBase.Add(Glow.ReadColor(m));
            }
            if (_lamps.Count == 0) Debug.LogWarning("[平交道] 找不到警示燈(06_Sign_平交道_左紅燈/右紅燈)。");
        }

        void SetupTrain()
        {
            Transform ra = MapUtil.Find("06_Rail_0.72"), rb = MapUtil.Find("06_Rail_-0.72");
            Renderer a = ra != null ? ra.GetComponent<Renderer>() : null;
            Renderer b = rb != null ? rb.GetComponent<Renderer>() : null;
            if (a == null || b == null)
            {
                Debug.LogWarning("[平交道] 找不到鐵軌,不產生火車。");
                return;
            }
            _trackCenter = (a.bounds.center + b.bounds.center) * 0.5f;
            _trackTop = Mathf.Max(a.bounds.max.y, b.bounds.max.y);
            _trackDir = a.bounds.size.x > a.bounds.size.z ? Vector3.right : Vector3.forward;

            _train = new GameObject("Train").transform;
            float[] lengths = { 9f, 12f, 12f, 12f };
            Color[] colors = { new Color(0.75f, 0.30f, 0.08f), new Color(0.82f, 0.84f, 0.88f), new Color(0.82f, 0.84f, 0.88f), new Color(0.82f, 0.84f, 0.88f) };
            float total = 0f;
            foreach (var l in lengths) total += l + 0.6f;
            total -= 0.6f;
            _trainHalf = total * 0.5f;

            float z = -_trainHalf;
            for (int i = 0; i < lengths.Length; i++)
            {
                var car = GameObject.CreatePrimitive(PrimitiveType.Cube);
                car.name = "TrainCar_" + i;
                car.transform.SetParent(_train, false);
                car.transform.localScale = new Vector3(2.9f, 3.3f, lengths[i]);
                car.transform.localPosition = new Vector3(0f, 0.35f + 1.65f, z + lengths[i] * 0.5f);
                car.GetComponent<Renderer>().material.color = colors[i];
                var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);   // 車身藍色腰帶
                Destroy(stripe.GetComponent<Collider>());
                stripe.transform.SetParent(_train, false);
                stripe.transform.localScale = new Vector3(2.96f, 0.5f, lengths[i] - 0.1f);
                stripe.transform.localPosition = new Vector3(0f, 1.3f, z + lengths[i] * 0.5f);
                stripe.GetComponent<Renderer>().material.color = new Color(0.12f, 0.30f, 0.62f);
                z += lengths[i] + 0.6f;
            }
            _trainRb = _train.gameObject.AddComponent<Rigidbody>();
            _trainRb.isKinematic = true;
            _trainRb.useGravity = false;
            _train.rotation = Quaternion.LookRotation(_trackDir, Vector3.up);
            _train.gameObject.SetActive(false);
        }

        void SetupBell()
        {
            var go = new GameObject("CrossingBell");
            go.transform.SetParent(transform, false);
            if (_line != null && _line.Valid) go.transform.position = _line.Pos + Vector3.up * 2f;
            _bell = go.AddComponent<AudioSource>();
            _bell.clip = MakeBell();
            _bell.loop = true;
            _bell.playOnAwake = false;
            _bell.spatialBlend = 0.8f;
            _bell.minDistance = 8f;
            _bell.maxDistance = 80f;
            _bell.volume = 0.7f;
        }

        // 程式合成的「噹、噹」警報聲,不需要音訊檔
        static AudioClip MakeBell()
        {
            const int rate = 22050;
            int n = (int)(rate * 0.9f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float local = t % 0.45f;
                float freq = t < 0.45f ? 1180f : 980f;
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * local) * Mathf.Exp(-local * 9f) * 0.6f;
            }
            var clip = AudioClip.Create("CrossingBell", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------ 狀態機
        void Go(S next)
        {
            _s = next;
            _t = 0f;
            bool alarm = next != S.Idle;
            if (_bell != null)
            {
                if (alarm && !_bell.isPlaying) _bell.Play();
                else if (!alarm && _bell.isPlaying) _bell.Stop();
            }
            if (next == S.Lowering) StartTrain();
        }

        void Update()
        {
            float dt = Time.deltaTime;

            if (!_armed && CourseHooks.DrivingStage("railway"))
            {
                _armed = true;
                _wait = FirstDelay;
            }

            switch (_s)
            {
                case S.Idle:
                    if (_armed)
                    {
                        _t += dt;
                        if (_t >= _wait) Go(S.Warning);
                    }
                    break;
                case S.Warning:
                    _t += dt;
                    if (_t >= WarnTime) Go(S.Lowering);
                    break;
                case S.Lowering:
                    _t += dt;
                    _gateT = Mathf.Clamp01(_t / LowerTime);
                    if (_t >= LowerTime) Go(S.Closed);
                    break;
                case S.Closed:
                    _gateT = 1f;
                    _t += dt;
                    if (_exam ? _t >= 5f : !_trainRunning) Go(S.Raising);
                    break;
                case S.Raising:
                    _t += dt;
                    _gateT = 1f - Mathf.Clamp01(_t / RaiseTime);
                    if (_t >= RaiseTime) { _wait = Interval; Go(S.Idle); }
                    break;
            }

            ApplyGates();
            if (_s != S.Idle)
            {
                bool left = (Time.time * 1.6f) % 1f < 0.5f;
                SetLamps(left, !left);
            }
            else SetLamps(false, false);
        }

        void LateUpdate() { CheckPlayer(Time.deltaTime); }

        void ApplyGates()
        {
            float e = _gateT * _gateT * (3f - 2f * _gateT);   // smoothstep
            foreach (var g in _gates)
                if (g.Pivot != null) g.Pivot.rotation = Quaternion.Slerp(g.Open, g.Closed, e);
        }

        void SetLamps(bool a, bool b)
        {
            for (int i = 0; i < _lamps.Count; i++)
            {
                bool on = (i % 2 == 0) ? a : b;
                Color baseCol = _lampBase[i];
                Glow.Apply(_lamps[i], on ? new Color(1f, 0.12f, 0.08f) : baseCol * 0.35f,
                    on ? new Color(2.2f, 0.15f, 0.08f) : Color.black);
            }
        }

        // ------------------------------------------------------------------ 火車
        void StartTrain()
        {
            if (_train == null) return;
            _trainS = -(_trainHalf + 25f);
            _trainRunning = true;
            _train.gameObject.SetActive(true);
            PlaceTrain();
        }

        void PlaceTrain()
        {
            Vector3 pos = _trackCenter + _trackDir * _trainS;
            pos.y = _trackTop;
            _trainRb.position = pos;
            _train.position = pos;
        }

        void FixedUpdate()
        {
            if (!_trainRunning || _train == null) return;
            _trainS += TrainSpeed * Time.fixedDeltaTime;
            Vector3 pos = _trackCenter + _trackDir * _trainS;
            pos.y = _trackTop;
            _trainRb.MovePosition(pos);
            if (_trainS > _trainHalf + 25f)
            {
                _trainRunning = false;
                _train.gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ 玩家規則
        void CheckPlayer(float dt)
        {
            DrivableCar car = CourseHooks.Car;
            if (car == null || !CourseHooks.DrivingStage("railway") || _line == null || !_line.Valid) return;

            float lat;
            float s = _line.Front(car, out lat);
            // 車頭在線前、本車道內連續停穩，才算完成停看聽。
            bool stoppedBeforeLine = s >= -3f && s < 0f && Mathf.Abs(lat) <= LineCrossing.LaneHalfWidth &&
                                     car.SpeedKmh < 0.5f;
            _stopT = stoppedBeforeLine ? _stopT + dt : 0f;
            if (_stopT >= 1f) _stopped = true;
            if (s < -3f || Mathf.Abs(lat) > LineCrossing.LaneHalfWidth) _stopped = false;

            if (_line.Crossed(car))
            {
                if (_s != S.Idle && !_finedForWarning)
                {
                    _finedForWarning = true;
                    CourseHooks.Violation("闖越");
                }
                else if (_s == S.Idle && !_stopped && !_finedForNoStop)
                {
                    _finedForNoStop = true;
                    CourseHooks.Violation("未停車");
                }
                _stopped = false;
            }

            if (_exam && _s != S.Idle)
            {
                CourseHooks.Status = "平交道警示中，請在停止線前等候";
                return;
            }

            switch (_s)
            {
                case S.Idle: CourseHooks.Status = _armed ? "平交道:停車、看、聽,確認無火車再通過" : null; break;
                case S.Raising: CourseHooks.Status = "柵欄升起中,確認安全後再通過"; break;
                default: CourseHooks.Status = "警示燈閃爍・火車接近,請在停止線前停車等候"; break;
            }
        }
    }
}
