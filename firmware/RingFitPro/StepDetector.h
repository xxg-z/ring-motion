/*
 * StepDetector.h —— 原地踏步检测（腿上 MPU6050）
 * ------------------------------------------------------------
 * 核心思路：只用【加速度模长】
 *     mag = sqrt(ax²+ay²+az²)
 * 因为重力总是 1g，走路/踏步时身体上下起伏会让 mag 在 1g 上下摆动；
 * 用模长做检测，MPU 在腿上怎么贴（正贴、反贴、侧贴）都不影响，不用标定朝向。
 *
 * 信号链：
 *   mag → 慢速低通(≈0.15Hz)得重力基线 → 相减得动态量 d
 *        → 一阶高通 0.7Hz（去身体前倾等慢变化）
 *        → 一阶低通 4.5Hz（去高频抖动）
 *        → 自适应阈值峰值检测 + 260ms 不应期
 *   相邻两步的间隔 → 步频 cadence（步/分）
 *   900ms 没检测到步 → 判为停下
 *
 * 输出：
 *   cadence  0~200 步/分（0 = 没在走）
 *   walking  是否在走
 *   forward  0~1，可直接当游戏里的前进力度（60步/分≈0.45，120步/分=1.0）
 */
#pragma once
#include <Arduino.h>
#include "Config.h"

class StepDetector {
public:
  // ---------- 对外结果 ----------
  int cadence = 0;        // 步/分
  bool walking = false;
  float forward = 0.0f;   // 0~1
  float magG = 1.0f;      // 当前加速度模长（g），调试用
  float lastS = 0.0f;     // 调试：带通后的信号
  float lastThr = 0.0f;   // 调试：当前阈值
  float lastPeak = 0.0f;  // 调试：滑动峰值
  unsigned long stepCount = 0;

  void reset() {
    cadence = 0; walking = false; forward = 0;
    m_Gravity = 1.0f; m_Hp = 0; m_Lp = 0; m_PrevD = 0;
    m_PeakMax = 0; m_Above = false; m_AboveNeg = false;
    m_LastStep = 0; m_Interval = 0; stepCount = 0;
  }

  // 每个样本调用一次。dt 单位秒。
  void update(float ax, float ay, float az, float dt) {
    if (dt <= 0) dt = 0.0166f;
    if (dt > 0.25f) dt = 0.25f;

    float mag = sqrtf(ax * ax + ay * ay + az * az);
    magG = mag;

    // ---- 重力基线（截止 ≈0.15Hz）----
    float aSlow = 1.0f - expf(-2.0f * PI * 0.15f * dt);
    m_Gravity += aSlow * (mag - m_Gravity);
    float d = mag - m_Gravity;

    // ---- 一阶高通 0.7Hz：去慢变化 ----
    float aHp = expf(-2.0f * PI * 0.7f * dt);
    m_Hp = aHp * (m_Hp + d - m_PrevD);
    m_PrevD = d;

    // ---- 一阶低通 4.5Hz：去高频 ----
    float aLp = 1.0f - expf(-2.0f * PI * 4.5f * dt);
    m_Lp += aLp * (m_Hp - m_Lp);
    float s = m_Lp;

    // ---- 峰值跟踪（自适应阈值）----
    float absS = fabsf(s);
    if (absS > m_PeakMax) m_PeakMax = absS;
    // 每秒衰减约 30%（时间常数 ≈2.8s）
    m_PeakMax *= expf(-dt / 2.8f);
    if (m_PeakMax < 0.06f) m_PeakMax = 0.06f;   // 0.06g 以下当噪声

    float thr = m_PeakMax * 0.45f;
    lastS = s;
    lastThr = thr;
    lastPeak = m_PeakMax;
    unsigned long now = millis();

    if (!m_Above && s > thr) {
      m_Above = true;
      if (now - m_LastStep > STEP_MIN_INTERVAL_MS) {
        if (m_LastStep != 0) {
          unsigned long iv = now - m_LastStep;
          int inst = (int)(60000UL / iv);
          if (inst >= 30 && inst <= 230) {
            m_Interval = (m_Interval == 0) ? inst : (int)(m_Interval * 0.6f + inst * 0.4f);
            cadence = (int)(cadence * (1.0f - STEP_SMOOTH) + inst * STEP_SMOOTH);
            stepCount++;
          }
        }
        m_LastStep = now;
      }
    } else if (m_Above && s < thr * 0.4f) {
      m_Above = false;
    }

    // 负峰也算一次（有些人踏步是往下压更明显），但要求是真的过峰
    if (!m_AboveNeg && s < -thr) {
      m_AboveNeg = true;
      if (now - m_LastStep > STEP_MIN_INTERVAL_MS && m_LastStep != 0) {
        unsigned long iv = now - m_LastStep;
        int inst = (int)(60000UL / iv);
        if (inst >= 30 && inst <= 230) {
          m_Interval = (m_Interval == 0) ? inst : (int)(m_Interval * 0.6f + inst * 0.4f);
          cadence = (int)(cadence * (1.0f - STEP_SMOOTH) + inst * STEP_SMOOTH);
          stepCount++;
        }
        m_LastStep = now;
      }
    } else if (m_AboveNeg && s > -thr * 0.4f) {
      m_AboveNeg = false;
    }

    // ---- 停走判定 ----
    if (m_LastStep == 0 || now - m_LastStep > STEP_TIMEOUT_MS) {
      // 慢慢衰减，避免一停就“急刹”
      cadence = (int)(cadence * 0.85f);
      if (cadence < 8) cadence = 0;
    }

    walking = cadence >= STEP_CADENCE_MIN;

    // ---- 步频 → 前进力度 ----
    float f = 0.0f;
    if (walking) {
      // 60 步/分 → 0.45，100 步/分 → 0.78，130 步/分以上 → 1.0
      f = (cadence - 40.0f) / 90.0f;
      f = constrain(f, 0.15f, 1.0f);
    }
    forward += (f - forward) * (1.0f - expf(-10.0f * dt));
  }

private:
  float m_Gravity = 1.0f;
  float m_PrevD = 0.0f;
  float m_Hp = 0.0f;
  float m_Lp = 0.0f;
  float m_PeakMax = 0.0f;
  bool  m_Above = false;
  bool  m_AboveNeg = false;
  unsigned long m_LastStep = 0;
  int   m_Interval = 0;
};
