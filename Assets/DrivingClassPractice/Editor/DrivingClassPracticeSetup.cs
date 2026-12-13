using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DrivingClass.PracticeEditor
{
    public static class DrivingClassPracticeSetup
    {
        [Serializable] private sealed class Manifest
        {
            public MaterialSpec[] materials;
            public MapSpec[] models;
        }
        [Serializable] private sealed class MaterialSpec
        {
            public string name;
            public string textureSet;
            public float[] baseColorSrgb;
            public float metallic;
            public float roughness;
            public float normalScale;
            public float[] emissionLinear;
        }
        [Serializable] private sealed class MapSpec
        {
            public string id;
            public string title;
            public string modelPath;
            public int meshCount;
            public ObjectSpec[] objects;
            public MarkerSpec[] markers;
        }
        [Serializable] private sealed class ObjectSpec
        {
            public string objectName;
            public string[] materialNames;
            public string role;
        }
        [Serializable] private sealed class MarkerSpec
        {
            public string name;
            public string objectName;
            public string facingName;
        }

        private const string ExamScenePath = "Assets/Scenes/ExamCourse.unity";

        private static MapSpec LoadExam(string root)
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(root + "/ExamCourseManifest.json");
            return json == null ? null : JsonUtility.FromJson<MapSpec>(json.text);
        }

        private const string AutoBuildKey = "DrivingClass.PracticeAutoBuildTried";

        /// <summary>開啟專案時若缺少任一練習場景,自動建立(每次開啟編輯器只嘗試一次)。</summary>
        [InitializeOnLoadMethod]
        private static void AutoBuildOnLoad()
        {
            if (Application.isBatchMode || SessionState.GetBool(AutoBuildKey, false))
                return;
            EditorApplication.delayCall += TryAutoBuild;
        }

        private static void TryAutoBuild()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryAutoBuild;
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            SessionState.SetBool(AutoBuildKey, true);
            try
            {
                string root = FindRoot();
                TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(root + "/PracticeMapManifest.json");
                Manifest manifest = JsonUtility.FromJson<Manifest>(json.text);
                if (LoadExam(root) != null && !File.Exists(ExamScenePath))
                {
                    Build(false);
                    return;
                }
                foreach (MapSpec map in manifest.models)
                    if (!File.Exists(root + "/Scenes/" + map.id + ".unity"))
                    {
                        Build(false);
                        return;
                    }
                DrivingClass.EditorTools.CourseBuildSettings.Sync(false);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        [MenuItem("Tools/Driving Class/建立考場與練習場景")]
        private static void BuildPracticeScenes()
        {
            Build(true);
        }

        /// <summary>
        /// Unity 不允許在「未儲存的未命名場景」開著時以 Additive 方式新增場景,
        /// (新開專案時預設就是這個狀態),所以先切換到主選單場景。
        /// </summary>
        private static void LeaveUntitledScene()
        {
            bool untitled = false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (String.IsNullOrEmpty(SceneManager.GetSceneAt(i).path))
                    untitled = true;
            if (!untitled)
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new InvalidOperationException("已取消。請先儲存目前場景,再重新執行。");
            // 使用者可能剛剛把未命名場景存檔了
            if (SceneManager.sceneCount == 1 && !String.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                return;
            const string menuScene = "Assets/Scenes/MainMenu.unity";
            if (!File.Exists(menuScene))
                throw new InvalidOperationException("請先開啟任一已儲存的場景,再重新執行。");
            EditorSceneManager.OpenScene(menuScene, OpenSceneMode.Single);
        }

        private static void Build(bool showDialog)
        {
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("請先結束 Play Mode。");
                string root = FindRoot();
                TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(root + "/PracticeMapManifest.json");
                Manifest manifest = JsonUtility.FromJson<Manifest>(json.text);
                ValidatePackage(root, manifest);
                MapSpec exam = LoadExam(root);
                if (exam != null && !(AssetImporter.GetAtPath(root + "/" + exam.modelPath) is ModelImporter))
                    throw new InvalidOperationException("找不到完整考場模型：" + exam.modelPath);
                RenderPipelineAsset pipeline = QualitySettings.renderPipeline;
                if (pipeline == null)
                    pipeline = GraphicsSettings.renderPipelineAsset;
                bool useUrp = pipeline != null &&
                    pipeline.GetType().FullName.IndexOf("Universal", StringComparison.OrdinalIgnoreCase) >= 0;
                if (pipeline != null && !useUrp)
                    throw new InvalidOperationException("這份工具支援 Built-in 與 URP，目前管線是 " + pipeline.GetType().FullName);
                Shader shader = Shader.Find(useUrp ? "Universal Render Pipeline/Lit" : "Standard");
                if (shader == null || !shader.isSupported)
                    throw new InvalidOperationException("找不到可用的 Shader。");

                LeaveUntitledScene();
                EnsureFolder(root + "/Materials");
                EnsureFolder(root + "/Scenes");
                var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
                foreach (MaterialSpec spec in manifest.materials)
                {
                    EditorUtility.DisplayProgressBar("建立練習地圖", "材質 " + spec.name, .1f);
                    materials.Add(spec.name, BuildMaterial(root, root + "/Materials", spec, shader, useUrp));
                }
                AssetDatabase.SaveAssets();
                int created = 0;
                for (int index = 0; index < manifest.models.Length; index++)
                {
                    MapSpec map = manifest.models[index];
                    EditorUtility.DisplayProgressBar("建立練習地圖", map.title,
                        .2f + .75f * index / manifest.models.Length);
                    string modelPath = ConfigureModel(root, map, materials);
                    string scenePath = root + "/Scenes/" + map.id + ".unity";
                    if (!File.Exists(scenePath))
                    {
                        CreatePracticeScene(modelPath, scenePath, map);
                        created++;
                    }
                }
                if (exam != null && !File.Exists(ExamScenePath))
                {
                    EditorUtility.DisplayProgressBar("建立場景", exam.title, .95f);
                    string modelPath = ConfigureModel(root, exam, materials);
                    CreatePracticeScene(modelPath, ExamScenePath, exam);
                    created++;
                }
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                DrivingClass.EditorTools.CourseBuildSettings.Sync(false);
                Debug.Log("[練習地圖] 已完成地圖的材質對應，新建立 " + created + " 個場景,並加入 Build Settings。");
                if (showDialog)
                    EditorUtility.DisplayDialog("考場與練習場景已整理",
                        "已完成地圖的材質對應。新建立 " + created + " 個場景。\n\n" +
                        "開啟 Assets/Scenes/MainMenu 按 Play 即可遊玩。", "完成");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("建立場景中斷", exception.Message, "關閉");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static string FindRoot()
        {
            foreach (string guid in AssetDatabase.FindAssets("DrivingClassPracticeSetup t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith("/Editor/DrivingClassPracticeSetup.cs", StringComparison.Ordinal))
                    continue;
                string root = Path.GetDirectoryName(Path.GetDirectoryName(path)).Replace('\\', '/');
                if (AssetDatabase.LoadAssetAtPath<TextAsset>(root + "/PracticeMapManifest.json") != null)
                    return root;
            }
            throw new InvalidOperationException("請把整個 DrivingClassPractice 資料夾複製到 Assets。");
        }

        private static void ValidatePackage(string root, Manifest manifest)
        {
            if (manifest == null || manifest.models == null || manifest.models.Length != 7 ||
                manifest.materials == null)
                throw new InvalidOperationException("地圖清單無法讀取或數量不符。");
            foreach (MapSpec map in manifest.models)
            {
                if (!(AssetImporter.GetAtPath(root + "/" + map.modelPath) is ModelImporter))
                    throw new InvalidOperationException("模型缺少或尚未匯入：" + map.modelPath);
            }
            foreach (MaterialSpec spec in manifest.materials)
            {
                if (String.IsNullOrEmpty(spec.textureSet))
                    continue;
                foreach (string suffix in new[] { "BaseColor", "Normal", "MetallicSmoothness" })
                    if (AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath(root, spec.textureSet, suffix)) == null)
                        throw new InvalidOperationException("缺少貼圖：" + spec.textureSet + "_" + suffix);
            }
        }

        private static string ConfigureModel(string root, MapSpec map, Dictionary<string, Material> materials)
        {
            string modelPath = root + "/" + map.modelPath;
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.preserveHierarchy = true;
            importer.isReadable = true;   // 執行時要用測試管網格建立碰撞體
            foreach (var material in materials)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.Key), material.Value);
            importer.SaveAndReimport();
            VerifyModel(modelPath, map, materials);
            return modelPath;
        }

        private static void VerifyModel(string path, MapSpec map, Dictionary<string, Material> materials)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null)
                throw new InvalidOperationException("無法讀取 " + path);
            var specs = new Dictionary<string, ObjectSpec>(StringComparer.Ordinal);
            foreach (ObjectSpec spec in map.objects)
                specs.Add(spec.objectName, spec);
            int count = 0;
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                ObjectSpec spec;
                if (!specs.TryGetValue(renderer.gameObject.name, out spec))
                    continue;
                Material[] actual = renderer.sharedMaterials;
                if (actual.Length != spec.materialNames.Length)
                    throw new InvalidOperationException("材質欄位數量不同：" + renderer.name);
                for (int index = 0; index < actual.Length; index++)
                    if (actual[index] != materials[spec.materialNames[index]])
                        throw new InvalidOperationException("材質對應失敗：" + renderer.name);
                count++;
            }
            if (count != map.meshCount)
                throw new InvalidOperationException(map.title + " 的網格數量不符：" + count + "/" + map.meshCount);
        }

        private static void CreatePracticeScene(string modelPath, string scenePath, MapSpec map)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                GameObject instance = PrefabUtility.InstantiatePrefab(model, scene) as GameObject;
                if (instance == null)
                    throw new InvalidOperationException("無法建立模型實例：" + modelPath);
                var specs = new Dictionary<string, ObjectSpec>(StringComparer.Ordinal);
                foreach (ObjectSpec spec in map.objects)
                    specs.Add(spec.objectName, spec);

                Bounds bounds = new Bounds();
                bool hasBounds = false;
                foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    ObjectSpec spec;
                    if (!specs.TryGetValue(renderer.gameObject.name, out spec))
                        continue;
                    if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                    else bounds.Encapsulate(renderer.bounds);
                    MeshFilter mesh = renderer.GetComponent<MeshFilter>();
                    if (mesh == null)
                        continue;
                    if (spec.role == "surface" || spec.role == "barrier")
                    {
                        MeshCollider collider = renderer.gameObject.AddComponent<MeshCollider>();
                        collider.sharedMesh = mesh.sharedMesh;
                    }
                    else if (spec.role == "movingBarrier")
                    {
                        renderer.gameObject.AddComponent<BoxCollider>();
                    }
                    else if (spec.role == "hiddenSensor")
                    {
                        renderer.enabled = false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    }
                }

                var transforms = new Dictionary<string, Transform>(StringComparer.Ordinal);
                foreach (Transform transform in instance.GetComponentsInChildren<Transform>(true))
                    transforms[transform.name] = transform;
                foreach (MarkerSpec marker in map.markers)
                {
                    Transform point;
                    Transform facing;
                    if (!transforms.TryGetValue(marker.objectName, out point) ||
                        !transforms.TryGetValue(marker.facingName, out facing))
                        throw new InvalidOperationException("缺少定位點：" + marker.name);
                    Vector3 direction = facing.position - point.position;
                    if (direction.sqrMagnitude > .001f)
                    {
                        point.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
                        // Prefab 實例的修改要記錄下來,存檔後才會保留
                        PrefabUtility.RecordPrefabInstancePropertyModifications(point);
                    }
                }

                GameObject lightObject = new GameObject("Practice Daylight");
                Light light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.25f;
                light.shadows = LightShadows.Soft;
                lightObject.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
                RenderSettings.sun = light;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.62f, .66f, .72f);

                GameObject cameraObject = new GameObject("Practice Overview Camera");
                Camera camera = cameraObject.AddComponent<Camera>();
                cameraObject.tag = "MainCamera";
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.z) * 1.18f;
                camera.farClipPlane = 500f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.65f, .70f, .75f);
                cameraObject.transform.position = bounds.center + Vector3.up * 100f;
                cameraObject.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                    throw new IOException("無法儲存場景：" + scenePath);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Material BuildMaterial(string root, string folder, MaterialSpec spec,
            Shader shader, bool useUrp)
        {
            string path = folder + "/" + spec.name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                Undo.RecordObject(material, "設定 V8 材質");
                material.shader = shader;
            }

            Color color = ToColor(spec.baseColorSrgb);
            material.SetColor(useUrp ? "_BaseColor" : "_Color", color);
            material.SetFloat("_Metallic", spec.metallic);
            material.SetFloat(useUrp ? "_Smoothness" : "_Glossiness", 1f - spec.roughness);
            material.SetFloat("_BumpScale", spec.normalScale);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");

            if (!String.IsNullOrEmpty(spec.textureSet))
            {
                Texture2D albedo = PrepareTexture(TexturePath(root, spec.textureSet, "BaseColor"), false, true);
                Texture2D normal = PrepareTexture(TexturePath(root, spec.textureSet, "Normal"), true, false);
                Texture2D packed = PrepareTexture(TexturePath(root, spec.textureSet, "MetallicSmoothness"), false, false);
                material.SetTexture(useUrp ? "_BaseMap" : "_MainTex", albedo);
                material.SetTexture("_BumpMap", normal);
                material.SetTexture("_MetallicGlossMap", packed);
                material.SetFloat(useUrp ? "_Smoothness" : "_GlossMapScale", 1f);
                material.EnableKeyword("_NORMALMAP");
                material.EnableKeyword("_METALLICGLOSSMAP");
                if (useUrp)
                    material.EnableKeyword("_METALLICSPECGLOSSMAP");
            }

            Color emission = ToColor(spec.emissionLinear);
            material.SetColor("_EmissionColor", emission);
            if (emission.r + emission.g + emission.b > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else
            {
                material.DisableKeyword("_EMISSION");
            }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Texture2D PrepareTexture(string path, bool isNormal, bool isColor)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException("無法讀取貼圖匯入設定：" + path);
            importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = isColor;
            importer.convertToNormalmap = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static string TexturePath(string root, string set, string suffix)
        {
            return root + "/Textures/" + set + "_" + suffix + ".png";
        }

        private static Color ToColor(float[] values)
        {
            return new Color(values[0], values[1], values[2], values.Length > 3 ? values[3] : 1f);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
