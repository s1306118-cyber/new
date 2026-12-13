using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace DrivingClass.EditorTools
{
    /// <summary>
    /// 編輯器小工具:
    ///  1. 場景有增減時自動整理 Build Settings(MainMenu → ExamCourse → Result → 七張練習地圖)
    ///  2. Tools → 台灣場考:同步 Build Settings / 開啟主選單場景 / 從主選單開始 Play
    /// 這支腳本不會修改任何材質或模型設定。
    /// </summary>
    public class CourseBuildSettings : AssetPostprocessor
    {
        static readonly string[] Core = { "MainMenu", "ExamCourse", "Result" };
        static bool _pending;

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            bool sceneChanged = imported.Concat(deleted).Concat(moved).Any(p => p.EndsWith(".unity"));
            if (!sceneChanged || _pending) return;
            _pending = true;
            EditorApplication.delayCall += () => { _pending = false; Sync(false); };
        }

        static bool IsPracticeScene(string path)
        {
            return Regex.IsMatch(Path.GetFileNameWithoutExtension(path), @"^\d\d_");
        }

        [MenuItem("Tools/台灣場考/同步 Build Settings")]
        static void SyncFromMenu() { Sync(true); }

        public static void Sync(bool log)
        {
            var all = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).ToList();

            var ordered = new List<string>();
            foreach (var name in Core)
            {
                var p = all.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x) == name);
                if (p != null) ordered.Add(p);
            }
            foreach (var p in all.Where(IsPracticeScene).OrderBy(x => Path.GetFileName(x)))
                if (!ordered.Contains(p)) ordered.Add(p);

            // 保留原本清單裡其他仍存在的場景
            foreach (var s in EditorBuildSettings.scenes)
                if (!ordered.Contains(s.path) && all.Contains(s.path)) ordered.Add(s.path);

            var current = EditorBuildSettings.scenes.Select(s => s.path).ToArray();
            if (!current.SequenceEqual(ordered))
                EditorBuildSettings.scenes = ordered.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();

            if (log) UnityEngine.Debug.Log("Build Settings 場景:\n" + string.Join("\n", ordered));
        }

        static string FindMainMenu()
        {
            return AssetDatabase.FindAssets("MainMenu t:Scene", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "MainMenu");
        }

        [MenuItem("Tools/台灣場考/開啟主選單場景")]
        static void OpenMainMenu()
        {
            var path = FindMainMenu();
            if (path == null) { UnityEngine.Debug.LogError("找不到 MainMenu 場景"); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(path);
        }

        [MenuItem("Tools/台灣場考/從主選單開始 Play")]
        static void PlayFromMenu()
        {
            var path = FindMainMenu();
            if (path == null) { UnityEngine.Debug.LogError("找不到 MainMenu 場景"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            EditorApplication.playModeStateChanged += ClearStartScene;
            EditorApplication.isPlaying = true;
        }

        static void ClearStartScene(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;
            EditorSceneManager.playModeStartScene = null;
            EditorApplication.playModeStateChanged -= ClearStartScene;
        }
    }
}
