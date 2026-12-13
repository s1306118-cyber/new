// ATmega32U4 (Leonardo / Micro / Pro Micro) —— 方向盤 + 油門 + 煞車 + 檔位開關
//
// 接線:
//   方向盤旋轉電阻 B10K : 中間腳 → A0   (兩側腳 → 5V / GND)
//   油門滑桿電阻        : OTB → A1      (VCC → 5V, GND → GND)
//   煞車滑桿電阻        : OTB → A2      (VCC → 5V, GND → GND)
//   檔位搖頭開關 MTS-1  : 中間腳 → GND,任一外側腳 → A3     (用內建上拉電阻,不需外接電阻)
//                         ON(導通)= D 前進檔,OFF(斷開)= R 倒車檔
//                         若撥動方向和預期相反:換另一隻外側腳,或把遊戲設定檔的 invertGearSwitch 改成 true
//
// 輸出格式(每 10 ms 一行,115200 baud):
//   方向,油門,煞車,檔位\n        例:512,0,0,1
// 前三個是 0~1023 整數;檔位:1 = 開關導通(D),0 = 開關斷開(R)。
// 遊戲端依此順序解析(也相容舊的三欄格式),請不要改順序。

const int PIN_STEER    = A0;
const int PIN_THROTTLE = A1;
const int PIN_BRAKE    = A2;
const int PIN_GEAR     = A3;   // 當數位腳使用

int gearState = 0;       // 已確認的狀態
int gearCandidate = 0;
int gearCount = 0;

// 讀 4 次取平均,降低電阻接觸雜訊(第一次讀值丟掉,讓多工器穩定)
int readSmooth(int pin) {
  analogRead(pin);
  long sum = 0;
  for (int i = 0; i < 4; i++) sum += analogRead(pin);
  return (int)(sum / 4);
}

// 連續 3 次(約 30 ms)讀到相同狀態才算數,避免開關彈跳
int readGear() {
  int raw = (digitalRead(PIN_GEAR) == LOW) ? 1 : 0;   // 接 GND = 導通 = 1
  if (raw == gearCandidate) {
    if (gearCount < 3) gearCount++;
    if (gearCount >= 3) gearState = raw;
  } else {
    gearCandidate = raw;
    gearCount = 1;
  }
  return gearState;
}

void setup() {
  Serial.begin(115200);   // 32U4 是 USB 原生序列埠,實際速率由 USB 決定,數值僅供相容
  pinMode(PIN_GEAR, INPUT_PULLUP);
  gearState = gearCandidate = (digitalRead(PIN_GEAR) == LOW) ? 1 : 0;
  gearCount = 3;
}

void loop() {
  int s = readSmooth(PIN_STEER);
  int t = readSmooth(PIN_THROTTLE);
  int b = readSmooth(PIN_BRAKE);
  int g = readGear();

  Serial.print(s);
  Serial.print(',');
  Serial.print(t);
  Serial.print(',');
  Serial.print(b);
  Serial.print(',');
  Serial.println(g);

  delay(10);
}
