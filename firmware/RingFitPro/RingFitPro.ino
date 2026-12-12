/*
 * ============================================================
 *  RingFitPro —— 健身环体感控制器 正式固件 v6
 *  ESP32-S3 / 环上 MPU6050 + 腿上 MPU6050 + 双 FSR + MAX30102
 *  4 片应变片全桥(HX711) + 双振动马达 + 状态 LED + 双按键
 * ============================================================
 *
 * 一、这套东西怎么对应到游戏
 * ------------------------------------------------------------
 *   环上 MPU   躯干左右扭  -> yaw 累积角    -> 人物转身（左/右）
 *              环向上旋    -> pitch 高      -> 人物跳跃
 *              环向下旋    -> pitch 低      -> 人物下蹲
 *   腿上 MPU   原地踏步    -> 步频 cadence -> 人物行走（走得快人物走得快）
 *   应变片     挤压环体    -> deform        -> 人物攻击
 *   双 FSR     按一下      -> btn 位        -> 特殊键（开开关 / 开门 / 交互）
 *   MAX30102   心率        -> hr + 告警位   -> HUD 显示 + 危险时减速/停
 *   双马达     收到下行命令 -> 震动反馈（命中/跳跃/受伤/心率告警）
 *   LED        板子状态     -> 一眼看出在等连接/正常/告警/故障
 *
 * 二、上行帧（60Hz，一行一帧，以 \n 结尾）
 * ------------------------------------------------------------
 *   $seq,deform,pitch,roll,yaw,strain,step,hr,btn,flags
 *     seq     序号，0~ 递增，用来算丢帧
 *     deform  -1.0 ~ +1.0   挤压量（正=挤压，负=拉开）；攻击判定用它
 *     pitch   -180~180 度   环前倾角（抬手为正那一套见 pitchSign）
 *     roll    -180~180 度   环侧倾角
 *     yaw     -720~720 度   累积转身角（右正左负，随安装方向可在 Unity 里取反）
 *     strain  整数          应变片原始值减零点（调试/看桥路是否接对）
 *     step    0~230         步频（步/分），0 = 没在走
 *     hr      0~220         心率 bpm，0 = 没贴手指 / 还没算出来
 *     btn     位掩码        bit0=FSR_A  bit1=FSR_B  bit2=按键A  bit3=按键B
 *     flags   位掩码        bit0 环上MPU  bit1 腿上MPU  bit2 心率模块
 *                           bit3 应变片   bit4 手指在   bit5 心率偏高
 *                           bit6 心率危险 bit7 正在走   bit8 标定中
 *   —— 前 5 个字段与 v5 完全一致，所以老的桥接/老的 Unity 也能凑合读。
 *
 * 三、下行命令（每行以 \n 结尾）
 * ------------------------------------------------------------
 *   V<0-255>,<ms>   两个马达一起震（例 V200,120）
 *   L<0-255>,<ms>   只震左马达         R<0-255>,<ms>  只震右马达
 *   c               应变片三点标定（静止 2s → 全力挤 2s → 全力拉 2s）
 *   f               双 FSR 标定（松手 1.5s → 按住 1.5s）
 *   z               应变片去皮 + 姿态(pitch)归零
 *   y               yaw 归零（面朝正前方时按）
 *   h               清除心率告警
 *   p               打印当前标定参数
 *   d               打印一次硬件自检结果
 *   r               恢复出厂标定（清 NVS）
 *   马达手感模板：H 命中 / J 跳跃 / D 受伤 / A 心率告警 / O 交互成功
 *
 * 四、开发板设置（Arduino IDE）
 * ------------------------------------------------------------
 *   开发板     ESP32S3 Dev Module
 *   USB CDC On Boot = Enabled   ← 不设的话串口监视器没输出
 *   端口       板子对应的 COM 口（本机是 COM3）
 *   波特率     115200
 *   依赖库     无（全部裸寄存器/裸时序实现）
 * ============================================================
 */

#include <Arduino.h>
#include <Wire.h>
#include <Preferences.h>

#include "Config.h"
#include "Mpu6050.h"
#include "SoftMpu.h"
#include "Hx711.h"
#include "Max3010x.h"
#include "StepDetector.h"
#include "Haptics.h"

// ============================================================
//  对象
// ============================================================
SoftMpu    ringMpu;      // 环上：17/18 软件 I2C（转向 / 上旋 / 下旋）
Mpu6050    legMpu;       // 腿上：踏步
Hx711      hx;           // 应变片
int        hxDt = PIN_HX_DT, hxSck = PIN_HX_SCK;   // 实际使用的引脚（启动时自动识别）
Max30102   heart;        // 心率
StepDetector step;
Motor      motorL, motorR;
StatusLed  led;
HapticDirector haptics;
Preferences prefs;

// ============================================================
//  标定参数（NVS 里可持久化，开机自动加载）
// ============================================================
float  strainZero  = STRAIN_ZERO_DEFAULT;
float  strainSpan  = STRAIN_SPAN_DEFAULT;   // 带符号：挤压为正时 >0
int8_t strainSign  = STRAIN_SIGN_DEFAULT;
float  pitchZero   = 0.0f;
float  fsrIdleA    = FSR_IDLE_DEFAULT;
float  fsrIdleB    = FSR_IDLE_DEFAULT;
float  fsrLevelA   = FSR_LEVEL_DEFAULT;
float  fsrLevelB   = FSR_LEVEL_DEFAULT;

// ============================================================
//  运行时状态
// ============================================================
float deformLp = 0.0f;
float strainNorm = 0.0f;
long  strainRaw = 0;
long  strainDelta = 0;

float pitchLp = 0.0f, rollLp = 0.0f;
float yawDeg = 0.0f, yawRateLp = 0.0f;
float yawRateRaw = 0.0f, yawBiasProj = 0.0f;   // 调试用：投影角速度 / 投影零偏
float legMagOut = 0.0f;      // 调试用：腿上 MPU 的加速度模长（≈1.0g 正常）
long  strainJitter = 0;      // 调试用：应变片相邻读数的抖动（几百=静止，十万+=在挤）
long  lastStrainRaw2 = 0;
int   legOkPct = 0;          // 调试用：腿上 MPU 读取成功率（%）
unsigned legCntOk = 0, legCntAll = 0;
float upX = 0, upY = 0, upZ = 1;
float gyroBias[3] = {0, 0, 0};
float winMin[3] = {1e9f, 1e9f, 1e9f};
float winMax[3] = {-1e9f, -1e9f, -1e9f};
float winSum[3] = {0, 0, 0};
int   winN = 0;
unsigned long winStart = 0;

bool  ringOk = false, legOk = false, hrOk = false, fsrAOn = false, fsrBOn = false;
unsigned long lastRingRetry = 0, lastLegRetry = 0, lastHrRetry = 0;
int   ringFailStreak = 0, legFailStreak = 0;

// FSR 去抖
struct FsrState {
  bool pressed = false;
  bool lastRaw = false;
  unsigned long changeAt = 0;
};
FsrState fsrA, fsrB;

// 按键
struct ButtonState {
  bool stable = false;       // 稳定态（true=按下）
  bool lastRaw = false;
  unsigned long changeAt = 0;
  unsigned long pressAt = 0;
  bool longFired = false;
  bool shortPressed = false;
};
ButtonState keyA, keyB;
#define LONG_PRESS_MS 1500
#define BTN_DEBOUNCE_MS 20

// 心率安全
struct HeartGuard {
  bool  finger = false;
  int   bpm = 0;
  int   level = 0;                  // 0 正常 / 1 偏高 / 2 危险
  bool  warnFlag = false;
  bool  dangerFlag = false;
  unsigned long overSince = 0;
  unsigned long clearSince = 0;
  unsigned long lastAlarmMs = 0;
};
HeartGuard guard;

// 标定状态机
enum CalMode { CAL_NONE, CAL_STRAIN, CAL_FSR };
CalMode calMode = CAL_NONE;
bool keyAStuck = false;   // KEY_A 开机就是低电平（没接/短路）时禁用它的长按功能
int  strainSignLocked = 0; // 0=还没定挤压方向，1=已定（按第一次大挤压的符号）
int     calPhase = 0;
unsigned long calT0 = 0;
double  calSum = 0;
int     calN = 0;
long    calMinRaw = LONG_MAX, calMaxRaw = LONG_MIN;
float   calMinA = 1e9f, calMaxA = -1e9f, calMinB = 1e9f, calMaxB = -1e9f;

// 主循环计时
unsigned long seq = 0;
unsigned long lastSampleMs = 0;
unsigned long lastMicros = 0;
unsigned long lastDebugMs = 0;

// 姿态零点
bool  pitchZeroValid = false;

// ============================================================
//  工具
// ============================================================
static inline float fsrToPress(long raw, float idle, float level) {
  if (idle <= level + 1.0f) return 0.0f;
  float p = (idle - (float)raw) / (idle - level);
  return constrain(p, 0.0f, 1.0f);
}

// FSR 读数：★每次读之前必须重设 INPUT_PULLUP
// （ESP32 core 3.x 的 analogRead() 内部会 pinMode(pin, ANALOG)，把上拉寄存器清掉，
//   不重设的话只有第一次读数正常，之后悬空漂到 80 左右）
float readFsr(int pin) {
  long sum = 0;
  for (int i = 0; i < FSR_ADC_SAMPLES; i++) {
#ifdef ESP32
    pinMode(pin, INPUT_PULLUP);
    delayMicroseconds(40);
#endif
    sum += analogRead(pin);
  }
  return (float)sum / (float)FSR_ADC_SAMPLES;
}

void updateFsrState(FsrState &st, float press01) {
  bool raw = st.pressed ? (press01 > 0.35f) : (press01 > 0.55f);  // 滞回
  unsigned long now = millis();
  if (raw != st.lastRaw) {
    st.lastRaw = raw;
    st.changeAt = now;
  } else if (now - st.changeAt >= FSR_DEBOUNCE_MS && st.pressed != raw) {
    st.pressed = raw;
  }
}

void updateKey(ButtonState &k, int pin) {
  bool raw = (digitalRead(pin) == LOW);     // 按下接地
  unsigned long now = millis();
  k.shortPressed = false;

  if (raw != k.lastRaw) {
    k.lastRaw = raw;
    k.changeAt = now;
    return;
  }
  if (now - k.changeAt < BTN_DEBOUNCE_MS) return;

  if (raw && !k.stable) {
    k.stable = true;
    k.pressAt = now;
    k.longFired = false;
  } else if (!raw && k.stable) {
    k.stable = false;
    if (!k.longFired && now - k.pressAt >= 40) k.shortPressed = true;  // 短按
    k.longFired = false;
  } else if (raw && k.stable && !k.longFired && now - k.pressAt >= LONG_PRESS_MS) {
    k.longFired = true;
  }
}

bool keyLongJustFired(ButtonState &k) {
  static bool lastA = false, lastB = false;
  bool cur = k.longFired;
  bool &last = (&k == &keyA) ? lastA : lastB;
  bool fired = cur && !last;
  last = cur;
  return fired;
}

// ============================================================
//  NVS
// ============================================================
// ============================================================
//  HX711 引脚自适应：两种接法各试几次，选能读出有效数据的那种
// ============================================================
bool hxProbeRead(int dt, int sck, long &out) {
  pinMode(sck, OUTPUT);
  digitalWrite(sck, LOW);
  pinMode(dt, INPUT);
  unsigned long t0 = micros();
  while (digitalRead(dt) == HIGH) {
    if (micros() - t0 > 80000UL) return false;
  }
  long v = 0;
  for (int i = 0; i < 24; i++) {
    digitalWrite(sck, HIGH);
    delayMicroseconds(8);
    v = (v << 1) | (digitalRead(dt) == HIGH ? 1L : 0L);
    digitalWrite(sck, LOW);
    delayMicroseconds(8);
  }
  digitalWrite(sck, HIGH); delayMicroseconds(8);
  digitalWrite(sck, LOW);  delayMicroseconds(8);
  if (v & 0x800000L) v |= ~0xFFFFFFL;
  out = v;
  return true;
}

int hxScore(int dt, int sck) {
  int good = 0;
  for (int i = 0; i < 6; i++) {
    long v;
    if (hxProbeRead(dt, sck, v)) {
      if (v != 0 && v != -1 && v != 8388607 && v != -8388608) good++;
    }
    delay(90);
  }
  return good;
}

void detectHxPins() {
  int a = hxScore(15, 16);
  int b = hxScore(16, 15);
  Serial.printf("# HX711 引脚探测: DT15/SCK16 得分 %d, DT16/SCK15 得分 %d\n", a, b);
  if (b > a) { hxDt = 16; hxSck = 15; }
  else if (a > b) { hxDt = 15; hxSck = 16; }
  else { hxDt = PIN_HX_DT; hxSck = PIN_HX_SCK; }
  Serial.printf("#   选用 DT=GPIO%d  SCK=GPIO%d\n", hxDt, hxSck);
}
void loadCalibration() {
  prefs.begin("ringfit", false);

  // 配置版本：改了默认标定值就 +1，旧的 NVS 数据自动作废
  const int CFG_VER = 3;
  int ver = prefs.getInt("cfgVer", 0);
  if (ver != CFG_VER) {
    strainZero = STRAIN_ZERO_DEFAULT;
    strainSpan = STRAIN_SPAN_DEFAULT;
    strainSign = STRAIN_SIGN_DEFAULT;
    pitchZero = 0;
    fsrIdleA = fsrIdleB = FSR_IDLE_DEFAULT;
    fsrLevelA = fsrLevelB = FSR_LEVEL_DEFAULT;
    prefs.putInt("cfgVer", CFG_VER);
    prefs.putFloat("sZero", strainZero);
    prefs.putFloat("sSpan", strainSpan);
    prefs.putInt("sSign", strainSign);
    prefs.putFloat("pZero", 0);
    prefs.putFloat("fIdleA", fsrIdleA);
    prefs.putFloat("fIdleB", fsrIdleB);
    prefs.putFloat("fLevA", fsrLevelA);
    prefs.putFloat("fLevB", fsrLevelB);
    prefs.end();
    Serial.printf("# 标定升级到 v%d：零点=%.0f 满量程=%.0f 方向=%d\n", CFG_VER, strainZero, strainSpan, strainSign);
    return;
  }

  strainZero = prefs.getFloat("sZero", STRAIN_ZERO_DEFAULT);
  strainSpan = prefs.getFloat("sSpan", STRAIN_SPAN_DEFAULT);
  strainSign = (int8_t)prefs.getInt("sSign", STRAIN_SIGN_DEFAULT);
  pitchZero  = prefs.getFloat("pZero", 0.0f);
  fsrIdleA   = prefs.getFloat("fIdleA", FSR_IDLE_DEFAULT);
  fsrIdleB   = prefs.getFloat("fIdleB", FSR_IDLE_DEFAULT);
  fsrLevelA  = prefs.getFloat("fLevA", FSR_LEVEL_DEFAULT);
  fsrLevelB  = prefs.getFloat("fLevB", FSR_LEVEL_DEFAULT);
  prefs.end();

  if (fabsf(strainSpan) < 1.0f) strainSpan = STRAIN_SPAN_DEFAULT;
  if (strainSign == 0) strainSign = 1;
  if (fabsf(pitchZero) > 0.01f) pitchZeroValid = true;
}

void saveCalibration() {
  prefs.begin("ringfit", false);
  prefs.putFloat("sZero", strainZero);
  prefs.putFloat("sSpan", strainSpan);
  prefs.putInt("sSign", strainSign);
  prefs.putFloat("pZero", pitchZero);
  prefs.putFloat("fIdleA", fsrIdleA);
  prefs.putFloat("fIdleB", fsrIdleB);
  prefs.putFloat("fLevA", fsrLevelA);
  prefs.putFloat("fLevB", fsrLevelB);
  prefs.end();
  Serial.println("# 标定参数已存入 NVS（断电不丢）");
}

void factoryResetCalibration() {
  prefs.begin("ringfit", false);
  prefs.clear();
  prefs.end();
  strainZero = STRAIN_ZERO_DEFAULT;
  strainSpan = STRAIN_SPAN_DEFAULT;
  strainSign = STRAIN_SIGN_DEFAULT;
  pitchZero = 0;
  fsrIdleA = fsrIdleB = FSR_IDLE_DEFAULT;
  fsrLevelA = fsrLevelB = FSR_LEVEL_DEFAULT;
  Serial.println("# 已恢复出厂标定");
}

// ============================================================
//  传感器初始化
// ============================================================
void initRingMpu() {
  // 环上 MPU 走 GPIO17/18 的软件 I2C（S3 没有第三组硬件 I2C 可用了）
  ringMpu.begin(PIN_RING_SDA, PIN_RING_SCL);
  ringOk = ringMpu.init();
  ringFailStreak = 0;
  winN = 0;
  if (ringOk) {
    Serial.printf("# 环上 MPU OK(软件I2C 17/18)  addr=0x%02X  WHO_AM_I=0x%02X\n", ringMpu.addr, ringMpu.who);
  } else {
    Serial.println("# !! 环上 MPU 没找到（GPIO17/18、3V3、GND）");
  }
}

void initLegMpu() {
  legMpu.attach(&Wire, PIN_LEG_SDA, PIN_LEG_SCL);
  legMpu.beginBus(LEG_I2C_HZ);
  legOk = legMpu.begin();
  legFailStreak = 0;
  if (legOk) {
    step.reset();
    Serial.printf("# 腿上 MPU OK   addr=0x%02X  WHO_AM_I=0x%02X\n", legMpu.addr, legMpu.who);
  } else {
    Serial.println("# !! 腿上 MPU 没找到（GPIO4/5）");
  }
}

void initHeart() {
  heart.attach(&Wire1);
  hrOk = heart.begin();
  if (hrOk) {
    Serial.printf("# 心率 MAX3010x OK  PART_ID=0x%02X\n", heart.partId);
  } else {
    Serial.println("# !! 心率模块没找到（0x57，GPIO8/9）");
  }
}

// 环上 MPU 陀螺零偏：开机需要把环放稳 1 秒
void calibrateGyroBias() {
  if (!ringOk) return;
  Serial.println("# 陀螺零偏标定：请把环放稳 1 秒 ...");
  float sx = 0, sy = 0, sz = 0;
  int n = 0;
  unsigned long t0 = millis();
  while (millis() - t0 < 1000) {
    float ax, ay, az, gx, gy, gz;
    if (ringMpu.read(&ax, &ay, &az, &gx, &gy, &gz)) { sx += gx; sy += gy; sz += gz; n++; }
    delay(4);
  }
  if (n > 20) {
    gyroBias[0] = sx / n;
    gyroBias[1] = sy / n;
    gyroBias[2] = sz / n;
  }
  Serial.printf("# 零偏 %.2f / %.2f / %.2f dps\n", gyroBias[0], gyroBias[1], gyroBias[2]);

  // 用加速度初始化“世界上方向”
  float ax, ay, az, gx, gy, gz;
  if (ringMpu.read(&ax, &ay, &az, &gx, &gy, &gz)) {
    float m = sqrtf(ax * ax + ay * ay + az * az);
    if (m > 0.3f) { upX = ax / m; upY = ay / m; upZ = az / m; }
  }
}

// ============================================================
//  全自动标定：每次开机（= 每次开局）把所有需要基线的传感器重新量一遍
//    1) 应变片零点  2) FSR 松手值与阈值  3) 陀螺零偏  4) pitch / yaw 归零
//  这样不用手动标，也不会把上次的旧值带进来
// ============================================================
void autoCalibrateAll() {
  Serial.println("# === 自动标定：约 2 秒，别挤压、别按键 ===");

  const int MAXN = 64;
  long  sBuf[MAXN];
  int   sN = 0;
  float fsrMaxA = 0.0f, fsrMaxB = 0.0f;
  float sx = 0, sy = 0, sz = 0;
  float ux = 0, uy = 0, uz = 0;
  int   gN = 0, pN = 0;
  float pSum = 0;

  unsigned long t0 = millis();
  while (millis() - t0 < AUTO_CAL_MS) {
    // 应变片：只收干净值，毛刺直接丢
    long v;
    if (hx.tryRead(v)) {
      bool bad = (v == -1 || v == 0 || v >= 8388600L || v <= -8388600L);
      if (!bad && sN < MAXN) sBuf[sN++] = v;
    }
    // FSR：取窗口内的最大值当松手值
    float fa = readFsr(PIN_FSR_A);
    float fb = readFsr(PIN_FSR_B);
    if (fa > fsrMaxA) fsrMaxA = fa;
    if (fb > fsrMaxB) fsrMaxB = fb;
    // 环上 MPU：陀螺零偏 + pitch 零点
    if (ringOk) {
      float ax, ay, az, gx, gy, gz;
      if (ringMpu.read(&ax, &ay, &az, &gx, &gy, &gz)) {
        sx += gx; sy += gy; sz += gz; gN++;
        float m = sqrtf(ax * ax + ay * ay + az * az);
        if (m > 0.2f) {
          ux += ax / m; uy += ay / m; uz += az / m;
          pSum += atan2f(-ax, sqrtf(ay * ay + az * az)) * 180.0f / PI;
          pN++;
        }
      }
    }
    delay(5);
  }

  // ---- 应变片零点：排序后掐掉两头 25%，取中间的平均值 ----
  if (sN >= 5) {
    for (int i = 1; i < sN; i++) {
      long k = sBuf[i];
      int j = i - 1;
      while (j >= 0 && sBuf[j] > k) { sBuf[j + 1] = sBuf[j]; j--; }
      sBuf[j + 1] = k;
    }
    int lo = sN / 4, hi = sN - sN / 4;
    long sum = 0;
    for (int i = lo; i < hi; i++) sum += sBuf[i];
    strainZero = (float)sum / (float)(hi - lo);
    Serial.printf("#   应变片零点 = %.0f（%d 个样本）\n", strainZero, sN);
  } else {
    Serial.println("#   !! 应变片没读到足够样本，零点沿用旧值");
  }
  strainDelta = 0;
  deformLp = 0;

  // ---- 量程：存储的值明显不合理就不用它（这种情况不需要你手动标）----
  if (strainSpan < STRAIN_SPAN_DEFAULT * 0.3f || strainSpan > STRAIN_SPAN_DEFAULT * 2.0f) {
    strainSpan = STRAIN_SPAN_DEFAULT;
    strainSign = STRAIN_SIGN_DEFAULT;
    Serial.printf("#   量程换成默认 %.0f\n", strainSpan);
  }

  // ---- FSR ----
  fsrIdleA = fsrMaxA;
  fsrIdleB = fsrMaxB;
  fsrLevelA = fsrIdleA - FSR_AUTO_DROP;
  fsrLevelB = fsrIdleB - FSR_AUTO_DROP;
  if (fsrLevelA < 200.0f) fsrLevelA = 200.0f;
  if (fsrLevelB < 200.0f) fsrLevelB = 200.0f;
  Serial.printf("#   FSR 松手值 A=%.0f B=%.0f，按下阈值 A=%.0f B=%.0f\n",
                fsrIdleA, fsrIdleB, fsrLevelA, fsrLevelB);

  // ---- 陀螺零偏 + 上方向 ----
  if (gN > 20) {
    gyroBias[0] = sx / gN;
    gyroBias[1] = sy / gN;
    gyroBias[2] = sz / gN;
  }
  if (pN > 10) {
    float um = sqrtf(ux * ux + uy * uy + uz * uz);
    if (um > 0.001f) { upX = ux / um; upY = uy / um; upZ = uz / um; }
    pitchZero = pSum / pN;
    pitchZeroValid = true;
    pitchLp = pitchZero;          // 下一帧从零点开始，不会突然跳一下
    rollLp = 0;
  }

  yawDeg = 0;
  yawRateLp = 0;
  saveCalibration();
  Serial.printf("#   陀螺零偏 %.2f/%.2f/%.2f dps，pitch 零点 %.1f°\n",
                gyroBias[0], gyroBias[1], gyroBias[2], pitchZero);
  Serial.println("# === 自动标定完成 ===");
}

// ============================================================
//  setup
// ============================================================
void setup() {
  Serial.begin(SERIAL_BAUD);
  Serial.setTimeout(50);       // parseInt 别卡 1 秒（否则一条残缺命令会掉 60 帧）
  delay(300);

  Serial.println();
  Serial.println("# ================================================");
  Serial.println("#  RingFitPro v6  ESP32-S3  健身环体感控制器");
  Serial.println("#  双MPU + 双FSR + MAX30102 + 应变片 + 双马达");
  Serial.println("# ================================================");

  // ---------- 输出 ----------
  motorL.begin(PIN_MOTOR_L);
  motorR.begin(PIN_MOTOR_R);
  motorL.stop();
  motorR.stop();
  haptics.attach(&motorL, &motorR);

  led.begin(PIN_LED);
  led.set(LED_BOOT);

  // ---------- 按键 ----------
  pinMode(PIN_KEY_A, INPUT_PULLUP);
  pinMode(PIN_KEY_B, INPUT_PULLUP);
  delay(20);
  // 上电就一直是低电平 = 这个键没接/接错/短路，直接禁用，免得开机 1.5 秒后自动进标定
  if (digitalRead(PIN_KEY_A) == LOW) {
    keyAStuck = true;
    Serial.println("# !! KEY_A(GPIO7) 一直是低电平，已禁用长按标定（改用串口 c 标定）");
  }

  // ---------- FSR ----------
  analogReadResolution(12);
  analogSetPinAttenuation(PIN_FSR_A, ADC_11db);
  analogSetPinAttenuation(PIN_FSR_B, ADC_11db);
  pinMode(PIN_FSR_A, INPUT_PULLUP);
  pinMode(PIN_FSR_B, INPUT_PULLUP);
  delay(30);

  // ---------- 标定参数 ----------
  loadCalibration();

  // ---------- I2C 总线（控制器分配见 initRingMpu）----------
  Wire.begin(PIN_LEG_SDA, PIN_LEG_SCL);
  Wire.setClock(LEG_I2C_HZ);
  Wire.setTimeOut(50);
  Wire1.begin(PIN_I2C_SDA, PIN_I2C_SCL);
  Wire1.setClock(I2C_HZ);
  Wire1.setTimeOut(50);

  initRingMpu();
  initHeart();
  initLegMpu();

  // ---------- 应变片 ----------
  detectHxPins();
  hx.begin(hxDt, hxSck);
  delay(50);
  // hx.enableFastMode();       // 80Hz 快速模式：需要 SCK 高 80us，会让 HX711 短暂掉电，先不启用
  delay(100);
  long probe = 0;
  bool hxOk = hx.readAverage(10, probe);
  if (hxOk) {
    Serial.printf("# HX711 在线，原始值 = %ld\n", probe);
    if (fabsf(strainSpan - STRAIN_SPAN_DEFAULT) < 1.0f) {
      // 第一次用：用当前读数当零点
      strainZero = (float)probe;
      Serial.printf("# 首次上电，把当前读数设为应变片零点 = %.0f\n", strainZero);
    }
  } else {
    Serial.println("# !! HX711 没读到（DT=15 SCK=16，VCC=3V3，GND 共地）");
  }

  // ---------- 全部传感器自动标定（每次开局重新量一遍）----------
  autoCalibrateAll();

  // ---------- 就绪 ----------
  led.set(LED_WAIT);
  Serial.println("# 命令: k=全部传感器重新自动标定 c=应变片挤压标定 f=FSR标定 z=去皮+姿态归零 y=yaw归零");
  Serial.println("#       V/L/R=马达 p=参数 d=自检 h=清告警 r=恢复出厂");
  Serial.println("# 开始输出 60Hz 数据帧 ...");

  lastSampleMs = millis();
  lastMicros = micros();
  lastDebugMs = millis();
}

// ============================================================
//  环上 MPU：pitch / roll / yaw
// ============================================================
void sampleRingMpu(float dt) {
  if (!ringOk) return;

  float ax, ay, az, gx, gy, gz;
  if (!ringMpu.read(&ax, &ay, &az, &gx, &gy, &gz)) {
    if (++ringFailStreak > 30) {
      ringOk = false;
      Serial.println("# 环上 MPU 连续读失败，准备重连");
    }
    return;
  }
  ringFailStreak = 0;

  float m = sqrtf(ax * ax + ay * ay + az * az);
  if (m < 0.2f) return;

  // ---- 姿态角 ----
  float p = atan2f(-ax, sqrtf(ay * ay + az * az)) * 180.0f / PI;
  float r = atan2f(ay, az) * 180.0f / PI;
  pitchLp += ANG_ALPHA * (p - pitchLp);
  rollLp += ANG_ALPHA * (r - rollLp);

  // ---- 世界上方向（低通）----
  float ux = ax / m, uy = ay / m, uz = az / m;
  upX += UP_ALPHA * (ux - upX);
  upY += UP_ALPHA * (uy - upY);
  upZ += UP_ALPHA * (uz - upZ);
  float um = sqrtf(upX * upX + upY * upY + upZ * upZ);
  if (um > 0.001f) { upX /= um; upY /= um; upZ /= um; }

  // ---- 绕世界竖轴的角速度 = gyro · up ----
  float rate = gx * upX + gy * upY + gz * upZ;

  // 静止窗口学习零偏（0.5s）
  float g3[3] = {gx, gy, gz};
  if (winN == 0) {
    winStart = millis();
    for (int i = 0; i < 3; i++) { winMin[i] = 1e9f; winMax[i] = -1e9f; winSum[i] = 0; }
  }
  for (int i = 0; i < 3; i++) {
    if (g3[i] < winMin[i]) winMin[i] = g3[i];
    if (g3[i] > winMax[i]) winMax[i] = g3[i];
    winSum[i] += g3[i];
  }
  winN++;
  if (millis() - winStart >= 500) {
    bool still = (winMax[0] - winMin[0] < 8.0f) &&
                 (winMax[1] - winMin[1] < 8.0f) &&
                 (winMax[2] - winMin[2] < 8.0f);
    if (still && winN > 20) {
      for (int i = 0; i < 3; i++) gyroBias[i] = winSum[i] / winN;
    }
    winN = 0;
  }

  float bias = gyroBias[0] * upX + gyroBias[1] * upY + gyroBias[2] * upZ;
  float d = rate - bias;
  yawRateRaw = rate;
  yawBiasProj = bias;
  if (fabsf(d) < YAW_DEAD) d = 0;
  yawRateLp += 0.5f * (d - yawRateLp);

  yawDeg += yawRateLp * dt;
  if (yawDeg > YAW_LIMIT) yawDeg -= YAW_LIMIT * 2;
  if (yawDeg < -YAW_LIMIT) yawDeg += YAW_LIMIT * 2;
}

// ============================================================
//  应变片：原始值 -> deform
// ============================================================
void sampleStrain() {
  static long pendVal = 0;
  static int  pendN = 0;
  long raw;
  if (hx.tryRead(raw)) {
    // 毛刺过滤：HX711 偶尔会蹦出“全是 1”或一下跳几十万的假值，直接丢掉；
    // 但如果连续 3 个读数互相吻合，说明是真的到了一大档（比如用力挤压），就认它
    bool bad = (raw == -1 || raw == 0 || raw >= 8388600L || raw <= -8388600L);
    if (!bad && labs(raw - strainRaw) > 250000L) {
      if (pendN > 0 && labs(raw - pendVal) < 60000L) pendN++;
      else { pendVal = raw; pendN = 1; }
      if (pendN < 3) bad = true;
      else pendN = 0;          // 连续三次都差不多 -> 接受，并清掉待定
    } else {
      pendN = 0;
    }
    if (!bad) {
      strainRaw = raw;
      strainDelta = raw - (long)strainZero;
      long dj = labs(raw - lastStrainRaw2);
      lastStrainRaw2 = raw;
      strainJitter = (long)(strainJitter * 0.8f + dj * 0.2f);
    }
  }

  // 静止（没人捏）时慢慢把零点拉回真实值，抵掉温漂和蠕变；正在挤压时不跟
  static unsigned long stillSince = 0;
  if (calMode == CAL_NONE && fabsf((float)strainDelta) < STRAIN_DRIFT_MAX) {
    if (stillSince == 0) stillSince = millis();
    else if (millis() - stillSince > 1500) {
      strainZero += STRAIN_DRIFT_ALPHA * ((float)strainRaw - strainZero);
      strainDelta = strainRaw - (long)strainZero;
    }
  } else {
    stillSince = 0;
  }

  // 大偏差静止归零：环一直被压着动都不动（放桌上 / 装配预紧），4 秒后当作新的零点，
  // 否则会一直显示满挤压、疯狂触发攻击。持续用力捏的时候读数在变，不会误判。
  static long stabRaw = 0;
  static unsigned long stabAt = 0;
  if (labs((long)strainRaw - stabRaw) > 15000L) {
    stabRaw = strainRaw;
    stabAt = millis();
  } else if (stabAt > 0 && calMode == CAL_NONE && millis() - stabAt > 4000) {
    strainZero += 0.004f * ((float)strainRaw - strainZero);
    strainDelta = strainRaw - (long)strainZero;
  }

  if (calMode == CAL_STRAIN) {
    if (strainDelta < calMinRaw) calMinRaw = strainDelta;
    if (strainDelta > calMaxRaw) calMaxRaw = strainDelta;
  }

  float span = strainSpan;
  if (fabsf(span) < 1000.0f) span = (span < 0 ? -1000.0f : 1000.0f);
  // 只看挤压强度，不看方向：应变片 A+/A- 接反、桥路极性反了都照样能攻击
  float n = fabsf((float)strainDelta) / fabsf(span);
  strainNorm = n;

  if (fabsf(n) < STRAIN_DEADBAND) n = 0.0f;
  n = constrain(n, -1.0f, 1.0f);
  deformLp += STRAIN_LP_ALPHA * (n - deformLp);
}

// ============================================================
//  FSR：两个“按键”
// ============================================================
void sampleFsr() {
  float rawA = readFsr(PIN_FSR_A);
  float rawB = readFsr(PIN_FSR_B);

  if (calMode == CAL_FSR) {
    if (rawA < calMinA) calMinA = rawA;
    if (rawA > calMaxA) calMaxA = rawA;
    if (rawB < calMinB) calMinB = rawB;
    if (rawB > calMaxB) calMaxB = rawB;
    return;
  }

  float pA = fsrToPress((long)rawA, fsrIdleA, fsrLevelA);
  float pB = fsrToPress((long)rawB, fsrIdleB, fsrLevelB);
  updateFsrState(fsrA, pA);
  updateFsrState(fsrB, pB);
  fsrAOn = fsrA.pressed;
  fsrBOn = fsrB.pressed;
}

// ============================================================
//  心率安全逻辑
// ============================================================
void updateHeartGuard() {
  guard.finger = heart.fingerOn;
  guard.bpm = heart.bpm;

  unsigned long now = millis();
  static unsigned long noFingerSince = 0;

  if (!guard.finger || guard.bpm <= 0) {
    // 没手指/无数据：超过 5 秒自动解除告警（人摘了传感器不该一直亮红灯）
    if (noFingerSince == 0) noFingerSince = now;
    if (now - noFingerSince > 5000) {
      guard.level = 0;
      guard.warnFlag = false;
      guard.dangerFlag = false;
      guard.overSince = 0;
      guard.clearSince = 0;
    }
    return;
  }
  noFingerSince = 0;

  if (guard.bpm >= HR_DANGER_BPM) {
    if (guard.overSince == 0) guard.overSince = now;
    if (guard.overSince != 0 && now - guard.overSince >= HR_WARN_HOLD_MS) {
      guard.level = 2;
      guard.dangerFlag = true;
      guard.warnFlag = true;
    } else if (guard.bpm >= HR_WARN_BPM) {
      guard.level = guard.level > 0 ? guard.level : 1;
      guard.warnFlag = true;
    }
  } else if (guard.bpm >= HR_WARN_BPM) {
    guard.overSince = 0;
    guard.clearSince = 0;
    guard.level = 1;
    guard.warnFlag = true;
  } else if (guard.bpm < HR_CLEAR_BPM) {
    guard.overSince = 0;
    if (guard.level != 0) {
      if (guard.clearSince == 0) guard.clearSince = now;
      if (now - guard.clearSince >= HR_CLEAR_HOLD_MS) {
        guard.level = 0;
        guard.warnFlag = false;
        guard.dangerFlag = false;
        guard.clearSince = 0;
        Serial.println("# 心率已回到安全范围");
      }
    }
  }

  // 危险状态下的触觉提醒：每 8 秒提醒一次，别一直震
  if (guard.dangerFlag && now - guard.lastAlarmMs > 8000) {
    guard.lastAlarmMs = now;
    haptics.alarm();
    Serial.printf("# !! 心率过高 %d bpm，请放慢动作\n", guard.bpm);
  }
}

// ============================================================
//  标定流程（全部非阻塞）
// ============================================================
void startStrainCal() {
  if (fabsf(strainSpan - STRAIN_SPAN_DEFAULT) >= 1.0f) {
    // 已经标过：仍按当前值为零点重标
  }
  strainZero = (float)strainRaw;
  calMode = CAL_STRAIN;
  calPhase = 0;
  calT0 = millis();
  calSum = 0;
  calN = 0;
  calMinRaw = LONG_MAX;
  calMaxRaw = LONG_MIN;
  Serial.println("# === 应变片标定开始 ===");
  Serial.println("# [1/3] 手离开环，别碰，保持 2 秒 ...");
}

void startFsrCal() {
  calMode = CAL_FSR;
  calPhase = 0;
  calT0 = millis();
  calMinA = 1e9f; calMaxA = -1e9f;
  calMinB = 1e9f; calMaxB = -1e9f;
  Serial.println("# === FSR 标定开始 ===");
  Serial.println("# [1/2] 两个 FSR 都不要按，保持 1.5 秒 ...");
}

void updateCalibration() {
  if (calMode == CAL_NONE) return;
  unsigned long el = millis() - calT0;

  if (calMode == CAL_STRAIN) {
    if (calPhase == 0) {
      calSum += strainRaw;
      calN++;
      if (el >= 2000) {
        strainZero = (float)(calSum / (calN > 0 ? calN : 1));
        Serial.printf("# 零点 = %.0f\n", strainZero);
        Serial.println("# [2/3] 请【全力挤压】健身环，保持 2 秒 ...");
        calPhase = 1;
        calT0 = millis();
        calMinRaw = LONG_MAX;
        calMaxRaw = LONG_MIN;
      }
    } else if (calPhase == 1) {
      if (strainDelta < calMinRaw) calMinRaw = strainDelta;
      if (strainDelta > calMaxRaw) calMaxRaw = strainDelta;
      if (el >= 2000) {
        Serial.printf("# 挤压区间 [%ld, %ld]\n", calMinRaw, calMaxRaw);
        Serial.println("# [3/3] 请【全力拉开】健身环，保持 2 秒 ...");
        calPhase = 2;
        calT0 = millis();
        calMinRaw = LONG_MAX;
        calMaxRaw = LONG_MIN;
      }
    } else {
      if (strainDelta < calMinRaw) calMinRaw = strainDelta;
      if (strainDelta > calMaxRaw) calMaxRaw = strainDelta;
      if (el >= 2000) {
        finishStrainCal();
      }
    }
  } else if (calMode == CAL_FSR) {
    if (calPhase == 0) {
      if (el >= 1500) {
        // 松手值 = 这一段的平均值（用最大值近似最松状态）
        fsrIdleA = calMaxA;
        fsrIdleB = calMaxB;
        Serial.printf("# 松手值 A=%.0f B=%.0f\n", fsrIdleA, fsrIdleB);
        Serial.println("# [2/2] 请两个 FSR 各按 3 次（交替用力按），保持 1.5 秒 ...");
        calPhase = 1;
        calT0 = millis();
        calMinA = 1e9f; calMaxA = -1e9f;
        calMinB = 1e9f; calMaxB = -1e9f;
      }
    } else {
      if (el >= 1500) {
        // 按下值 = 最小值；阈值取中间靠下的位置，保证轻按也能触发
        float pressA = (calMinA < 1e8f) ? calMinA : (fsrIdleA - 1500.0f);
        float pressB = (calMinB < 1e8f) ? calMinB : (fsrIdleB - 1500.0f);
        fsrLevelA = fsrIdleA - (fsrIdleA - pressA) * 0.55f;
        fsrLevelB = fsrIdleB - (fsrIdleB - pressB) * 0.55f;
        Serial.printf("# 触发阈值 A=%.0f B=%.0f\n", fsrLevelA, fsrLevelB);
        if (fsrIdleA - pressA < 300.0f) Serial.println("# !! FSR A 变化太小，检查接线/按压力度");
        if (fsrIdleB - pressB < 300.0f) Serial.println("# !! FSR B 变化太小，检查接线/按压力度");
        Serial.println("# === FSR 标定完成 ===");
        saveCalibration();
        calMode = CAL_NONE;
      }
    }
  }
}

void finishStrainCal() {
  float push = (float)calMaxRaw;
  float pull = (float)calMinRaw;
  float ap = fabsf(push), an = fabsf(pull);
  float span = (ap > an) ? push : pull;

  Serial.println("# === 应变片标定完成 ===");
  Serial.printf("#   挤压区间最大 %ld，拉开区间最小 %ld\n", (long)push, (long)pull);

  if (fabsf(span) < 5000.0f) {
    Serial.println("# !! 变化量太小（不足 5000），桥路大概率接错：");
    Serial.println("#    外表面 2 片必须接【对角】(E+→A+ / A-→E-)，内表面 2 片接另一对角");
    Serial.println("#    用万用表量：A+↔A- 和 E+↔E- 都应该是 ~350Ω");
    strainSpan = (fabsf(span) < 1000.0f) ? STRAIN_SPAN_DEFAULT : fabsf(span);
  } else {
    strainSign = (push > 0) ? 1 : -1;
    strainSpan = fabsf(span) * 0.85f;     // 留 15% 余量，全力挤才到 1.0
    Serial.printf("#   挤压方向 %s，满量程 = %.0f\n",
                  strainSign > 0 ? "正" : "负", strainSpan);
  }

  saveCalibration();
  calMode = CAL_NONE;
}

// ============================================================
//  下行命令
// ============================================================
void handleDownlink() {
  while (Serial.available() > 0) {
    char c = Serial.read();
    if (c == '\r' || c == '\n' || c == ' ') continue;

    switch (c) {
      case 'V': case 'v': {
        int val = Serial.parseInt();
        int ms = Serial.parseInt();
        motorL.pulse(val, ms > 0 ? ms : 300);
        motorR.pulse(val, ms > 0 ? ms : 300);
        break;
      }
      case 'L': case 'l': {
        int val = Serial.parseInt();
        int ms = Serial.parseInt();
        motorL.pulse(val, ms > 0 ? ms : 300);
        break;
      }
      case 'R': case 'r': {
        // 注意：小写 r 已分配给“恢复出厂”，这里只认大写 R
        if (c == 'R') {
          int val = Serial.parseInt();
          int ms = Serial.parseInt();
          motorR.pulse(val, ms > 0 ? ms : 300);
        } else {
          factoryResetCalibration();
        }
        break;
      }
      case 'c': case 'C': startStrainCal(); break;
      case 'k': case 'K': autoCalibrateAll(); break;     // 全部传感器重新自动标定      case 'f': case 'F': startFsrCal(); break;
      case 'z': case 'Z': {
        long sum = 0, v = 0;
        int n = 0;
        unsigned long t0 = millis();
        while (millis() - t0 < 800) {
          if (hx.tryRead(v)) { sum += v; n++; }
          else delay(3);
        }
        if (n > 0) {
          strainZero = (float)(sum / n);
          saveCalibration();
          Serial.printf("# 应变片去皮完成 零点 = %.0f\n", strainZero);
        }
        pitchZero = pitchLp;
        pitchZeroValid = true;
        Serial.printf("# 姿态归零：pitch 0°（raw %.1f°）\n", pitchZero);
        break;
      }
      case 'y': case 'Y':
        yawDeg = 0.0f;
        Serial.println("# yaw 已归零");
        break;
      case 'h': case 'H':
        guard.level = 0;
        guard.warnFlag = false;
        guard.dangerFlag = false;
        guard.overSince = 0;
        guard.clearSince = 0;
        Serial.println("# 心率告警已清除");
        break;
      case 'p': case 'P': printParams(); break;
      case 'd': case 'D': printSelfTest(); break;
      case 's': case 'S': scanI2C(); break;            // 扫描两条 I2C 总线
      case 'j': case 'J': haptics.jump(); break;
      case 'a': case 'A': haptics.alarm(); break;
      case 'o': case 'O': haptics.ok(); break;
      default: break;
    }
  }
}

// 应变片读数是否像“正常值”
const char* hxStateText() {
  if (!hx.ok) return "无信号";
  long a = strainRaw < 0 ? -strainRaw : strainRaw;
  if (a >= 8000000L) return "饱和-桥路开路";
  if (a <= 1) return "通信异常";
  if (a > 1000 && ((a & (a - 1)) == 0)) return "位错-接线不稳";
  if (a > 1000 && (((a + 1) & a) == 0)) return "位错-接线不稳";
  return "正常";
}

// 扫描两条 I2C 总线，看模块到底有没有应答（腿总线 4/5，心率总线 8/9）
void scanI2C() {
  Serial.println("# ---------- I2C 扫描 ----------");
  Serial.printf("# 腿总线  SDA=%d SCL=%d @%dHz:", PIN_LEG_SDA, PIN_LEG_SCL, LEG_I2C_HZ);
  int n1 = 0;
  for (uint8_t a = 8; a < 120; a++) {
    Wire.beginTransmission(a);
    if (Wire.endTransmission() == 0) { Serial.printf(" 0x%02X", a); n1++; }
  }
  Serial.printf("   共 %d 个\n", n1);

  Serial.printf("# 心率/环总线 SDA=%d SCL=%d @%dHz:", PIN_I2C_SDA, PIN_I2C_SCL, I2C_HZ);
  int n2 = 0;
  for (uint8_t a = 8; a < 120; a++) {
    Wire1.beginTransmission(a);
    if (Wire1.endTransmission() == 0) { Serial.printf(" 0x%02X", a); n2++; }
  }
  Serial.printf("   共 %d 个\n", n2);
  Serial.println("# 腿 MPU6050 正常地址 0x68（AD0 接 3V3 则 0x69）");
  Serial.println("# ------------------------------");
}

void printParams() {
  Serial.println("# ---------- 当前参数 ----------");
  Serial.printf("# strainZero=%.0f  strainSpan=%.0f  sign=%d\n", strainZero, strainSpan, strainSign);
  Serial.printf("# pitchZero=%.1f  (raw pitch=%.1f)\n", pitchZero, pitchLp);
  Serial.printf("# FSR A: idle=%.0f level=%.0f   FSR B: idle=%.0f level=%.0f\n",
                fsrIdleA, fsrLevelA, fsrIdleB, fsrLevelB);
  Serial.printf("# deform=%.3f  yaw=%.1f  step=%d  hr=%d\n", deformLp, yawDeg, step.cadence, guard.bpm);
}

void printSelfTest() {
  Serial.println("# ---------- 硬件自检 ----------");
  Serial.printf("# 环上 MPU : %s  addr=0x%02X\n", ringOk ? "OK" : "FAIL", ringMpu.addr);
  Serial.printf("# 腿上 MPU : %s  addr=0x%02X\n", legOk ? "OK" : "FAIL", legMpu.addr);
  Serial.printf("# 心率模块 : %s  PART_ID=0x%02X\n", hrOk ? "OK" : "FAIL", heart.partId);
  Serial.printf("# 应变片   : %s  raw=%ld delta=%ld\n", hx.ok ? "OK" : "FAIL", strainRaw, strainDelta);
  Serial.printf("#   FSR A raw=%.0f  FSR B raw=%.0f\n", readFsr(PIN_FSR_A), readFsr(PIN_FSR_B));
  Serial.printf("# 手指     : %s  hr=%d\n", guard.finger ? "ON" : "OFF", guard.bpm);
  Serial.printf("# 帧号=%lu  已运行 %lu 秒\n", seq, millis() / 1000);
}

// ============================================================
//  上行帧
// ============================================================
void sendFrame() {
  int btn = 0;
  if (fsrAOn) btn |= 0x01;
  if (fsrBOn) btn |= 0x02;
  if (keyA.stable) btn |= 0x04;
  if (keyB.stable) btn |= 0x08;

  int flags = 0;
  if (ringOk) flags |= 0x01;
  if (legOk) flags |= 0x02;
  if (hrOk) flags |= 0x04;
  if (hx.ok) flags |= 0x08;
  if (guard.finger) flags |= 0x10;
  if (guard.warnFlag) flags |= 0x20;
  if (guard.dangerFlag) flags |= 0x40;
  if (step.walking) flags |= 0x80;
  if (calMode != CAL_NONE) flags |= 0x100;

  Serial.print('$');
  Serial.print(seq++);
  Serial.print(',');
  Serial.print(deformLp, 3);
  Serial.print(',');
  Serial.print(pitchLp - (pitchZeroValid ? pitchZero : 0.0f), 1);
  Serial.print(',');
  Serial.print(rollLp, 1);
  Serial.print(',');
  Serial.print(yawDeg, 1);
  Serial.print(',');
  Serial.print(strainDelta);
  Serial.print(',');
  Serial.print(step.cadence);
  Serial.print(',');
  Serial.print(guard.bpm);
  Serial.print(',');
  Serial.print(btn);
  Serial.print(',');
  Serial.print(flags);
  Serial.print(',');
  Serial.print(legMagOut, 2);     // 第 11 字段：腿上加速度模长（调试）
  Serial.print(',');
  Serial.print(strainJitter);     // 第 12 字段：应变片抖动（调试）
  Serial.print(',');
  Serial.print(step.lastS, 3);    // 第 13 字段：踏步带通信号（调试）
  Serial.print(',');
  Serial.print(step.lastThr, 3);  // 第 14 字段：踏步阈值（调试）
  Serial.print(',');
  Serial.print(legOkPct);         // 第 15 字段：腿上 MPU 读取成功率（%）
  Serial.println();
}
// ============================================================
//  loop
// ============================================================
void loop() {
  handleDownlink();
  updateCalibration();

  unsigned long now = millis();
  unsigned long dtUs = micros() - lastMicros;
  lastMicros = micros();
  float dt = dtUs * 1e-6f;
  if (dt > 0.2f) dt = 0.2f;

  // ---- 采样节拍 ----
  if (now - lastSampleMs >= (1000 / SAMPLE_HZ)) {
    lastSampleMs = now;

    sampleFsr();
    sampleRingMpu(dt);
    sampleStrain();

    // 腿上 MPU → 踏步
    if (legOk) {
      float ax, ay, az, gx, gy, gz;
      // 腿上 I2C 很容易读到全 0 / 刷错的样本，同一次多读几次，取第一个合理的
      bool got = false;
      float lm = 0;
      for (int k = 0; k < 3 && !got; k++) {
        if (legMpu.read(&ax, &ay, &az, &gx, &gy, &gz)) {
          lm = sqrtf(ax * ax + ay * ay + az * az);
          if (lm > 0.3f && lm < 2.5f) got = true;
        }
      }
      legCntAll++;
      if (got) {
        legCntOk++;
        legFailStreak = 0;
        step.update(ax, ay, az, dt);
        legMagOut = lm;
      } else if (++legFailStreak > 60) {
        legOk = false;
        Serial.println("# 腿上 MPU 连续读失败，准备重连");
      }
    }

    // 心率
    if (hrOk) {
      heart.poll();
      updateHeartGuard();
    }

    // 按键
    if (!keyAStuck) updateKey(keyA, PIN_KEY_A);
    updateKey(keyB, PIN_KEY_B);

    // 长按功能
    if (!keyAStuck && keyLongJustFired(keyA)) {
      startStrainCal();
    }
    if (keyLongJustFired(keyB)) {
      guard.level = 0;
      guard.warnFlag = false;
      guard.dangerFlag = false;
      guard.overSince = 0;
      haptics.ok();
      Serial.println("# 长按清零心率告警");
    }

    sendFrame();
  }

  // ---- 马达超时 ----
  motorL.update();
  motorR.update();

  // ---- 传感器断线重连（每 2 秒试一次）----
  if (!ringOk && now - lastRingRetry > 2000) {
    lastRingRetry = now;
    ringOk = ringMpu.init();
    if (ringOk) { winN = 0; Serial.printf("# 环上 MPU 重连成功 0x%02X\n", ringMpu.who); }
  }
  if (!legOk && now - lastLegRetry > 2000) {
    lastLegRetry = now;
    legOk = legMpu.begin();
    if (legOk) { step.reset(); Serial.printf("# 腿上 MPU 重连成功 0x%02X\n", legMpu.who); }
  }
  if (!hrOk && now - lastHrRetry > 3000) {
    lastHrRetry = now;
    hrOk = heart.begin();
    if (hrOk) Serial.printf("# 心率模块重连成功 0x%02X\n", heart.partId);
  }

  // ---- LED ----
  LedState s;
  if (calMode != CAL_NONE) s = LED_CAL;
  else if (guard.dangerFlag) s = LED_WARN;
  else if (!ringOk && !hx.ok) s = LED_FAULT;
  else if (Serial) s = LED_READY;
  else s = LED_WAIT;
  led.set(s);
  led.update();

  // ---- 调试行（每秒一行，串口监视器看得清）----
  if (now - lastDebugMs >= 1000) {
    lastDebugMs = now;
    Serial.printf("# 环MPU[17/18]:%s  腿MPU[4/5]:%s  心率[8/9]:%s\n",
                  ringOk ? "OK" : "--", legOk ? "OK" : "--", hrOk ? "OK" : "--");
    Serial.printf("# HX711[15/16]=%ld (%s)   挤压=%.2f  步频=%d  心率=%d\n",
                  strainRaw, hxStateText(), deformLp, step.cadence, guard.bpm);
    legOkPct = (legCntAll > 0) ? (int)(100UL * legCntOk / legCntAll) : 0;
    Serial.printf("# 腿读成功率=%d%%   腿|a|=%.2fg  踏步s=%.3f thr=%.3f\n",
                  legOkPct, legMagOut, step.lastS, step.lastThr);
    legCntOk = 0; legCntAll = 0;
    Serial.printf("# 姿态 pitch=%.1f yaw=%.1f  环速=%.1f 零偏=%.1f 环率=%.1f  FSR=%d%d  flags=0x%03X\n",
                  pitchLp - (pitchZeroValid ? pitchZero : 0.0f), yawDeg,
                  yawRateRaw, yawBiasProj, yawRateLp,
                  fsrAOn ? 1 : 0, fsrBOn ? 1 : 0,
                  (ringOk ? 1 : 0) | (legOk ? 2 : 0) | (hrOk ? 4 : 0) | (hx.ok ? 8 : 0) |
                  (guard.finger ? 16 : 0) | (guard.warnFlag ? 32 : 0) | (guard.dangerFlag ? 64 : 0) |
                  (step.walking ? 128 : 0));
  }
}
