# StickFix

Windows 手柄右摇杆量程修正工具。

部分手柄（谷粒等）在 DirectInput 下右摇杆只能上报到约 `16383`，
而正常手柄是 `32767` —— 游戏读到的就是**一半量程**，表现为视角转动速度只有一半。

StickFix 会把物理手柄的数据转发到一个**虚拟 Xbox 360 手柄**上，
并对右摇杆按倍率放大，使推到底时的数值与正常手柄一致。

<!-- English -->
Windows tool that corrects a gamepad's right-stick range. Some controllers
report only half of the nominal axis range over DirectInput, so games see a
half-speed camera. StickFix republishes the pad as a virtual Xbox 360
controller with the right stick scaled to full range.

## 工作原理 / How it works

```
物理手柄 ──XInput──> StickFix ──ViGEm──> 虚拟 Xbox 360 手柄 ──DirectInput──> 游戏
                   (右摇杆 ×N)
```

1. 从物理手柄读 XInput 数据
2. 右摇杆乘以指定倍率（钳制在 ±32767）
3. 通过 ViGEmBus 发布为虚拟 Xbox 360 手柄
4. 修正运行时自动隐藏物理手柄的 HID 节点，游戏只能读到虚拟手柄
5. 停止修正或退出程序时自动恢复物理手柄

## 环境要求 / Requirements

- Windows 10 / 11
- **ViGEmBus** 驱动（必需）
  - 检查：`sc query ViGEmBus`
  - 安装：https://github.com/nefarius/ViGEmBus/releases
- 管理员权限（用于隐藏物理手柄节点；`StickFix.bat` 会自动提权）
- .NET 9 运行时

## 使用 / Usage

```
StickFix.bat
```

1. 接上手柄
2. 点「启动」
3. 打开游戏

「自动」按钮会测量两个摇杆的实际最大量程并自动算出倍率
（使用前请先把两个摇杆都推到最底）。

**键位自定义**：点击界面上的任意键位（面键、十字键、肩键、摇杆中心点），
再按手柄上对应的按键即可重新绑定。适用于位掩码被厂商改过的手柄。

## 命令行版 / Console

```
fixer\publish\fixer.exe --scale 2
```

| 参数 | 说明 |
|---|---|
| `--scale <x>` | 右摇杆倍率（默认 2.0） |
| `--left <x>` | 左摇杆倍率（默认 1.0） |
| `--slot <n>` | 源 XInput slot（默认自动） |
| `--hide-physical` | 隐藏物理手柄（需管理员） |
| `--probe` | 仅测量物理手柄量程 |
| `--dinput` | DirectInput 诊断 |
| `--list-hid` | 列出 HID 节点 |

## 构建 / Build

```
dotnet publish Gui\Gui.csproj    -c Release -r win-x64 --self-contained false -o Gui\publish
dotnet publish fixer\fixer.csproj -c Release -r win-x64 --self-contained false -o fixer\publish
```

## 目录结构 / Layout

```
Core/      核心库：XInput 读取、ViGEm 虚拟手柄、HID 节点管理、转发引擎
Gui/       WPF + WebView2 图形界面（前端在 Gui/ui/index.html）
fixer/     命令行版本
Gui/ui/    前端源码 + audit.py（CSS/类名/国际化审计脚本）
```

修改前端后重新发布即可生效。改动 CSS 后建议跑一次：

```
python Gui\ui\audit.py
```

它会检查类名冲突、CSS 结构完整性和中英文案键位是否对齐。

## 交接文档 / Handoff

维护与二次开发前请先读 [HANDOFF.md](HANDOFF.md)：里面记录了关键机制、已踩过的坑、
诊断手段和未实现的设计建议。

## 许可 / License

MIT
