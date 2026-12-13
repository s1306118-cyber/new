using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrivingClass
{
    /// <summary>
    /// 主選單:
    ///   主頁 → 單一關卡練習 / 綜合練習 / 模擬考試 / 設定 / 成績紀錄 / 離開
    /// 所有介面皆以程式碼建立(見 UIKit)。
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        const float DashSpacing = 260f;
        const float RoadHeight = 170f;

        Transform _root;
        GameObject _main, _single, _series, _settings, _records;
        GameObject[] _screens;
        GameObject _modal;

        // 動態內容容器
        RectTransform _gridContent, _seriesLeft, _seriesRoute, _settingsBody, _recordsLeft, _recordsRight;
        Text _singleInfo, _seriesTitle, _seriesInfo, _routeTitle;
        PlayMode _seriesMode = PlayMode.Comprehensive;

        // 主頁動畫
        RectTransform _dashes, _car;
        float _dashX;

        // ------------------------------------------------------------------ 建立
        void Awake()
        {
            GameSession.LoadPrefs();
            var canvas = UIKit.CreateCanvas("MenuCanvas");
            _root = canvas.transform;

            var bg = UIKit.Panel(_root, "Background", Theme.Bg, false);
            UIKit.Stretch(bg.rectTransform);
            bg.raycastTarget = false;

            BuildMain();
            BuildSingle();
            BuildSeries();
            BuildSettings();
            BuildRecords();

            _screens = new[] { _main, _single, _series, _settings, _records };
            Show(_main);
        }

        GameObject NewScreen(string name)
        {
            var rt = UIKit.NewRect(name, _root);
            UIKit.Stretch(rt);
            return rt.gameObject;
        }

        void Show(GameObject target)
        {
            CloseModal();
            foreach (var s in _screens) s.SetActive(s == target);
            if (target == _single) RefreshSingle();
            else if (target == _series) RefreshSeries();
            else if (target == _settings) RefreshSettings();
            else if (target == _records) RefreshRecords();
        }

        void CloseModal()
        {
            if (_modal != null) Destroy(_modal);
            _modal = null;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_modal != null) CloseModal();
                else if (_main != null && !_main.activeSelf) Show(_main);
            }

            // 主頁的馬路動畫
            if (_main != null && _main.activeInHierarchy && _dashes != null)
            {
                _dashX -= 420f * Time.deltaTime;
                if (_dashX <= -DashSpacing) _dashX += DashSpacing;
                _dashes.anchoredPosition = new Vector2(_dashX, 0f);
                _car.anchoredPosition = new Vector2(420f, 96f + Mathf.Sin(Time.time * 9f) * 1.6f);
            }
        }

        // ------------------------------------------------------------------ 主頁
        void BuildMain()
        {
            _main = NewScreen("Main");
            var t = _main.transform;
            BuildRoad(t);

            // 左側:標題
            var left = UIKit.VBox(t, "Title", 14, 0, TextAnchor.MiddleLeft);
            UIKit.Place(UIKit.RT(left), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(140, 80), new Vector2(900, 520));
            var tag = UIKit.Label(left.transform, "TAIWAN  DRIVING  TEST  SIMULATOR", 26, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(tag.gameObject, -1, 40);
            var title = UIKit.Label(left.transform, "汽車場考模擬", 124, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(title.gameObject, -1, 170);
            var sub = UIKit.Label(left.transform, "普通小型車  ・  場地駕駛考驗", 40, Theme.Dim, TextAnchor.MiddleLeft);
            UIKit.Size(sub.gameObject, -1, 60);
            var line = UIKit.Label(left.transform, "單關練習  →  綜合練習  →  模擬考試", 28, Theme.Blue, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(line.gameObject, -1, 60);

            // 右側:主要按鈕
            var right = UIKit.VBox(t, "Menu", 22, 0, TextAnchor.MiddleCenter);
            UIKit.Place(UIKit.RT(right), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-140, 80), new Vector2(680, 720));
            UIKit.BigButton(right.transform, "單一關卡練習", "針對單一場考項目反覆練習", Theme.Blue,
                () => Show(_single), 150);
            UIKit.BigButton(right.transform, "綜合練習", "依考試路線完整演練・顯示提示", Theme.Green,
                () => OpenSeries(PlayMode.Comprehensive), 150);
            UIKit.BigButton(right.transform, "模擬考試", "100 分起扣・70 分及格・不提示", Theme.Accent,
                () => OpenSeries(PlayMode.Exam), 150);

            var row = UIKit.HBox(right.transform, "Small", 16, 0, TextAnchor.MiddleCenter);
            UIKit.Size(row.gameObject, -1, 84);
            UIKit.Btn(row.transform, "設定", Theme.PanelAlt, () => Show(_settings), 30, -1, 84);
            UIKit.Btn(row.transform, "成績紀錄", Theme.PanelAlt, () => Show(_records), 30, -1, 84);
            UIKit.Btn(row.transform, "離開", Theme.PanelAlt, Quit, 30, -1, 84);

            var note = UIKit.Label(t, "※ 扣分項目依公路局公告整理,標示 * 者為示意數值;實際考驗請以監理單位最新公告為準。",
                22, Theme.Dim, TextAnchor.MiddleLeft);
            UIKit.Place(note.rectTransform, new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(140, RoadHeight + 24), new Vector2(1640, 40));
        }

        void BuildRoad(Transform parent)
        {
            var strip = UIKit.Panel(parent, "Road", Theme.Road, false);
            strip.raycastTarget = false;
            var srt = strip.rectTransform;
            srt.anchorMin = new Vector2(0, 0);
            srt.anchorMax = new Vector2(1, 0);
            srt.pivot = new Vector2(0.5f, 0);
            srt.sizeDelta = new Vector2(0, RoadHeight);
            srt.anchoredPosition = Vector2.zero;
            strip.gameObject.AddComponent<RectMask2D>();

            var edge = UIKit.Panel(strip.transform, "Edge", Theme.Hex("#2B3342"), false);
            edge.raycastTarget = false;
            edge.rectTransform.anchorMin = new Vector2(0, 1);
            edge.rectTransform.anchorMax = new Vector2(1, 1);
            edge.rectTransform.pivot = new Vector2(0.5f, 1);
            edge.rectTransform.sizeDelta = new Vector2(0, 6);
            edge.rectTransform.anchoredPosition = Vector2.zero;

            // 中線虛線
            _dashes = UIKit.NewRect("Dashes", strip.transform);
            UIKit.Place(_dashes, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero,
                new Vector2(DashSpacing * 14f, 12f));
            for (int i = 0; i < 14; i++)
            {
                var d = UIKit.Panel(_dashes, "Dash", Theme.Accent, false);
                d.raycastTarget = false;
                UIKit.Place(d.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                    new Vector2(i * DashSpacing, 0), new Vector2(130, 10));
            }

            // 小車
            _car = UIKit.NewRect("Car", strip.transform);
            UIKit.Place(_car, new Vector2(0, 0), new Vector2(0, 0), new Vector2(420, 96), new Vector2(240, 70));
            var body = UIKit.Panel(_car, "Body", Theme.Blue);
            body.raycastTarget = false;
            UIKit.Place(body.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 14), new Vector2(240, 34));
            var cab = UIKit.Panel(_car, "Cabin", Theme.Hex("#7CC4EA"));
            cab.raycastTarget = false;
            UIKit.Place(cab.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(50, 44), new Vector2(134, 28));
            var win = UIKit.Panel(cab.transform, "Window", Theme.Hex("#15202E"));
            win.raycastTarget = false;
            UIKit.Stretch(win.rectTransform, 10, 5, 10, 5);
            var light = UIKit.Panel(_car, "Light", Theme.Accent, false);
            light.raycastTarget = false;
            UIKit.Place(light.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(226, 32), new Vector2(14, 10));
            foreach (float wx in new[] { 24f, 172f })
            {
                var wheel = UIKit.Circle(_car, "Wheel", Theme.Hex("#0A0E14"), 44);
                UIKit.Place(wheel.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(wx, 0), new Vector2(44, 44));
                var hub = UIKit.Circle(wheel.transform, "Hub", Theme.Dim, 18);
                UIKit.Place(hub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 18));
            }
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ 單一關卡
        void BuildSingle()
        {
            _single = NewScreen("Single");
            UIKit.Header(_single.transform, "單一關卡練習", () => Show(_main), out _singleInfo);

            var sr = UIKit.VScroll(_single.transform, "Scroll");
            UIKit.Stretch(UIKit.RT(sr), 100, 50, 100, 160);
            _gridContent = sr.content;

            // 內容改用格狀排列(取代預設的垂直排列)
            DestroyImmediate(_gridContent.GetComponent<VerticalLayoutGroup>());  // LayoutGroup 不可重複,需立即移除
            var grid = _gridContent.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(540, 230);
            grid.spacing = new Vector2(28, 28);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.padding = new RectOffset(0, 0, 10, 24);
        }

        void RefreshSingle()
        {
            _singleInfo.text = GameSession.OptionSummary();
            UIKit.Clear(_gridContent);
            var stages = StageDatabase.GetStages(GameSession.Trans, GameSession.Class);
            // 只從單一關卡練習隱藏;綜合練習與模擬考試不受影響
            stages.RemoveAll(x => x.Id == "start_end" || x.Id == "zebra" || x.Id == "junction");
            for (int i = 0; i < stages.Count; i++) BuildStageCard(_gridContent, stages[i], i + 1);
        }

        void BuildStageCard(Transform parent, StageDef s, int number)
        {
            var img = UIKit.Panel(parent, "Card_" + s.Id, Theme.Panel);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            UIKit.StyleButton(btn);
            btn.onClick.AddListener(() => ShowStageDetail(s));

            var badge = UIKit.Circle(img.transform, "Badge", Theme.Blue, 64);
            UIKit.Place(badge.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -24), new Vector2(64, 64));
            var num = UIKit.Label(badge.transform, number.ToString(), 32, Theme.Dark, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Stretch(num.rectTransform);

            var name = UIKit.Label(img.transform, s.Name, 38, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.SetAnchors(name.rectTransform, 0, 0.55f, 1, 1, 104, 0, 20, 18);
            var sub = UIKit.Label(img.transform, s.Subtitle, 24, Theme.Dim, TextAnchor.MiddleLeft);
            UIKit.SetAnchors(sub.rectTransform, 0, 0.30f, 1, 0.55f, 104, 0, 20, 0);

            if (!PracticeMaps.IsAvailable(s))
            {
                string message = PracticeMaps.HasExamCourse ? "V8 考場未設置此關" : "需要先建立完整考場";
                var none = UIKit.Label(img.transform, message, 24, Theme.Dim, TextAnchor.MiddleLeft);
                UIKit.SetAnchors(none.rectTransform, 0, 0, 1, 0.30f, 28, 8, 20, 0);
                btn.interactable = false;
                return;
            }

            int best = SaveData.GetBest(s.Id);
            string rec = best < 0 ? "尚未練習" : "最佳 " + best + " 分  ・  已練習 " + SaveData.GetTries(s.Id) + " 次";
            Color recColor = best < 0 ? Theme.Dim : (best >= GameSession.PassScore ? Theme.Green : Theme.Accent);
            var recLabel = UIKit.Label(img.transform, rec, 24, recColor, TextAnchor.MiddleLeft);
            UIKit.SetAnchors(recLabel.rectTransform, 0, 0, 1, 0.30f, 28, 8, 20, 0);

            if (s.ProfessionalOnly || s.ManualOnly)
            {
                var tag = UIKit.Label(img.transform, s.ProfessionalOnly ? "職業班" : "手排", 22, Theme.Accent,
                    TextAnchor.MiddleRight, FontStyle.Bold);
                UIKit.Place(tag.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-22, -22), new Vector2(120, 36));
            }
        }

        // 關卡詳情彈窗
        void ShowStageDetail(StageDef s)
        {
            CloseModal();
            var card = UIKit.Modal(_root, "StageDetail", 1440, 880, out _modal);
            UIKit.MakeV(card, 16, 40);

            var title = UIKit.Label(card, s.Name + "  ・  " + s.Subtitle, 46, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(title.gameObject, -1, 70);
            var desc = UIKit.Label(card, s.Description, 26, Theme.Dim, TextAnchor.UpperLeft);
            UIKit.Size(desc.gameObject, -1, 80);

            var cols = UIKit.HBox(card.transform, "Cols", 24, 0, TextAnchor.UpperLeft, true, true);
            UIKit.Size(cols.gameObject, -1, -1, -1, 1);

            // 左欄:操作要領
            var tipsContent = Column(cols.transform, "操作要領");
            foreach (var tip in s.Tips)
            {
                UIKit.Label(tipsContent, "•  " + tip, 26, Theme.Fg, TextAnchor.UpperLeft);
            }

            // 右欄:扣分項目
            var dedContent = Column(cols.transform, "扣分項目");
            bool hasUnverified = false;
            foreach (var d in s.GetDeductions(GameSession.Trans, GameSession.Class))
            {
                var row = UIKit.HBox(dedContent, "Ded", 12, 0, TextAnchor.UpperLeft);
                var txt = UIKit.Label(row.transform, d.Text + (d.Verified ? "" : " *"), 26, Theme.Fg, TextAnchor.UpperLeft);
                UIKit.Size(txt.gameObject, -1, -1, 1);
                var pts = UIKit.Label(row.transform, "-" + d.Points, 28, d.IsFatal ? Theme.Red : Theme.Accent,
                    TextAnchor.UpperRight, FontStyle.Bold);
                UIKit.Size(pts.gameObject, 90, -1, 0);
                if (!d.Verified) hasUnverified = true;
            }
            if (hasUnverified)
                UIKit.Label(dedContent, "* 示意數值,尚未對照最新評分表", 22, Theme.Dim, TextAnchor.UpperLeft);

            var btns = UIKit.HBox(card.transform, "Buttons", 24, 0, TextAnchor.MiddleRight, false);
            UIKit.Size(btns.gameObject, -1, 84);
            UIKit.Btn(btns.transform, "返回", Theme.PanelAlt, CloseModal, 30, 240, 80);
            UIKit.Btn(btns.transform, "開始練習", Theme.Accent, () =>
            {
                GameSession.StartSingle(s);
                StartCourse();
            }, 32, 340, 80);
        }

        /// <summary>帶標題與捲動區的欄位,回傳可加入內容的容器。</summary>
        RectTransform Column(Transform parent, string title)
        {
            var p = UIKit.Panel(parent, "Col_" + title, Theme.PanelAlt);
            UIKit.Size(p.gameObject, -1, -1, 1, 1);
            UIKit.MakeV(p.rectTransform, 12, 24);
            var l = UIKit.Label(p.transform, title, 30, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(l.gameObject, -1, 44);
            var sr = UIKit.VScroll(p.transform, "Scroll", 12);
            UIKit.Size(sr.gameObject, -1, -1, 1, 1);
            return sr.content;
        }

        // ------------------------------------------------------------------ 綜合練習 / 模擬考試
        void OpenSeries(PlayMode mode)
        {
            _seriesMode = mode;
            Show(_series);
        }

        void BuildSeries()
        {
            _series = NewScreen("Series");
            _seriesTitle = UIKit.Header(_series.transform, "", () => Show(_main), out _seriesInfo);

            var body = UIKit.HBox(_series.transform, "Body", 28, 0, TextAnchor.UpperLeft, true, true);
            UIKit.Stretch(UIKit.RT(body), 100, 180, 100, 160);

            var left = UIKit.VBox(body.transform, "Left", 24, 0, TextAnchor.UpperLeft, true, false);
            UIKit.Size(left.gameObject, 700);
            _seriesLeft = UIKit.RT(left);

            var route = UIKit.Panel(body.transform, "Route", Theme.Panel);
            UIKit.Size(route.gameObject, -1, -1, 1, 1);
            UIKit.MakeV(route.rectTransform, 12, 28);
            _routeTitle = UIKit.Label(route.transform, "考驗路線", 32, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(_routeTitle.gameObject, -1, 48);
            var sr = UIKit.VScroll(route.transform, "RouteScroll", 10);
            UIKit.Size(sr.gameObject, -1, -1, 1, 1);
            _seriesRoute = sr.content;

            var start = UIKit.Btn(_series.transform, "開始", Theme.Accent, OnSeriesStart, 40);
            UIKit.Place(UIKit.RT(start), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-100, 50), new Vector2(560, 92));
        }

        void RefreshSeries()
        {
            bool exam = _seriesMode == PlayMode.Exam;
            _seriesTitle.text = exam ? "模擬考試" : "綜合練習";
            _seriesInfo.text = GameSession.OptionSummary();

            UIKit.Clear(_seriesLeft);

            // 規則卡
            var rules = UIKit.Panel(_seriesLeft, "Rules", Theme.Panel);
            UIKit.MakeV(rules.rectTransform, 12, 28);
            UIKit.Label(rules.transform, exam ? "考試規則" : "練習說明", 32, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            string[] lines = exam
                ? new[]
                {
                    "起始 100 分,累計扣分後 70 分(含)以上為合格",
                    "單項重大違規一次扣 32 分,即不合格並中止考試",
                    "考試中不顯示操作提示,依序完成所有關卡"
                }
                : new[]
                {
                    "依考試路線依序練習所有關卡",
                    "顯示操作提示與扣分項目,可於設定中關閉提示",
                    "扣分僅供參考,不會中途中止,結束後顯示各關明細"
                };
            foreach (var line in lines)
                UIKit.Label(rules.transform, "•  " + line, 26, Theme.Fg, TextAnchor.UpperLeft);

            // 選項卡
            var opt = UIKit.Panel(_seriesLeft, "Options", Theme.Panel);
            UIKit.MakeV(opt.rectTransform, 14, 28);
            UIKit.Label(opt.transform, "選項", 32, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.OptionRow(opt.transform, "傳動方式", new[] { "自排", "手排" }, (int)GameSession.Trans, i =>
            {
                GameSession.Trans = (Transmission)i;
                GameSession.SavePrefs();
                _seriesInfo.text = GameSession.OptionSummary();
                RefreshRoute();
            });
            UIKit.OptionRow(opt.transform, "駕照種類", new[] { "普通小型車", "職業小型車" }, (int)GameSession.Class, i =>
            {
                GameSession.Class = (LicenseClass)i;
                GameSession.SavePrefs();
                _seriesInfo.text = GameSession.OptionSummary();
                RefreshRoute();
            });

            RefreshRoute();
        }

        void RefreshRoute()
        {
            UIKit.Clear(_seriesRoute);
            var stages = GameSession.RouteStages();
            _routeTitle.text = "考驗路線(共 " + stages.Count + " 關)"
                + (PracticeMaps.HasExamCourse ? "・V8 完整考場" : "・僅含可用的練習地圖");
            for (int i = 0; i < stages.Count; i++)
            {
                var row = UIKit.HBox(_seriesRoute, "Stage", 18, 0, TextAnchor.MiddleLeft, false);
                UIKit.Size(row.gameObject, -1, 64);
                var badge = UIKit.Circle(row.transform, "Badge", _seriesMode == PlayMode.Exam ? Theme.Accent : Theme.Green, 48);
                UIKit.Size(badge.gameObject, 48, 48);
                var n = UIKit.Label(badge.transform, (i + 1).ToString(), 26, Theme.Dark, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIKit.Stretch(n.rectTransform);
                var name = UIKit.Label(row.transform, stages[i].Name, 32, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
                UIKit.Size(name.gameObject, 260, 64);
                var sub = UIKit.Label(row.transform, stages[i].Subtitle, 24, Theme.Dim, TextAnchor.MiddleLeft);
                UIKit.Size(sub.gameObject, -1, 64, 1);
            }
        }

        void OnSeriesStart()
        {
            GameSession.StartSeries(_seriesMode);
            StartCourse();
        }

        /// <summary>進入遊玩場景:單一關卡 → 獨立練習地圖(沒有就用考場);綜合練習/考試 → 考場。</summary>
        void StartCourse()
        {
            string target = PracticeMaps.SceneForSession();
            if (!Application.CanStreamedLevelBeLoaded(target))
            {
                ShowMessage(target == SceneBootstrap.CourseScene
                    ? "找不到完整考場「ExamCourse」。\n請停止 Play，執行考場建立工具。"
                    : "找不到場景「" + target + "」。\n請停止 Play,執行\nTools → Driving Class → 建立考場與練習場景");
                return;
            }
            SceneLoader.Load(target);
        }

        void ShowMessage(string msg)
        {
            CloseModal();
            var card = UIKit.Modal(_root, "Message", 940, 440, out _modal);
            UIKit.MakeV(card, 28, 44, TextAnchor.MiddleCenter);
            var t = UIKit.Label(card, msg, 30, Theme.Fg, TextAnchor.MiddleCenter);
            UIKit.Size(t.gameObject, -1, 200);
            var row = UIKit.HBox(card, "Buttons", 0, 0, TextAnchor.MiddleCenter, false);
            UIKit.Size(row.gameObject, -1, 84);
            UIKit.Btn(row.transform, "知道了", Theme.Accent, CloseModal, 32, 280, 80);
        }

        // ------------------------------------------------------------------ 設定
        void BuildSettings()
        {
            _settings = NewScreen("Settings");
            Text info;
            UIKit.Header(_settings.transform, "設定", () => Show(_main), out info);

            var card = UIKit.Panel(_settings.transform, "Card", Theme.Panel);
            UIKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0, -50), new Vector2(1240, 760));
            UIKit.MakeV(card.rectTransform, 20, 44);
            _settingsBody = card.rectTransform;
        }

        void RefreshSettings()
        {
            UIKit.Clear(_settingsBody);
            var t = _settingsBody;

            UIKit.OptionRow(t, "傳動方式", new[] { "自排", "手排" }, (int)GameSession.Trans, i =>
            {
                GameSession.Trans = (Transmission)i;
                GameSession.SavePrefs();
            });
            UIKit.OptionRow(t, "駕照種類", new[] { "普通小型車", "職業小型車" }, (int)GameSession.Class, i =>
            {
                GameSession.Class = (LicenseClass)i;
                GameSession.SavePrefs();
            });
            UIKit.OptionRow(t, "操作提示", new[] { "開", "關" }, GameSession.Hints ? 0 : 1, i =>
            {
                GameSession.Hints = i == 0;
                GameSession.SavePrefs();
            });

            float[] vols = { 0f, 0.35f, 0.7f, 1f };
            int volIdx = 3;
            for (int k = 0; k < vols.Length; k++)
                if (Mathf.Abs(GameSession.Volume - vols[k]) < 0.18f) { volIdx = k; break; }
            UIKit.OptionRow(t, "音量", new[] { "靜音", "低", "中", "高" }, volIdx, i =>
            {
                GameSession.Volume = vols[i];
                GameSession.SavePrefs();
            });

            var note = UIKit.Label(t, "• 自排車不考「換檔穩定」;職業小型車加考「曲巷調頭」。\n• 「操作提示」僅影響單一關卡與綜合練習,模擬考試一律不提示。",
                24, Theme.Dim, TextAnchor.UpperLeft);
            UIKit.Size(note.gameObject, -1, 100);

            var clearRow = UIKit.HBox(t, "ClearRow", 0, 0, TextAnchor.MiddleLeft, false);
            UIKit.Size(clearRow.gameObject, -1, 80);
            UIKit.Btn(clearRow.transform, "清除所有成績紀錄", Theme.DangerBg, () =>
                UIKit.Confirm(_root, "確定要清除所有關卡最佳成績與考試紀錄嗎?\n此動作無法復原。", "清除", () =>
                {
                    SaveData.ClearRecords();
                }), 28, 380, 76);
        }

        // ------------------------------------------------------------------ 成績紀錄
        void BuildRecords()
        {
            _records = NewScreen("Records");
            Text info;
            UIKit.Header(_records.transform, "成績紀錄", () => Show(_main), out info);

            var body = UIKit.HBox(_records.transform, "Body", 28, 0, TextAnchor.UpperLeft, true, true);
            UIKit.Stretch(UIKit.RT(body), 100, 60, 100, 160);

            _recordsLeft = RecordColumn(body.transform, "各關最佳成績");
            _recordsRight = RecordColumn(body.transform, "模擬考試紀錄(最近 10 次)");
        }

        RectTransform RecordColumn(Transform parent, string title)
        {
            var p = UIKit.Panel(parent, "Col_" + title, Theme.Panel);
            UIKit.Size(p.gameObject, -1, -1, 1, 1);
            UIKit.MakeV(p.rectTransform, 12, 28);
            var l = UIKit.Label(p.transform, title, 32, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(l.gameObject, -1, 48);
            var sr = UIKit.VScroll(p.transform, "Scroll", 6);
            UIKit.Size(sr.gameObject, -1, -1, 1, 1);
            return sr.content;
        }

        void RefreshRecords()
        {
            UIKit.Clear(_recordsLeft);
            UIKit.Clear(_recordsRight);

            UIKit.Row(_recordsLeft, new[] { "關卡", "最佳", "次數" }, new float[] { -1, 130, 110 },
                new[] { Theme.Dim, Theme.Dim, Theme.Dim }, 24);
            foreach (var s in StageDatabase.All)
            {
                int best = SaveData.GetBest(s.Id);
                Color c = best < 0 ? Theme.Dim : (best >= GameSession.PassScore ? Theme.Green : Theme.Accent);
                UIKit.Row(_recordsLeft,
                    new[] { s.Name, best < 0 ? "--" : best + " 分", SaveData.GetTries(s.Id).ToString() },
                    new float[] { -1, 130, 110 },
                    new[] { Theme.Fg, c, Theme.Dim }, 28);
            }

            var exams = SaveData.GetExams();
            if (exams.Count == 0)
            {
                var none = UIKit.Label(_recordsRight, "尚無考試紀錄,去挑戰一次模擬考試吧!", 28, Theme.Dim, TextAnchor.UpperLeft);
                UIKit.Size(none.gameObject, -1, 60);
                return;
            }
            UIKit.Row(_recordsRight, new[] { "時間", "分數", "結果" }, new float[] { -1, 110, 140 },
                new[] { Theme.Dim, Theme.Dim, Theme.Dim }, 24);
            foreach (var e in exams)
            {
                UIKit.Row(_recordsRight,
                    new[] { e.Time, e.Score + " 分", e.Pass ? "合格" : "不合格" },
                    new float[] { -1, 110, 140 },
                    new[] { Theme.Fg, Theme.Fg, e.Pass ? Theme.Green : Theme.Red }, 28);
            }
        }
    }
}
