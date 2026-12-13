using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DrivingClass
{
    /// <summary>
    /// 考場(ExamCourse 場景)的遊玩流程:
    ///  1. 依物件名稱自動找出各關卡的區域(StageKeys)與壓線感應管(SensorKeys)
    ///  2. 生成可駕駛的車、跟車鏡頭、抬頭顯示
    ///  3. 依 GameSession 的關卡順序逐關進行:進入區域 → 完成 → 下一關 → 結算
    ///  4. 壓到感應管自動扣分;其他違規目前用測試鍵(1~9)模擬
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class CourseController : MonoBehaviour
    {
        const bool DebugKeys = true;       // 測試鍵:N 完成本關、1~9 模擬扣分
        const float ParkHold = 1.5f;       // 停車類關卡:停穩幾秒算完成
        const int PracticeSensorLayer = 2;  // Ignore Raycast
        const float ExitHold = 1.0f;       // 通過類關卡:駛離區域後幾秒算完成

        // 物件名稱關鍵字 → 關卡 Id(第一個是 Id,其餘是關鍵字)。名稱不同時請在這裡增減。
        static readonly string[][] StageKeys =
        {
            new[] { "start_end", "起終點", "StartEnd" },
            new[] { "slope", "坡道", "Ramp" },
            new[] { "curve", "S型" },
            new[] { "reverse", "倒車入庫", "Reverse" },
            new[] { "parallel", "路邊停車", "平行", "Parallel" },
            new[] { "rightangle", "直角轉彎" },
            new[] { "railway", "平交道", "X斜線", "Railway" },
            new[] { "zebra", "斑馬", "Crosswalk", "Zebra" },
            new[] { "junction", "路口", "Junction" },
        };
        // 名稱含這些字的物件視為「壓線感應管」
        static readonly string[] SensorKeys = { "感應", "壓線", "壓管", "測試管" };

        class Part { public Bounds bounds; public string group; }
        class ZoneInfo
        {
            public List<Part> parts = new List<Part>();
            public HashSet<string> groups = new HashSet<string>();
        }
        class Toast { public Text text; public float life; }
        enum State { Intro, Driving, Transition, Failed }

        // 場景資料
        readonly Dictionary<string, ZoneInfo> _zones = new Dictionary<string, ZoneInfo>();
        readonly Dictionary<Collider, string> _sensors = new Dictionary<Collider, string>();
        readonly Dictionary<Collider, float> _sensorLast = new Dictionary<Collider, float>();
        readonly HashSet<Collider> _ignore = new HashSet<Collider>();
        readonly Collider[] _buf = new Collider[24];
        readonly Dictionary<string, List<WheelLineSensor>> _wheelLines = new Dictionary<string, List<WheelLineSensor>>();

        DrivableCar _car;
        FollowCamera _cam;
        Vector3 _spawnPos;
        Quaternion _spawnRot;

        // 流程狀態
        StageDef _stage;
        StageResult _result;
        State _state;
        float _timer;
        bool _hasNext, _hasZone, _entered, _inside, _hasMoved, _leaving;
        float _outsideTime, _stillTime;
        readonly HashSet<string> _visited = new HashSet<string>();

        // UI
        Transform _root;
        GameObject _banner, _tipsPanel, _modal;
        Text _bannerTitle, _bannerSub, _stageTitle, _scoreCaption, _scoreValue, _speedText, _guide, _arrowText;
        RectTransform _arrow, _toastRoot, _tipsRoot;
        readonly List<Toast> _toasts = new List<Toast>();

        // ------------------------------------------------------------------ 初始化
        void Awake()
        {
            string practiceStage = PracticeMaps.StageFor(SceneManager.GetActiveScene().name);
            _practice = practiceStage != null;
            if (_practice)
            {
                // 獨立練習地圖:單一關卡,或沒有考場時的綜合練習/考試其中一關。
                // 直接在該場景按 Play 時自動補上對應的關卡
                _prefix = SceneManager.GetActiveScene().name.Substring(0, 2);
                bool ok = GameSession.Queue != null && GameSession.Index < GameSession.Queue.Count
                          && !GameSession.Finished && GameSession.CurrentStage.Id == practiceStage;
                if (!ok)
                {
                    GameSession.LoadPrefs();
                    GameSession.StartSingle(StageDatabase.ById(practiceStage));
                }
            }
            else if (GameSession.Queue == null || GameSession.Queue.Count == 0)
            {
                // 直接在 ExamCourse 場景按 Play 測試時,自動補上一場綜合練習
                GameSession.LoadPrefs();
                GameSession.StartSeries(PlayMode.Comprehensive);
            }

            SnapSlopePipe();
            LiftRoadLines();
            var examGround = !_practice ? MapUtil.Find("ExamGround") : null;
            _mappedExam = examGround != null;
            if (_practice) BuildPractice();
            else if (_mappedExam) BuildMappedExam(examGround);
            else BuildZones();
            SpawnCar();
            SetupCamera();
            BuildHud();
            StartStage();
        }

        // 完整考場的坡道壓線管原本浮在路面上方,開場時貼回路面
        static void SnapSlopePipe()
        {
            var pipe = MapUtil.Find("Cube_黃線_坡道定點停車壓線管");
            if (pipe == null || !pipe.TryGetComponent<Renderer>(out var r)) return;
            Vector3 c = r.bounds.center;
            float road = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(c + Vector3.up * 0.5f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                if (h.transform != pipe && h.normal.y > 0.5f) road = Mathf.Max(road, h.point.y);
            if (float.IsNegativeInfinity(road)) return;
            pipe.position += Vector3.up * (road + 0.008f - c.y);
            Physics.SyncTransforms();
        }

        // 考場標線與路面同高會互相閃爍或整條消失,抬高 1.2 公分
        static void LiftRoadLines()
        {
            foreach (var r in FindObjectsOfType<MeshRenderer>())
                if (r.name.StartsWith("Line_")) r.transform.position += Vector3.up * 0.012f;
        }

        static string StageOf(string objName)
        {
            foreach (var row in StageKeys)
                for (int i = 1; i < row.Length; i++)
                    if (objName.Contains(row[i])) return row[0];
            return null;
        }

        static bool IsSensor(string n)
        {
            foreach (var k in SensorKeys) if (n.Contains(k)) return true;
            return false;
        }

        static string GroupOf(string n)
        {
            var m = Regex.Match(n, "_C(\\d)_");   // 直角轉彎 C1~C4 四個轉角
            return m.Success ? "C" + m.Groups[1].Value : "0";
        }

        // 需要在定點停穩才算通過的路徑點。S 彎倒車出來後不用停,到達倒車完成點就算完成
        bool NeedsStill(WpDef def)
        {
            if (!def.stop) return false;
            if (_stage != null && _stage.Id == "curve" && def.marker == "ReverseFinish") return false;
            return true;
        }

        static bool IsParking(string id) { return id == "reverse" || id == "parallel"; }

        // ---- 獨立練習地圖(02_Ramp ~ 08_Intersection)用的路徑點 ----
        // 地圖內有 NN_Spawn / NN_Finish 等定位點,依序走到每個點即完成;stop=true 需在該點停穩
        struct WpDef
        {
            public string marker, label; public bool stop; public float radius;
            public WpDef(string marker, string label, bool stop, float radius)
            { this.marker = marker; this.label = label; this.stop = stop; this.radius = radius; }
        }
        class Waypoint
        {
            public WpDef def;
            public Vector3 position, forward, right;
        }

        static readonly Dictionary<string, WpDef[]> PracticeWaypoints = new Dictionary<string, WpDef[]>
        {
            { "slope",    new[] { new WpDef("StopZone", "坡上停止區", true, 3f),  new WpDef("Finish", "完成點", false, 3f) } },
            { "curve",    new[] { new WpDef("ForwardStop", "前進停止區", true, 3f), new WpDef("ReverseFinish", "倒車完成點", true, 3f) } },
            { "reverse",  new[] { new WpDef("Alignment", "對位點", false, 3f),    new WpDef("Finish", "停車格", true, 2.2f) } },
            { "parallel", new[] { new WpDef("Alignment", "對位點", false, 3f),    new WpDef("Finish", "停車格", true, 2.2f) } },
            { "railway",  new[] { new WpDef("StopLine", "停止線(停看聽後通過)", false, 3f), new WpDef("Finish", "完成點", false, 3f) } },
            { "zebra",    new[] { new WpDef("StopLine", "停止線", false, 3f),     new WpDef("Finish", "完成點", false, 3f) } },
            { "junction", new[] { new WpDef("StopLine", "停止線", false, 3f),     new WpDef("Finish", "完成點", false, 3f) } },
        };

        static readonly Dictionary<string, WpDef[]> ExamWaypoints = new Dictionary<string, WpDef[]>
        {
            { "start_end", new[] { new WpDef("Finish", "駛離起點停車格", false, 2f) } },
            { "shift", new[] { new WpDef("Entry", "直線加速起點", false, 2f), new WpDef("Finish", "直線加速終點", false, 2f) } },
            { "slope", PracticeWaypoints["slope"] },
            { "curve", new[] { new WpDef("CurveEntry", "S 彎入口", false, 1.6f),
                new WpDef("CurveMid", "沿 S 彎前進", false, 1.6f),
                new WpDef("ForwardStop", "前進停止區", true, 1.6f),
                new WpDef("CurveMidReturn", "沿 S 彎倒車", false, 1.6f),
                new WpDef("CurveReturn", "沿原路倒車", false, 1.6f),
                new WpDef("ReverseFinish", "倒回主要道路", true, 2f) } },   // 倒車回到主要道路上才算結束(不必停,也不必回到指定點)
            { "reverse", PracticeWaypoints["reverse"] },
            { "parallel", PracticeWaypoints["parallel"] },
            { "rightangle", new[] { new WpDef("Corner1", "右下彎道", false, 2.4f),
                new WpDef("Corner2", "右上彎道", false, 2.4f), new WpDef("Corner3", "左上彎道", false, 2.4f),
                new WpDef("Corner4", "左下彎道", false, 2.4f) } },
            { "railway", PracticeWaypoints["railway"] },
            { "zebra", PracticeWaypoints["zebra"] },
            { "junction", PracticeWaypoints["junction"] },
        };

        bool _mappedExam;
        bool UsesWaypoints { get { return _practice || _mappedExam; } }
        bool _practice;
        string _prefix;
        int _wpIndex;
        float _wpStill;
        readonly List<Waypoint> _wps = new List<Waypoint>();
        readonly HashSet<DeductionItem> _waypointLineItems = new HashSet<DeductionItem>();
        Bounds _mapGround, _parkingBay;
        bool _hasMapGround, _hasParkingBay;
        Vector3[] _previousWheels;
        bool _hasWheelSample;
        Vector3 _previousRoutePosition;
        bool _curveReversing, _curveCorrecting, _parkReversed, _reversingAtPipe;
        bool _parkingOutside;
        float _slopeFurthest;
        bool _slopeStopped, _slopeRolledBack, _slopeMissed, _slopeOutside, _slopeEntered;
        LineCrossing _waypointStopLine;
        // 完整考場的號誌關卡:車子開過斑馬線就完成,不必開到指定完成點
        // 完整考場的 S 彎:倒車回到銜接的主要道路上才算結束
        bool _hasMainRoad;
        Bounds _mainRoad;
        bool _hasZebraEnd;
        Vector3 _zebraOrigin, _zebraForward;
        float _zebraAlong;
        static readonly DeductionItem EdgeDeduction = new DeductionItem("撞到路緣、護牆或場地邊界", 16, false);
        readonly HashSet<Collider> _edgeColliders = new HashSet<Collider>();
        readonly List<WheelLineSensor> _curbSides = new List<WheelLineSensor>();
        bool _pendingEdgeContact;
        float _lastEdgeContact = float.NegativeInfinity;
        const float EdgeSeparationTime = 0.65f;


        void BuildMapBoundary(Transform ground)
        {
            if (ground == null || !ground.TryGetComponent<MeshRenderer>(out var renderer)) return;
            _mapGround = renderer.bounds;
            _hasMapGround = true;

            RegisterCourseEdges();
            Vector3 min = _mapGround.min, max = _mapGround.max;
            Vector3 center = _mapGround.center;
            // 碰撞牆內面留在地板內，避免輪胎先懸空才撞牆。
            const float edge = 0.35f;
            var boundary = new GameObject("Course Boundary");
            boundary.transform.SetParent(transform, false);
            AddBoundaryWall(boundary, new Vector3(min.x + edge - 0.5f, max.y, center.z),
                new Vector3(1f, 10f, max.z - min.z + 2f));
            AddBoundaryWall(boundary, new Vector3(max.x - edge + 0.5f, max.y, center.z),
                new Vector3(1f, 10f, max.z - min.z + 2f));
            AddBoundaryWall(boundary, new Vector3(center.x, max.y, min.z + edge - 0.5f),
                new Vector3(max.x - min.x + 2f, 10f, 1f));
            AddBoundaryWall(boundary, new Vector3(center.x, max.y, max.z - edge + 0.5f),
                new Vector3(max.x - min.x + 2f, 10f, 1f));
        }

        void AddBoundaryWall(GameObject boundary, Vector3 center, Vector3 size)
        {
            var wall = boundary.AddComponent<BoxCollider>();
            wall.center = boundary.transform.InverseTransformPoint(center);
            wall.size = size;
            _edgeColliders.Add(wall);
        }

        void RegisterCourseEdges()
        {
            foreach (var mesh in FindObjectsOfType<MeshFilter>())
            {
                string name = mesh.name;
                bool curb = name.Contains("路緣") || name.StartsWith("Island_") ||
                            name.Contains("_RaisedIsland_") || name.Contains("_JunctionIsland_");
                bool guard = name.Contains("護牆") || name.Contains("_RampGuard_");
                if (!curb && !guard) continue;
                if (mesh.TryGetComponent<Collider>(out var col)) _edgeColliders.Add(col);

                // 內建車能爬上低路緣，額外用輪胎路徑判斷是否跨過側面。
                if (curb && mesh.sharedMesh != null && mesh.sharedMesh.isReadable && mesh.GetComponent<Renderer>() != null)
                    _curbSides.Add(new WheelLineSensor(mesh, sidesOnly: true));
            }
        }

        void OnObstacleContact(Collider obstacle)
        {
            if (_state == State.Driving && !_leaving && _edgeColliders.Contains(obstacle))
                _pendingEdgeContact = true;
        }

        void OnEdgeBlocked()
        {
            if (_state == State.Driving && !_leaving) _pendingEdgeContact = true;
        }

        void CountEdgeContact()
        {
            if (_state != State.Driving) return;
            float now = Time.time;
            bool separateImpact = now - _lastEdgeContact >= EdgeSeparationTime;
            _lastEdgeContact = now;
            if (separateImpact) Penalize(EdgeDeduction);
        }

        static bool WithinSurface(Bounds bounds, Vector3 point)
        {
            return point.x >= bounds.min.x && point.x <= bounds.max.x &&
                   point.z >= bounds.min.z && point.z <= bounds.max.z;
        }

        // 越界時不再送回起點:扣分後放回最近一個安全位置,關卡進度保留
        Vector3 _lastInsidePos;
        Quaternion _lastInsideRot;
        bool _hasLastInside;

        bool RestoreIfOutOfBounds()
        {
            if (!_hasMapGround) return false;
            Vector3 point = _car.transform.position;
            if (WithinSurface(_mapGround, point) && point.y >= _mapGround.min.y - 0.5f)
            {
                bool wheelsInside = true;
                foreach (var wheel in _car.Wheels)
                    wheelsInside &= WithinSurface(_mapGround, _car.transform.TransformPoint(wheel));
                if (wheelsInside)
                {
                    // 離邊界 2 公尺以上才記為安全位置,放回去時不會馬上又碰到邊界
                    Bounds inner = _mapGround;
                    inner.Expand(new Vector3(-4f, 0f, -4f));
                    if (WithinSurface(inner, point) && _car.transform.up.y > 0.8f)
                    {
                        _lastInsidePos = point;
                        _lastInsideRot = _car.transform.rotation;
                        _hasLastInside = true;
                    }
                    return false;
                }
            }

            CountEdgeContact();
            if (_state != State.Driving) return true;   // 這次扣分已讓考試中止
            if (_hasLastInside)
            {
                _car.Place(_lastInsidePos, _lastInsideRot);
                _hasWheelSample = _pendingEdgeContact = false;
                _previousRoutePosition = _car.transform.position;
                AddToast("已回到最近的安全位置", false);
            }
            else
            {
                ResetCar();
                AddToast("已返回起點，重新走本關路線", false);
            }
            return true;
        }

        void ResetCar()
        {
            _car.Place(_spawnPos, _spawnRot);
            _hasWheelSample = _pendingEdgeContact = false;
            if (UsesWaypoints && _state == State.Driving) ResetWaypointProgress();
            CourseHooks.RaiseReset();
        }

        void ResetWaypointProgress()
        {
            _wpIndex = 0;
            _wpStill = 0f;
            _hasMoved = false;
            _hasLastInside = false;
            _curveReversing = _curveCorrecting = _parkReversed = _reversingAtPipe = _parkingOutside = false;
            _previousRoutePosition = _car.transform.position;
            _slopeFurthest = 0f;
            _slopeStopped = _slopeEntered = false;
            if (_waypointStopLine != null) _waypointStopLine.Reset();
        }

        void BuildPractice()
        {
            string sid = GameSession.CurrentStage.Id;
            BuildMapBoundary(MapUtil.Find(_prefix + "_Ground"));
            foreach (var mf in FindObjectsOfType<MeshFilter>())
            {
                string name = mf.name;
                if (name.StartsWith(_prefix + "_") && name.Contains("TestPipe"))
                    AddWaypointSensor(mf, name.EndsWith("_Entry") ? null : sid);
            }
            SetWaypoints(PracticeWaypoints, _prefix, sid);
            AttachStageRules(sid);
        }

        void BuildMappedExam(Transform ground)
        {
            BuildMapBoundary(ground);
            const string prefix = "ExamSensor_";
            foreach (var mf in FindObjectsOfType<MeshFilter>())
            {
                if (!mf.name.StartsWith(prefix)) continue;
                int separator = mf.name.IndexOf('_', prefix.Length);
                if (separator > prefix.Length)
                    AddWaypointSensor(mf, mf.name.Substring(prefix.Length, separator - prefix.Length));
            }
            AttachStageRules("railway");
            AttachStageRules("zebra");
            AttachStageRules("junction");
        }

        void AddWaypointSensor(MeshFilter mesh, string sid)
        {
            if (mesh.sharedMesh == null) return;
            var col = mesh.GetComponent<Collider>();
            if (col == null)
            {
                var mc = mesh.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh.sharedMesh;
                col = mc;
            }
            _ignore.Add(col);
            mesh.gameObject.layer = PracticeSensorLayer;
            if (sid == null) return;
            if (!mesh.sharedMesh.isReadable)
            {
                Debug.LogWarning("[考場] 無法讀取壓線網格 " + mesh.name);
                return;
            }
            if (!_wheelLines.TryGetValue(sid, out var sensors))
                _wheelLines[sid] = sensors = new List<WheelLineSensor>();
            sensors.Add(new WheelLineSensor(mesh));
        }

        void SetWaypoints(Dictionary<string, WpDef[]> route, string prefix, string sid)
        {
            _wps.Clear();
            _waypointStopLine = null;
            _hasParkingBay = false;
            var bay = MapUtil.Find(prefix + "_ParkingBay");
            if (bay != null && bay.TryGetComponent<MeshRenderer>(out var bayRenderer))
            {
                _parkingBay = bayRenderer.bounds;
                _parkingBay.Expand(new Vector3(-0.4f, 0f, -0.4f));
                _hasParkingBay = true;
            }
            if (IsParking(sid) && !_hasParkingBay)
            {
                Debug.LogWarning("[考場] 找不到停車格 " + prefix + "_ParkingBay");
                return;
            }
            if (!route.TryGetValue(sid, out var defs)) return;
            foreach (var def in defs)
            {
                if (!MapUtil.Marker(prefix + "_" + def.marker, out var position, out var forward))
                {
                    Debug.LogWarning("[考場] 找不到定位點 " + prefix + "_" + def.marker);
                    _wps.Clear();
                    return;
                }
                _wps.Add(new Waypoint
                {
                    def = def,
                    position = position,
                    forward = forward,
                    right = Vector3.Cross(Vector3.up, forward)
                });
            }
            if (sid == "railway" || sid == "zebra" || sid == "junction")
                _waypointStopLine = new LineCrossing(prefix + "_StopLine");

            _hasMainRoad = false;
            if (_mappedExam && sid == "curve" && MapUtil.Marker(prefix + "_ReverseFinish", out var rfPos, out _))
            {
                // 找出離「倒車完成點」最近的主要幹道路面
                float bestDist = float.MaxValue;
                foreach (var r in FindObjectsOfType<MeshRenderer>())
                {
                    if (!r.name.StartsWith("Cube_主要幹道_")) continue;
                    Bounds b = r.bounds;
                    float dx = Mathf.Max(b.min.x - rfPos.x, 0f, rfPos.x - b.max.x);
                    float dz = Mathf.Max(b.min.z - rfPos.z, 0f, rfPos.z - b.max.z);
                    float d = dx * dx + dz * dz;
                    if (d < bestDist) { bestDist = d; _mainRoad = b; _hasMainRoad = true; }
                }
                if (!_hasMainRoad) Debug.LogWarning("[考場] 找不到主要幹道路面,S 彎改以倒車完成點判定。");
            }

            _hasZebraEnd = false;
            if (_mappedExam && sid == "junction" && _wps.Count > 0 &&
                MapUtil.Marker(prefix + "_StopLine", out var slPos, out var slFwd))
            {
                // 路口斑馬線(Line_斑馬線_N_平面):取沿行進方向最遠的那一側
                float far = float.NegativeInfinity;
                foreach (var r in FindObjectsOfType<MeshRenderer>())
                {
                    if (!r.name.StartsWith("Line_斑馬線_")) continue;
                    Bounds b = r.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 corner = new Vector3(
                            (i & 1) == 0 ? b.min.x : b.max.x,
                            0f,
                            (i & 4) == 0 ? b.min.z : b.max.z);
                        far = Mathf.Max(far, Vector3.Dot(corner - slPos, slFwd));
                    }
                }
                if (!float.IsNegativeInfinity(far))
                {
                    _zebraOrigin = slPos;
                    _zebraForward = slFwd;
                    _zebraAlong = far;
                    _hasZebraEnd = true;
                }
                else Debug.LogWarning("[考場] 找不到路口斑馬線,號誌關卡仍以完成點判定。");
            }
        }

        // 號誌、平交道、行人這些會動的設施,在執行時依關卡掛上控制器(場景檔不必放任何腳本)
        void AttachStageRules(string sid)
        {
            switch (sid)
            {
                case "junction": gameObject.AddComponent<TrafficSignals>(); break;
                case "railway": gameObject.AddComponent<RailwayCrossing>(); break;
                case "zebra": gameObject.AddComponent<PedestrianCrossing>(); break;
            }
        }

        /// <summary>設施回報違規:依關鍵字找該關扣分表裡的項目並扣分。</summary>
        void ReportViolation(string keyword)
        {
            if (_state != State.Driving) return;
            foreach (var d in _stage.GetDeductions(GameSession.Trans, GameSession.Class))
            {
                if (!d.Text.Contains(keyword)) continue;
                Debug.Log("[考場] 違規:" + keyword + " → " + d.Text);
                Penalize(d);
                return;
            }
            Debug.LogWarning("[考場] 扣分表裡找不到含「" + keyword + "」的項目");
        }

        void OnDestroy()
        {
            if (_car != null)
            {
                _car.ObstacleContact -= OnObstacleContact;
                _car.EdgeBlocked -= OnEdgeBlocked;
            }
            // 換場景時,舊場景的清理不能清掉新場景剛註冊的車輛與設施
            if (CourseHooks.Car == null || CourseHooks.Car == _car) CourseHooks.Clear();
        }

        void BuildZones()
        {
            foreach (var r in FindObjectsOfType<MeshRenderer>())
            {
                string id = StageOf(r.gameObject.name);
                if (id == null) continue;
                ZoneInfo z;
                if (!_zones.TryGetValue(id, out z)) { z = new ZoneInfo(); _zones[id] = z; }
                Bounds b = r.bounds;
                b.Expand(new Vector3(2f, 20f, 2f));          // 水平放寬 1m、垂直不設限
                string g = GroupOf(r.gameObject.name);
                z.parts.Add(new Part { bounds = b, group = g });
                z.groups.Add(g);
            }

            foreach (var c in FindObjectsOfType<Collider>())
            {
                string n = c.gameObject.name;
                if (!IsSensor(n)) continue;
                _ignore.Add(c);                                // 感應管不擋車
                c.gameObject.layer = 2;
                string id = StageOf(n);
                if (id != null) _sensors[c] = id;
            }

            var sb = new StringBuilder("[考場] 關卡區域:");
            foreach (var kv in _zones) sb.Append(kv.Key).Append("(").Append(kv.Value.parts.Count).Append(") ");
            sb.Append("  感應管:").Append(_sensors.Count).Append(" 個已綁定關卡 / 共 ").Append(_ignore.Count).Append(" 個");
            Debug.Log(sb.ToString());
        }

        void SpawnCar()
        {
            // 有 Resources/PlayerVehicle(VPP 紅色車輛)就用它,否則用內建簡易車
            _car = CarFactory.Create(_ignore);
            _car.ObstacleContact += OnObstacleContact;
            _car.EdgeBlocked += OnEdgeBlocked;
            if (_hasMapGround)
            {
                _car.Limit = _mapGround;
                _car.Limit.Expand(new Vector3(-0.7f, 0f, -0.7f));   // 與邊界牆內面一致
                _car.HasLimit = true;
            }
            CourseHooks.Begin(_car, ReportViolation);

            // 單一關卡:出生在該關區域;綜合/考試:出生在起終點。
            // 想自訂位置,在場景放空物件 CarSpawn_關卡Id(例:CarSpawn_reverse)或 CarSpawn。
            string sid = (_practice || GameSession.Mode == PlayMode.SingleStage) ? GameSession.CurrentStage.Id : "start_end";
            Vector3 pos = Vector3.zero;
            Quaternion rot = Quaternion.identity;

            GameObject marker = GameObject.Find("CarSpawn_" + sid);
            if (marker == null && _practice) marker = GameObject.Find(_prefix + "_Spawn");
            if (marker == null) marker = GameObject.Find("CarSpawn");
            ZoneInfo z;
            if (marker != null)
            {
                pos = marker.transform.position;
                rot = marker.transform.rotation;
                // 練習地圖:用 NN_SpawnFacing 決定車頭方向,不依賴場景裡存的旋轉值
                var facing = _practice ? GameObject.Find(marker.name + "Facing") : null;
                Vector3 look = facing != null ? facing.transform.position - pos : rot * Vector3.forward;
                look.y = 0f;
                rot = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look.normalized) : Quaternion.identity;
            }
            else if (_zones.TryGetValue(sid, out z) && z.parts.Count > 0)
            {
                Bounds all = z.parts[0].bounds;
                foreach (var p in z.parts) all.Encapsulate(p.bounds);
                pos = all.center;
                rot = all.size.x > all.size.z ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
                RaycastHit hit;
                if (Physics.Raycast(new Vector3(pos.x, all.max.y, pos.z), Vector3.down, out hit, 400f, ~0,
                        QueryTriggerInteraction.Ignore))
                    pos.y = hit.point.y;
            }

            _spawnPos = pos + Vector3.up * 0.05f;
            // 起點停車格:車頭朝另一邊
            if (_mappedExam && sid == "start_end") rot = Quaternion.AngleAxis(180f, Vector3.up) * rot;
            _spawnRot = rot;
            _car.Place(_spawnPos, _spawnRot);
            if (UsesWaypoints) _previousWheels = new Vector3[_car.Wheels.Length];
        }

        void SetupCamera()
        {
            var cam = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();
            if (cam == null) return;
            cam.orthographic = false;                 // 練習地圖附的相機是正交俯視,改成透視跟車
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.05f;
            var sky = Resources.Load<Shader>("Sky");
            if (sky != null)
            {
                RenderSettings.skybox = new Material(sky);
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            if (cam.farClipPlane < 500f) cam.farClipPlane = 500f;
            if (FindObjectOfType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            _cam = cam.GetComponent<FollowCamera>();
            if (_cam == null) _cam = cam.gameObject.AddComponent<FollowCamera>();
            _cam.Target = _car.transform;
            _cam.DriverEyeLocal = _car.DriverEye;
            float eyeY = _car.DriverEye.y;
            _cam.LeftMirrorLocal = new Vector3(-1.05f, eyeY - 0.25f, _car.DriverEye.z + 0.45f);
            _cam.RightMirrorLocal = new Vector3(1.05f, eyeY - 0.25f, _car.DriverEye.z + 0.45f);
        }

        // ------------------------------------------------------------------ HUD
        static void Shade(Text t)
        {
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.75f);
            s.effectDistance = new Vector2(2f, -2f);
        }

        static readonly Color Glass = new Color(0.10f, 0.14f, 0.20f, 0.80f);

        void BuildHud()
        {
            var canvas = UIKit.CreateCanvas("CourseHud");
            _root = canvas.transform;

            // ---- 頂部列 ----
            var top = UIKit.Panel(_root, "TopBar", Glass, false);
            top.raycastTarget = false;
            var trt = top.rectTransform;
            trt.anchorMin = new Vector2(0, 1);
            trt.anchorMax = new Vector2(1, 1);
            trt.pivot = new Vector2(0.5f, 1);
            trt.sizeDelta = new Vector2(0, 100);
            trt.anchoredPosition = Vector2.zero;

            Color modeColor = GameSession.Mode == PlayMode.Exam ? Theme.Accent
                            : GameSession.Mode == PlayMode.Comprehensive ? Theme.Green : Theme.Blue;
            var chip = UIKit.Panel(top.transform, "ModeChip", modeColor);
            chip.raycastTarget = false;
            UIKit.Place(chip.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(40, 0), new Vector2(230, 56));
            var chipText = UIKit.Label(chip.transform, GameSession.ModeName(GameSession.Mode), 26, Theme.Dark,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Stretch(chipText.rectTransform);

            _stageTitle = UIKit.Label(top.transform, "", 38, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.SetAnchors(_stageTitle.rectTransform, 0, 0, 1, 1, 300, 0, 340, 0);

            _scoreCaption = UIKit.Label(top.transform, "", 22, Theme.Dim, TextAnchor.MiddleRight);
            UIKit.Place(_scoreCaption.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-40, -8), new Vector2(260, 32));
            _scoreValue = UIKit.Label(top.transform, "", 56, Theme.Green, TextAnchor.MiddleRight, FontStyle.Bold);
            UIKit.Place(_scoreValue.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 4), new Vector2(260, 64));

            // ---- 扣分提示(頂部置中)----
            var toastBox = UIKit.VBox(_root, "Toasts", 6, 0, TextAnchor.UpperCenter);
            _toastRoot = UIKit.RT(toastBox);
            UIKit.Place(_toastRoot, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -120), new Vector2(1000, 260));

            // ---- 操作要領(左側)----
            var tips = UIKit.Panel(_root, "Tips", Glass);
            tips.raycastTarget = false;
            _tipsPanel = tips.gameObject;
            _tipsRoot = tips.rectTransform;
            UIKit.Place(_tipsRoot, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(30, 30), new Vector2(520, 10));
            UIKit.MakeV(_tipsRoot, 8, 22);
            var fit = tips.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // ---- 底部列 ----
            var bottom = UIKit.Panel(_root, "BottomBar", Glass, false);
            bottom.raycastTarget = false;
            var brt = bottom.rectTransform;
            brt.anchorMin = new Vector2(0, 0);
            brt.anchorMax = new Vector2(1, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.sizeDelta = new Vector2(0, 110);
            brt.anchoredPosition = Vector2.zero;

            _speedText = UIKit.Label(bottom.transform, "0 km/h", 44, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Place(_speedText.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(40, 0), new Vector2(300, 80));

            _arrowText = UIKit.Label(bottom.transform, "▲", 60, Theme.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            _arrow = _arrowText.rectTransform;
            UIKit.Place(_arrow, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(390, 0), new Vector2(80, 80));

            _guide = UIKit.Label(bottom.transform, "", 30, Theme.Fg, TextAnchor.MiddleLeft);
            UIKit.SetAnchors(_guide.rectTransform, 0, 0, 1, 1, 460, 0, 660, 0);

            string help = "W/S 或 ↑↓:油門・煞車・倒車    A/D 或 ←→:轉向    Space:手煞車\n"
                        + "C:切換視角    M:後視鏡    R:回到起點    Esc:離開"
                        + (DebugKeys && !UsesWaypoints ? (GameSession.IsSeries ? "\n測試:1~9 模擬扣分" : "\n測試:N 完成本關    1~9 模擬扣分") : "");
            var helpText = UIKit.Label(bottom.transform, help, 20, Theme.Dim, TextAnchor.MiddleRight);
            UIKit.Place(helpText.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-30, 0), new Vector2(640, 100));

            // ---- 中央橫幅 ----
            var banner = UIKit.Panel(_root, "Banner", new Color(0.06f, 0.09f, 0.14f, 0.90f));
            banner.raycastTarget = false;
            _banner = banner.gameObject;
            UIKit.Place(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(1000, 300));
            UIKit.MakeV(banner.rectTransform, 12, 30, TextAnchor.MiddleCenter);
            _bannerTitle = UIKit.Label(banner.transform, "", 58, Theme.Fg, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Size(_bannerTitle.gameObject, -1, 90);
            _bannerSub = UIKit.Label(banner.transform, "", 30, Theme.Dim, TextAnchor.MiddleCenter);
            UIKit.Size(_bannerSub.gameObject, -1, 110);

            Dashboard.Create(_root, _car, _cam);
            Shade(_speedText);
            Shade(_guide);
        }

        void ShowBanner(string title, string sub)
        {
            _bannerTitle.text = title;
            _bannerSub.text = sub;
            _banner.SetActive(true);
        }

        void RebuildTips()
        {
            UIKit.Clear(_tipsRoot);
            if (!GameSession.ShowHints) { _tipsPanel.SetActive(false); return; }
            _tipsPanel.SetActive(true);
            UIKit.Label(_tipsRoot, "操作要領", 28, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            foreach (var tip in _stage.Tips)
                UIKit.Label(_tipsRoot, "•  " + tip, 24, Theme.Fg, TextAnchor.UpperLeft);
        }

        void RefreshScore()
        {
            int score = GameSession.IsSeries ? GameSession.Score : _result.Score;
            _scoreCaption.text = GameSession.IsSeries ? "累計分數" : "本關分數";
            _scoreValue.text = score.ToString();
            _scoreValue.color = score >= 85 ? Theme.Green : (score >= GameSession.PassScore ? Theme.Accent : Theme.Red);
        }

        void AddToast(string msg, bool fatal)
        {
            var t = UIKit.Label(_toastRoot, msg, 40, fatal ? Theme.Red : Theme.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Size(t.gameObject, -1, 54);
            Shade(t);
            _toasts.Add(new Toast { text = t, life = 3.2f });
            while (_toasts.Count > 4)
            {
                Destroy(_toasts[0].text.gameObject);
                _toasts.RemoveAt(0);
            }
        }

        void UpdateToasts(float dt)
        {
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                var t = _toasts[i];
                t.life -= dt;
                if (t.life <= 0f)
                {
                    Destroy(t.text.gameObject);
                    _toasts.RemoveAt(i);
                    continue;
                }
                var c = t.text.color;
                c.a = Mathf.Clamp01(t.life);        // 最後 1 秒淡出
                t.text.color = c;
            }
        }

        // ------------------------------------------------------------------ 關卡流程
        void StartStage()
        {
            _stage = GameSession.CurrentStage;
            CourseHooks.StageId = _stage.Id;
            CourseHooks.Status = null;
            _result = GameSession.BeginStage();
            if (_mappedExam)
            {
                SetWaypoints(ExamWaypoints, "Exam_" + _stage.Id, _stage.Id);
                if (MapUtil.Marker("CarSpawn_" + _stage.Id, out var pos, out var forward))
                {
                    _spawnPos = pos + Vector3.up * .05f;
                    _spawnRot = Quaternion.LookRotation(_stage.Id == "start_end" ? -forward : forward);
                }
                // 車頭轉向後,駛離停車格的目標點改在新車頭正前方 5 公尺
                if (_stage.Id == "start_end" && _wps.Count > 0)
                {
                    var wp = _wps[0];
                    wp.forward = _spawnRot * Vector3.forward;
                    wp.right = Vector3.Cross(Vector3.up, wp.forward);
                    wp.position = _spawnPos + wp.forward * 5f;
                    _car.Place(_spawnPos, _spawnRot);   // 開場就套用轉 180 度後的方向
                }
            }
            _entered = _inside = _hasMoved = false;
            _visited.Clear();
            _outsideTime = _stillTime = 0f;
            ResetWaypointProgress();
            _waypointLineItems.Clear();
            _slopeRolledBack = _slopeMissed = _slopeOutside = false;
            _hasWheelSample = false;
            _hasZone = UsesWaypoints ? _wps.Count > 0 : _zones.ContainsKey(_stage.Id);

            _stageTitle.text = GameSession.IsSeries
                ? "第 " + (GameSession.Index + 1) + " / " + GameSession.Queue.Count + " 關  ・  " + _stage.Name
                : _stage.Name;
            RebuildTips();
            RefreshScore();

            if (_mappedExam && GameSession.IsSeries && GameSession.Index > 0)
            {
                BeginDriving();
                return;
            }

            _state = State.Intro;
            _timer = 4f;
            _car.InputEnabled = false;
            string head = GameSession.IsSeries
                ? "第 " + (GameSession.Index + 1) + " / " + GameSession.Queue.Count + " 關"
                : GameSession.ModeName(GameSession.Mode);
            ShowBanner(head, _stage.Name + "  ・  " + _stage.Subtitle + "\n按 Enter 開始");
        }

        void BeginDriving()
        {
            _state = State.Driving;
            _previousRoutePosition = _car.transform.position;
            _car.InputEnabled = true;
            CourseHooks.Driving = true;
            _banner.SetActive(false);
        }

        void FinishStage()
        {
            if (_state != State.Driving || (UsesWaypoints && (_wps.Count == 0 || _wpIndex != _wps.Count))) return;
            _hasNext = GameSession.CompleteStage();
            _state = State.Transition;
            // 同一張地圖接下一關:車子不停、不跳橫幅,直接接著開
            if (_hasNext && GameSession.IsSeries && _mappedExam)
            {
                _timer = 0f;
                AddToast("第 " + (GameSession.Index + 1) + " 關完成,下一關:" + GameSession.Queue[GameSession.Index + 1].Name, false);
                return;
            }
            CourseHooks.Driving = false;
            _timer = 2.4f;
            _car.InputEnabled = false;
            int d = _result.Deducted;
            string score = _stage.Name + "　" + _result.Score + " 分" + (d == 0 ? "" : "（扣 " + d + " 分）");
            if (!GameSession.IsSeries) ShowBanner("本關完成", score);
            else if (_hasNext)
                ShowBanner("第 " + (GameSession.Index + 1) + " / " + GameSession.Queue.Count + " 關完成",
                    score + "\n下一關：" + GameSession.Queue[GameSession.Index + 1].Name);
            else if (GameSession.RouteCompleted) ShowBanner("全部關卡完成", score);
        }

        void Advance()
        {
            if (_hasNext)
            {
                GameSession.NextStage();
                string next = PracticeMaps.SceneForSession();
                if (next == SceneManager.GetActiveScene().name) StartStage();
                else
                {
                    _leaving = true;               // 下一關在另一張地圖
                    SceneLoader.Load(next);
                }
            }
            else if (GameSession.RouteCompleted)
            {
                _leaving = true;
                GameSession.Finish();
                SceneLoader.Load(SceneBootstrap.ResultScene);
            }
        }

        void Penalize(DeductionItem item)
        {
            bool abort = GameSession.ApplyDeduction(item);
            RefreshScore();
            AddToast("-" + item.Points + "  " + item.Text, item.IsFatal);
            if (abort)
            {
                _state = State.Failed;
                CourseHooks.Driving = false;
                _car.InputEnabled = false;
                ShowFailDialog();
            }
        }

        void ShowFailDialog()
        {
            if (_modal != null) Destroy(_modal);
            var card = UIKit.Modal(_root, "FailDialog", 920, 480, out _modal);
            UIKit.MakeV(card, 22, 44, TextAnchor.MiddleCenter);
            var title = UIKit.Label(card, "不合格", 84, Theme.Red, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Size(title.gameObject, -1, 120);
            var msg = UIKit.Label(card,
                "累計分數 " + GameSession.Score + " 分,低於及格分數 " + GameSession.PassScore + " 分,考試中止。",
                30, Theme.Fg, TextAnchor.MiddleCenter);
            UIKit.Size(msg.gameObject, -1, 90);
            var row = UIKit.HBox(card, "Buttons", 0, 0, TextAnchor.MiddleCenter, false);
            UIKit.Size(row.gameObject, -1, 90);
            UIKit.Btn(row.transform, "查看成績", Theme.Accent, () =>
            {
                _leaving = true;
                GameSession.Finish();
                SceneLoader.Load(SceneBootstrap.ResultScene);
            }, 34, 360, 84);
        }

        void AskLeave()
        {
            if (_modal != null || _leaving) return;
            _modal = UIKit.Confirm(_root, "確定要離開並放棄目前進度嗎?\n(未完成的關卡不會計入成績)", "離開", () =>
            {
                _leaving = true;
                SceneLoader.Load(SceneBootstrap.MainMenuScene);
            });
        }

        // ------------------------------------------------------------------ 每格更新
        void Update()
        {
            CourseHooks.Driving = !_leaving && _state == State.Driving;
            if (_leaving) return;
            float dt = Time.deltaTime;
            UpdateToasts(dt);
            HandleKeys();
            if (UsesWaypoints && RestoreIfOutOfBounds()) return;

            switch (_state)
            {
                case State.Intro:
                    _timer -= dt;
                    if (_timer <= 0f || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                        BeginDriving();
                    break;
                case State.Driving:
                    if (!UsesWaypoints)
                    {
                        if (_car.SpeedKmh > 2f) _hasMoved = true;
                        UpdateSensors();
                        if (_state == State.Driving) UpdateProgress(dt);
                    }
                    break;
                case State.Transition:
                    _timer -= dt;
                    if (_timer <= 0f) Advance();
                    break;
            }

            if (!UsesWaypoints || _state != State.Driving) UpdateGuidance();
            _speedText.text = Mathf.RoundToInt(_car.SpeedKmh) + " km/h";
        }

        void LateUpdate()
        {
            if (!UsesWaypoints || _leaving || _state != State.Driving) return;
            if (_car.SpeedKmh > 2f) _hasMoved = true;
            UpdateWaypointSensors();
            if (_pendingEdgeContact) CountEdgeContact();
            _pendingEdgeContact = false;
            if (_state == State.Driving) UpdateWaypointProgress(Time.deltaTime);
            _previousRoutePosition = _car.transform.position;
            UpdateGuidance();
        }

        void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) AskLeave();
            if (Input.GetKeyDown(KeyCode.R) && (_state == State.Driving || (!UsesWaypoints && _state != State.Failed)))
                ResetCar();

            if (UsesWaypoints || !DebugKeys || _state != State.Driving) return;
            if (!GameSession.IsSeries && Input.GetKeyDown(KeyCode.N)) FinishStage();   // 綜合/考試不可跳關
            var list = _stage.GetDeductions(GameSession.Trans, GameSession.Class);
            for (int i = 0; i < 9 && i < list.Count; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Penalize(list[i]);
        }

        bool Inside(ZoneInfo z, Vector3 p, out string group)
        {
            foreach (var part in z.parts)
            {
                if (part.bounds.Contains(p)) { group = part.group; return true; }
            }
            group = null;
            return false;
        }

        void UpdateProgress(float dt)
        {
            if (!_hasZone) { _inside = false; return; }
            ZoneInfo z = _zones[_stage.Id];
            string group;
            _inside = Inside(z, _car.transform.position, out group);

            if (_inside)
            {
                _entered = true;
                _visited.Add(group);
                _outsideTime = 0f;
            }
            else if (_entered)
            {
                _outsideTime += dt;
            }

            if (IsParking(_stage.Id))
            {
                // 停車類:開進區域後停穩一段時間即完成
                if (_inside && _hasMoved && _car.SpeedKmh < 1f) _stillTime += dt; else _stillTime = 0f;
                if (_stillTime >= ParkHold) FinishStage();
            }
            else
            {
                // 通過類:走完所有部分(例如直角轉彎的四個轉角)並駛離區域
                bool allVisited = _visited.Count >= z.groups.Count;
                if (_entered && _hasMoved && !_inside && allVisited && _outsideTime >= ExitHold) FinishStage();
            }
        }

        void UpdateWaypointProgress(float dt)
        {
            if (_wpIndex >= _wps.Count) return;
            var wp = _wps[_wpIndex];
            Vector3 p = _car.transform.position, c = wp.position;
            bool near = new Vector2(p.x - c.x, p.z - c.z).sqrMagnitude <= wp.def.radius * wp.def.radius;
            if (_wpIndex == 0 && _waypointStopLine != null) near = _waypointStopLine.Crossed(_car);
            else if (_mappedExam && !wp.def.stop) near = CrossedWaypoint(wp, _previousRoutePosition, p);

            // 號誌關卡:越過停止線後,車子開過斑馬線(整台車駛離)就算完成
            if (_hasZebraEnd && _stage.Id == "junction" && _wpIndex == _wps.Count - 1)
            {
                Vector3 d = p - _zebraOrigin;
                d.y = 0f;
                near = Vector3.Dot(d, _zebraForward) >= _zebraAlong;
            }

            // 起終點程序:車子離開起點超過 5 公尺就算駛離,不限出去的路線
            if (_mappedExam && _stage.Id == "start_end") near = _hasMoved && DistanceFromStart() >= 5f;

            if (_stage.Id == "slope" && !CheckSlope(wp, near)) return;
            if (_state != State.Driving) return;

            if (_stage.Id == "curve" && (wp.def.marker == "CurveMidReturn" || wp.def.marker == "CurveReturn" || wp.def.marker == "ReverseFinish"))
            {
                float speed = _car.ForwardSpeed;
                if (speed < -0.2f) _curveReversing = true;
                if (_curveReversing && speed > 0.2f && !_curveCorrecting)
                {
                    _curveCorrecting = true;
                    if (GameSession.Class == LicenseClass.Normal) ReportViolation("往前修正");
                }
                if (speed < -0.2f) _curveCorrecting = false;
                if (wp.def.marker == "ReverseFinish" && _mappedExam && _hasMainRoad)
                {
                    // 完整考場:整個車身倒回主要道路上(車身中心在路面內)才算結束
                    near = _curveReversing && WithinSurface(_mainRoad, p);
                }
                else if (wp.def.marker == "ReverseFinish")
                {
                    // 倒車出來後不用停,也不要求車頭角度:靠近完成點,或倒車穿過完成點所在的橫線就算完成
                    Vector3 off = p - wp.position;
                    off.y = 0f;
                    bool close = off.sqrMagnitude <= 3.5f * 3.5f;
                    float before = Vector3.Dot(_previousRoutePosition - wp.position, wp.forward);
                    float after = Vector3.Dot(off, wp.forward);
                    bool crossed = before * after <= 0f && before != after &&
                                   Mathf.Abs(Vector3.Dot(off, wp.right)) <= 4f;
                    near = _curveReversing && (close || crossed);
                }
                else
                    near &= _curveReversing && Vector3.Dot(_car.transform.forward, wp.forward) < -0.8f;
                if (_state != State.Driving) return;
            }

            bool parking = IsParking(_stage.Id) && wp.def.stop && _hasParkingBay;
            if (parking)
            {
                if (_car.ForwardSpeed < -0.2f) _parkReversed = true;
                near &= _parkReversed && WithinSurface(_parkingBay, p) &&
                        Vector3.Dot(_car.transform.forward, wp.forward) > 0.9f;
            }

            if (NeedsStill(wp.def))
            {
                float maxTravel = dt / 3.6f; // 1 km/h，包含 VPP 側滑。
                bool still = _car.SpeedKmh < 1f && (p - _previousRoutePosition).sqrMagnitude <= maxTravel * maxTravel;
                _wpStill = near && _hasMoved && still ? _wpStill + dt : 0f;
                if (_wpStill < ParkHold) return;
            }
            else if (!near)
            {
                return;
            }

            if (parking)
            {
                foreach (var wheel in _car.Wheels)
                {
                    if (WithinSurface(_parkingBay, _car.transform.TransformPoint(wheel))) continue;
                    PenalizeWaypointLine(false);
                    if (!_parkingOutside && _state == State.Driving) AddToast("請把四輪停入格內", false);
                    _parkingOutside = true;
                    _wpStill = 0f;
                    return;
                }
            }
            if (_state != State.Driving) return;

            if (_stage.Id == "slope" && _wpIndex == 0)
            {
                _slopeStopped = true;
                _slopeFurthest = AlongWaypoint(wp);
                foreach (var wheel in _car.Wheels)
                {
                    Vector3 offset = _car.transform.TransformPoint(wheel) - wp.position;
                    if (Mathf.Abs(Vector3.Dot(offset, wp.right)) < 2.8f || _slopeOutside) continue;
                    _slopeOutside = true;
                    ReportViolation("超出定點範圍");
                    break;
                }
                if (_state != State.Driving) return;
            }

            AddToast("通過:" + wp.def.label, false);
            _wpIndex++;
            _wpStill = 0f;
            if (_wpIndex >= _wps.Count) FinishStage();
        }

        float DistanceFromStart()
        {
            Vector3 d = _car.transform.position - _spawnPos;
            d.y = 0f;
            return d.magnitude;
        }

        float AlongWaypoint(Waypoint wp)
        {
            return Vector3.Dot(_car.transform.position - wp.position, wp.forward);
        }

        bool CheckSlope(Waypoint wp, bool near)
        {
            const float stopHalfLength = 1f;   // 坡上兩條黃色線相距 2 m。
            if (_wpIndex == 0)
            {
                float along = AlongWaypoint(wp);
                Vector3 offset = _car.transform.position - wp.position;
                float lateral = Mathf.Abs(Vector3.Dot(offset, wp.right));
                if (_mappedExam && !_slopeEntered)
                {
                    if (lateral <= 3.2f && along >= -11f && along <= stopHalfLength) _slopeEntered = true;
                    else return false;
                }
                if (along > stopHalfLength && lateral <= 3.2f)
                {
                    if (!_slopeMissed)
                    {
                        _slopeMissed = true;
                        ReportViolation("未停於指定位置");
                    }
                    _wpStill = 0f;
                    if (!_mappedExam && !GameSession.IsSeries) _wpIndex++;   // 綜合/考試必須回到停止區
                    else CourseHooks.Status = "請回到坡上停止區停穩，再往終點行駛";
                    return false;
                }
                bool inside = near && Mathf.Abs(along) <= stopHalfLength && lateral <= 2.8f;
                if (!inside) _wpStill = 0f;
                else CourseHooks.Status = null;
                return inside;
            }

            if (_slopeStopped && !_slopeRolledBack)
            {
                float along = AlongWaypoint(_wps[0]);
                _slopeFurthest = Mathf.Max(along, _slopeFurthest);
                if (_slopeFurthest - along > 0.5f)
                {
                    _slopeRolledBack = true;
                    ReportViolation("後溜");
                }
            }
            return true;
        }

        void PenalizeWaypointLine(bool reversing)
        {
            var item = _stage.FindLineDeduction(GameSession.Trans, GameSession.Class, reversing);
            // 同一項壓線違規只扣一次，S 彎前進和倒車是不同項目。
            if (item != null && _waypointLineItems.Add(item)) Penalize(item);
        }

        static bool CrossedWaypoint(Waypoint wp, Vector3 previous, Vector3 current)
        {
            Vector3 origin = wp.position;
            float before = Vector3.Dot(previous - origin, wp.forward);
            float after = Vector3.Dot(current - origin, wp.forward);
            if (before >= 0f || after < 0f) return false;
            Vector3 crossing = Vector3.Lerp(previous, current, -before / (after - before));
            return Mathf.Abs(Vector3.Dot(crossing - origin, wp.right)) <= wp.def.radius;
        }

        void UpdateWaypointSensors()
        {
            _wheelLines.TryGetValue(_stage.Id, out var sensors);
            bool contact = false;
            var wheels = _car.Wheels;
            for (int i = 0; i < wheels.Length; i++)
            {
                Vector3 point = _car.transform.TransformPoint(wheels[i]);
                Vector3 previous = _hasWheelSample ? _previousWheels[i] : point;
                if (!contact && sensors != null) contact = TouchesWheel(sensors, previous, point);
                if (!_pendingEdgeContact && _hasWheelSample)
                    _pendingEdgeContact = TouchesWheel(_curbSides, previous, point);
                _previousWheels[i] = point;
            }
            _hasWheelSample = true;

            if (Mathf.Abs(_car.ForwardSpeed) > 0.05f)
                _reversingAtPipe = _car.ForwardSpeed < 0f;
            if (contact) PenalizeWaypointLine(_reversingAtPipe);
        }

        static bool TouchesWheel(List<WheelLineSensor> sensors, Vector3 previous, Vector3 current)
        {
            foreach (var sensor in sensors)
                if (sensor.Touches(previous, current)) return true;
            return false;
        }

        void UpdateSensors()
        {
            if (_sensors.Count == 0) return;
            string stageId = _stage.Id;
            foreach (var local in _car.Wheels)
            {
                Vector3 wp = _car.transform.TransformPoint(local);
                int n = Physics.OverlapSphereNonAlloc(wp, 0.14f, _buf, ~0, QueryTriggerInteraction.Collide);
                for (int i = 0; i < n; i++)
                {
                    Collider c = _buf[i];
                    string sid;
                    if (!_sensors.TryGetValue(c, out sid) || sid != stageId) continue;

                    float last;
                    bool recent = _sensorLast.TryGetValue(c, out last) && Time.time - last < 1.5f;
                    _sensorLast[c] = Time.time;          // 持續壓著不會重複扣分
                    if (recent) continue;

                    var item = _stage.FindLineDeduction(GameSession.Trans, GameSession.Class, _car.ForwardSpeed < -0.2f);
                    if (item == null) continue;
                    Debug.Log("[考場] 壓線:" + c.gameObject.name + " → " + item.Text);
                    Penalize(item);
                    if (_state != State.Driving) return;
                }
            }
        }

        void UpdateGuidance()
        {
            if (_state == State.Intro)
            {
                _guide.text = "準備開始:" + _stage.Name;
                _arrowText.enabled = false;
                return;
            }
            if (_state != State.Driving)
            {
                _guide.text = "";
                _arrowText.enabled = false;
                return;
            }
            if (!_hasZone)
            {
                _guide.text = _stage.Name + (UsesWaypoints ? "\n場景中找不到此關的定位點" : "\n場景中找不到對應物件,請按 N 完成本關");
                _arrowText.enabled = false;
                return;
            }

            if (UsesWaypoints)
            {
                if (_wpIndex >= _wps.Count) { _guide.text = ""; _arrowText.enabled = false; return; }
                var wp = _wps[_wpIndex];
                Vector3 cp = _car.transform.position;
                Vector3 to = wp.position - cp;
                to.y = 0f;
                _guide.text = "前往:" + wp.def.label + "  ・  " + Mathf.RoundToInt(to.magnitude) + " m   (" + (_wpIndex + 1) + "/" + _wps.Count + ")"
                            + (NeedsStill(wp.def) ? "\n到達後停穩 " + ParkHold + " 秒" : "");
                if (!string.IsNullOrEmpty(CourseHooks.Status)) _guide.text += "\n" + CourseHooks.Status;
                _arrowText.enabled = true;
                if (_mappedExam && _stage.Id == "start_end")
                {
                    _guide.text = "駛離起點停車格  ・  再開 " + Mathf.CeilToInt(Mathf.Max(0f, 5f - DistanceFromStart())) + " m";
                    _arrowText.enabled = false;
                    return;
                }
                Vector3 f = Vector3.ProjectOnPlane(_car.transform.forward, Vector3.up);
                if (to.sqrMagnitude > 0.01f && f.sqrMagnitude > 0.01f)
                    _arrow.localRotation = Quaternion.Euler(0f, 0f, -Vector3.SignedAngle(f, to, Vector3.up));
                return;
            }

            ZoneInfo z = _zones[_stage.Id];
            Vector3 pos = _car.transform.position;
            bool needMore = _visited.Count < z.groups.Count;
            float best = float.MaxValue;
            Vector3 target = pos;
            foreach (var p in z.parts)
            {
                if (needMore && _visited.Contains(p.group)) continue;
                Vector3 c = p.bounds.center;
                float d = new Vector2(c.x - pos.x, c.z - pos.z).sqrMagnitude;
                if (d < best) { best = d; target = c; }
            }

            if (_inside)
            {
                _guide.text = "進行中:" + _stage.Name + "\n" + (IsParking(_stage.Id) ? "停穩 " + ParkHold + " 秒即完成" : "駛離此區域即完成");
                _arrowText.enabled = false;
            }
            else
            {
                _guide.text = "前往:" + _stage.Name + "  ・  " + Mathf.RoundToInt(Mathf.Sqrt(best)) + " m";
                _arrowText.enabled = true;
                Vector3 dir = target - pos;
                dir.y = 0f;
                Vector3 fwd = Vector3.ProjectOnPlane(_car.transform.forward, Vector3.up);
                if (dir.sqrMagnitude > 0.01f && fwd.sqrMagnitude > 0.01f)
                {
                    float angle = Vector3.SignedAngle(fwd, dir, Vector3.up);
                    _arrow.localRotation = Quaternion.Euler(0f, 0f, -angle);
                }
            }
        }
    }
}
