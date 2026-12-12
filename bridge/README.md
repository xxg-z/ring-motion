# RingPulseBridge — 串口转 HTTP 桥接

一个 C# 控制台小程序，独占串口、解析遥测帧，把最新一帧通过本地 HTTP 暴露为 JSON。

**为什么不让 Unity 直接读串口**：串口是独占资源（接上游戏就没法开串口监视器）、游戏崩溃重启后端口常不释放、将来换 Wi-Fi 还得改游戏代码。加一层桥接后，游戏只依赖一个 HTTP 接口。

## 编译

```bat
csc Bridge.cs /out:RingPulseBridge.exe /optimize
```

或用 Visual Studio 新建控制台项目，把 `Bridge.cs` 加进去直接生成。

## 运行

```bat
RingPulseBridge.exe COM3 8124
```

| 参数 | 说明 |
|---|---|
| 第 1 个 | 串口号（如 `COM3`），留空或写 `AUTO` 则自动扫描 |
| 第 2 个 | HTTP 端口，默认 8124 |
| 第 3 个 | UDP 端口（Wi-Fi 模式），默认 8125 |

启动成功后控制台显示：

```
RingPulseBridge  (protocol: $seq,deform,pitch,roll,yaw,strain,step,hr,btn,flags)
  串口 COM3 已打开，试读中...
  SERIAL OK
HTTP OK http://127.0.0.1:8124   UDP listen :8125
```

## 接口

| 接口 | 返回 |
|---|---|
| `GET /data` | 最新一帧 JSON（含 `ok` / `source` / `age` + 10 个数据字段） |
| `GET /ping` | `{"ok":true,"source":"serial"}` |
| `GET /cmd?c=y` | 向串口转发下行命令 |

字段定义见 [../docs/协议说明.md](../docs/协议说明.md)。

## 串口探测逻辑

1. 若显式指定端口，先试该端口；打不开或 **2 s 内收不到 `$` 开头的帧** 则转入全扫描
2. 全扫描按端口名排序，逐个打开试读 2 s，**只有收到合法帧才认定是设备**
3. 这一步能自动排除蓝牙虚拟串口（COM11/12 能打开，但永远不会有健身环的数据）

## 健壮性

- 每 35 s 检查数据新鲜度，超过 4 s 无新帧则尝试重新打开串口
- 串口异常时不清空 HTTP 服务，继续返回 `ok:false`，让游戏侧能区分「桥接没起来」和「硬件没发数据」
- 支持 UDP 兜底：ESP32 接入 Wi-Fi 后可直接把帧发到本机 8125 端口，与本机串口二选一

## 注意

同一个串口同时只能被一个程序占用。启动桥接前请关闭 Arduino 串口监视器，否则会报 `拒绝访问`。
