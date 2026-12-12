# Unity 接入层

本目录只包含**自己写的脚本**，不含 3DGameKit 的任何美术资源、场景或预制体。

## 三个模块

| 目录 | 内容 | 运行方式 |
|---|---|---|
| `RingMotion/` | 3DGameKit 动作关卡的体感改造（报告与视频的主角） | 进入任意 Level 场景自动接管 |
| `RingGame/` | 「环力冒险」自研玩法：标定 → 标题 → 闯关，含水晶收集 | 进入 RingLevel 场景自动启动 |
| `RingPark/` | 跑酷玩法：程序化生成赛道、限时闯关、多种障碍 | 进入 RingPark 场景自动启动 |

三个模块都采用 **RuntimeInitializeOnLoadMethod 自动挂载**，不需要手动往场景里拖任何一个组件。导入后直接 Play 即可。

## 前提

需要自行导入 Unity 官方免费模板 **3DGameKit**（Asset Store 搜 "3D Game Kit"）。本仓库不附带其资源。

导入后 Assets 结构应是：

```
Assets/
├── 3DGamekit/                 ← 官方模板，自行导入
├── RingMotion/                ← 本仓库
├── RingGame/
└── RingPark/
```

## 安装

1. 把 `RingMotion/` `RingGame/` `RingPark/` 三个文件夹整体拷进 Unity 工程的 `Assets/`
2. 确保桥接程序在运行（`127.0.0.1:8124`）
3. 打开 `3DGamekit/Scenes/Level1` 直接 Play —— 左下角出现「传感器已连接」即为成功

## RingMotion 脚本清单

| 文件 | 职责 |
|---|---|
| `RingSerialLink.cs` | 轮询桥接 `/data`，正则解析 10 个字段，暴露连接状态 |
| `RingMotionGestures.cs` | 手势判定：yaw 转身、pitch 跳/蹲、步频行走、应变片攻击（全部带滞回） |
| `RingMotionInput.cs` | 静态输入通道，把物理量转成角色输入 |
| `RingPlayerDriver.cs` | 驱动 3DGameKit 的 PlayerInput：Move / Jump / Crouch / Attack |
| `RingInteraction.cs` | 用 FSR 触发场景交互（开门、拾取、按按钮） |
| `RingMotionHUD.cs` | uGUI 体感 HUD：连接状态、各通道数值、四个模块自检 |
| `RingMotionBootstrap.cs` | 自动挂载入口，创建数据节点与 HUD |
| `RingMotionDialogue.cs` | 接管原文 TMP 英文对话，改为动态字体中文对话 |
| `RingFirstPersonCamera.cs` | 第一人称相机（可选替代原相机） |
| `Editor/NavMeshFix.cs` 等 | 修复迁移工程丢失的 NavMesh 配置（见下） |

## 与 3DGameKit 的关系

| 内容 | 来源 |
|---|---|
| 场景、角色、敌人、动画、UI 美术 | 3DGameKit（未修改） |
| 输入层 | **完全重写**（原为键鼠/手柄，现为传感器数据） |
| HUD | **新增**（原模板没有体感信息面板） |
| 对话系统 | 重写（原 TMP 字体在打包后失效） |
| NavMesh 配置 | 修复（迁移工程时丢失自定义 agent 类型） |

## 已知坑

**① 第二关敌人不移动**
报 `Failed to create agent because it is not close enough to the NavMesh`。原因是敌人使用的自定义 NavMeshAgent 类型定义在 `ProjectSettings/NavMeshAreas.asset`，迁移工程时该文件被覆盖。修复：手动补第二条 settings（半径 0.45 / 高度 1.8），把场景中敌人的 `agentTypeID` 改为 2，重新烘焙。`Editor/NavMeshFix.cs` 提供了一键修复。

**② 打包后文字变成竖白条**
TextMeshPro 的 SDF 字体图集在打包环境重建失败。解决：改用 uGUI + `Font.CreateDynamicFontFromOSFont("Microsoft YaHei UI")` 动态加载系统字体。

**③ 输入系统报错**
工程可能同时装了新旧输入系统。`SafeInput.cs` 做了统一封装，避免不同设置下编译报错。

## 构建

菜单 `工具 → 构建体感版`（`Editor/RingMotionBuild.cs`）会打包 Level1 + Level2 两个场景。构建产物约 2 GB，请勿提交到仓库，放 Release 即可。
