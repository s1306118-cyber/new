using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 可駕駛車輛的共同介面。CourseController 只依賴這個類別,
    /// 所以內建的 SimpleCar 與 Vehicle Physics Pro 的車(VppCar)可以互換。
    /// </summary>
    public abstract class DrivableCar : MonoBehaviour
    {
        /// <summary>是否接受駕駛輸入(false 時車輛應保持不動)。</summary>
        public abstract bool InputEnabled { get; set; }

        /// <summary>沿車頭方向的速度(m/s),倒車為負。</summary>
        public abstract float ForwardSpeed { get; }

        public float SpeedKmh { get { return Mathf.Abs(ForwardSpeed) * 3.6f; } }

        /// <summary>把車放到指定位置(pos 是路面高度,車輛自行加上離地高度)並清除速度。</summary>
        public abstract void Place(Vector3 pos, Quaternion rot);

        /// <summary>四個車輪接地點(車輛本地座標),用來偵測壓線。</summary>
        public abstract Vector3[] Wheels { get; }

        /// <summary>車輛原點到車頭前緣的距離(公尺),判斷「車頭過線」用。</summary>
        public virtual float FrontOffset { get { return 2.2f; } }

        /// <summary>駕駛視角的眼睛位置(車輛本地座標)。</summary>
        public virtual Vector3 DriverEye { get { return new Vector3(-0.4f, 1.28f, 0.25f); } }

        /// <summary>感應管等不應擋車的碰撞體。</summary>
        public abstract void SetIgnoredColliders(HashSet<Collider> ignore);

        public event System.Action<Collider> ObstacleContact;

        /// <summary>車子被地圖邊緣擋下時觸發。</summary>
        public event System.Action EdgeBlocked;
        protected void ReportEdgeBlocked() { EdgeBlocked?.Invoke(); }

        /// <summary>可行駛範圍(世界座標,只看 X/Z)。</summary>
        [System.NonSerialized] public bool HasLimit;
        [System.NonSerialized] public Bounds Limit;

        protected void ReportObstacleContact(Collider obstacle)
        {
            ObstacleContact?.Invoke(obstacle);
        }
    }

    /// <summary>
    /// 決定這次遊玩用哪一台車:
    /// Resources/PlayerVehicle(由 Tools → 台灣場考 → 車輛 設定的 VPP 紅色車輛)優先,
    /// 沒有的話退回內建的 SimpleCar(紅色簡易車),所以沒裝 VPP 也能玩。
    /// </summary>
    public static class CarFactory
    {
        public const string ResourceName = "PlayerVehicle";

        public static DrivableCar Create(HashSet<Collider> ignore)
        {
            DrivableCar car = null;
            GameObject prefab = Resources.Load<GameObject>(ResourceName);
            if (prefab != null)
            {
                if (prefab.GetComponentInChildren<Rigidbody>(true) != null)
                {
                    GameObject go = Object.Instantiate(prefab);
                    go.name = "Car";
                    car = go.GetComponent<VppCar>();
                    if (car == null) car = go.AddComponent<VppCar>();
                    Debug.Log("[車輛] 使用 Resources/" + ResourceName + "(VPP 車輛)");
                }
                else
                {
                    Debug.LogWarning("[車輛] Resources/" + ResourceName + " 沒有 Rigidbody,不像 VPP 車輛,改用內建簡易車。");
                }
            }

            if (car == null)
            {
                GameObject go = new GameObject("Car");
                car = go.AddComponent<SimpleCar>();
            }
            car.SetIgnoredColliders(ignore);
            DriveInput.ResetGear();     // 每次生成車輛都從 D 檔開始
            car.gameObject.AddComponent<FallGuard>().Init(car, ignore);
            car.gameObject.AddComponent<CarAudio>().Init(car, car is SimpleCar);
            return car;
        }
    }
}
