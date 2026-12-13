using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace DrivingClass
{
    /// <summary>結算頁:總分、合格/不合格、各關扣分明細。</summary>
    public class ResultController : MonoBehaviour
    {
        void Awake()
        {
            GameSession.EnsureValid();
            GameSession.Finish();   // 從別處進入時確保已存檔(可重複呼叫)

            var canvas = UIKit.CreateCanvas("ResultCanvas");
            var root = canvas.transform;
            var bg = UIKit.Panel(root, "Background", Theme.Bg, false);
            UIKit.Stretch(bg.rectTransform);
            bg.raycastTarget = false;

            bool hasResults = GameSession.Results.Count > 0;
            bool passed = hasResults && GameSession.Passed;
            bool aborted = hasResults && GameSession.Mode == PlayMode.Exam &&
                           !GameSession.RouteCompleted && GameSession.Score < GameSession.PassScore;
            int completed = 0;
            foreach (var r in GameSession.Results) if (r.Completed) completed++;

            // 標題
            var title = UIKit.Label(root, "測驗結果", 56, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Place(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(100, -50), new Vector2(800, 80));
            var sub = UIKit.Label(root, GameSession.ModeName(GameSession.Mode) + "  ・  " + GameSession.OptionSummary(),
                28, Theme.Dim, TextAnchor.MiddleRight);
            UIKit.Place(sub.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-100, -50), new Vector2(900, 80));

            var body = UIKit.HBox(root, "Body", 28, 0, TextAnchor.UpperLeft, true, true);
            UIKit.Stretch(UIKit.RT(body), 100, 170, 100, 150);

            // 左:總分
            var score = UIKit.Panel(body.transform, "Score", Theme.Panel);
            UIKit.Size(score.gameObject, 560);
            UIKit.MakeV(score.rectTransform, 10, 32, TextAnchor.MiddleCenter);

            Color verdictColor = passed ? Theme.Green : Theme.Red;
            var cap = UIKit.Label(score.transform, GameSession.IsSeries ? "最終分數" : "本關分數", 30, Theme.Dim, TextAnchor.MiddleCenter);
            UIKit.Size(cap.gameObject, -1, 44);
            var big = UIKit.Label(score.transform, hasResults ? GameSession.Score.ToString() : "--", 200, verdictColor,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Size(big.gameObject, -1, 250);
            var verdict = UIKit.Label(score.transform, !hasResults ? "尚無成績" : (passed ? "合格" : "不合格"), 72, verdictColor,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Size(verdict.gameObject, -1, 110);

            string detail = "累計扣分 " + GameSession.TotalDeducted + " 分  ・  及格 " + GameSession.PassScore + " 分";
            if (GameSession.IsSeries)
                detail += "\n已完成 " + completed + " / " + GameSession.Queue.Count + " 關";
            if (aborted) detail += "・考試中止";
            var d = UIKit.Label(score.transform, detail, 26, Theme.Dim, TextAnchor.MiddleCenter);
            UIKit.Size(d.gameObject, -1, 90);

            // 右:各關明細
            var list = UIKit.Panel(body.transform, "Detail", Theme.Panel);
            UIKit.Size(list.gameObject, -1, -1, 1, 1);
            UIKit.MakeV(list.rectTransform, 12, 28);
            var lt = UIKit.Label(list.transform, "各關明細", 32, Theme.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(lt.gameObject, -1, 48);
            var sr = UIKit.VScroll(list.transform, "DetailScroll", 14);
            UIKit.Size(sr.gameObject, -1, -1, 1, 1);

            if (!hasResults)
            {
                UIKit.Label(sr.content, "這次沒有完成任何關卡。", 28, Theme.Dim, TextAnchor.UpperLeft);
            }
            foreach (var r in GameSession.Results) AddStageRow(sr.content, r);

            // 底部按鈕
            var btns = UIKit.HBox(root, "Buttons", 24, 0, TextAnchor.MiddleRight, false);
            UIKit.Place(UIKit.RT(btns), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-100, 40), new Vector2(900, 90));
            UIKit.Btn(btns.transform, "返回主選單", Theme.PanelAlt, () => SceneLoader.Load(SceneBootstrap.MainMenuScene), 32, 340, 84);
            string again = GameSession.Mode == PlayMode.Exam ? "重新考試" : "再練一次";
            UIKit.Btn(btns.transform, again, Theme.Accent, () =>
            {
                GameSession.Restart();
                SceneLoader.Load(PracticeMaps.SceneForSession());
            }, 32, 340, 84);
        }

        static void AddStageRow(Transform parent, StageResult r)
        {
            var box = UIKit.Panel(parent, "Row_" + r.Stage.Id, Theme.PanelAlt);
            UIKit.MakeV(box.rectTransform, 6, 18);

            int deducted = r.Deducted;
            string status = r.Score + " 分" + (!r.Completed ? "・未完成" : "");
            Color statusColor = !r.Completed ? Theme.Red : (deducted == 0 ? Theme.Green : Theme.Accent);

            var head = UIKit.HBox(box.transform, "Head", 12, 0, TextAnchor.MiddleLeft);
            UIKit.Size(head.gameObject, -1, 46);
            var name = UIKit.Label(head.transform, r.Stage.Name, 32, Theme.Fg, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(name.gameObject, -1, 46, 1);
            var st = UIKit.Label(head.transform, status, 32, statusColor, TextAnchor.MiddleRight, FontStyle.Bold);
            UIKit.Size(st.gameObject, 235, 46, 0);

            if (r.Items.Count > 0)
            {
                var sb = new StringBuilder();
                foreach (var item in r.Items)
                    sb.Append("-").Append(item.Points).Append("  ").Append(item.Text).Append('\n');
                var text = UIKit.Label(box.transform, sb.ToString().TrimEnd(), 24, Theme.Dim, TextAnchor.UpperLeft);
            }
        }
    }
}
