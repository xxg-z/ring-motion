# 调试小工具

开发过程中用来验证硬件的小脚本，不需要 Unity 就能看到数据。

| 文件 | 用途 |
|---|---|
| `读串口.ps1` | 最常用。读串口原始输出，可加 `-Send c` 自动发命令 |
| `看串口数据.bat` | 双击即用，等同上面的默认参数版 |
| `看force.ps1` | 只提取压力相关字段，适合调 FSR 阈值 |
| `看全量.ps1` | 全字段格式化输出，带时间戳 |
| `看数据.ps1` | 彩色终端显示（连接状态 + 各通道） |
| `录数据.ps1` / `录数据2/3.ps1` | 把串口输出录成 CSV，用于画特性曲线；2/3 是迭代版本，逻辑更完善 |
| `测线.bat` | 逐根线测通断（配合万用表） |
| `应变片标定.bat` | 一键发 `c` 命令，按提示走三点标定 |
| `编译烧写.ps1` | 用 arduino-cli 编译烧写固件 |

## 用法例

```powershell
# 只看数据
.\读串口.ps1 -Port COM3

# 看 10 秒，期间自动发送标定命令
.\读串口.ps1 -Port COM3 -Seconds 10 -Send c

# 录 30 秒到 CSV
.\录数据.ps1 -Port COM3 -Seconds 30 -Out raw.csv
```

> PowerShell 脚本如果提示「禁止运行脚本」，先执行：
> `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`

## 注意

- `arduino-cli` 编译时 build path 必须是纯英文路径，中文路径会导致链接器报 `No such file`
- 同一串口同时只能被一个程序占用，用这些脚本前先关掉桥接和 Arduino 串口监视器
