# 调试小工具

开发过程中用来验证硬件的小脚本，不依赖 Unity 就能看到数据。

| 文件 | 用途 |
|---|---|
| `读串口.ps1` | 读串口原始输出，支持 `-Send c` 自动发命令。**最常用** |
| `看串口数据.bat` | 双击即用，等同 `读串口.ps1 -Port COM3` |
| `应变片标定.bat` | 一键发 `c` 命令，按提示走三点标定（松手 2 s → 全力挤 2 s → 全力拉 2 s） |
| `测线.bat` | 逐根线测通断（配合万用表） |
| `编译烧写.ps1` | 用 arduino-cli 编译并烧写固件 |

## 用法

```powershell
# 读串口，默认 COM3
.\读串口.ps1 -Port COM3

# 看 10 秒，期间自动发送标定命令 c
.\读串口.ps1 -Port COM3 -Seconds 10 -Send c
```

> 若提示「禁止运行脚本」，先执行：
> `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`

## 注意

- `arduino-cli` 编译时 build path 必须是纯英文路径，中文路径会导致链接器报 `No such file`
- 同一串口同时只能被一个程序占用：用这些脚本前先关掉桥接服务和 Arduino 串口监视器
