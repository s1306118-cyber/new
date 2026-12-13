using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DrivingClass
{
    /// <summary>用程式碼建立 uGUI 的小工具,讓場景檔保持乾淨(場景只需要相機)。</summary>
    public static class UIKit
    {
        // ------------------------------------------------------------------ 字型
        static Font _font;

        /// <summary>
        /// 優先使用 Resources/UIFont(可自行放入 Noto Sans TC 等字型檔,打包時最穩);
        /// 找不到時改用作業系統內建的繁中字型。
        /// </summary>
        public static Font UIFont
        {
            get
            {
                if (_font != null) return _font;
                _font = Resources.Load<Font>("UIFont");
                if (_font == null)
                {
                    _font = Font.CreateDynamicFontFromOSFont(new[]
                    {
                        "Microsoft JhengHei UI", "Microsoft JhengHei", "PingFang TC", "Heiti TC",
                        "Noto Sans CJK TC", "Noto Sans TC", "Noto Sans CJK JP",
                        "Droid Sans Fallback", "Arial Unicode MS", "Arial"
                    }, 32);
                }
                return _font;
            }
        }

        // ------------------------------------------------------------------ 圓角 / 圓形 Sprite
        static Sprite _round, _circle;
        public static Sprite RoundSprite { get { if (_round == null) _round = MakeSprite(64, 22, true); return _round; } }
        public static Sprite CircleSprite { get { if (_circle == null) _circle = MakeSprite(64, 32, false); return _circle; } }

        static Sprite MakeSprite(int size, int radius, bool sliced)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;
                    float cx = Mathf.Clamp(fx, radius, size - radius);
                    float cy = Mathf.Clamp(fy, radius, size - radius);
                    float d = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - cy) * (fy - cy));
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            Vector4 border = sliced ? new Vector4(radius, radius, radius, radius) : Vector4.zero;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, border);
        }

        // ------------------------------------------------------------------ Canvas / EventSystem
        public static Canvas CreateCanvas(string name, int sortingOrder = 0)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        // ------------------------------------------------------------------ RectTransform 工具
        public static RectTransform RT(Component c) { return (RectTransform)c.transform; }

        public static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        public static void Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        /// <summary>設定錨點範圍與內縮邊距(左、下、右、上)。</summary>
        public static void SetAnchors(RectTransform rt, float xMin, float yMin, float xMax, float yMax,
            float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var go = t.GetChild(i).gameObject;
                go.SetActive(false);               // 先停用,讓 Layout 立刻忽略
                UnityEngine.Object.Destroy(go);
            }
        }

        // ------------------------------------------------------------------ 基本元件
        public static Image Panel(Transform parent, string name, Color color, bool rounded = true)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (rounded)
            {
                img.sprite = RoundSprite;
                img.type = Image.Type.Sliced;
            }
            return img;
        }

        public static Image Circle(Transform parent, string name, Color color, float diameter)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = CircleSprite;
            img.color = color;
            img.raycastTarget = false;
            rt.sizeDelta = new Vector2(diameter, diameter);
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = NewRect("Text", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = UIFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            return t;
        }

        // ------------------------------------------------------------------ Layout 工具
        public static LayoutElement Size(GameObject go, float w = -1, float h = -1, float flexW = -1, float flexH = -1)
        {
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            if (w >= 0) le.preferredWidth = w;
            if (h >= 0) le.preferredHeight = h;
            if (flexW >= 0) le.flexibleWidth = flexW;
            if (flexH >= 0) le.flexibleHeight = flexH;
            return le;
        }

        public static VerticalLayoutGroup MakeV(RectTransform rt, float spacing = 0, int padding = 0,
            TextAnchor align = TextAnchor.UpperLeft, bool expandW = true, bool expandH = false)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(padding, padding, padding, padding);
            v.childAlignment = align;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = expandW;
            v.childForceExpandHeight = expandH;
            return v;
        }

        public static HorizontalLayoutGroup MakeH(RectTransform rt, float spacing = 0, int padding = 0,
            TextAnchor align = TextAnchor.UpperLeft, bool expandW = true, bool expandH = false)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(padding, padding, padding, padding);
            h.childAlignment = align;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = expandW;
            h.childForceExpandHeight = expandH;
            return h;
        }

        public static VerticalLayoutGroup VBox(Transform parent, string name, float spacing = 0, int padding = 0,
            TextAnchor align = TextAnchor.UpperLeft, bool expandW = true, bool expandH = false)
        {
            return MakeV(NewRect(name, parent), spacing, padding, align, expandW, expandH);
        }

        public static HorizontalLayoutGroup HBox(Transform parent, string name, float spacing = 0, int padding = 0,
            TextAnchor align = TextAnchor.UpperLeft, bool expandW = true, bool expandH = false)
        {
            return MakeH(NewRect(name, parent), spacing, padding, align, expandW, expandH);
        }

        // ------------------------------------------------------------------ 按鈕
        public static void StyleButton(Button btn)
        {
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(0.86f, 0.92f, 1f, 1f);
            cb.pressedColor = new Color(0.68f, 0.68f, 0.68f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            cb.fadeDuration = 0.08f;
            btn.colors = cb;
            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
        }

        static Color TextOn(Color bg)
        {
            float lum = bg.r * 0.299f + bg.g * 0.587f + bg.b * 0.114f;
            return lum > 0.55f ? Theme.Dark : Theme.Fg;
        }

        public static Button Btn(Transform parent, string label, Color bg, Action onClick,
            int fontSize = 30, float w = -1, float h = -1)
        {
            var img = Panel(parent, "Button_" + label, bg);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            StyleButton(btn);
            var t = Label(img.transform, label, fontSize, TextOn(bg), TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(t.rectTransform, 10, 4, 10, 4);
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            Size(img.gameObject, w, h);
            return btn;
        }

        /// <summary>主選單用的大按鈕:左側色條 + 標題 + 說明。</summary>
        public static Button BigButton(Transform parent, string title, string sub, Color accent, Action onClick, float h)
        {
            var img = Panel(parent, "Big_" + title, Theme.Panel);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            StyleButton(btn);
            btn.onClick.AddListener(() => onClick());
            Size(img.gameObject, -1, h);

            var bar = Panel(img.transform, "Accent", accent);
            bar.raycastTarget = false;
            bar.rectTransform.anchorMin = new Vector2(0, 0);
            bar.rectTransform.anchorMax = new Vector2(0, 1);
            bar.rectTransform.offsetMin = new Vector2(18, 20);
            bar.rectTransform.offsetMax = new Vector2(30, -20);

            var t = Label(img.transform, title, 42, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetAnchors(t.rectTransform, 0, 0.45f, 1, 1, 58, 0, 70, 14);
            var s = Label(img.transform, sub, 24, Theme.Dim, TextAnchor.MiddleLeft);
            SetAnchors(s.rectTransform, 0, 0, 1, 0.45f, 58, 14, 70, 0);
            var arrow = Label(img.transform, "›", 64, accent, TextAnchor.MiddleRight, FontStyle.Bold);
            SetAnchors(arrow.rectTransform, 0.7f, 0, 1, 1, 0, 0, 28, 0);
            return btn;
        }

        /// <summary>分段選項列(例如:傳動方式 [自排][手排]),選中者以主色顯示。</summary>
        public static void OptionRow(Transform parent, string title, string[] options, int current, Action<int> onChange)
        {
            var row = HBox(parent, "Option_" + title, 16, 0, TextAnchor.MiddleLeft, false);
            Size(row.gameObject, -1, 72);
            var lbl = Label(row.transform, title, 30, Theme.Dim);
            Size(lbl.gameObject, 220, 72);

            var buttons = new List<Button>();
            for (int i = 0; i < options.Length; i++)
                buttons.Add(Btn(row.transform, options[i], Theme.PanelAlt, null, 28, 230, 66));

            Action<int> paint = sel =>
            {
                for (int k = 0; k < buttons.Count; k++)
                {
                    var bg = k == sel ? Theme.Accent : Theme.PanelAlt;
                    buttons[k].GetComponent<Image>().color = bg;
                    buttons[k].GetComponentInChildren<Text>().color = TextOn(bg);
                }
            };
            for (int i = 0; i < buttons.Count; i++)
            {
                int idx = i;
                buttons[i].onClick.AddListener(() =>
                {
                    paint(idx);
                    if (onChange != null) onChange(idx);
                });
            }
            paint(current);
        }

        // ------------------------------------------------------------------ 捲動區
        /// <summary>垂直捲動清單;子物件請加到 sr.content,內容會自動撐高。</summary>
        public static ScrollRect VScroll(Transform parent, string name, float spacing = 10, int padding = 0)
        {
            var rt = NewRect(name, parent);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = Color.clear;                       // 讓整塊區域可以拖曳捲動
            var sr = rt.gameObject.AddComponent<ScrollRect>();

            var vp = NewRect("Viewport", rt);
            Stretch(vp);
            vp.gameObject.AddComponent<RectMask2D>();

            var content = NewRect("Content", vp);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            MakeV(content, spacing, padding);
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr.viewport = vp;
            sr.content = content;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 40f;
            return sr;
        }

        // ------------------------------------------------------------------ 表格列
        public static HorizontalLayoutGroup Row(Transform parent, string[] cells, float[] widths, Color[] colors,
            int size = 28, FontStyle style = FontStyle.Normal)
        {
            var row = HBox(parent, "Row", 12, 0, TextAnchor.MiddleLeft);
            Size(row.gameObject, -1, 52);
            for (int i = 0; i < cells.Length; i++)
            {
                var l = Label(row.transform, cells[i], size, colors[i], TextAnchor.MiddleLeft, style);
                if (widths[i] >= 0) Size(l.gameObject, widths[i], -1, 0);
                else Size(l.gameObject, -1, -1, 1);
            }
            return row;
        }

        // ------------------------------------------------------------------ 標題列
        /// <summary>子頁面頂部標題列(返回鍵 + 標題 + 右側資訊)。</summary>
        public static Text Header(Transform parent, string title, Action onBack, out Text rightInfo)
        {
            var bar = Panel(parent, "Header", Theme.Panel, false);
            var rt = bar.rectTransform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, 120);
            rt.anchoredPosition = Vector2.zero;

            var back = Btn(bar.transform, "‹  返回", Theme.PanelAlt, onBack, 30);
            Place(RT(back), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, 0), new Vector2(210, 74));

            var t = Label(bar.transform, title, 50, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetAnchors(t.rectTransform, 0, 0, 1, 1, 300, 0, 700, 0);

            rightInfo = Label(bar.transform, "", 28, Theme.Dim, TextAnchor.MiddleRight);
            Place(rightInfo.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-60, 0), new Vector2(620, 80));
            return t;
        }

        // ------------------------------------------------------------------ 彈窗
        /// <summary>建立置中彈窗。backdrop 銷毀即關閉;回傳的 card 可自行加入 Layout 與內容。</summary>
        public static RectTransform Modal(Transform root, string name, float w, float h, out GameObject backdrop)
        {
            var bd = Panel(root, name, Theme.Overlay, false);
            Stretch(bd.rectTransform);
            backdrop = bd.gameObject;
            var card = Panel(bd.transform, "Card", Theme.Panel);
            Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            return card.rectTransform;
        }

        public static GameObject Confirm(Transform root, string message, string yesText, Action onYes)
        {
            GameObject bd;
            var card = Modal(root, "Confirm", 860, 400, out bd);
            MakeV(card, 28, 44, TextAnchor.MiddleCenter);
            var msg = Label(card, message, 34, Theme.Fg, TextAnchor.MiddleCenter);
            Size(msg.gameObject, -1, 160);
            var row = HBox(card, "Buttons", 24, 0, TextAnchor.MiddleCenter, false);
            Size(row.gameObject, -1, 84);
            Btn(row.transform, "取消", Theme.PanelAlt, () => UnityEngine.Object.Destroy(bd), 30, 280, 80);
            Btn(row.transform, yesText, Theme.Red, () =>
            {
                UnityEngine.Object.Destroy(bd);
                if (onYes != null) onYes();
            }, 30, 280, 80);
            return bd;
        }
    }
}
