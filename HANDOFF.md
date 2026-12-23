# Stick Fix 交接说明

> 面向后续会话/维护者。读完这一份就能接手，不用重走我踩过的坑。

## 一、这是什么

Windows 手柄右摇杆量程修正工具。部分手柄（谷粒等）在 DirectInput 下右摇杆推到顶只上报
约 `16383`（正常应为 `32767`），游戏读到的就是一半量程，表现为视角转动速度减半。

工具把物理手柄的数据转发到一个**虚拟 Xbox 360 手柄**上，右摇杆按倍率放大后输出，
游戏读到的是满量程。

**不是只针对尼尔机械纪元** —— 任何读 XInput / DirectInput 的游戏都适用。

## 二、目录结构

```
Core/     核心库（无 UI 依赖）
  XInput.cs          读物理手柄（xinput1_4 / xinput9_1_0）
  ViGEm.cs           虚拟 Xbox 360 手柄 + 震动反馈事件
  HidNodes.cs        枚举/启停手柄 HID 节点（DirectInput 可见性）
  DirectInputProbe.cs  DirectInput 枚举、找物理/虚拟手柄序号
  StickRelay.cs      转发引擎（读物理 → 放大 → 写虚拟）
  Log.cs             诊断日志
Gui/      WPF + WebView2 图形界面
  ui/index.html      前端全部（HTML/CSS/JS 单文件）
  ui/audit.py        CSS / JS / i18n 审计脚本
fixer/    命令行版（同一套 Core）
```

## 三、关键机制（务必理解，改代码前先看这里）

### 1. 两条输入路径，手柄同时暴露

| 路径 | 谁在用 | 说明 |
|---|---|---|
| XInput（USB 父设备） | 我们读数据 | 全量程，正常 |
| DirectInput（HID 子节点） | **游戏读的是这条** | 半量程就是从这里来的 |

游戏只导入 `DirectInput8Create`，不读 XInput。

### 2. 为什么要隐藏物理手柄

游戏枚举 DirectInput 时会先抓到物理手柄（半量程）就一直读它，修正等于没做。
所以**修正运行期间禁用物理手柄的 HID 节点**，游戏只剩虚拟手柄可选。

- 需要管理员权限 → `StickFix.bat` 会自动提权
- 只在**修正运行中**隐藏；未启动 / 停止 / 退出时自动恢复
- 隐藏的是 HID 节点，**XInput 那条路仍然通**（否则读不到数据）

### 3. 震动只有一条路能通

**`XInputSetState` 在这个手柄上不工作**（返回成功但马达不动），而且它**还会覆盖
浏览器刚设好的马达电平** → 两个驱动打架 → 震动变成一段一段。

唯一可用的是 **Chromium Gamepad API**：

```js
gamepad.vibrationActuator.playEffect('dual-rumble', {
    startDelay: 0, duration: 5000,
    weakMagnitude:   右马达高频 (0..1),
    strongMagnitude: 左马达低频 (0..1)
})
```

（谷粒官方网页工具 `test.gulikit.com` 用的就是这个，源码在 `Downloads/js/gamepad.js`。）

我们的链路：**游戏 → 虚拟手柄 → ViGEm 反馈事件 → C# → 前端 → playEffect → 物理手柄**。
马达**只由浏览器驱动**，C# 侧绝不能再写马达。

### 4. Chrome 里两个手柄的 id 一样

物理手柄和 ViGEm 虚拟手柄在 Chrome 里都叫 `Xbox 360 Controller`，**按 id 分不出来**。

必须靠**序号**：宿主用 DirectInput 枚举（Chrome 用的也是同一套，顺序一致），
按 ViGEm 的 GUID `6e4a8750-…` 找出虚拟手柄位置 → 下发给前端 → 前端只震物理那个序号。

> 虚拟手柄刚创建时 DirectInput 可能还没枚举到，宿主会重试最多 2 秒。

### 5. 反馈回路

前端如果震了虚拟手柄 → ViGEm 把它当成"游戏震动"上报 → 宿主转发 → 前端以为是游戏在震
→ 滑块被改写、状态乱闪。**必须避免碰到虚拟手柄。**

另外拖动滑块期间前端会通知宿主 `manualRumble`，宿主在这期间丢弃所有反馈
（那是自己的回声）。

## 四、这个项目踩过的坑（都修了，别改回去）

| 坑 | 后果 | 现状 |
|---|---|---|
| CSS 类名 `.field` / `.bar` 一名两用 | 布局全乱 | 审计脚本会查 |
| 正则删 CSS 留下孤儿片段 | 后续规则全部失效 | 审计脚本会查 |
| `parseInt('0x4000', 10)` → 0 | 所有按键不亮 | 已改 16 进制 |
| `parseInt` 漏 radix | 同上 | — |
| `dwPacketNumber` 写死 0 | XInput 状态被驱动丢弃 | 已改递增 |
| 宿主只发一帧震动值 | 前端读成"有震动→没震动" | 已改每帧发当前值 |
| 前端有**两处**写状态文字 | 每帧翻转，疯狂闪烁 | 只剩 `pushRumble` 一处 |
| `XInputSetState` 与浏览器抢马达 | 震动断续 | 已完全移除 |
| 前端调了未定义的 `onVirtualIndex` 等 | 宿主消息一进来就抛异常 | 审计脚本会查 |
| `virtual` 作匿名属性名 | C# 编译错 | 改名 `virtualIndex` |

## 五、当前状态（已实测）

| 功能 | 状态 |
|---|---|
| 右摇杆半量程 → 满量程 | ✅ 游戏内实测通过 |
| 虚拟手柄自动隐藏 / 恢复 | ✅ |
| 震动转发（游戏 → 物理手柄） | ✅ 通路验证通过 |
| 手动震动滑块（连续、可拖动） | ✅ 手感与未启动时一致 |
| 震动状态显示不闪烁 | ✅ |
| 键位自定义绑定 | ✅ 点击键位→按手柄按键 |
| 中英切换 | ✅ |
| 窗口缩放自适应 | ✅ 880×470 起正常 |
| 输入延迟 | 转发循环 1ms；物理手柄自身 125–250Hz 是下限 |

**未验证**：其他游戏里的震动还原度（用户计划自行在游戏中测试）。
交替震动模式（游戏发不同电平）理论可还原：宿主每帧发当前电平，前端按变化重发。

## 六、怎么构建 / 运行

```
构建 GUI :
  dotnet publish Gui\Gui.csproj    -c Release -r win-x64 --self-contained false -o Gui\publish
构建 CLI :
  dotnet publish fixer\fixer.csproj -c Release -r win-x64 --self-contained false -o fixer\publish

运行 GUI : D:\Tools\GameSirStickFix\StickFix.bat   （自动提权）
运行 CLI : fixer\publish\fixer.exe --scale 2 [--hide-physical]
```

## 七、诊断手段

**运行时日志**：`Gui\publish\stickfix.log`
记录：启动信息、震动反馈事件、padIndices、状态变化、playEffect 调用、滑块事件。

**审计脚本**（改前端后必跑）：
```
cd Gui\ui && python audit.py
```
检查：类名冲突、CSS 孤儿片段/括号配平、JS 调用了但未定义的函数、
JS 引用的元素 id 是否存在、中英文案键位对齐。

> 元素 id 检查很关键：删掉界面元素后 JS 仍在引用会让 `null.style` 抛异常，
> **整个渲染循环中断**（按键全不亮），且界面上看不出任何报错。

> 这个脚本很有用 —— 本项目有一半的 bug 是它没查出来导致的。改前端后一定要跑。

## 八、用户提出但**未实现**的设计建议

1. **完全模块化的按键转发**：现在是一个手柄整体替换；理想做法是按键/轴级分别转发
   （游戏要的每个信号都来自虚拟手柄，但可以按需重组）。用户明确说这是"设计建议"，
   暂时搁置。
2. 震动强度滑块希望和谷粒官方工具的 UI 风格一致（已做成可拖动连续滑块）。
3. **把键位区改成整幅手柄线框图**（一次尝试，因布局/比例反复调整未达预期而回退）。
   现有形态是「两个摇杆圆 + 一条按钮条」，可用但不够像真手柄。

## 九、注意事项

- **别用 `Get-Process msedge | Stop-Process`** —— 会把用户正在用的浏览器一起关掉，
  而且无头渲染进程和正常进程同名。清理时只杀带 `--headless` 参数的（用
  `Get-CimInstance Win32_Process` 判断）。
- 提权运行的进程，非提权 shell 杀不掉，需要再起一个提权的 powershell 去杀。
- GitHub 推送偶尔 `Connection was reset`，加 `-c http.version=HTTP/1.1` 可绕过。
- 仓库是 **public**（用户要求所有项目都 public）。
