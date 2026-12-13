using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace DrivingClass
{
    public static class SaveData
    {
        const string Prefix = "dc_";
        const int MaxExamHistory = 10;

        public class ExamEntry
        {
            public string Time;
            public int Score;
            public bool Pass;
        }

        public static int GetInt(string key, int def) { return PlayerPrefs.GetInt(Prefix + key, def); }
        public static void SetInt(string key, int value) { PlayerPrefs.SetInt(Prefix + key, value); }
        public static void Flush() { PlayerPrefs.Save(); }

        public static int GetBest(string stageId) { return PlayerPrefs.GetInt(Prefix + "best_" + stageId, -1); }
        public static int GetTries(string stageId) { return PlayerPrefs.GetInt(Prefix + "tries_" + stageId, 0); }

        public static void RecordStage(string stageId, int score)
        {
            if (score > GetBest(stageId)) PlayerPrefs.SetInt(Prefix + "best_" + stageId, score);
            PlayerPrefs.SetInt(Prefix + "tries_" + stageId, GetTries(stageId) + 1);
        }

        public static List<ExamEntry> GetExams()
        {
            var list = new List<ExamEntry>();
            string raw = PlayerPrefs.GetString(Prefix + "exams", "");
            foreach (var part in raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split('|');
                int score;
                if (f.Length < 3 || !int.TryParse(f[1], out score)) continue;
                list.Add(new ExamEntry { Time = f[0], Score = score, Pass = f[2] == "1" });
            }
            return list;
        }

        public static void AddExam(int score, bool pass)
        {
            var list = GetExams();
            list.Insert(0, new ExamEntry
            {
                Time = DateTime.Now.ToString("yyyy/MM/dd HH:mm"),
                Score = score,
                Pass = pass
            });
            if (list.Count > MaxExamHistory) list.RemoveRange(MaxExamHistory, list.Count - MaxExamHistory);

            var sb = new StringBuilder();
            foreach (var e in list)
                sb.Append(e.Time).Append('|').Append(e.Score).Append('|').Append(e.Pass ? "1" : "0").Append(';');
            PlayerPrefs.SetString(Prefix + "exams", sb.ToString());
        }

        /// <summary>清除成績與考試紀錄(不影響偏好設定)。</summary>
        public static void ClearRecords()
        {
            foreach (var s in StageDatabase.All)
            {
                PlayerPrefs.DeleteKey(Prefix + "best_" + s.Id);
                PlayerPrefs.DeleteKey(Prefix + "tries_" + s.Id);
            }
            PlayerPrefs.DeleteKey(Prefix + "exams");
            PlayerPrefs.Save();
        }
    }
}
