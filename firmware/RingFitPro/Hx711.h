/*
 * Hx711.h —— HX711 24 位称重 ADC（4 片应变片全桥）
 * ------------------------------------------------------------
 * 与常见的 HX711 库相比，这里只做两件关键改进：
 *   1) 非阻塞：tryRead() 只读“已经就绪”的那一个样本，没就绪立刻返回，
 *      主循环 60Hz 不会被 HX711 的 10Hz 拖慢（配合 80Hz 快速模式）
 *   2) 自带快速模式：给 SCK 一个 >60us 的高电平，HX711 切换到 80Hz 输出，
 *      挤压→游戏攻击的延迟从 100ms 降到 12.5ms，手感完全不同
 *
 * 接线：DT → GPIO15，SCK → GPIO16，VCC → 3V3，GND → GND（必须共地）
 * 桥路：E+ / E- 激励，A+ / A- 差分输出（4 片全桥：受拉片与受压片必须在对臂）
 */
#pragma once
#include <Arduino.h>

class Hx711 {
public:
  int dout = -1, sck = -1;
  bool ok = false;
  long lastRaw = 0;
  unsigned long lastReadMs = 0;
  unsigned long readCount = 0;

  void begin(int pinDout, int pinSck) {
    dout = pinDout; sck = pinSck;
    pinMode(sck, OUTPUT);
    digitalWrite(sck, LOW);
    pinMode(dout, INPUT);
  }

  // 切 80Hz 输出（HX711 只在复位后锁存 RATE 脚，所以必须用这位操作）
  void enableFastMode() {
    digitalWrite(sck, HIGH);
    delayMicroseconds(80);
    digitalWrite(sck, LOW);
    delayMicroseconds(20);
  }

  bool ready() const {
    return dout >= 0 && digitalRead(dout) == LOW;
  }

  // 读一个样本；返回 false 表示当前没数据（不等于坏掉）
  bool tryRead(long &out) {
    if (!ready()) return false;
    if (!readRaw(out)) return false;
    lastRaw = out;
    lastReadMs = millis();
    readCount++;
    ok = true;
    return true;
  }

  // 阻塞读若干个样本求平均（仅 setup / 标定时用）
  bool readAverage(int n, long &out) {
    long sum = 0;
    int got = 0;
    unsigned long t0 = millis();
    while (got < n && millis() - t0 < 1500) {
      long v;
      if (tryRead(v)) { sum += v; got++; }
      else delay(2);
    }
    if (got == 0) return false;
    out = sum / got;
    return true;
  }

private:
  bool readRaw(long &v) {
    long val = 0;
    // 注意：这里不能关中断。24 位读一次约 500us，而腿上 MPU 的硬件 I2C 只有 20kHz
    // （一个字节 450us），关中断会把那笔传输打断，导致腿 MPU 反复失败。
    // 毛刺改由 sampleStrain() 里的“连续三次吻合”过滤。
    for (int i = 0; i < 24; i++) {
      digitalWrite(sck, HIGH);
      delayMicroseconds(10);
      val = (val << 1) | (digitalRead(dout) == HIGH ? 1L : 0L);
      digitalWrite(sck, LOW);
      delayMicroseconds(10);
    }
    // 第 25 个脉冲：选择下一次转换的通道 A / 增益 128
    digitalWrite(sck, HIGH);
    delayMicroseconds(10);
    digitalWrite(sck, LOW);
    delayMicroseconds(10);
    if (val & 0x800000L) val |= ~0xFFFFFFL;   // 24 位补码符号扩展
    v = val;
    return true;
  }
};
