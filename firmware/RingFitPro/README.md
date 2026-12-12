# RingFitPro 固件

ESP32-S3 裸机固件，60 Hz 采集 6 路传感器并输出一行遥测帧。**不依赖任何第三方传感器库**（HX711、MPU6050、MAX30102 全部自己实现），便于控制时序和排查问题。

## 文件说明

| 文件 | 内容 |
|---|---|
| `RingFitPro.ino` | 主循环、定时调度、手势状态机、帧封装 |
| `Config.h` | 引脚定义、阈值、NVS 键名、版本号 |
| `Hx711.h` | 24 位位操作读取、去皮、三点标定 |
| `Mpu6050.h` | I2C 初始化、批量读寄存器、姿态解算入口 |
| `SoftMpu.h` | 腿部 IMU（第二路 I2C）与步频检测 |
| `StepDetector.h` | 步频算法 |
| `Max3010x.h` | 心率/血氧寄存器配置与采样 |
| `Haptics.h` | ULN2003 马达驱动与震动节奏 |

## 编译与烧写

1. Arduino IDE 安装 **esp32 by Espressif** 开发板包（core 3.x）
2. 选择板型 `ESP32S3 Dev Module`，Flash 16MB，PSRAM 打开
3. **把 build path 设成纯英文目录**（Preferences → 编译输出路径），中文路径会导致链接器报 `No such file or directory`
4. 打开 `RingFitPro.ino` 编译烧写，波特率 115200 查看输出

## 关键实现点

**① 每次读 ADC 前恢复上拉**

```c
static inline uint16_t readFsr(uint8_t pin) {
    pinMode(pin, INPUT_PULLUP);      // core 3.x 的 analogRead 会清掉上拉
    uint32_t acc = 0;
    for (int i = 0; i < 4; i++) acc += analogRead(pin);
    return acc / 4;
}
```

**② HX711 读取期间关中断**

24 个时钟约 500 μs，被 I2C 事务打断会导致位对齐错乱、读数偶发跳变几万码。

```c
noInterrupts();
for (int i = 0; i < 24; i++) { ... }
interrupts();
```

**③ yaw 投影积分**

```c
float n = sqrtf(ax*ax + ay*ay + az*az);
if (n > 0.5f) {
    float ux = ax/n, uy = ay/n, uz = az/n;     // 世界竖轴
    float rate = gx*ux + gy*uy + gz*uz;        // 投影，抑制横滚串扰
    if (mag < 3.0f) stillMs += dt*1000; else stillMs = 0;
    if (stillMs > 1500) gBias += 0.004f * (rate - gBias);
    yaw += (rate - gBias) * dt;
}
```

**④ 开机自动标定**

`setup()` 里用 2 s 窗口完成：应变片零点（64 样本排序后掐掉两端 25%）、FSR 松手阈值、陀螺零偏、pitch/yaw 归零，结果写入 NVS。

**⑤ 传感器自愈**

每 2 s 检查一次 `WHO_AM_I`，连续两次失败则重建 I2C 总线（SCL 打 9 个时钟解锁后重新 `begin`），支持热插拔。

## 已知问题

**HX711 采样率 10 SPS 导致挤压响应迟滞。**
`RATE` 引脚接地时 HX711 只有 10 Hz（100 ms 一次），加上读取采用忙等、去毛刺会丢弃大幅跳变，实测从挤压到串口输出 100–300 ms。改进方向：把 `RATE` 接 3.3 V 切到 80 SPS、读取改成就绪检查 + 非阻塞采样、去毛刺改为连续 3 帧才丢。

## 串口命令

见 [../../docs/协议说明.md](../../docs/协议说明.md)。
