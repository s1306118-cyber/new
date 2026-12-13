using UnityEngine;

namespace DrivingClass
{
    /// <summary>
    /// 駕駛輸入的單一出口。遊戲裡所有需要「油門 / 煞車 / 方向」的地方(SimpleCar、VPP 車輛、儀表板、引擎聲)
    /// 都改讀這裡,而不是直接呼叫 Input.GetAxis,所以鍵盤與 Arduino 硬體可以無縫切換。
    ///
    ///   Arduino 還沒送出資料(或被 F5 關閉)→ 走鍵盤:W/S/↑/↓、A/D/←/→、Space
    ///   Arduino 已連線 → 走硬體:方向盤電阻、油門滑桿、煞車滑桿(Space 仍可當手煞車)
    ///
    /// 資料由 <see cref="ArduinoInput"/> 每個 Update 寫入。
    /// </summary>
    public static class DriveInput
    {
        /// <summary>true = 目前由 Arduino 提供輸入(收過資料,且沒被 F5 切回鍵盤)。</summary>
        public static bool UseArduino;

        /// <summary>曾經連上、現在收不到資料。此時輸出強制放油門 + 全力煞車(斷線保護)。</summary>
        public static bool LinkLost;

        /// <summary>方向:-1(左極限)~ 1(右極限),已套用校正、反向、死區與平滑。</summary>
        public static float Steer;

        /// <summary>油門踏板 0~1(永遠是正值;前進或倒車由 <see cref="Reverse"/> 決定)。</summary>
        public static float Throttle;

        /// <summary>煞車踏板 0~1。</summary>
        public static float Brake;

        /// <summary>倒車檔(R)。只有 Arduino 模式使用;鍵盤模式沿用 S 鍵 = 倒車的舊行為。</summary>
        public static bool Reverse;

        /// <summary>
        /// 縱向軸 -1~1,語意與 Input.GetAxisRaw("Vertical") 相同:正 = 前進油門,負 = 倒車 / 煞車。
        /// Arduino 模式:油門滑桿 × 檔位(D = +、R = −)。
        /// </summary>
        public static float Vertical
        {
            get
            {
                if (UseArduino) return Reverse ? -Throttle : Throttle;
                return Input.GetAxisRaw("Vertical");
            }
        }

        /// <summary>橫向軸 -1~1(右為正),語意與 Input.GetAxisRaw("Horizontal") 相同。</summary>
        public static float Horizontal
        {
            get { return UseArduino ? Steer : Input.GetAxisRaw("Horizontal"); }
        }

        /// <summary>
        /// 煞車量 0~1:煞車滑桿與 Space(手煞車)取大者。鍵盤模式下只有 Space,等於全力煞車。
        /// 斷線保護時固定為 1。
        /// </summary>
        public static float BrakeAmount
        {
            get
            {
                float b = Input.GetKey(KeyCode.Space) ? 1f : 0f;
                if (UseArduino) b = Mathf.Max(b, LinkLost ? 1f : Brake);
                return b;
            }
        }

        /// <summary>重設狀態(換車 / 重新開始關卡時呼叫):回到前進檔。</summary>
        public static void ResetGear()
        {
            Reverse = false;
        }
    }
}
