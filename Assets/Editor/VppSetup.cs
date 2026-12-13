using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DrivingClass.EditorTools
{
    /// <summary>
    /// Vehicle Physics Pro (Community Edition) 紅色車輛的匯入工具。
    /// 流程:Package Manager 匯入 VPP → 「自動挑選紅色車輛」→(可選)「移除 VPP 未使用資源」。
    /// 本工具不直接引用 VPP 的型別,所以沒匯入 VPP 時專案照樣能編譯、能玩(退回內建紅色簡易車)。
    /// </summary>
    public static class VppSetup
    {
        const string Target = "Assets/Resources/PlayerVehicle.prefab";
        const string Menu = "Tools/台灣場考/車輛/";

        // ------------------------------------------------------------------ 挑選
        static bool IsVppVehicle(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && mb.GetType().Name == "VPVehicleController") return true;
            return false;
        }

        static int RedScore(GameObject go)
        {
            int score = 0;
            if (go.name.IndexOf("red", StringComparison.OrdinalIgnoreCase) >= 0) score += 100;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    Color c;
                    if (m.HasProperty("_Color")) c = m.GetColor("_Color");
                    else if (m.HasProperty("_BaseColor")) c = m.GetColor("_BaseColor");
                    else continue;
                    if (m.name.IndexOf("red", StringComparison.OrdinalIgnoreCase) >= 0) score += 20;
                    if (c.r > 0.55f && c.g < 0.30f && c.b < 0.30f) score += 10;
                }
            }
            return score;
        }

        class Candidate { public string Path; public GameObject Go; public int Red; }

        static List<Candidate> FindVehicles()
        {
            var list = new List<Candidate>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path == Target) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null || !IsVppVehicle(go)) continue;
                list.Add(new Candidate { Path = path, Go = go, Red = RedScore(go) });
            }
            return list.OrderByDescending(c => c.Red).ThenBy(c => c.Path).ToList();
        }

        [MenuItem(Menu + "自動挑選 VPP 紅色車輛")]
        static void AutoPick()
        {
            var cars = FindVehicles();
            if (cars.Count == 0)
            {
                EditorUtility.DisplayDialog("找不到 VPP 車輛",
                    "專案裡沒有任何含 VPVehicleController 的 Prefab。\n\n" +
                    "請先在 Asset Store 把 Vehicle Physics Pro - Community Edition 加到「我的資產」,\n" +
                    "再從 Window → Package Manager → My Assets 匯入,等編譯完成後重新執行。", "確定");
                return;
            }
            var best = cars[0];
            if (best.Red <= 0)
            {
                string names = string.Join("\n", cars.Take(12).Select(c => "• " + c.Path));
                EditorUtility.DisplayDialog("沒有明顯的紅色車輛",
                    "找到 " + cars.Count + " 台 VPP 車輛,但看不出哪一台是紅色:\n\n" + names +
                    "\n\n請在 Project 視窗點選你要的那一台,再執行「使用選取的 Prefab 當玩家車輛」。", "確定");
                return;
            }
            Install(best.Path);
        }

        [MenuItem(Menu + "使用選取的 Prefab 當玩家車輛")]
        static void UseSelected()
        {
            string path = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : null;
            var go = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("請先選取車輛 Prefab", "請在 Project 視窗點選一個 VPP 車輛的 .prefab 檔。", "確定");
                return;
            }
            if (!IsVppVehicle(go) &&
                !EditorUtility.DisplayDialog("這不像 VPP 車輛", "選取的 Prefab 上沒有 VPVehicleController,仍要使用嗎?", "仍要使用", "取消"))
                return;
            Install(path);
        }

        static void Install(string srcPath)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Target) != null) AssetDatabase.DeleteAsset(Target);
            if (!AssetDatabase.CopyAsset(srcPath, Target))
            {
                Debug.LogError("[VPP] 無法複製 " + srcPath + " → " + Target);
                return;
            }

            var root = PrefabUtility.LoadPrefabContents(Target);
            try
            {
                if (root.GetComponent<VppCar>() == null) root.AddComponent<VppCar>();
                if (root.GetComponent<Rigidbody>() == null)
                    Debug.LogWarning("[VPP] 這個 Prefab 的根物件沒有 Rigidbody,請確認它是完整的 VPP 車輛。");
                root.name = "PlayerVehicle";
                PrefabUtility.SaveAsPrefabAsset(root, Target);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[VPP] 已把 " + srcPath + " 設為玩家車輛 → " + Target);
            EditorUtility.DisplayDialog("玩家車輛已設定",
                "來源:" + srcPath + "\n已複製為 " + Target + "\n\n" +
                "遊戲會自動使用它。車子陷進路面或離地太高時,選取該 Prefab 調整 VppCar 的 PlaceHeight。\n\n" +
                "接著可執行「移除 VPP 未使用資源」把其他車輛與示範場景清掉(建議先 commit 備份)。", "確定");
        }

        [MenuItem(Menu + "還原成內建紅色簡易車")]
        static void Revert()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Target) == null)
            {
                EditorUtility.DisplayDialog("沒有需要還原的東西", "目前沒有 " + Target + ",遊戲本來就在用內建簡易車。", "確定");
                return;
            }
            if (EditorUtility.DisplayDialog("還原成內建簡易車", "刪除 " + Target + " 後,遊戲改用內建紅色簡易車。\n(不會動到 VPP 資料夾)", "刪除", "取消"))
            {
                AssetDatabase.DeleteAsset(Target);
                AssetDatabase.Refresh();
            }
        }

        // ------------------------------------------------------------------ 清理
        // 只清「素材」(場景、模型、貼圖、材質、音效、動畫…);程式碼、Shader、Editor、Resources、Plugins 一律保留,
        // 因為 VPP 的程式彼此以程式碼互相引用,刪掉會造成編譯錯誤。
        static readonly string[] PrunableExt =
        {
            ".unity", ".prefab", ".mat", ".fbx", ".obj", ".blend", ".png", ".jpg", ".jpeg", ".tga", ".psd", ".tif", ".tiff",
            ".exr", ".hdr", ".wav", ".mp3", ".ogg", ".anim", ".controller", ".overridecontroller", ".physicmaterial",
            ".physicsmaterial", ".mixer", ".flare", ".cubemap", ".rendertexture"
        };
        static readonly string[] ProtectedFolders = { "/resources/", "/editor/", "/plugins/", "/shaders/", "/gizmos/", "/streamingassets/" };

        static List<string> FindVppRoots()
        {
            var roots = new List<string>();
            foreach (var pattern in new[] { "*Vehicle Physics Pro*", "*VehiclePhysics*" })
                foreach (var dir in Directory.GetDirectories("Assets", pattern, SearchOption.AllDirectories))
                    roots.Add(dir.Replace('\\', '/'));
            roots = roots.Distinct().OrderBy(r => r.Length).ToList();
            // 只保留最上層(避免子資料夾重複處理)
            return roots.Where(r => !roots.Any(o => o != r && r.StartsWith(o + "/"))).ToList();
        }

        [MenuItem(Menu + "移除 VPP 未使用資源 (只保留玩家車輛)")]
        static void Prune()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Target) == null)
            {
                EditorUtility.DisplayDialog("請先設定玩家車輛", "找不到 " + Target + "。請先執行「自動挑選 VPP 紅色車輛」。", "確定");
                return;
            }
            var roots = FindVppRoots();
            if (roots.Count == 0)
            {
                EditorUtility.DisplayDialog("找不到 VPP 資料夾", "Assets 底下沒有名稱含 Vehicle Physics Pro 的資料夾。", "確定");
                return;
            }

            var keep = new HashSet<string>(AssetDatabase.GetDependencies(Target, true));
            // 原始車輛 Prefab 也要留著(PlayerVehicle 可能是它的 Variant)
            var toDelete = new List<string>();
            foreach (var root in roots)
            {
                foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    string p = file.Replace('\\', '/');
                    if (p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    if (keep.Contains(p)) continue;
                    string lower = p.ToLowerInvariant();
                    if (ProtectedFolders.Any(f => lower.Contains(f))) continue;
                    if (!PrunableExt.Contains(Path.GetExtension(lower))) continue;
                    toDelete.Add(p);
                }
            }

            if (toDelete.Count == 0)
            {
                EditorUtility.DisplayDialog("沒有可移除的資源", "VPP 資料夾裡沒有玩家車輛用不到的素材。", "確定");
                return;
            }
            string sample = string.Join("\n", toDelete.Take(15));
            if (!EditorUtility.DisplayDialog("移除 VPP 未使用資源",
                    "將刪除 " + toDelete.Count + " 個玩家車輛用不到的素材(場景、模型、貼圖、材質、音效…)。\n" +
                    "程式碼、Shader、Editor、Resources 不會動。\n\n此操作無法復原,建議先 commit 或備份。\n\n前 15 筆:\n" + sample,
                    "刪除", "取消"))
                return;

            int n = 0;
            try
            {
                foreach (var p in toDelete)
                {
                    EditorUtility.DisplayProgressBar("移除 VPP 未使用資源", p, (float)n / toDelete.Count);
                    AssetDatabase.DeleteAsset(p);
                    n++;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            AssetDatabase.Refresh();
            Debug.Log("[VPP] 已移除 " + n + " 個未使用素材。");
        }
    }
}
