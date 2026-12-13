# 台灣汽車場考模擬 — v3(選單 + 考場流程 + 七張獨立練習地圖 + VPP 紅色車輛 + 動態號誌)

Unity 2022.3.62f3(LTS)・Built-in 渲染管線・uGUI(全程式碼建構)

## 第一次開啟(三步)
1. 用 Unity Hub 開啟本資料夾,等匯入與編譯完成(第一次會比較久)。
2. 編譯完成後工具會**自動建立 V8 完整考場與七個練習場景**(Console 出現 `[練習地圖] 已完成…`)。
   若沒有自動執行,手動點選單 **Tools → Driving Class → 建立考場與練習場景**。
   - 它會建立共用材質並產生 `Assets/Scenes/ExamCourse.unity`，以及 `Assets/DrivingClassPractice/Scenes/02_Ramp.unity … 08_Intersection.unity`。
   - 材質對應由該工具處理,**不要手動改 FBX 的材質或重新 Extract Materials**,以免材質跑掉。
   - 場景建立後,Build Settings 會自動整理(也可手動:**Tools → 台灣場考 → 同步 Build Settings**)。
3. 打開 `Assets/Scenes/MainMenu.unity` 按 Play(或 **Tools → 台灣場考 → 從主選單開始 Play**)。

## V8 完整考場
綜合練習和模擬考試都使用由 `1027last_v8_Unity.blend` 匯出的完整考場，各關在同一張地圖上接續進行。
整合後的模型位於 `Assets/DrivingClassPractice/Models/ExamCourseV8.fbx`。
場景工具會依照 `ExamCourseManifest.json` 套用材質、設定碰撞與定位點朝向。

自排共有 9 關，手排多一段直線加速區。V8 沒有曲巷調頭區，因此該關在 V8 停用。V8 的平交道使用既有警示燈和越線判定，
七張獨立練習地圖仍從單一關卡選單進入。完整考場也有防墜邊界，越界時會回到本關起點並保留扣分。

## 場景分流
| 入口 | 載入的場景 |
|---|---|
| 單一關卡:上下坡道/曲線進退/倒車入庫/平行停車/鐵路平交道/斑馬線停讓/交岔路口 | 對應的練習地圖 02~08 |
| 單一關卡:起終點程序/換檔穩定/直角轉彎(沒有獨立地圖) | ExamCourse |
| 綜合練習、模擬考試 | ExamCourse |

練習地圖的流程:出生在 `NN_Spawn` → 依序走到各路徑點(停止區、對位點、完成點;需停車的點要停穩 1.5 秒)→ 完成 → 結算。
黃色測試管會依輪跡自動扣分，同一扣分項目每關只扣一次。停車格入口可正常進出，停妥時會檢查四輪是否在格內。
平交道、斑馬線和號誌路口在車頭越過本車道停止線時判定違規。到了地圖邊緣會被隱形邊界擋住，
如果穿越邊界或掉到地板以下，車輛會回到起點、重走本關路線並保留扣分。按 R 也可回起點。
V8 必須依序通過關卡檢查點，停車格內四輪停妥後才完成該關。進度會標示「第幾關完成」，最後才顯示「全部關卡完成」。

## 選單流程
```
主選單
├─ 單一關卡練習 → 關卡卡片(最佳成績/練習次數)→ 詳情(要領、扣分表)→ 開始
├─ 綜合練習     → 規則 + 傳動/駕照選項 + 考驗路線 → 開始(顯示提示,不中止)
├─ 模擬考試     → 100 分起扣,70 分及格;累計低於 70 即中止(不提示)
├─ 設定         → 自排/手排、普通/職業小型車、操作提示、音量、清除紀錄
├─ 成績紀錄     → 各關最佳成績、最近 10 次考試
└─ 離開
```
關卡 → 結算(Result):總分、合格判定、各關扣分明細、再練一次/重新考試。

## 關卡(`Assets/Scripts/Core/StageData.cs`)
起終點程序 → 換檔穩定(僅手排)→ 上下坡道 → 曲線進退 → 倒車入庫 → 平行路邊停車
→ 直角轉彎 → 曲巷調頭(僅職業班)→ 鐵路平交道 → 斑馬線停讓 → 交岔路口

- 自排不考「換檔穩定」;職業小型車加考「曲巷調頭」。
- 扣分項目標示 `Verified = false` 者為**示意數值**(UI 上以 * 標示),
  請對照公路局最新《小型車駕駛人場考評分標準及成績紀錄表》校對後修改。
- 通過標準 70 分、單項重大違規扣 32 分,於 `GameSession.PassScore` 設定。

## 考場流程（`ExamCourse`）
- 主選單載入完整考場後，`CourseController` 生成車輛、跟車鏡頭和抬頭顯示。
- 綜合練習和模擬考試會在灰色起點停車格出生。依畫面的關卡定位點行駛、停車或倒車，完成後在原地進入下一階段。
- S 彎、停車格及直角彎以車輪前後兩幀的移動路徑偵測壓線。路口號誌、平交道警示及行人會配合目前的關卡判定。
- 撞到凸起的路緣、護牆或地圖邊界扣 16 分，貼著同一段邊緣時只扣一次。車輛越界時會回到本關起點。
- `R` 回到目前關卡起點並保留已扣分數。

## 程式結構
| 檔案 | 用途 |
|---|---|
| `Core/StageData.cs` | 關卡、扣分項目資料表 |
| `Core/GameSession.cs` | 跨場景遊玩狀態、計分、模式流程 |
| `Core/SaveData.cs` | PlayerPrefs 存檔 |
| `UI/UIKit.cs` | 程式碼建 UI 的小工具(按鈕、捲動、彈窗...) |
| `UI/MainMenuController.cs` | 主選單所有畫面 |
| `Course/CourseController.cs` | 考場流程:關卡區域、壓線偵測、HUD、計分與換關 |
| `Course/SimpleCar.cs` | 暫用的可駕駛小客車(可換成 Vehicle Physics Pro) |
| `Course/FollowCamera.cs` | 追車 / 俯視 / 駕駛視角 |
| `UI/ResultController.cs` | 結算頁 |
| `UI/SceneFlow.cs` | 場景淡入淡出 + 依場景名稱自動建立控制器 |

場景檔只有一台相機;介面由 `SceneBootstrap` 在場景載入後自動建立。

## 換成更擬真的車輛
`SimpleCar` 只需提供 `ForwardSpeed`、`SpeedKmh`、`Place()`、`InputEnabled` 與 `WheelLocal` 輪位;
換成 Vehicle Physics Pro 時,在 `CourseController.SpawnCar()` 改成生成該車並提供同樣的資訊即可。
扣分與換關一律透過:
```csharp
GameSession.ApplyDeduction(item);   // 扣分(模擬考試回傳 true 代表應中止)
GameSession.CompleteStage();        // 完成本關
```

## v3 新增:VPP 紅色車輛 + 會動的號誌/平交道/行人

### 1. 換成 Vehicle Physics Pro 的紅色車輛
Asset Store 的資產無法由程式代為下載,請在你的 Unity 登入帳號操作:
1. 到 Asset Store 的 *Vehicle Physics Pro - Community Edition* 按「加到我的資產」。
2. Unity:**Window → Package Manager → My Assets** → 找到該資產 → Download → Import(整包匯入即可,等編譯完成)。
3. 選單 **Tools → 台灣場考 → 車輛 → 自動挑選 VPP 紅色車輛**。
   - 工具會掃描所有含 `VPVehicleController` 的 Prefab,挑出紅色的那台,複製成 `Assets/Resources/PlayerVehicle.prefab` 並自動掛上 `VppCar`。
   - 看不出哪台是紅色時,會列出清單;在 Project 視窗點選要用的 Prefab,改執行 **使用選取的 Prefab 當玩家車輛**。
4. (可選)**移除 VPP 未使用資源 (只保留玩家車輛)**:只刪場景、模型、貼圖、材質、音效等「素材」,程式碼/Shader/Editor/Resources 不動。刪除前會列出清單並要求確認,請先 commit 備份。
5. 沒有 `Resources/PlayerVehicle` 時,遊戲自動使用內建的**紅色簡易車**,所以沒裝 VPP 也能玩。
   想退回簡易車:**還原成內建紅色簡易車**。

`VppCar` 不直接引用 VPP 型別(速度取自 Rigidbody、輸入開關靠 `VehiclePhysics` 命名空間內名稱含 Input 的元件),
因此沒匯入 VPP 時專案照常編譯。車子放下時陷進路面或離地太高 → 調 `PlayerVehicle` 的 `VppCar.PlaceHeight`。
VPP 預設的鍵盤軸沿用 Unity Input Manager(Vertical / Horizontal);手煞車鍵請在 VPP 的輸入元件確認。

### 2. 會動的場地設施(執行時自動掛上,場景檔不必改)
| 地圖 | 控制器 | 行為 | 扣分 |
|---|---|---|---|
| 08 交岔路口 | `TrafficSignals` | 四組號誌紅→綠→黃輪替,燈面各用自己的材質實例切換;開始時玩家方向為紅燈;兩個交通車預留點產生會依號誌停等的交通車 | 紅燈時車頭越過停止線 →「未遵守號誌指示」 |
| 06 平交道 | `RailwayCrossing` | 警示燈交替閃爍 + 警報鈴聲 → 兩組柵欄放下 → 火車通過 → 柵欄升起,每 45 秒循環 | 警示中越線 →「闖越平交道」(新增項目);沒停看聽就越線 →「未停車查看」 |
| 07 斑馬線 | `PedestrianCrossing` | 行人沿 4 個路徑點過馬路並擺動手腳,走到對面等 9 秒再走回來 | 行人在路上時車頭越過停止線 →「未停讓行人」 |

底部引導列會即時顯示設施狀態(紅燈倒數、火車接近、行人穿越中)。
號誌秒數、火車間隔、行人速度都是各控制器上的 public 欄位,直接改預設值即可。
08 的「無號誌 T 字路口」路權判定、行人讓路給玩家等進階規則尚未做。

### 3. 程式結構變動
- `Course/DrivableCar.cs`:車輛抽象類別 + `CarFactory`(選車)+ `CarModel`(基本幾何車身)。`SimpleCar` 與 `VppCar` 都繼承它。
- `Course/CourseHooks.cs`:設施與 CourseController 的橋接(取得玩家車輛、回報違規、顯示狀態)。
- `Editor/VppSetup.cs`:VPP 紅色車輛匯入/清理工具。
- 黃色測試管改放在 *Ignore Raycast* 圖層並對車輛忽略碰撞,實體物理的車壓上去不會被頂起,仍能偵測壓線。

## 合併回原專案(drivingclass)
把本專案的 `Assets/Scripts`、`Assets/Scenes`、`Assets/Resources` 複製進原專案,
再於 Build Settings 加入 MainMenu / ExamCourse / Result 即可。

## 其他資料夾
- `Docs/`:練習地圖附的說明(尺寸、定位點、後續程式銜接)
- `SourceFiles/`:七張地圖的 `.blend` 原檔與預覽圖(刻意放在 Assets 外,Unity 不會匯入)

## v4 變更(以本節為準,上文舊說明若不同請忽略)
- 單一關卡練習不再顯示「起終點程序、斑馬線停讓、交岔路口」;綜合練習與模擬考試維持原本關卡。
- 防墜:內建車開到地圖邊緣會停下;`FallGuard` 在車輛掉落、懸空或翻覆時放回最後的安全位置。
- 車輛外觀改為程式建模房車(`CarModel.cs`),含轉動/轉向車輪、煞車燈、車身俯仰側傾。
- `CarAudio.cs`:程式合成的引擎、加速、煞車聲。

## v5 變更
- 內建車縮小為 0.82 倍(`SimpleCar.Size`)。
- 預設第一人稱視角(C 切換),新增儀表板 `Dashboard.cs`。

## v6 變更
- 坡道壓線管貼回路面;新增天空(Resources/Sky.shader)。
- 起點停車格車頭轉 180 度;車身 0.68 倍、最大轉向 36 度。

## v9 變更
- 方向盤改為程式繪製的擬真樣式。
- 起終點程序改以「離開起點 5 公尺」判定完成。

## v10 變更
- 考驗順序:駛離、上下坡、交岔路口、平交道、斑馬線、倒車入庫、S 型、路邊停車、其餘。
- 號誌燈面移出遮光罩並持續變換;標線抬高避免消失;停止線判定半寬 3 公尺。

## v11 變更
- 完整考場的綜合練習/考試:過關後直接接下一關,不停車、不用按 Enter。
