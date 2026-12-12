/*
 * Mpu6050.h —— MPU6050 / MPU6500 驱动
 * ------------------------------------------------------------
 * 支持两种通信方式：
 *   1) 硬件 I2C：attach(&Wire, sda, scl)      —— 速度快，适合腿上那颗
 *   2) 软件 I2C：attachBitBang(sda, scl)      —— 不占 I2C 控制器，任何 GPIO 都能用
 *      （ESP32-S3 的 Wire1 路由不到某些引脚，环上那颗换到 17/18 后就用这种方式）
 *
 * 为什么软件 I2C 也能跑 60Hz：
 *   14 字节 × 9 bit × 8us ≈ 1ms，占 16.7ms 周期的 6%，完全够。
 */
#pragma once
#include <Arduino.h>
#include <Wire.h>
#include "driver/gpio.h"

class Mpu6050 {
public:
  TwoWire *bus = nullptr;
  uint8_t addr = 0x68;
  uint8_t who = 0;
  bool ok = false;
  bool useBB = false;
  int sdaPin = -1, sclPin = -1;

  void attach(TwoWire *b, int sda, int scl) {
    bus = b; sdaPin = sda; sclPin = scl; useBB = false;
  }

  void attachBitBang(int sda, int scl) {
    sdaPin = sda; sclPin = scl; useBB = true; bus = nullptr;
  }

  // 打开总线（可重复调用，用于断线重连）
  bool beginBus(uint32_t hz) {
    if (useBB) {
      pinMode(sdaPin, INPUT_PULLUP);
      pinMode(sclPin, INPUT_PULLUP);
      delay(2);
      return true;
    }
    if (!bus) return false;
    bus->begin(sdaPin, sclPin);
    bus->setClock(hz);
    bus->setTimeOut(50);
    // 模块没板载上拉时，必须手动打开 S3 的 GPIO 内部上拉
    gpio_set_pull_mode((gpio_num_t)sdaPin, GPIO_PULLUP_ONLY);
    gpio_set_pull_mode((gpio_num_t)sclPin, GPIO_PULLUP_ONLY);
    return true;
  }

  bool writeReg(uint8_t reg, uint8_t val) {
    if (useBB) {
      bbStart();
      bool ok1 = bbWrite(addr << 1);
      bool ok2 = bbWrite(reg);
      bool ok3 = bbWrite(val);
      bbStop();
      return ok1 && ok2 && ok3;
    }
    if (!bus) return false;
    bus->beginTransmission(addr);
    bus->write(reg);
    bus->write(val);
    return bus->endTransmission() == 0;
  }

  bool readRegs(uint8_t reg, uint8_t *buf, uint8_t n) {
    if (useBB) return bbReadRegs(reg, buf, n);
    if (!bus) return false;
    bus->beginTransmission(addr);
    bus->write(reg);
    if (bus->endTransmission(false) != 0) return false;
    if (bus->requestFrom((int)addr, (int)n) != (int)n) return false;
    for (uint8_t i = 0; i < n; i++) buf[i] = bus->read();
    return true;
  }

  // 兼容写法：begin(sda,scl) 直接绑定软件 I2C 并准备总线
  bool begin(int sda, int scl) {
    attachBitBang(sda, scl);
    return beginBus(100000);
  }

  // 兼容写法：init() 真正探测芯片并下发配置
  bool init() {
    ok = false;
    return begin();
  }

  // 返回 true 表示初始化成功
  bool begin() {
    ok = false;
    if (!beginBus(100000)) return false;

    // 自动认地址：AD0 悬空/接地 0x68，AD0 接 3V3 是 0x69
    const uint8_t cand[2] = {0x68, 0x69};
    bool found = false;
    for (uint8_t i = 0; i < 2; i++) {
      addr = cand[i];
      uint8_t w = 0;
      if (readRegs(0x75, &w, 1)) { who = w; found = true; break; }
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

  // 一次读 14 字节：acc(6) + temp(2) + gyro(6)
  bool read(float *ax, float *ay, float *az, float *gx, float *gy, float *gz) {
    if (!ok) return false;
    uint8_t b[14];
    bool got = false;
    for (int attempt = 0; attempt < 3 && !got; attempt++) {
      got = readRegs(0x3B, b, 14);
      if (!got) delayMicroseconds(300);
    }
    if (!got) return false;

    int16_t rax = (int16_t)((b[0] << 8) | b[1]);
    int16_t ray = (int16_t)((b[2] << 8) | b[3]);
    int16_t raz = (int16_t)((b[4] << 8) | b[5]);
    int16_t rgx = (int16_t)((b[8] << 8) | b[9]);
    int16_t rgy = (int16_t)((b[10] << 8) | b[11]);
    int16_t rgz = (int16_t)((b[12] << 8) | b[13]);

    const float A = 16384.0f;  // ±2g
    *ax = rax / A; *ay = ray / A; *az = raz / A;
    const float G = 65.5f;     // ±500dps
    *gx = rgx / G;
    *gy = rgy / G;
    *gz = rgz / G;
    return true;
  }

private:
  // ---------------- 软件 I2C ----------------
  inline void bbSdaLow()  { pinMode(sdaPin, OUTPUT); digitalWrite(sdaPin, LOW); }
  inline void bbSdaHigh() { pinMode(sdaPin, INPUT_PULLUP); }
  inline void bbSclLow()  { pinMode(sclPin, OUTPUT); digitalWrite(sclPin, LOW); }
  inline void bbSclHigh() { pinMode(sclPin, INPUT_PULLUP); delayMicroseconds(3); }

  void bbStart() { bbSdaHigh(); bbSclHigh(); delayMicroseconds(3); bbSdaLow(); delayMicroseconds(3); bbSclLow(); delayMicroseconds(2); }
  void bbStop()  { bbSdaLow(); delayMicroseconds(2); bbSclHigh(); delayMicroseconds(3); bbSdaHigh(); delayMicroseconds(3); }

  bool bbWrite(uint8_t b) {
    for (int i = 0; i < 8; i++) {
      if (b & 0x80) bbSdaHigh(); else bbSdaLow();
      b <<= 1;
      delayMicroseconds(2);
      bbSclHigh();
      bbSclLow();
      delayMicroseconds(2);
    }
    bbSdaHigh(); delayMicroseconds(2);
    bbSclHigh();
    bool ack = (digitalRead(sdaPin) == LOW);
    bbSclLow(); delayMicroseconds(2);
    return ack;
  }

  uint8_t bbRead(bool ack) {
    uint8_t v = 0;
    bbSdaHigh();
    for (int i = 0; i < 8; i++) {
      v <<= 1;
      bbSclHigh();
      if (digitalRead(sdaPin)) v |= 1;
      bbSclLow(); delayMicroseconds(2);
    }
    if (ack) bbSdaLow(); else bbSdaHigh();
    bbSclHigh(); bbSclLow(); delayMicroseconds(2);
    bbSdaHigh();
    return v;
  }

  bool bbReadRegs(uint8_t reg, uint8_t *buf, uint8_t n) {
    bbStart();
    if (!bbWrite(addr << 1)) { bbStop(); return false; }
    if (!bbWrite(reg)) { bbStop(); return false; }
    bbStart();
    if (!bbWrite((addr << 1) | 1)) { bbStop(); return false; }
    for (uint8_t i = 0; i < n; i++) buf[i] = bbRead(i < n - 1);
    bbStop();
    return true;
  }
};
