using UnityEngine;
using UnityEngine.UI;

namespace DrivingClass
{
    /// <summary>第一人稱儀表板:時速表、轉速表、檔位、煞車燈號與方向盤。只在駕駛視角顯示。</summary>
    public class Dashboard : MonoBehaviour
    {
        DrivableCar _car;
        FollowCamera _cam;
        GameObject _panel;
        RectTransform _speedNeedle, _rpmNeedle, _wheel;
        Text _speed, _gear, _brake;
        float _steer, _rpm = 0.8f;
        bool _reverse;

        public static void Create(Transform hud, DrivableCar car, FollowCamera cam)
        {
            var d = hud.gameObject.AddComponent<Dashboard>();
            d._car = car;
            d._cam = cam;
            d.Build(hud);
        }

        void Build(Transform hud)
        {
            var panel = Img(hud, null, new Color(0.04f, 0.05f, 0.07f, 0.94f), 0, 240, 820, 260);
            panel.transform.SetAsFirstSibling();           // 不蓋住提示與對話框
            _panel = panel.gameObject;
            Transform p = panel.transform;

            _speedNeedle = Dial(p, -270, "km/h", 0, 60);
            _rpmNeedle = Dial(p, 270, "x1000 rpm", 0, 6);

            _gear = Label(p, "P", 64, Theme.Accent, 0, 95, 200);
            _speed = Label(p, "0", 34, Theme.Fg, 0, 55, 200);
            _brake = Label(p, "● 煞車", 22, Theme.Red, 0, 28, 200);

            _wheel = Img(p, SteeringWheel(), Color.white, 0, -135, 300, 300).rectTransform;
        }

        // 程式繪製的三幅式真皮方向盤:立體握把、縫線、金屬輻條與中央氣囊蓋
        static Sprite SteeringWheel()
        {
            const int n = 512;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x - 255.5f) / 255.5f, v = (y - 255.5f) / 255.5f;
                    float r = Mathf.Sqrt(u * u + v * v), au = Mathf.Abs(u);
                    Color c = Color.clear;

                    // 左右輻條(往中心略寬)與下方輻條
                    float side = Mathf.Min(0.17f - au * 0.07f - Mathf.Abs(v + 0.03f + au * 0.05f), 0.82f - r);
                    float down = Mathf.Min(0.14f - au, Mathf.Min(-v, 0.82f - r));
                    float spoke = Mathf.Max(side, down);
                    if (spoke > -0.004f)
                    {
                        c = Gray(0.12f + 0.12f * Mathf.Clamp01(spoke * 12f));
                        bool trim = (down > 0f && au < 0.07f && r > 0.42f) || (side > 0f && au > 0.44f && au < 0.68f && Mathf.Abs(v + 0.06f) < 0.025f);
                        if (trim) c = Gray(0.72f - au * 0.3f);
                        c.a = Mathf.Clamp01((spoke + 0.004f) * 250f);
                    }

                    // 握把:截面做圓柱狀明暗
                    float t = (r - 0.89f) / 0.105f;
                    if (Mathf.Abs(t) < 1f)
                    {
                        float round = Mathf.Sqrt(1f - t * t);
                        float grain = Mathf.PerlinNoise(x * 0.22f, y * 0.22f) * 0.045f;
                        Color leather = Gray(0.05f + 0.2f * round * round + grain);
                        float angle = Mathf.Atan2(v, u) * Mathf.Rad2Deg;
                        if (Mathf.Abs(t + 0.55f) < 0.07f && Mathf.Repeat(angle, 4f) < 2.4f) leather = new Color(0.65f, 0.6f, 0.52f);   // 縫線
                        if (Mathf.Abs(angle - 90f) < 3f) leather = Theme.Accent * (0.55f + 0.45f * round);    // 正中記號
                        leather.a = Mathf.Clamp01((1f - Mathf.Abs(t)) * 25f);
                        c = Color.Lerp(c, leather, leather.a);
                        c.a = Mathf.Max(c.a, leather.a);
                    }

                    // 中央蓋板與素面圓徽
                    float hub = Mathf.Pow(au / 0.34f, 4f) + Mathf.Pow(Mathf.Abs(v + 0.04f) / 0.27f, 4f);
                    if (hub < 1f) c = Gray(0.09f + 0.14f * (1f - hub) + (hub > 0.86f ? 0.12f : 0f));
                    if (r < 0.085f) c = r > 0.062f ? Gray(0.75f) : Gray(0.2f + (0.062f - r) * 3f);
                    px[y * n + x] = c;
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        static Color Gray(float g) { return new Color(g, g, g * 1.06f, 1f); }

        RectTransform Dial(Transform parent, float x, string unit, int min, int max)
        {
            var face = Img(parent, Circle(0.93f), new Color(0.6f, 0.65f, 0.72f), x, 0, 220, 220).transform;
            for (int i = 0; i <= 6; i++)
            {
                float a = (135f - i * 45f) * Mathf.Deg2Rad;     // 0 在左下,順時針到右下
                Label(face, (min + (max - min) * i / 6).ToString(), 20, Theme.Fg,
                    -Mathf.Sin(a) * 80f, Mathf.Cos(a) * 80f, 50);
            }
            Label(face, unit, 18, Theme.Dim, 0, -50, 140);
            var needle = Img(face, null, Theme.Red, 0, 0, 6, 82).rectTransform;
            needle.pivot = new Vector2(0.5f, 0.05f);
            return needle;
        }

        static Image Img(Transform parent, Sprite sprite, Color color, float x, float y, float w, float h)
        {
            var go = new GameObject("Gauge", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            // 最外層面板貼齊畫面下方,其餘以父物件中心定位
            bool root = parent.GetComponent<Canvas>() != null;
            var anchor = new Vector2(0.5f, root ? 0f : 0.5f);
            UIKit.Place(img.rectTransform, anchor, new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(w, h));
            return img;
        }

        static Text Label(Transform parent, string text, int size, Color color, float x, float y, float w)
        {
            var t = UIKit.Label(parent, text, size, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.raycastTarget = false;
            UIKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(w, size * 1.5f));
            return t;
        }

        static Sprite Circle(float inner)
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - 63.5f, y - 63.5f).magnitude / 63.5f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, r <= 1f && r >= inner ? 1f : 0f));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        void Update()
        {
            if (_car == null || _panel == null) return;
            bool show = _cam != null && _cam.FirstPerson;
            if (_panel.activeSelf != show) _panel.SetActive(show);
            if (!show) return;

            float v = _car.ForwardSpeed, kmh = _car.SpeedKmh;
            bool on = _car.InputEnabled;
            float gas = on ? DriveInput.Vertical : 0f;
            if (DriveInput.UseArduino) _reverse = DriveInput.Reverse;     // 硬體有實際的 D / R 檔位
            else if (v > 0.1f) _reverse = false;
            else if (v < -0.1f) _reverse = true;
            else if (gas != 0f) _reverse = gas < 0f;
            bool braking = on && (DriveInput.BrakeAmount > 0.05f || gas * v < -0.05f);

            float target = 0.8f + Mathf.Clamp01(kmh / 30f) * 2.2f + (braking ? 0f : Mathf.Abs(gas) * 1.2f);
            _rpm = Mathf.Lerp(_rpm, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
            _speedNeedle.localRotation = Quaternion.Euler(0f, 0f, 135f - Mathf.Clamp01(kmh / 60f) * 270f);
            _rpmNeedle.localRotation = Quaternion.Euler(0f, 0f, 135f - Mathf.Clamp01(_rpm / 6f) * 270f);
            _speed.text = Mathf.RoundToInt(kmh) + " km/h";
            _gear.text = !on ? "P" : (_reverse ? "R" : "D");
            _brake.enabled = braking;

            _steer = Mathf.MoveTowards(_steer, on ? DriveInput.Horizontal : 0f, (DriveInput.UseArduino ? 14f : 2.2f) * Time.deltaTime);
            _wheel.localRotation = Quaternion.Euler(0f, 0f, -_steer * 120f);
        }
    }
}
