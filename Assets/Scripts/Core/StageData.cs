using System.Collections.Generic;

namespace DrivingClass
{
    public enum PlayMode { SingleStage, Comprehensive, Exam }
    public enum Transmission { Automatic, Manual }
    public enum LicenseClass { Normal, Professional }

    /// <summary>單一扣分項目。Verified=false 代表數值為示意,需對照公路局最新評分表再調整。</summary>
    public class DeductionItem
    {
        public readonly string Text;
        public readonly int Points;
        public readonly bool Verified;
        public readonly Transmission? OnlyTrans;
        public readonly LicenseClass? OnlyClass;

        public DeductionItem(string text, int points, bool verified = true,
            Transmission? onlyTrans = null, LicenseClass? onlyClass = null)
        {
            Text = text;
            Points = points;
            Verified = verified;
            OnlyTrans = onlyTrans;
            OnlyClass = onlyClass;
        }

        /// <summary>一次扣 32 分 = 單項即不合格(70 分及格)。</summary>
        public bool IsFatal { get { return Points >= 32; } }

        public bool AppliesTo(Transmission t, LicenseClass c)
        {
            return (!OnlyTrans.HasValue || OnlyTrans.Value == t)
                && (!OnlyClass.HasValue || OnlyClass.Value == c);
        }
    }

    public class StageDef
    {
        public string Id;
        public string Name;
        public string Subtitle;
        public string Description;
        public string[] Tips;
        public DeductionItem[] Deductions;
        public bool ManualOnly;        // 僅手排車考驗(例:換檔穩定)
        public bool ProfessionalOnly;  // 僅職業駕照考驗(例:曲巷調頭)

        public bool AppliesTo(Transmission t, LicenseClass c)
        {
            return (!ManualOnly || t == Transmission.Manual)
                && (!ProfessionalOnly || c == LicenseClass.Professional);
        }

        /// <summary>壓到感應管時要扣的項目。reversing=倒車中(曲線進退前進/倒車扣分不同)。找不到回傳 null。</summary>
        public DeductionItem FindLineDeduction(Transmission t, LicenseClass c, bool reversing)
        {
            DeductionItem fallback = null;
            foreach (var d in Deductions)
            {
                if (!d.AppliesTo(t, c)) continue;
                if (!(d.Text.Contains("壓管線") || d.Text.Contains("壓線"))) continue;
                if (Id == "curve")
                {
                    if (d.Text.Contains("倒車") == reversing) return d;
                    continue;
                }
                if (fallback == null) fallback = d;
            }
            return fallback;
        }

        public List<DeductionItem> GetDeductions(Transmission t, LicenseClass c)
        {
            var list = new List<DeductionItem>();
            foreach (var d in Deductions)
                if (d.AppliesTo(t, c)) list.Add(d);
            return list;
        }
    }

    public static class StageDatabase
    {
        // 順序即「綜合練習 / 模擬考試」的考驗路線順序
        public static readonly StageDef[] All =
        {
            new StageDef {
                Id = "start_end", Name = "起終點程序", Subtitle = "上車檢查・起駛・終點熄火",
                Description = "從上車前檢查到終點停車熄火的完整程序。每一次起駛前,都要確認車輛與四周安全。",
                Tips = new[] {
                    "上車前繞車一圈,察看車底與輪胎有無異物",
                    "調整座椅、頭枕、照後鏡,並繫妥安全帶",
                    "起駛前口誦並檢查儀表,確認手煞車已鬆開",
                    "顯示方向燈,轉頭察看照後鏡與視野死角後再起駛",
                    "上下車開門採「兩段式開門」,先留意來往人車" },
                Deductions = new[] {
                    new DeductionItem("上車前未察看車輛四周、車底及輪胎有無異物", 32),
                    new DeductionItem("起駛前未調整座椅、頭枕或照後鏡", 4),
                    new DeductionItem("未依規定繫安全帶", 32),
                    new DeductionItem("起駛前未檢查儀表作用", 4),
                    new DeductionItem("發動引擎未放空檔或未踩離合器", 16, true, Transmission.Manual),
                    new DeductionItem("發動引擎未入 P 檔或未踩煞車", 16, true, Transmission.Automatic),
                    new DeductionItem("起駛前未鬆開手煞車及檢查煞車作用", 16),
                    new DeductionItem("起駛前未依規定顯示方向燈", 32),
                    new DeductionItem("起駛前未轉頭察看照後鏡及注意前後左右人車", 32),
                    new DeductionItem("上、下車開車門前未留意有無人車通過", 32),
                    new DeductionItem("終點停車後下車前未熄火或未拉緊手煞車", 16) } },

            new StageDef {
                Id = "shift", Name = "換檔穩定", Subtitle = "依序加速換檔・直線行駛", ManualOnly = true,
                Description = "起駛後依序加速並換至指定檔位,過程中維持車身穩定與直線行駛。(手排車)",
                Tips = new[] {
                    "離合器放得平順,避免車身頓挫",
                    "依轉速適時換檔,換檔時視線仍看前方",
                    "全程保持車輪不壓線" },
                Deductions = new[] {
                    new DeductionItem("換檔不穩定、車身明顯頓挫", 8, false),
                    new DeductionItem("中途熄火(連續扣分)", 8, false),
                    new DeductionItem("未依規定換至指定檔位", 16, false),
                    new DeductionItem("行駛中車輪壓線", 32, false) } },

            new StageDef {
                Id = "slope", Name = "上下坡道", Subtitle = "坡道停車・起步不後溜",
                Description = "於坡道上依規定停車後再起步,車輛不得明顯後溜,並遵守起駛前的安全確認。",
                Tips = new[] {
                    "停車時拉緊手煞車,起步前先顯示方向燈與察看後方",
                    "手排:慢放離合器同時補油;自排:放開煞車後輕踩油門",
                    "感覺車身有動力後再放手煞車" },
                Deductions = new[] {
                    new DeductionItem("起駛前未依規定顯示方向燈或未察看照後鏡", 32),
                    new DeductionItem("坡道起步後溜超過規定距離", 16, false),
                    new DeductionItem("中途熄火(連續扣分)", 8, false),
                    new DeductionItem("停車時車輪壓線或超出定點範圍", 16, false),
                    new DeductionItem("未停於指定位置", 16, false) } },

            new StageDef {
                Id = "curve", Name = "曲線進退", Subtitle = "S 型彎道前進與倒退",
                Description = "在 S 型彎道內前進,再倒車回到起點,全程車輪不得壓到管線。",
                Tips = new[] {
                    "低速穩定前進,多利用後視鏡判斷車身與標線距離",
                    "前進時車輪壓管線是重大違規",
                    "倒車時視線轉向後方,方向盤小幅修正" },
                Deductions = new[] {
                    new DeductionItem("前進時車輪壓管線", 32),
                    new DeductionItem("倒車時車輪壓管線", 16, true, null, LicenseClass.Professional),
                    new DeductionItem("普通小型車倒車時往前修正(連續扣分)", 8, true, null, LicenseClass.Normal),
                    new DeductionItem("中途熄火(連續扣分)", 8, false) } },

            new StageDef {
                Id = "reverse", Name = "倒車入庫", Subtitle = "一次倒車完成入庫",
                Description = "起駛後倒車進入指定車庫,限倒車 1 次完成,車輪不得壓線且須停入指定範圍。",
                Tips = new[] {
                    "起駛、轉向前先顯示方向燈並轉頭察看",
                    "利用兩側照後鏡確認車身與庫線的距離",
                    "壓管線後仍須繼續完成,前輪停入指定線內" },
                Deductions = new[] {
                    new DeductionItem("車輪壓管線或未停入指定範圍內", 16),
                    new DeductionItem("熄火(連續扣分)", 8),
                    new DeductionItem("起駛前未依規定顯示方向燈或未察看照後鏡、轉頭注意人車", 32) } },

            new StageDef {
                Id = "parallel", Name = "平行路邊停車", Subtitle = "倒車平行停入路邊",
                Description = "將車倒入路邊指定停車格,限倒車 1 次完成,車輪不壓線並停入指定範圍。",
                Tips = new[] {
                    "先顯示方向燈,與前車保持適當側向間距",
                    "倒車時轉頭察看並搭配照後鏡修正",
                    "停妥後車身應平行路緣,車輪在指定線內" },
                Deductions = new[] {
                    new DeductionItem("車輪壓管線或未停入指定範圍內", 16),
                    new DeductionItem("熄火(連續扣分)", 8),
                    new DeductionItem("起駛前未依規定顯示方向燈或未察看照後鏡、轉頭注意人車", 32) } },

            new StageDef {
                Id = "rightangle", Name = "直角轉彎", Subtitle = "90 度轉彎・內側不壓線",
                Description = "通過直角轉彎路段,轉彎前顯示方向燈,車輪不得壓到內側管線。",
                Tips = new[] {
                    "轉彎前提早顯示方向燈並察看後方",
                    "減速進彎,視線看向轉彎後的行進方向",
                    "內輪差要抓準,車輪不要壓到內側管線" },
                Deductions = new[] {
                    new DeductionItem("車輪壓管線", 16, false),
                    new DeductionItem("轉彎前未顯示方向燈或未轉頭察看", 32),
                    new DeductionItem("中途熄火(連續扣分)", 8, false) } },

            new StageDef {
                Id = "uturn", Name = "曲巷調頭", Subtitle = "窄巷前進後退調頭", ProfessionalOnly = true,
                Description = "在窄巷中以前進、後退完成調頭,不得壓線。(職業駕照考驗項目)",
                Tips = new[] {
                    "轉彎時打到底,及早修正車身",
                    "前進後退均需轉頭察看並控制車速" },
                Deductions = new[] {
                    new DeductionItem("車輪壓管線", 32, false),
                    new DeductionItem("調頭超過規定次數", 16, false),
                    new DeductionItem("中途熄火(連續扣分)", 8, false) } },

            new StageDef {
                Id = "railway", Name = "鐵路平交道", Subtitle = "停・看・聽・通過",
                Description = "通過鐵路平交道前必須停車查看,通過時不得在軌道範圍內換檔或熄火。",
                Tips = new[] {
                    "停止線前完全停車,左右察看與聆聽",
                    "確認安全後一次通過,過程不換檔",
                    "若在軌道上熄火,立即按下緊急按鈕" },
                Deductions = new[] {
                    new DeductionItem("在鐵路平交道前未停車查看", 32),
                    new DeductionItem("在軌道範圍內換檔或熄火", 32),
                    new DeductionItem("柵欄放下或警示燈閃爍時闖越平交道", 32, false) } },

            new StageDef {
                Id = "zebra", Name = "斑馬線停讓", Subtitle = "行人穿越道停讓行人",
                Description = "行經行人穿越道線時,須減速停讓行人優先通行,並確認視野死角後再起駛。",
                Tips = new[] {
                    "接近斑馬線先減速,觀察是否有行人準備穿越",
                    "有行人時停於線前,待行人通過後再起駛",
                    "起駛前轉頭察看照後鏡與視野死角" },
                Deductions = new[] {
                    new DeductionItem("行人穿越道線未停讓行人", 32),
                    new DeductionItem("未轉頭察看照後鏡、檢查視野死角", 32) } },

            new StageDef {
                Id = "junction", Name = "交岔路口", Subtitle = "號誌路口與無號誌路口",
                Description = "通過有號誌與無號誌的交岔路口:轉彎前顯示方向燈,依號誌行駛,並停讓行人與來車。",
                Tips = new[] {
                    "轉彎前提早顯示方向燈並察看後方",
                    "無號誌路口減速慢行,先停讓行人與已在路口的車輛",
                    "紅燈停止線前停車,不搶黃燈" },
                Deductions = new[] {
                    new DeductionItem("轉彎前未顯示方向燈或未轉頭察看", 32),
                    new DeductionItem("無號誌路口未減速停讓行人", 32),
                    new DeductionItem("未遵守號誌指示", 32, false) } },
        };

        public static List<StageDef> GetStages(Transmission t, LicenseClass c)
        {
            var list = new List<StageDef>();
            foreach (var s in All)
                if (s.AppliesTo(t, c)) list.Add(s);
            return list;
        }

        public static StageDef ById(string id)
        {
            foreach (var s in All) if (s.Id == id) return s;
            return null;
        }
    }
}
