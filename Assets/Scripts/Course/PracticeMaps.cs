using UnityEngine;

namespace DrivingClass
{
    /// <summary>單一關卡 ↔ 獨立練習地圖場景(DrivingClassPractice 套件產生的 02~08 場景)。</summary>
    public static class PracticeMaps
    {
        // { 關卡 Id, 場景名稱 }  起終點、換檔穩定、直角轉彎、曲巷調頭沒有獨立地圖,單關練習時改用考場
        static readonly string[][] Table =
        {
            new[] { "slope",    "02_Ramp" },
            new[] { "curve",    "03_SCurve" },
            new[] { "reverse",  "04_ReverseParking" },
            new[] { "parallel", "05_ParallelParking" },
            new[] { "railway",  "06_Railway" },
            new[] { "zebra",    "07_Pedestrian" },
            new[] { "junction", "08_Intersection" },
        };

        public static string SceneFor(string stageId)
        {
            foreach (var row in Table) if (row[0] == stageId) return row[1];
            return null;
        }

        /// <summary>場景名稱對應的關卡 Id;不是練習地圖則回傳 null。</summary>
        public static string StageFor(string sceneName)
        {
            foreach (var row in Table) if (row[1] == sceneName) return row[0];
            return null;
        }

        /// <summary>專案是否有放入完整考場(ExamCourse)。</summary>
        public static bool HasExamCourse
        {
            get { return Application.CanStreamedLevelBeLoaded(SceneBootstrap.CourseScene); }
        }

        /// <summary>這一關目前能不能玩:有考場,或有自己的練習地圖。</summary>
        public static bool IsAvailable(StageDef stage)
        {
            return (HasExamCourse && stage.Id != "uturn") || SceneFor(stage.Id) != null;
        }

        /// <summary>
        /// 目前這場遊玩(的目前關卡)該載入哪個場景:
        /// 單一關卡優先用獨立練習地圖;綜合/考試優先用考場,沒有考場時逐關載入練習地圖。
        /// </summary>
        public static string SceneForSession()
        {
            if (GameSession.Queue == null || GameSession.Index >= GameSession.Queue.Count)
                return SceneBootstrap.CourseScene;
            if (GameSession.IsSeries && HasExamCourse) return SceneBootstrap.CourseScene;
            string s = SceneFor(GameSession.CurrentStage.Id);
            if (s != null && (!HasExamCourse || Application.CanStreamedLevelBeLoaded(s))) return s;
            return SceneBootstrap.CourseScene;
        }
    }
}
