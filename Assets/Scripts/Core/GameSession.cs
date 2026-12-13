using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>單一關卡在本次遊玩中的結果。</summary>
    public class StageResult
    {
        public StageDef Stage;
        public readonly List<DeductionItem> Items = new List<DeductionItem>();
        public bool Completed;
        public int Score { get { return Mathf.Max(0, GameSession.StartScore - Deducted); } }

        public int Deducted
        {
            get
            {
                int sum = 0;
                foreach (var i in Items) sum += i.Points;
                return sum;
            }
        }
    }

    /// <summary>
    /// 跨場景共用的遊玩狀態。真正的駕駛關卡只需要呼叫:
    ///   GameSession.ApplyDeduction(item)  — 發生違規時扣分
    ///   GameSession.CompleteStage()       — 完成本關
    /// 其餘(下一關、結算、存檔)由 CourseController / ResultController 處理。
    /// </summary>
    public static class GameSession
    {
        public const int StartScore = 100;
        public const int PassScore = 70;

        public static PlayMode Mode = PlayMode.SingleStage;
        public static Transmission Trans = Transmission.Automatic;
        public static LicenseClass Class = LicenseClass.Normal;
        public static bool Hints = true;
        public static float Volume = 1f;

        public static List<StageDef> Queue = new List<StageDef>();
        public static int Index;
        public static List<StageResult> Results = new List<StageResult>();
        public static StageResult Current;
        public static bool Finished;

        static bool _prefsLoaded;

        public static StageDef CurrentStage { get { return Queue[Index]; } }
        public static bool IsSeries { get { return Mode != PlayMode.SingleStage; } }
        public static bool ShowHints { get { return Hints && Mode != PlayMode.Exam; } }

        public static int TotalDeducted
        {
            get
            {
                int sum = 0;
                foreach (var r in Results) sum += r.Deducted;
                return sum;
            }
        }

        public static int Score { get { return Mathf.Max(0, StartScore - TotalDeducted); } }
        public static bool RouteCompleted
        {
            get
            {
                if (Queue.Count == 0 || Results.Count != Queue.Count) return false;
                foreach (var result in Results)
                    if (!result.Completed) return false;
                return true;
            }
        }

        public static bool Passed { get { return RouteCompleted && Score >= PassScore; } }

        // ---------- 偏好設定 ----------
        public static void LoadPrefs()
        {
            Trans = (Transmission)SaveData.GetInt("trans", 0);
            Class = (LicenseClass)SaveData.GetInt("class", 0);
            Hints = SaveData.GetInt("hints", 1) == 1;
            Volume = SaveData.GetInt("volume", 100) / 100f;
            AudioListener.volume = Volume;
            _prefsLoaded = true;
        }

        public static void SavePrefs()
        {
            SaveData.SetInt("trans", (int)Trans);
            SaveData.SetInt("class", (int)Class);
            SaveData.SetInt("hints", Hints ? 1 : 0);
            SaveData.SetInt("volume", Mathf.RoundToInt(Volume * 100f));
            SaveData.Flush();
            AudioListener.volume = Volume;
        }

        // ---------- 開始遊玩 ----------
        public static void StartSingle(StageDef stage)
        {
            Mode = PlayMode.SingleStage;
            Queue = new List<StageDef> { stage };
            Begin();
        }

        public static void StartSeries(PlayMode mode)
        {
            Mode = mode;
            Queue = RouteStages();
            Begin();
        }

        /// <summary>綜合練習 / 模擬考試的考驗路線。沒有考場時,只包含有練習地圖的關卡。</summary>
        public static List<StageDef> RouteStages()
        {
            var list = StageDatabase.GetStages(Trans, Class);
            list.RemoveAll(s => !PracticeMaps.IsAvailable(s));
            // 考驗順序;沒列到的關卡(直角轉彎、換檔穩定、曲巷調頭)排在最後
            string[] order = { "start_end", "slope", "junction", "railway", "zebra", "reverse", "curve", "parallel" };
            list = list.OrderBy(s => { int i = System.Array.IndexOf(order, s.Id); return i < 0 ? order.Length : i; }).ToList();
            return list;
        }

        public static void Restart()
        {
            if (Mode == PlayMode.SingleStage && Queue.Count > 0) StartSingle(Queue[0]);
            else StartSeries(Mode == PlayMode.SingleStage ? PlayMode.Comprehensive : Mode);
        }

        static void Begin()
        {
            Index = 0;
            Results = new List<StageResult>();
            Current = null;
            Finished = false;
        }

        /// <summary>直接從 Stage 場景按 Play 測試時,自動補上預設狀態。</summary>
        public static void EnsureValid()
        {
            if (!_prefsLoaded) LoadPrefs();
            if (Queue == null || Queue.Count == 0)
                StartSingle(RouteStages()[0]);
        }

        // ---------- 關卡進行中 ----------
        public static StageResult BeginStage()
        {
            if (Results.Count > Index)
            {
                Current = Results[Index];
                return Current;
            }
            Current = new StageResult { Stage = Queue[Index] };
            Results.Add(Current);
            return Current;
        }

        /// <summary>扣分。回傳 true 代表模擬考試因分數低於及格線而應立即中止。</summary>
        public static bool ApplyDeduction(DeductionItem item)
        {
            if (Current == null) BeginStage();
            Current.Items.Add(item);
            return Mode == PlayMode.Exam && Score < PassScore;
        }

        public static void UndoLast()
        {
            if (Current != null && Current.Items.Count > 0)
                Current.Items.RemoveAt(Current.Items.Count - 1);
        }

        /// <summary>完成本關。回傳 true 代表還有下一關。</summary>
        public static bool CompleteStage()
        {
            if (Current == null) BeginStage();
            Current.Completed = true;
            return Index + 1 < Queue.Count;
        }

        public static void NextStage()
        {
            Index++;
            Current = null;
        }

        /// <summary>結算並存檔(可重複呼叫,只會處理一次)。</summary>
        public static void Finish()
        {
            if (Finished) return;
            Finished = true;
            foreach (var r in Results)
                if (r.Completed)
                    SaveData.RecordStage(r.Stage.Id, r.Score);
            if (Mode == PlayMode.Exam && Results.Count > 0)
                SaveData.AddExam(Score, Passed);
            SaveData.Flush();
        }

        // ---------- 顯示用文字 ----------
        public static string OptionSummary()
        {
            return (Trans == Transmission.Automatic ? "自排" : "手排") + "  ・  "
                 + (Class == LicenseClass.Normal ? "普通小型車" : "職業小型車");
        }

        public static string ModeName(PlayMode m)
        {
            switch (m)
            {
                case PlayMode.SingleStage: return "單一關卡練習";
                case PlayMode.Comprehensive: return "綜合練習";
                default: return "模擬考試";
            }
        }
    }
}
