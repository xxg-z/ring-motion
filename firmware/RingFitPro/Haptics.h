/*
 * Haptics.h —— 双振动马达 + 状态 LED（全部非阻塞）
 * ------------------------------------------------------------
 * 马达驱动方式（实物实测过的接法，别改）：
 *   马达一端 → 驱动模块 VCC(3V3)，另一端 → OUTn，INn 给高电平。
 *   接在 OUT 和 GND 之间是永远不会转的 —— 最初“没反应”就是这个原因。
 *   所以这里 PWM 输出的是“高电平占空比”，不是低边开关。
 *
 * 两个马达故意用不同频率区分：
 *   左马达 20kHz（安静）、右马达 20kHz
 * 需要“哪里震”时用左/右单独震，做方向提示。
 */
#pragma once
#include <Arduino.h>
#include "Config.h"

class Motor {
public:
  int pin = -1;
  int val = 0;
  unsigned long offAt = 0;
  bool running = false;

  void begin(int p) {
    pin = p;
    ledcAttach(pin, MOTOR_PWM_HZ, MOTOR_PWM_BITS);
    ledcWrite(pin, 0);
  }

  // val: 0~255，ms: 持续毫秒（0 = 用默认 300，>MOTOR_MAX_MS 会被夹住）
  void pulse(int v, unsigned long ms) {
    if (pin < 0) return;
    if (ms == 0) ms = 300;
    if (ms > MOTOR_MAX_MS) ms = MOTOR_MAX_MS;
    v = constrain(v, 0, 255);
    if (v == 0) { stop(); return; }
    val = v;
    ledcWrite(pin, val);
    offAt = millis() + ms;
    running = true;
  }

  void stop() {
    if (pin < 0) return;
    ledcWrite(pin, 0);
    val = 0;
    running = false;
  }

  void update() {
    if (running && (long)(millis() - offAt) >= 0) stop();
  }
};

// ============================================================
// 状态 LED：一眼看出板子在什么状态
//   慢闪(1Hz)      等待上位机连接（桥接没开 / 串口没打开）
//   常亮           正常工作中
//   快闪(4Hz)      心率超限告警
//   双闪           标定/设置中
//   三连短闪       传感器异常（环上 MPU 或应变片没读到）
// ============================================================
enum LedState { LED_BOOT, LED_WAIT, LED_READY, LED_WARN, LED_CAL, LED_FAULT };

class StatusLed {
public:
  int pin = -1;
  LedState state = LED_BOOT;

  void begin(int p) {
    pin = p;
    pinMode(pin, OUTPUT);
    digitalWrite(pin, LOW);
  }

  void set(LedState s) {
    if (s == state) return;
    state = s;
    m_T0 = millis();
  }

  void update() {
    if (pin < 0) return;
    unsigned long t = millis() - m_T0;
    bool on = false;

    switch (state) {
      case LED_BOOT:  on = (t % 1000) < 120; break;
      case LED_WAIT:  on = (t % 1000) < 120; break;                 // 1Hz 短亮
      case LED_READY: on = true; break;
      case LED_WARN:  on = (t % 250) < 125; break;                  // 4Hz 方波
      case LED_CAL:   on = ((t % 600) < 200) || ((t % 600) >= 300 && (t % 600) < 500); break; // 双闪
      case LED_FAULT: {
        unsigned long p = t % 1500;
        on = (p < 90) || (p >= 200 && p < 290) || (p >= 400 && p < 490);   // 三连短闪
        break;
      }
    }
    digitalWrite(pin, on ? HIGH : LOW);
  }

private:
  unsigned long m_T0 = 0;
};

// ============================================================
// 手柄马达“提示音”库：给游戏调用，几个常用手感模板
// ============================================================
class HapticDirector {
public:
  Motor *left = nullptr;
  Motor *right = nullptr;

  void attach(Motor *l, Motor *r) { left = l; right = r; }

  // 攻击命中：两下短促的强震
  void hit() {
    if (left) left->pulse(200, 90);
    if (right) right->pulse(200, 90);
  }

  // 跳跃：弱的单次
  void jump() {
    if (left) left->pulse(120, 120);
    if (right) right->pulse(120, 120);
  }

  // 受到伤害：左右交替，模拟心跳
  void hurt() {
    if (left) left->pulse(230, 160);
  }

  // 心率告警：两声长震
  void alarm() {
    if (left) left->pulse(255, 350);
    if (right) right->pulse(255, 350);
  }

  // 交互成功：右侧轻震
  void ok() {
    if (right) right->pulse(150, 80);
  }
};
