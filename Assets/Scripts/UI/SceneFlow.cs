using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DrivingClass
{
    /// <summary>場景切換,附淡入淡出。用法:SceneLoader.Load("ExamCourse");</summary>
    public class SceneLoader : MonoBehaviour
    {
        static SceneLoader _inst;
        Image _fade;
        bool _busy;

        static SceneLoader Instance
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("SceneLoader");
                    DontDestroyOnLoad(go);
                    _inst = go.AddComponent<SceneLoader>();
                    _inst.BuildFade();
                }
                return _inst;
            }
        }

        void BuildFade()
        {
            var canvas = UIKit.CreateCanvas("FadeCanvas", 999);
            canvas.transform.SetParent(transform, false);
            _fade = UIKit.Panel(canvas.transform, "Fade", Color.black, false);
            UIKit.Stretch(_fade.rectTransform);
            _fade.color = new Color(0, 0, 0, 0);
            _fade.raycastTarget = false;
        }

        public static void Load(string sceneName)
        {
            var inst = Instance;
            if (inst._busy) return;
            inst.StartCoroutine(inst.Run(sceneName));
        }

        IEnumerator Run(string sceneName)
        {
            _busy = true;
            _fade.raycastTarget = true;          // 切換期間擋住所有點擊
            yield return Fade(0f, 1f, 0.22f);
            SceneManager.LoadScene(sceneName);
            yield return null;
            yield return Fade(1f, 0f, 0.22f);
            _fade.raycastTarget = false;
            _busy = false;
        }

        IEnumerator Fade(float from, float to, float duration)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                _fade.color = new Color(0, 0, 0, Mathf.Lerp(from, to, Mathf.Clamp01(t / duration)));
                yield return null;
            }
            _fade.color = new Color(0, 0, 0, to);
        }
    }

    /// <summary>
    /// 每個場景載入後,依場景名稱自動建立對應的介面控制器。
    /// 場景檔本身只需要一台相機,不必手動掛任何腳本。
    /// </summary>
    public static class SceneBootstrap
    {
        public const string MainMenuScene = "MainMenu";
        public const string ResultScene = "Result";
        public const string CourseScene = "ExamCourse";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;   // 避免關閉 Domain Reload 時重複訂閱
            SceneManager.sceneLoaded += OnSceneLoaded;
            Build(SceneManager.GetActiveScene().name);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Build(scene.name);
        }

        static void Build(string sceneName)
        {
            switch (sceneName)
            {
                case MainMenuScene:
                    if (Object.FindObjectOfType<MainMenuController>() == null)
                        new GameObject("MainMenuController").AddComponent<MainMenuController>();
                    break;
                case CourseScene:
                    if (Object.FindObjectOfType<CourseController>() == null)
                        new GameObject("CourseController").AddComponent<CourseController>();
                    break;
                default:
                    if (PracticeMaps.StageFor(sceneName) != null && Object.FindObjectOfType<CourseController>() == null)
                        new GameObject("CourseController").AddComponent<CourseController>();
                    break;
                case ResultScene:
                    if (Object.FindObjectOfType<ResultController>() == null)
                        new GameObject("ResultController").AddComponent<ResultController>();
                    break;
            }
        }
    }
}
