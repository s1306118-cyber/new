using UnityEngine;
using UnityEngine.UI;

namespace DrivingClass
{
    /// <summary>跟隨車輛的鏡頭。C 鍵循環切換:追車 → 俯視 → 駕駛視角。M 鍵開關左右後視鏡(畫面左右兩側的小視窗,看車後方)。</summary>
    public class FollowCamera : MonoBehaviour
    {
        public Transform Target;
        public Vector3 DriverEyeLocal = new Vector3(-0.4f, 1.28f, 0.25f);   // 駕駛眼睛位置(車輛本地座標)
        // 左右後視鏡:鏡頭放在車身兩側(車輛本地座標),朝後並略往外轉
        public Vector3 LeftMirrorLocal = new Vector3(-1.05f, 1.05f, 0.7f);
        public Vector3 RightMirrorLocal = new Vector3(1.05f, 1.05f, 0.7f);
        public float MirrorYaw = 10f;
        public bool MirrorOn = true;

        class SideMirror
        {
            public Camera Cam;
            public RenderTexture Rt;
            public GameObject Ui;
            public bool Left;
        }
        readonly SideMirror[] _mirrors = new SideMirror[2];
        int _mode = 2;   // 0 追車、1 俯視、2 駕駛視角(預設第一人稱)
        public bool FirstPerson { get { return _mode == 2; } }

        public string ModeName
        {
            get { return _mode == 0 ? "追車視角" : (_mode == 1 ? "俯視視角" : "駕駛視角"); }
        }

        void Start()
        {
            BuildMirror();
        }

        void OnDestroy()
        {
            foreach (var m in _mirrors)
            {
                if (m == null) continue;
                if (m.Rt != null) { m.Rt.Release(); Destroy(m.Rt); }
                if (m.Ui != null) Destroy(m.Ui);
                if (m.Cam != null) Destroy(m.Cam.gameObject);
            }
        }

        // 左右後視鏡:各一台朝後的鏡頭拍到 RenderTexture,顯示在畫面左右兩側;左右翻轉成鏡像
        void BuildMirror()
        {
            _mirrors[0] = MakeMirror(true);
            _mirrors[1] = MakeMirror(false);
        }

        SideMirror MakeMirror(bool left)
        {
            var m = new SideMirror { Left = left };
            m.Rt = new RenderTexture(512, 320, 16);
            m.Rt.name = left ? "LeftMirrorRT" : "RightMirrorRT";

            var camGo = new GameObject(left ? "LeftMirrorCamera" : "RightMirrorCamera");
            m.Cam = camGo.AddComponent<Camera>();
            Camera main = GetComponent<Camera>();
            m.Cam.clearFlags = main != null ? main.clearFlags : CameraClearFlags.Skybox;
            m.Cam.backgroundColor = main != null ? main.backgroundColor : Color.gray;
            m.Cam.cullingMask = main != null ? main.cullingMask : ~0;
            m.Cam.fieldOfView = 45f;
            m.Cam.nearClipPlane = 0.1f;
            m.Cam.farClipPlane = 300f;
            m.Cam.depth = (main != null ? main.depth : 0f) - 1f;
            m.Cam.targetTexture = m.Rt;

            m.Ui = new GameObject(left ? "LeftMirrorUI" : "RightMirrorUI");
            var canvas = m.Ui.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;
            var scaler = m.Ui.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var frame = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(m.Ui.transform, false);
            var fr = (RectTransform)frame.transform;
            float x = left ? 0f : 1f;
            fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(x, 0.5f);
            fr.anchoredPosition = new Vector2(left ? 24f : -24f, -40f);
            fr.sizeDelta = new Vector2(376f, 248f);
            var fimg = frame.GetComponent<Image>();
            fimg.color = new Color(0.05f, 0.06f, 0.08f, 0.92f);
            fimg.raycastTarget = false;

            var view = new GameObject("View", typeof(RectTransform), typeof(RawImage));
            view.transform.SetParent(frame.transform, false);
            var vr = (RectTransform)view.transform;
            vr.anchorMin = Vector2.zero;
            vr.anchorMax = Vector2.one;
            vr.offsetMin = new Vector2(8f, 8f);
            vr.offsetMax = new Vector2(-8f, -8f);
            var raw = view.GetComponent<RawImage>();
            raw.texture = m.Rt;
            raw.uvRect = new Rect(1f, 0f, -1f, 1f);   // 左右翻轉,和真正的後視鏡一樣
            raw.raycastTarget = false;
            return m;
        }

        void UpdateMirror()
        {
            bool show = MirrorOn && _mode != 1 && Target != null;   // 俯視時不需要
            foreach (var m in _mirrors)
            {
                if (m == null) continue;
                if (m.Ui.activeSelf != show) m.Ui.SetActive(show);
                if (m.Cam.enabled != show) m.Cam.enabled = show;
                if (!show) continue;
                Transform t = m.Cam.transform;
                t.position = Target.TransformPoint(m.Left ? LeftMirrorLocal : RightMirrorLocal);
                // 朝正後方,再往車身外側轉一點,才看得到車身側邊與外線道
                t.rotation = Target.rotation * Quaternion.Euler(0f, 180f + (m.Left ? MirrorYaw : -MirrorYaw), 0f);
            }
        }

        void LateUpdate()
        {
            if (Target == null) return;
            if (Input.GetKeyDown(KeyCode.C)) _mode = (_mode + 1) % 3;
            if (Input.GetKeyDown(KeyCode.M)) MirrorOn = !MirrorOn;
            UpdateMirror();

            Vector3 pos;
            Quaternion rot;
            bool snap = false;

            if (_mode == 0)
            {
                Vector3 flat = Vector3.ProjectOnPlane(Target.forward, Vector3.up);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                flat.Normalize();
                pos = Target.position - flat * 8f + Vector3.up * 3.6f;
                rot = Quaternion.LookRotation(Target.position + Vector3.up * 1.2f - pos, Vector3.up);
            }
            else if (_mode == 1)
            {
                pos = Target.position + Vector3.up * 40f;
                rot = Quaternion.Euler(90f, 0f, 0f);
            }
            else
            {
                // 台灣靠右行駛,駕駛座在車內左側
                pos = Target.TransformPoint(DriverEyeLocal);
                rot = Target.rotation;
                snap = true;
            }

            if (snap)
            {
                transform.SetPositionAndRotation(pos, rot);
                return;
            }
            float t = 1f - Mathf.Exp(-6f * Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, pos, t),
                Quaternion.Slerp(transform.rotation, rot, t));
        }
    }
}
