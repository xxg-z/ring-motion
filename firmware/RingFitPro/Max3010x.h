/*
 * Max3010x.h —— MAX30102 心率检测（裸寄存器 + 自带 BPM 算法）
 * ------------------------------------------------------------
 * 不用 SparkFun 库的原因：它的 readSensor() 是阻塞式 100Hz 轮询，
 * 会和双 MPU 抢总线；而且我们只需要 IR 通道算 BPM，不需要血氧。
 *
 * 工作方式：
 *   芯片按 100Hz 自动把样本塞进 FIFO（32 深，4 样本平均）；
 *   主循环每次调用 poll() 把 FIFO 里攒下的样本一次读空，
 *   每个样本过一遍带通 + 自适应峰值检测，得到心跳间隔。
 *   —— 这样即使主循环偶尔被 HX711 占用，也不会丢样本。
 *
 * 接线：VIN → 3V3，GND → GND，SDA → GPIO8，SCL → GPIO9（和环上 MPU 并联）
 *       地址固定 0x57，不会和 MPU 的 0x68 打架。
 */
#pragma once
#include <Arduino.h>
#include <Wire.h>

class Max30102 {
public:
  TwoWire *bus = nullptr;
  uint8_t addr = 0x57;
  bool ok = false;
  uint8_t partId = 0;

  // ---------- 对外结果 ----------
  int bpm = 0;              // 0 = 还没算出来 / 没贴手指
  bool fingerOn = false;    // 是否检测到手指
  long irDc = 0;            // IR 直流分量（贴手指后典型 5万~12万）
  bool beatThisPoll = false;

  void attach(TwoWire *b) { bus = b; }

  bool begin() {
    ok = false;
    if (!bus) return false;

    // 先看看芯片在不在
    uint8_t id = 0;
    if (!readRegs(0xFF, &id, 1)) return false;
    partId = id;
    if (id != 0x15 && id != 0x11) {
      // 0x15 = MAX30102/30105，0x11 = MAX30100。别的值基本是没接上
      if (id == 0x00 || id == 0xFF) return false;
    }

    writeReg(0x09, 0x40);          // 软复位
    delay(30);
    unsigned long t0 = millis();
    uint8_t mode = 0xFF;
    while (millis() - t0 < 200) {
      if (readRegs(0x09, &mode, 1) && (mode & 0x40) == 0) break;
      delay(5);
    }

    writeReg(0x09, 0x03);          // SpO2 模式：RED + IR 双通道
    writeReg(0x0A, 0x27);          // 4096nA 量程 / 100Hz / 411us 脉宽
    writeReg(0x0C, 0x32);          // RED 电流 ~10mA
    writeReg(0x0D, 0x32);          // IR  电流 ~10mA
    // 0x5F = 4 样本平均 + **rollover 使能** + almost-full 15
    // ★不能写 0x4F：rollover 关掉后 FIFO 一满就停止采样，心率会永久卡死
    writeReg(0x08, 0x5F);
    writeReg(0x04, 0x00);          // 写指针归零
    writeReg(0x05, 0x00);          // 溢出计数归零（不清它芯片可能不再采样）
    writeReg(0x06, 0x00);          // 读指针归零
    delay(10);

    // 清一次中断标志
    uint8_t dummy[2];
    readRegs(0x00, dummy, 2);

    ok = true;
    return true;
  }

  // 主循环每帧调用一次（60Hz）。返回 false 表示这次没拿到新样本
  bool poll() {
    beatThisPoll = false;
    if (!ok) return false;

    // 看门狗：连续 3 秒一个样本都没有 -> 重新配置（FIFO 停摆时自愈）
    if (m_LastDataMs != 0 && millis() - m_LastDataMs > 3000) {
      m_LastDataMs = millis();
      configure();
      return false;
    }

    uint8_t ptrs[3];
    if (!readRegs(0x04, ptrs, 3)) return false;
    uint8_t wr = ptrs[0] & 0x1F;
    uint8_t rd = ptrs[2] & 0x1F;
    int n = (int)wr - (int)rd;
    if (n < 0) n += 32;
    if (n == 0) return false;
    if (n > 8) n = 8;              // 一次别读太多（48 字节），给主循环留时间
    m_LastDataMs = millis();

    bus->beginTransmission(addr);
    bus->write(0x07);
    if (bus->endTransmission(false) != 0) return false;
    if (bus->requestFrom((int)addr, n * 6) != n * 6) return false;

    for (int i = 0; i < n; i++) {
      uint32_t red = ((uint32_t)bus->read() << 16) | ((uint32_t)bus->read() << 8) | bus->read();
      uint32_t ir  = ((uint32_t)bus->read() << 16) | ((uint32_t)bus->read() << 8) | bus->read();
      (void)red;
      processIr(ir & 0x03FFFF);
    }
    return true;
  }

  void resetBpm() {
    bpm = 0; m_LastBeat = 0; m_PeakMax = 0; m_Above = false;
    m_LastInterval = 0; m_Beats = 0;
  }

private:
  // ---------- BPM 算法状态 ----------
  float m_Dc = 0;
  float m_Lp = 0;
  float m_PeakMax = 0;
  bool  m_Above = false;
  unsigned long m_LastBeat = 0;
  int   m_LastInterval = 0;
  int   m_Beats = 0;
  unsigned long m_LastSampleMs = 0;
  unsigned long m_LastDataMs = 0;

  // 重新下发一遍采样配置（不动寄存器里的 LED 电流之外的东西）
  bool configure() {
    writeReg(0x09, 0x03);
    writeReg(0x0A, 0x27);
    writeReg(0x0C, 0x32);
    writeReg(0x0D, 0x32);
    writeReg(0x08, 0x5F);
    writeReg(0x05, 0x00);    // 清溢出计数
    writeReg(0x04, 0x00);
    writeReg(0x06, 0x00);
    return true;
  }

  bool writeReg(uint8_t reg, uint8_t val) {
    if (!bus) return false;
    bus->beginTransmission(addr);
    bus->write(reg);
    bus->write(val);
    return bus->endTransmission() == 0;
  }

  bool readRegs(uint8_t reg, uint8_t *buf, uint8_t n) {
    if (!bus) return false;
    bus->beginTransmission(addr);
    bus->write(reg);
    if (bus->endTransmission(false) != 0) return false;
    if (bus->requestFrom((int)addr, (int)n) != (int)n) return false;
    for (uint8_t i = 0; i < n; i++) buf[i] = bus->read();
    return true;
  }

  void processIr(uint32_t ir) {
    // 手指检出：IR 直流太低就是没贴手指（环境光 + 反射几乎没有）
    if (ir < 20000) {
      fingerOn = false;
      if (bpm != 0 && millis() - m_LastBeat > 3000) resetBpm();
      m_Dc = ir;
      irDc = (long)ir;
      return;
    }

    if (!fingerOn) {
      // 刚贴上：重新起算
      fingerOn = true;
      m_Dc = ir;
      m_Lp = 0;
      m_PeakMax = 0;
      m_Above = false;
      resetBpm();
      m_LastSampleMs = millis();
    }

    irDc = (long)m_Dc;

    // 去直流（0.5Hz 左右）→ 得到脉搏交流成分
    m_Dc += 0.008f * ((float)ir - m_Dc);
    float ac = (float)ir - m_Dc;

    // 低通 ~6Hz：把高频噪声压掉，保留脉搏主波（1~3Hz）
    m_Lp += 0.35f * (ac - m_Lp);

    // 自适应峰值跟踪（缓慢衰减）
    if (m_Lp > m_PeakMax) m_PeakMax = m_Lp;
    m_PeakMax *= 0.99985f;
    if (m_PeakMax < 8.0f) m_PeakMax = 8.0f;

    float thr = m_PeakMax * 0.55f;
    unsigned long now = millis();

    if (!m_Above && m_Lp > thr) {
      m_Above = true;
      unsigned long dt = now - m_LastBeat;
      // 300~2200ms 对应 27~200 bpm，区间外的当噪声
      if (m_LastBeat != 0 && dt > 300 && dt < 2200) {
        int inst = (int)(60000UL / dt);
        if (m_Beats == 0) bpm = inst;
        else bpm = (int)((bpm * 4 + inst) / 5);   // 平滑，免得数字乱跳

        int interval = (int)dt;
        if (m_LastInterval > 0 && abs(interval - m_LastInterval) > 400) {
          // 间隔突变（漏拍/抖动）→ 不做跳变，慢慢拉
          interval = (m_LastInterval + interval) / 2;
        }
        m_LastInterval = interval;
        m_Beats++;
        beatThisPoll = true;
      }
      m_LastBeat = now;
    } else if (m_Above && m_Lp < thr * 0.5f) {
      m_Above = false;
    }

    // 3 秒没心跳 → 数据不可信，清零重来
    if (m_LastBeat != 0 && now - m_LastBeat > 3000) {
      bpm = 0;
      m_Beats = 0;
      m_PeakMax = 0;
      m_Above = false;
    }
  }
};
