using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>程式建模的四門房車(玩家車與交通車共用)。</summary>
    public static class CarModel
    {
        /// <param name="police">true = 白底深藍弧形塗裝、車頭蓋「警察 POLICE」、黑色車頂的警車外觀(玩家車用)。</param>
        public static CarVisual Build(Transform parent, Color body, bool collider, bool police = false)
        {
            var visual = parent.gameObject.AddComponent<CarVisual>();
            Material template = TemplateMaterial();
            Material paint = Mat(template, body, 0.35f, 0.85f);
            Material glass = Mat(template, new Color(0.08f, 0.13f, 0.18f), 0.4f, 0.95f);
            Material black = Mat(template, new Color(0.03f, 0.03f, 0.035f), 0f, 0.2f);
            Material chrome = Mat(template, new Color(0.75f, 0.77f, 0.8f), 0.9f, 0.7f);
            Material head = Mat(template, new Color(1f, 0.97f, 0.85f), 0f, 0.9f);
            visual.TailMaterial = Mat(template, new Color(0.3f, 0.01f, 0.01f), 0f, 0.8f);

            var shell = new GameObject("Body").transform;
            shell.SetParent(parent, false);
            visual.Body = shell;

            // 每個截面:z, 底高, 頂高, 底部半寬, 頂部半寬
            Loft(shell, "Lower", paint, new[] {
                S(-2.2f, .42f, .86f, .78f, .72f), S(-2.05f, .30f, .98f, .90f, .82f), S(-1.2f, .28f, .99f, .91f, .84f),
                S(0.9f, .28f, .96f, .91f, .84f), S(1.9f, .30f, .80f, .89f, .78f), S(2.2f, .40f, .66f, .76f, .66f) });
            if (police)
            {
                // 跨界休旅車的斜背車頂:座艙往後延伸,後窗斜下到行李廂
                Loft(shell, "Glass", glass, new[] {
                    S(-1.95f, .98f, 1.03f, .78f, .74f), S(-1.25f, .97f, 1.40f, .80f, .66f),
                    S(0.25f, .95f, 1.43f, .82f, .66f), S(1.05f, .94f, .97f, .80f, .76f) });
                Loft(shell, "Roof", black, new[] {
                    S(-1.30f, 1.39f, 1.45f, .68f, .62f), S(-0.35f, 1.42f, 1.51f, .69f, .62f), S(0.28f, 1.41f, 1.46f, .68f, .62f) });
                AddPoliceLivery(shell, template);
            }
            else
            {
                Loft(shell, "Glass", glass, new[] {
                    S(-1.55f, .96f, .99f, .80f, .76f), S(-0.95f, .96f, 1.43f, .82f, .66f),
                    S(0.25f, .95f, 1.43f, .82f, .66f), S(1.05f, .94f, .97f, .80f, .76f) });
                Loft(shell, "Roof", paint, new[] {
                    S(-0.98f, 1.41f, 1.47f, .68f, .62f), S(-0.35f, 1.42f, 1.51f, .69f, .62f), S(0.28f, 1.41f, 1.46f, .68f, .62f) });
            }

            Box(shell, black, 0f, .42f, 2.19f, 1.1f, .16f, .05f);       // 水箱護罩
            Box(shell, chrome, 0f, .55f, 2.2f, .5f, .04f, .04f);
            Box(shell, chrome, 0f, .62f, -2.21f, .5f, .16f, .02f);      // 車牌
            Box(shell, black, 0f, .36f, -2.18f, 1.5f, .14f, .08f);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(shell, head, side * .52f, .60f, 2.19f, .32f, .11f, .06f);
                Box(shell, visual.TailMaterial, side * .52f, .74f, -2.19f, .36f, .13f, .06f);
                Box(shell, paint, side * 1.0f, 1.04f, .82f, .22f, .13f, .14f);   // 後照鏡
                Box(shell, black, side * .755f, 1.19f, -.33f, .05f, .48f, .09f); // B 柱
                Box(shell, black, side * .915f, .38f, 0f, .03f, .14f, 1.9f);     // 側裙
                Box(shell, chrome, side * .905f, .80f, .15f, .03f, .035f, .18f); // 門把
                Box(shell, chrome, side * .905f, .80f, -.75f, .03f, .035f, .18f);
            }

            for (int i = 0; i < 4; i++)
            {
                Vector3 w = SimpleCar.WheelLocal[i];
                var pivot = new GameObject("Wheel").transform;
                pivot.SetParent(parent, false);
                pivot.localPosition = new Vector3(w.x < 0f ? -.86f : .86f, .35f, w.z);
                var spin = new GameObject("Spin").transform;
                spin.SetParent(pivot, false);
                Cylinder(spin, black, .70f, .13f);
                Cylinder(spin, chrome, .44f, .14f);
                Cylinder(spin, black, .32f, .143f);
                Box(spin, chrome, 0f, 0f, 0f, .295f, .38f, .07f);
                Box(spin, chrome, 0f, 0f, 0f, .295f, .07f, .38f);
                visual.Spins.Add(spin);
                if (i < 2) visual.Steers.Add(pivot);
            }

            if (collider)
            {
                var box = parent.gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.8f, 0f);
                box.size = new Vector3(1.8f, 1.5f, 4.4f);
            }
            return visual;
        }

        // 白車身 + 深藍弧形塗裝 + 車頭蓋「警察 POLICE」
        static void AddPoliceLivery(Transform shell, Material template)
        {
            Material navy = Mat(template, new Color(0.06f, 0.12f, 0.36f), 0.2f, 0.6f);
            for (int side = -1; side <= 1; side += 2)
            {
                // 兩片疊起來的斜帶:前低後高,後半較寬,模擬側面的弧形色塊
                PartAt(shell, PrimitiveType.Cube, navy, new Vector3(side * 0.888f, 0.66f, 0.15f), new Vector3(0.02f, 0.17f, 2.3f), new Vector3(12f, 0f, 0f));
                PartAt(shell, PrimitiveType.Cube, navy, new Vector3(side * 0.884f, 0.76f, -0.55f), new Vector3(0.02f, 0.34f, 1.15f), new Vector3(14f, 0f, 0f));
                // 前保桿下緣深色飾條
                Box(shell, navy, side * 0.45f, 0.36f, 2.2f, 0.7f, 0.1f, 0.05f);
            }

            Font font = UIKit.UIFont;
            if (font == null) return;
            AddHoodText(shell, font, "警察", 0.30f, 1.62f, 140);
            AddHoodText(shell, font, "POLICE", 0.20f, 1.30f, 110);
        }

        static void AddHoodText(Transform shell, Font font, string text, float characterSize, float z, int fontSize)
        {
            var go = new GameObject("Hood_" + text);
            go.transform.SetParent(shell, false);
            go.transform.localPosition = new Vector3(0f, 0.935f - (z - 0.9f) * 0.16f + 0.012f, z);
            // 文字面朝上(略往車頭傾斜貼合引擎蓋),字頭朝車尾,站在車頭前面才讀得到
            go.transform.localRotation = Quaternion.Euler(99f, 180f, 0f);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = text;
            tm.fontSize = fontSize;
            tm.characterSize = characterSize * 0.1f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = new Color(0.06f, 0.12f, 0.36f);
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        static void PartAt(Transform parent, PrimitiveType type, Material m, Vector3 pos, Vector3 scale, Vector3 euler)
        {
            Part(parent, type, m, pos, scale, euler);
        }

        static float[] S(float z, float bottom, float top, float wb, float wt) { return new[] { z, bottom, top, wb, wt }; }

        static Material TemplateMaterial()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var m = go.GetComponent<Renderer>().sharedMaterial;
            go.SetActive(false);
            Object.Destroy(go);
            return m;
        }

        static Material Mat(Material template, Color color, float metallic, float gloss)
        {
            var m = new Material(template) { color = color };
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            return m;
        }

        static void Loft(Transform parent, string name, Material mat, float[][] sections)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i + 1 < sections.Length; i++)
            {
                Vector3[] a = Ring(sections[i]), b = Ring(sections[i + 1]);
                Vector3 inside = (Center(a) + Center(b)) * 0.5f;
                for (int k = 0; k < a.Length; k++)
                {
                    int n = (k + 1) % a.Length;
                    Quad(verts, tris, inside, a[k], a[n], b[n], b[k]);
                }
            }
            Vector3[] first = Ring(sections[0]), last = Ring(sections[sections.Length - 1]);
            Vector3 mid = Center(Ring(sections[sections.Length / 2]));
            Quad(verts, tris, mid, first[0], first[1], first[2], first[3]);
            Quad(verts, tris, mid, last[0], last[1], last[2], last[3]);

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static Vector3[] Ring(float[] s)
        {
            return new[] {
                new Vector3(-s[3], s[1], s[0]), new Vector3(s[3], s[1], s[0]),
                new Vector3(s[4], s[2], s[0]), new Vector3(-s[4], s[2], s[0]) };
        }

        static Vector3 Center(Vector3[] r) { return (r[0] + r[1] + r[2] + r[3]) * 0.25f; }

        // 依「背向內部點」自動決定三角形方向,讓面朝外
        static void Quad(List<Vector3> v, List<int> t, Vector3 inside, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 normal = Vector3.Cross(c - a, d - b);
            bool flip = Vector3.Dot(normal, (a + b + c + d) * 0.25f - inside) < 0f;
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            if (flip) t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            else t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        static void Box(Transform parent, Material m, float x, float y, float z, float sx, float sy, float sz)
        {
            Part(parent, PrimitiveType.Cube, m, new Vector3(x, y, z), new Vector3(sx, sy, sz), Vector3.zero);
        }

        static void Cylinder(Transform parent, Material m, float diameter, float halfWidth)
        {
            Part(parent, PrimitiveType.Cylinder, m, Vector3.zero, new Vector3(diameter, halfWidth, diameter), new Vector3(0f, 0f, 90f));
        }

        static void Part(Transform parent, PrimitiveType type, Material m, Vector3 pos, Vector3 scale, Vector3 euler)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Object.Destroy(col); }   // 外觀不需要碰撞
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
        }
    }

    /// <summary>車輪轉動、前輪轉向、煞車燈與車身俯仰側傾。</summary>
    public class CarVisual : MonoBehaviour
    {
        public Transform Body;
        public Material TailMaterial;
        public readonly List<Transform> Spins = new List<Transform>();
        public readonly List<Transform> Steers = new List<Transform>();
        float _roll, _pitch, _angle;

        public void Animate(float speed, float accel, float steerDeg, bool braking, float dt)
        {
            _angle = Mathf.Repeat(_angle + speed / 0.35f * Mathf.Rad2Deg * dt, 360f);
            foreach (var w in Spins) w.localRotation = Quaternion.Euler(_angle, 0f, 0f);
            foreach (var w in Steers) w.localRotation = Quaternion.Euler(0f, steerDeg, 0f);

            float k = 1f - Mathf.Exp(-6f * dt);
            _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(-accel * 0.3f, -2.5f, 2.5f), k);
            _roll = Mathf.Lerp(_roll, Mathf.Clamp(steerDeg * speed * 0.012f, -2.5f, 2.5f), k);
            if (Body != null) Body.localRotation = Quaternion.Euler(_pitch, 0f, _roll);

            if (TailMaterial != null)
                TailMaterial.color = braking ? new Color(1f, 0.08f, 0.05f) : new Color(0.3f, 0.01f, 0.01f);
        }
    }
}
