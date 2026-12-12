/*
 * SoftMpu.h —— 用软件 I2C（bit-bang）驱动 MPU6050/6500
 * ------------------------------------------------------------
 * 为什么需要它：
 *   ESP32-S3 只有两组硬件 I2C。这套硬件里
 *     腿上 MPU → GPIO4/5（硬件 I2C0）
 *     心率     → GPIO8/9（硬件 I2C1）
 *   环上 MPU 换到了 GPIO17/18，已经没有第三组硬件 I2C 可用了，
 *   于是用软件 I2C 直接翻转引脚。实测 40kHz 下读 14 字节约 1.3ms，
 *   60Hz 采样完全够。
 *
 * 与硬件 I2C 相比的代价：慢一点、占用一点 CPU；好处是任意引脚都能用，
 * 而且不受 S3 上 Wire1 路由限制的影响。
 */
#pragma once
#include <Arduino.h>
#include "driver/gpio.h"

class SoftMpu {
public:
  int sda = -1, scl = -1;
  uint8_t addr = 0x68;
  uint8_t who = 0;
  bool ok = false;

  void begin(int sdaPin, int sclPin) {
    sda = sdaPin;
    scl = sclPin;
    gpio_set_pull_mode((gpio_num_t)sda, GPIO_PULLUP_ONLY);
    gpio_set_pull_mode((gpio_num_t)scl, GPIO_PULLUP_ONLY);
    pinMode(sda, INPUT_PULLUP);
    pinMode(scl, INPUT_PULLUP);
    delay(5);
  }

  // 探测 0x68 / 0x69 并完成初始化
  bool init() {
    ok = false;
    if (sda < 0) return false;

    const uint8_t cand[2] = {0x68, 0x69};
    bool found = false;
    for (uint8_t i = 0; i < 2; i++) {
      addr = cand[i];
      uint8_t id = 0;
      if (readRegs(0x75, &id, 1)) { who = id; found = true; break; }
    }
    if (!found) return false;

    writeReg(0x6B, 0x00); delay(20);   // 退出睡眠
    writeReg(0x6B, 0x01); delay(20);   // 时钟源 = X 轴陀螺 PLL
    writeReg(0x1C, 0x00);              // 加速度 ±2g
    writeReg(0x1B, 0x08);              // 陀螺 ±500dps
    writeReg(0x1A, 0x03);              // DLPF 44Hz
    writeReg(0x19, 0x04);              // 采样率 200Hz
    writeReg(0x23, 0x00);              // 关 FIFO
    delay(30);

    uint8_t b[6];
    ok = readRegs(0x3B, b, 6);
    return ok;
  }

  bool read(float *ax, float *ay, float *az, float *gx, float *gy, float *gz) {
    if (!ok) return false;
    uint8_t b[14];
    bool got = false;
    for (int attempt = 0; attempt < 3 && !got; attempt++) {
      got = readRegs(0x3B, b, 14);
    }
    if (!got) return false;

    int16_t rax = (int16_t)((b[0] << 8) | b[1]);
    int16_t ray = (int16_t)((b[2] << 8) | b[3]);
    int16_t raz = (int16_t)((b[4] << 8) | b[5]);
    int16_t rgx = (int16_t)((b[8] << 8) | b[9]);
    int16_t rgy = (int16_t)((b[10] << 8) | b[11]);
    int16_t rgz = (int16_t)((b[12] << 8) | b[13]);

    const float A = 16384.0f;
    const float G = 65.5f;
    *ax = rax / A; *ay = ray / A; *az = raz / A;
    *gx = rgx / G; *gy = rgy / G; *gz = rgz / G;
    return true;
  }

private:
  // ---------------- 基础时序 ----------------
  inline void sdaLow()  { pinMode(sda, OUTPUT); digitalWrite(sda, LOW); }
  inline void sdaHigh() { pinMode(sda, INPUT_PULLUP); }
  inline void sclLow()  { pinMode(scl, OUTPUT); digitalWrite(scl, LOW); }
  inline void sclHigh() { pinMode(scl, INPUT_PULLUP); delayMicroseconds(4); }

  void start() { sdaHigh(); sclHigh(); delayMicroseconds(4); sdaLow(); delayMicroseconds(4); sclLow(); delayMicroseconds(2); }
  void stop()  { sdaLow(); delayMicroseconds(2); sclHigh(); delayMicroseconds(4); sdaHigh(); delayMicroseconds(4); }

  bool writeByte(uint8_t b) {
    for (int i = 0; i < 8; i++) {
      if (b & 0x80) sdaHigh(); else sdaLow();
      b <<= 1;
      delayMicroseconds(2);
      sclHigh();
      sclLow();
      delayMicroseconds(2);
    }
    sdaHigh(); delayMicroseconds(2);
    sclHigh();
    bool ack = (digitalRead(sda) == LOW);
    sclLow(); delayMicroseconds(2);
    return ack;
  }

  uint8_t readByte(bool ack) {
    uint8_t v = 0;
    sdaHigh();
    for (int i = 0; i < 8; i++) {
      v <<= 1;
      sclHigh();
      if (digitalRead(sda)) v |= 1;
      sclLow(); delayMicroseconds(2);
    }
    if (ack) sdaLow(); else sdaHigh();
    sclHigh(); sclLow(); delayMicroseconds(2);
    sdaHigh();
    return v;
  }

  bool writeReg(uint8_t reg, uint8_t val) {
    start();
    if (!writeByte(addr << 1)) { stop(); return false; }
    if (!writeByte(reg)) { stop(); return false; }
    if (!writeByte(val)) { stop(); return false; }
    stop();
    return true;
  }

  bool readRegs(uint8_t reg, uint8_t *buf, uint8_t n) {
    start();
    if (!writeByte(addr << 1)) { stop(); return false; }
    if (!writeByte(reg)) { stop(); return false; }
    start();
    if (!writeByte((addr << 1) | 1)) { stop(); return false; }
    for (uint8_t i = 0; i < n; i++) buf[i] = readByte(i < n - 1);
    stop();
    return true;
  }
};
