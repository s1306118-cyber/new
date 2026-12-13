using System;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 場地設施(號誌、平交道、行人)與 CourseController 之間的橋接。
    /// 設施不直接認識 CourseController,只透過這裡取得車輛、回報違規。
    /// </summary>
    public static class CourseHooks
    {
        public static DrivableCar Car;          // 玩家車輛
        public static string StageId;
        public static bool Driving;             // 正在駕駛(不在開場橫幅 / 過關轉場 / 失敗)
        public static string Status;            // 顯示在底部引導列的設施狀態文字(例:號誌倒數)
        static Action<string> _onViolation;

        /// <summary>按 R 把車放回起點時觸發,設施可以藉此重設越線和停車偵測。</summary>
        public static event Action Reset;

        public static void Begin(DrivableCar car, Action<string> onViolation)
        {
            Car = car;
            Driving = false;
            Status = null;
            _onViolation = onViolation;
        }

        public static bool DrivingStage(string id) { return Driving && StageId == id; }

        /// <summary>回報違規。keyword 是扣分項目文字裡的關鍵字,由 CourseController 對應到該關的扣分表。</summary>
        public static void Violation(string keyword)
        {
            if (_onViolation != null) _onViolation(keyword);
        }

        public static void RaiseReset()
        {
            if (Reset != null) Reset();
        }

        public static void Clear()
        {
            Car = null;
            StageId = null;
            Driving = false;
            Status = null;
            _onViolation = null;
            Reset = null;
        }
    }

    public static class MapUtil
    {
        public static Transform Find(string name)
        {
            GameObject go = GameObject.Find(name);
            return go != null ? go.transform : null;
        }

        /// <summary>
        /// 取得定位點的位置與水平朝向。朝向取自同名的 Facing 物件(例:08_StopLine 與 08_StopLineFacing),
        /// 不依賴場景裡存的旋轉值。
        /// </summary>
        public static bool Marker(string name, out Vector3 pos, out Vector3 forward)
        {
            pos = Vector3.zero;
            forward = Vector3.forward;
            Transform p = Find(name);
            if (p == null) return false;
            pos = p.position;
            Transform f = Find(name + "Facing");
            Vector3 d = f != null ? f.position - p.position : p.forward;
            d.y = 0f;
            forward = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
            return true;
        }
    }

    /// <summary>在定位點位置補一條白色停止線(完整考場的平交道沒有畫線)。材質沿用場景裡的 DC_WhitePaint。</summary>
    public static class StopLinePaint
    {
        public static void Create(string marker, float width, float thickness = 0.25f)
        {
            Vector3 pos, fwd;
            if (!MapUtil.Marker(marker, out pos, out fwd)) return;

            Material paint = null;
            foreach (var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
            {
                Material m = r.sharedMaterial;
                if (m != null && m.name.StartsWith("DC_WhitePaint")) { paint = m; break; }
            }

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = marker + "_Paint";
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            var rend = go.GetComponent<MeshRenderer>();
            if (paint != null) rend.sharedMaterial = paint;
            else rend.material.color = Color.white;

            const float h = 0.006f;
            go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            go.transform.localScale = new Vector3(width, h, thickness);
            go.transform.position = new Vector3(pos.x, pos.y + 0.006f + h * 0.5f, pos.z);
        }
    }

    /// <summary>偵測車頭「由線前越過線」的瞬間(例如停止線)。</summary>
    public class LineCrossing
    {
        public readonly Vector3 Pos;
        public readonly Vector3 Forward;
        public readonly Vector3 Right;
        public readonly bool Valid;
        public const float LaneHalfWidth = 3f;
        float _prev, _prevLateral;
        bool _hasPrev;

        public LineCrossing(string marker)
        {
            Vector3 p, f;
            Valid = MapUtil.Marker(marker, out p, out f);
            Pos = p;
            Forward = f;
            Right = Vector3.Cross(Vector3.up, f);
            if (!Valid) Debug.LogWarning("[場地設施] 找不到定位點 " + marker);
        }

        /// <summary>車頭到線的有號距離:負 = 還沒到線,正 = 已過線。lateral 是左右偏移。</summary>
        public float Front(DrivableCar car, out float lateral)
        {
            Vector3 front = car.transform.position + car.transform.forward * car.FrontOffset - Pos;
            front.y = 0f;
            lateral = Vector3.Dot(front, Right);
            return Vector3.Dot(front, Forward);
        }

        /// <summary>每格呼叫一次。車頭由線前越到線後的那一格回傳 true。</summary>
        public bool Crossed(DrivableCar car)
        {
            if (!Valid || car == null) return false;
            float lat;
            float s = Front(car, out lat);
            bool crossed = false;
            if (_hasPrev && _prev < 0f && s >= 0f)
            {
                float atLine = Mathf.Lerp(_prevLateral, lat, -_prev / (s - _prev));
                crossed = Mathf.Abs(atLine) <= LaneHalfWidth;
            }
            _prev = s;
            _prevLateral = lat;
            _hasPrev = true;
            return crossed;
        }

        public void Reset() { _hasPrev = false; }
    }

    /// <summary>號誌燈 / 警示燈的發光控制。每個燈用自己的材質實例,避免共用材質讓所有燈一起變色。</summary>
    public static class Glow
    {
        public static Color ReadColor(Material m)
        {
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.GetColor("_Color");
            return Color.gray;
        }

        public static void Apply(Material m, Color color, Color emission)
        {
            color.a = 1f;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", emission);
        }
    }
}
