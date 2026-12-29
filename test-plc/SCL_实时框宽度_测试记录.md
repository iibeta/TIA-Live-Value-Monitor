# SCL 实时框宽度测试记录（2026-12-27）

## 1. 需求

- 用户 m18509：SCL 实时框也要像 GRAPH 一样**按当前显示文本自适应，并额外加 2 个字符余量**；同时核对 TIA 数据类型长度，不能超过 Help 规定的合法最大值。
- 用户 m18862：`INT` 等实时框没有看到 +2 余量。
- 用户 m18943：`WORD` 和时间类也没有加 2，要求全部检查一遍。
- 用户 m19230：“byte dint word这类还是来回变位置” —— 要求继续定位并修复宽度/位置来回抖动。
- 用户 m20169：截断的过长值悬停改用 TIA 官方提示；随后明确要求解除自绘提示，否则官方提示不显示。
- 用户补充：把修复的问题写入相应说明手册。

## 2. 实现改动（`src/v20-scl/`）

### 2.1 统一宽度算法（Layout.cs）

SCL 与 GRAPH 共用同一段逻辑（`LayoutEngine.BuildSpans`，当前 `src/v20-scl/Layout.cs` 约 1211–1269 行，v91 最终版）：

1. `display` 来自原生 `GetDebugDetailNodes(line)` 的 `OutputString`；普通类型超过 `MaxInlineChars(36)` 时行内显示截为 33 字符 + `...`；`ValueFormat.KindKey(kind)` 为 `string`/`wstring` 时（v94 起）使用 `MaxInlineStringChars(30)`，截为 27 字符 + `...`。截断只影响行内显示，不改数据源；v97 起 SCL 自绘悬停提示程序已删除，v98 起入口清理旧残留提示窗体；悬停原生变量名时由 TIA 官方 Tooltip 显示（官方提示自身对长文本可能再次用 `...` 截断）。
2. `baseInk = MeasureInk(g, st, display)`。
3. `margin = Math.Max(2, MeasureInk(g, st, "00"))`（约 2 个字符宽）。
4. `wanted = baseInk + margin`（当前文本 + 2 字符余量）。
5. 按 `(source ?? "") + "|" + (kind ?? "")` 记录到 `st.HighWater`（SCL）/`st.GraphWidths`（GRAPH），**只在大值时抬高**，小值不缩回；**不再用当前帧 `baseInk`、`capInk` 或 `MaxWidthReference` 把高水位向下压回**。
6. `pad = Math.Max(2, round(LinePx * 0.15))`，`slotW = ink + 2*pad + 2`，`gap = Math.Max(3, LinePx/5)`，`Advance = slotW + 2*gap`。

**修复的关键缺陷**：
- v84 曾写成先 `capInk = max(baseInk, capLabelInk)`，再 `wanted = min(baseInk + margin, capInk)`。当当前显示文本长度已达到类型上限（`WORD 16#0000`、`DATE/TOD/DT/DTL`、5 位 `INT` 等）时，`capInk == baseInk`，`+2` 余量被 `Math.Min` 截掉；v85/v86 改为 `capInk = max(...) + margin` 补上了余量。
- v88 仍保留 `if (high > capInk) high = capInk;`。比例字体下同长度合法值像素宽度可差 1px，而 `capInk` 每帧按当前 `baseInk` 和 `capLabel` 计算，导致已积累的 `high` 每帧被压回再放大：v86 日志实测 `#iCycles|Int|-14356` 的框宽在 `87/88/87/88` 之间连续来回，直接对应 Byte/Int/DInt/Word 的框宽和位置抖动。v90 删除该钳制，v91 删除诊断代码并最终稳定。

### 2.2 类型参考表（ValueFormat.cs，仅 SCL 侧）

`src/v20-scl/ValueFormat.cs` 的 `MaxWidthReference` 以 TIA Portal V20 本机 Help（`Help/zh-CN/ProgDatentypenzhCN.zip`、`ProgSCL2MzhCN.zip`）为准更新。**该表仅作合法显示范围核对与测试参考，v90/v91 起不参与运行时封顶/回缩**：

| 类型 | 行内参考（WidthReference） | Help 合法最大显示（MaxWidthReference） | 说明 |
|---|---|---|---|
| BOOL | `FALSE` | `FALSE` | 5 字符 |
| SINT | `-128` | `-128` | 4 |
| INT | `-32768` | `-32768` | 6 |
| DINT | `-2147483648` | `-2147483648` | 11 |
| LINT | `-9999999999999999` | `-9223372036854775808` | 20 |
| USINT | `255` | `255` | 3 |
| UINT | `65535` | `65535` | 5 |
| UDINT | `4294967295` | `4294967295` | 10 |
| ULINT | `99999999999999999` | `18446744073709551615` | 20 |
| BYTE | `16#FF` | `16#FF` | 5 |
| WORD | `16#FFFF` | `16#FFFF` | 7 |
| DWORD | `16#FFFF_FFFF` | `16#FFFF_FFFF` | 12 |
| LWORD | `16#FFFF_FFFF_FFFF` | `16#FFFF_FFFF_FFFF_FFFF` | 22 |
| CHAR | `CHAR#'X'` | `CHAR#'\x7F'` | 11 |
| WCHAR | `WCHAR#'X'` | `WCHAR#'\x7F'` | 12 |
| REAL | `-3.402823E+38` | `-3.402823E+38` | 13（已由保守 15 字符改为 Help 值） |
| LREAL | `-1.23456789E+308` | `-1.7976931348623157E+308` | 24 |
| TIME | `T#12h34m56s789ms` | `T#-24d_20h_31m_23s_648ms` | 24 |
| LTIME | `LT#1h49m56s797ms123us` | `LT#-106751d_23h_47m_16s_854ms_775us_808ns` | 41，运行时按 36 字符截断 |
| S5TIME | `S5T#2H46M30S` | `S5T#2H46M30S` | 12 |
| DATE | `D#2169-06-06` | `D#2169-06-06` | 12 |
| TOD | `TOD#23:59:59.999` | `TOD#23:59:59.999` | 16 |
| DT | `DT#2080-12-31-23:59:59.999` | `DT#2089-12-31-23:59:59.999` | 26（Help 上限 2089，旧 2080 已修正） |
| DTL | `DTL#1970-01-01-00:00:00.0` | `DTL#2262-04-11-23:47:16.854775807` | 33 |
| LTOD | `LTOD#00:00:00.0` | `LTOD#23:59:59.999_999_999` | 25 |
| LDT | `LDT#1970-01-01-00:00:00.0` | `LDT#2262-04-11-23:47:16.854_775_807` | 35 |
| STRING | `XXXXXXXXXX` | `null`（行内上限 30） | Help 最大 254 字符；v94 起行内显示 30 字符（27+`...`）；官方 Tooltip 仅原生源变量 token 可见 |
| WSTRING | `XXXXXXXXXX` | `null`（行内上限 30） | Help 最大 16382 字符，同上；原生监视串带 `WSTRING#'` 前缀可到约 40 字符 |

补充：

- `LTIME`、`DTL`、`DT` 等旧参考串与 Help 冲突（`10675199d`、`DT#2080` 等）已在 `MaxWidthReference` 中修正；`IsScalarKind` 增加 `ltod/ltimeofday/ldt/ldateandtime/dateandltime`。
- `DTL` 实际原生输出示例（TIA 日志）：`DTL#2026-12-26-16:37:19.430699761`，长度 33，未超过 cap。
- 宽度只影响绘制的槽位，不改变显示的字符串；运行时宽度为“已见最宽 `OutputString` 墨迹宽度 + 2 字符余量”的高水位，因为原生输出本身是合法值且行内文本有上限（普通类型最多 36 字符，STRING/WSTRING 最多 30 字符）；Help 表用于核对合法范围。字符串超 30 字符只做视觉省略，官方 Tooltip 只在原生源变量 token 上显示，且 TIA 自身会对长文本用 `...` 截断，不再由工具自绘提示框补全。
- `src/v20/ValueFormat.cs`（STL 共享）**未修改**；STL 继续使用既有宽度策略。

### 2.3 版本与构建

- `src/v20-scl/Session.cs`：v86 `editor-v20-port-86-scl-adaptive-margin` → v90 `editor-v20-port-90-scl-width-stable` → 最终 v91 `editor-v20-port-91-scl-width-stable`。
- 构建：历史 v86 `build/scl-v86.rsp` → `Scl.v86.dll`（119296 bytes，00:42:33）；v90 `build/scl-v90.rsp` → `Scl.v90.dll`（120320 bytes，01:00:14）；最终 `build/scl-v91.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v91.dll`（119296 bytes，01:02:33 构建）。
- 注入：最终 `Start-EditorInline.ps1 -TiaPid 15192 -Module Scl -SclPayload ...Scl.v91.dll -EnableMonitor`；启动日志 `01:02:36 START pid=15192 version=editor-v20-port-91-scl-width-stable enabled=true`。

## 3. 验证

### 3.1 反射审计（v86 DLL，全部类型）

用独立 PowerShell 反射调用 `TiaStMonitor.V20.ValueFormat.MaxWidthReference` 与 `WidthReference`，逐类型输出（长度按字符数）：

```
bool     refLen=5   capLen=5   cap=FALSE
sint     refLen=4   capLen=4   cap=-128
int      refLen=6   capLen=6   cap=-32768
dint     refLen=11  capLen=11  cap=-2147483648
lint     refLen=17  capLen=20  cap=-9223372036854775808
usint    refLen=3   capLen=3   cap=255
uint     refLen=5   capLen=5   cap=65535
udint    refLen=10  capLen=10  cap=4294967295
ulint    refLen=17  capLen=20  cap=18446744073709551615
byte     refLen=5   capLen=5   cap=16#FF
word     refLen=7   capLen=7   cap=16#FFFF
dword    refLen=12  capLen=12  cap=16#FFFF_FFFF
lword    refLen=17  capLen=22  cap=16#FFFF_FFFF_FFFF_FFFF
char     refLen=8   capLen=11  cap=CHAR#'\x7F'
wchar    refLen=9   capLen=12  cap=WCHAR#'\x7F'
real     refLen=13  capLen=13  cap=-3.402823E+38
lreal    refLen=16  capLen=24  cap=-1.7976931348623157E+308
time     refLen=16  capLen=24  cap=T#-24d_20h_31m_23s_648ms
ltime    refLen=21  capLen=41  cap=LT#-106751d_23h_47m_16s_854ms_775us_808ns
s5time   refLen=12  capLen=12  cap=S5T#2H46M30S
date     refLen=12  capLen=12  cap=D#2169-06-06
tod      refLen=16  capLen=16  cap=TOD#23:59:59.999
dt       refLen=26  capLen=26  cap=DT#2089-12-31-23:59:59.999
dtl      refLen=29  capLen=33  cap=DTL#2262-04-11-23:47:16.854775807
ltod     refLen=25  capLen=25  cap=LTOD#23:59:59.999_999_999
ldt      refLen=27  capLen=35  cap=LDT#2262-04-11-23:47:16.854_775_807
string   refLen=10  capLen=0   cap=(null -> 36 国)
wstring  refLen=10  capLen=0   cap=(null -> 36 国)
```

### 3.2 TIA 在线实测（SCL v86，TIA PID 15192 / HWND 66972）

- 当前测试项目：独立测试项目；打开 `FB_TIA_MON_TEST_SCL [FB3]`，在线监控开启。
- 截图证据：
  - `logs/scl-v86-adaptive-margin-full.png`（全窗，1600×1234）
  - `logs/scl-v86-adaptive-margin.png`（代码区裁切，1180×800）
- 浏览器/窗口像素换算：截图 1600×1234 对应物理 1774×1368（scale≈0.9019）；物理坐标 = (2 + image_x/0.9019, image_y/0.902)。
- 橙色值框像素宽度扫描（v86 截图，单位 screenshot px）：
  - 第 396 行：`w=74/75/75`（同一行 3 个框一致）；
  - 第 455 行：`w=75/76/76`；
  - 第 475 行：`w=63/63/63`；
  - 第 515 行：`w=92/92/44`（两个 WORD 16#0003 框 92px，一个 INT 3 框 44px）；
  - 第 554 行：`w=136/136/91`；
  - 第 574 行：`w=92/91/136`；
  - 第 634 行：`w=137/137/64`；
  - 第 713 行：`w=34/33/305`（305 为长日期/DTL 或字符串框）。
- 与 v85 对比：同位置/同行框宽一致（v86 只收窄 REAL 上限），说明加 2 字符修复主要作用在 v85→v86 前的固定宽度类型上，且未造成旧类型框重新变宽/变窄。
- 日志 `SCL_TRACE`（00:42:42 后，`editor-v20.log`）示例：
  - `#byB|Byte|16#0F|x=62,y=6710,dx=66,w=82`，`#byNot|Byte|16#0F|x=81,y=6732,dx=85,w=82`，`#byA|Byte|16#F0|x=187,y=6732,dx=281,w=82`；
  - `#lrA|LReal|93.75|x=55,y=6798,dx=59,w=74`、`REAL_TO_LREAL|LReal|93.75|x=209,y=6798,dx=295,w=74`、`#rA|Real|93.75|x=245,y=6798,dx=413,w=74`；
  - 同一视图连续刷新、值变化时宽度保持稳定（LReal 74、Byte 82 等）。
- OCR 可见的实际转换/类型（物理裁剪 x200,y580,w1000,h240）：`#lrA 67.0`、`REAL_TO_LREAL 67.0`、`#rFromLReal 68.0`、`#iFromDInt 1003`、`DINT_TO_INT 1003`、`#wFromInt 16#0003`、`INT_TO_WORD 16#0003`、`#dwFromWord 16#00F0`、`WORD_TO_DWORD 16#00F0`、`#byFromWord 16#F0`、`BYTE_TO_WORD 16#00F0`、`#dwFromDInt 16#0000_03EB`、`#iRetVal 0`、`#dtNow DTL#2026-12-26-16:37:51...` 等。

### 3.3 GRAPH 回归（v86 注入后）

- 切到 `FB_TIA_MON_TEST_GRAPH [FB9101]`，在线监控开启，动作表值框正常显示；日志 `GRAPH_PAINT ... n=3/2 ...` 正常，无 `FAULT/ERROR`。
- 在 S2 动作行双击中间的 `#iGraphCount` 并 Ctrl+C，剪贴板读到 `#iGraphCount`（长度 12）；截图 `logs/graph-v86-regression.png`。说明 v86 的宽度/值格式改动不影响 GRAPH 的点击/选择/复制。
- 此前的详细 GRAPH 修复与验证过程见 `test-plc/GRAPH_与混合块_测试记录.md`。

### 3.4 STL 回归

- 本次仅修改 `src/v20-scl/` 的 `Layout.cs`、`ValueFormat.cs`、`Session.cs`；`src/v20/ValueFormat.cs` 与 `src/v20-stl/StlOverlay.cs` 未改动。
- `stl-enabled.flag` 仍在（22:31:07 写入），STL v48 模块未重新注入/未改动；无 STL 错误日志。
- 共享工具栏：SCL v86 注入后接管 owner，工具栏按钮仍可点击（此前已验证左右两侧）。

## 4. Help 核对记录

- Help 源：`D:\Program Files\Siemens\Automation\Portal V20\Help\zh-CN\ProgDatentypenzhCN.zip`、`ProgSCL2MzhCN.zip`。
- 已读取/提取：LINT、ULINT、LWORD、REAL、LREAL、TIME、LTIME、DT、DTL、TOD、LTOD、LDT、STRING、WSTRING、WCHAR，以及数据类型概览页（`17963929867`）。
- WSTRING Help：max 16382 字符；WCHAR 范围 `$0000–$D7FF`；LTOD 最大 `LTOD#23:59:59.999_999_999`（Help 示例含 `400_365_215`）；LDT 最大 `LDT#2262-04-11-23:47:16.854_775_807`。
- 提取文件位于 `preview/help_extract/`（如 `WSTRING_help.txt`、`WCHAR_help.txt`、`LTOD_help.txt`、`LDT_help.txt`、`DT_OVERVIEW_help.txt` 等）。

## 5. 结论与未覆盖项

- SCL 宽度已统一为“当前文本自适应 + 2 字符余量 + 高位只增不减 + 禁止向下钳制”，v90/v91 已修复 Byte/Int/DInt/Word 来回变位置并实测无框变窄；所有类型 Help 上限已通过反射表核对，固定类型 `+2` 被截断的 bug 已修复；Help 上限仅作核对参考，不再参与运行时回缩。
- 极端字符串（普通类型 >36 字符、STRING/WSTRING >30 字符）行内以省略号展示；v97 起删除自绘提示后，官方 Tooltip 只在原生源变量 token 上显示且 TIA 自身对长文本可能再次截断，当前不保证悬停能看到完整 254 字符（后续只能在 TIA 原生 `ToolTipInfoRequest`/`TipInfo` 通路扩展）。
- 尚未逐类型做 28 种类型的长时间在线动态值压力测试；已做代码/Help 表审计与 TIA 现场典型类型（BYTE/INT/DINT/WORD/REAL/LREAL/DT/DTL）截图/日志验证。

## 6. v90/v91 宽度回缩修复验证（2026-12-27 01:00–01:03）

- **根因证据（v86 日志）**：`#iCycles|Int|-14356` 在连续帧中 `w=87 → 88 → 87 → 88`，同长度值宽度来回变；根因是 `if (high > capInk) high = capInk;` 每帧用当前帧宽度上限把高水位压回。
- **v90 修复**：删除钳制，仅保留 high-water 增长；`Session.Version=editor-v20-port-90-scl-width-stable`；01:00:14 构建 `Scl.v90.dll`，01:00:18 注入。随后 3 张间隔约 12 秒截图（01:01:27–01:01:53）像素扫描显示 `#iCycles` 相关框宽稳定在 `79/80px`，没有回缩。
- **v91 清理与复验**：删除 `SCL_POS_CHANGE`、`WidthTraceLogs` 诊断代码；`Session.Version=editor-v20-port-91-scl-width-stable`；01:02:33 构建 `Scl.v91.dll`（119296 bytes），01:02:36 注入。注入后 high-water 从零开始，相隔约 15 秒的两张截图（01:02:56、01:03:11）逐框比较：**shrunk count=0，grown count=4**（仅 4 个框各首次增长 1px，没有任何框变窄或左移）。
- **完整计数循环后的复核（01:05:45）**：再取截图 `logs/scl-v91-width-stable-final.png`，与 01:03:11 截图逐框比较：**same=42，shrunk=0，grown=5**。其中 `#iCycles` 所在行（图内 y=410/450/569）宽度由 73/74 增长到 79，y=1085 由 74 增长到 80，y=1105 由 53 增长到 62；其余 42 个已有框宽完全不变，没有任何框变窄或左移。此时 `#iCycles` 已跨过完整正负计数范围，79/80px 即为该信号在当前字体下的最大宽度，高水位已稳定。
- **稳定后再次复核（01:06:13）**：截图 `logs/scl-v91-width-stable-final2.png` 与前一张比较：**same=50，shrunk=0，grown=0**，所有 50 个既有框宽完全一致。说明达到最大宽度后保持稳定，不再出现任何回缩或位置跳动。

## 7. v92 字符串行内显示上限（2026-12-27 01:11–01:12）

- **用户反馈**：SCL 的字符串类值框长度明显过长（`#sConcat`、`#sLong*` 等橙框约 28–36 字符）。
- **原因**：TIA 原生 `OutputString` 对 `String` 可返回约 32 字符（如 `'HELLO TIA PLCSCL STRING TEST'` 带引号 30 字符），`WString` 可达约 40 字符（含 `WSTRING#'` 前缀）；原生监视文本本身已被 TIA 在约 32/40 处省略，之前统一按 `MaxInlineChars=36` 截断，字符串框自然远宽于数值框。
- **v92 修改**：`src/v20-scl/Layout.cs` 增加 `MaxInlineStringChars=16`；`display` 截断前用 `ValueFormat.KindKey(kind)` 判断，`string`/`wstring` 使用 16（显示 13 字符 + `...`），其他类型保持 36；`SpanInfo.Tooltip` 仍写入 `"值: " + fullValue`，沿用既有 `ValueHover` 悬停路径。`Session.Version=editor-v20-port-92-scl-string-cap`。
- **构建/注入**：`build/scl-v92.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v92.dll`，01:12:02 注入 TIA PID 15192（`START ... version=editor-v20-port-92-scl-string-cap enabled=true`）。
- **TIA 现场验证（TIA 内 SCL `FB_TIA_MON_TEST_SCL`，字符串指令段）**：
  - 注入前 OCR：`#sB` 值框 `'SCL STRING TEST'`（含引号 17 字符）、`#sConcat`/`CONCAT` 值框 `'HELLO TIA PLCSCL STRING TEST'`（30 字符）以及右侧函数结果同长。
  - 注入后 OCR：`#sConcat` 与 `CONCAT` 结果框均缩为 `'HELLO TIA PL..`（16 字符显示含省略号），`#sB` 缩为 `'SCL STRING T..`，`#sInsert` 缩为 `'HELLO XYZTIA..`；`#sA 'HELLO TIA PLC'`（15 字符）及 `#sLeft 'HELLO'`、`#sRight 'PLC'` 等未超限值保持完整；`#bStrEq` 等非字符串旁的值框及数值类型宽度策略未变。
  - 截图：注入后窗口截图 `logs/scl-v92-string-cap.png`（页面停在字符串测试段，可见缩短后的字符串框；普通数值类型未重测，沿用 v91 稳定验证）。
- **未单独验证项**：v92 未重新截图确认悬停弹窗；截断框仍设置 `SpanInfo.Tooltip`，沿用 v83/v86 已使用的 `ValueHover` 钩子，仅显示文本截断上限变化。

## 8. v93 字符串上限放宽与悬停字体对齐（2026-12-27 01:14–01:16）

- **用户反馈**：字符串值框过长应该截断，但 v92 的 16 字符上限“太短”；悬停提示的字体要和博途（TIA）一致。
- **v93 修改**：
  - `src/v20-scl/Layout.cs`：`MaxInlineStringChars` 由 16 改为 24（显示 21 字符 + `...`）；`STRING/WSTRING` 仍单独使用该上限，其他类型保持 36。
  - `src/v20-scl/Paint.cs`：创建 `ValueHover.HoverBox` 时从 `frame.Font` 写入 `FontName/FontSize/FontStyle`。
  - `src/v20-scl/ValueHover.cs`：`HoverBox` 携带字体；`ApplyTipFont` 将 `TipLabel.Font` 设为与 TIA 编辑器一致的 `Siemens Sans 9pt`（来自 `SyncTypography` 的 `view.ScaledFont`，原生日志 `Siemens Sans|9|22`），并在 `ShowTip` 日志追加字体。
  - `Session.Version=editor-v20-port-93-scl-string-fit-tipfont`；`build/scl-v93.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v93.dll`（csc exit 0），01:15:37 注入 TIA PID 15192。
- **现场验证（SCL 字符串测试段）**：
  - 注入后 `#sConcat`/`CONCAT` 框约 24 字符（`'HELLO TIA PLCSCL STRING ...`），`#sInsert` 等较长值按 24 截断；**17 字符的 `#sB 'SCL STRING TEST'` 恢复完整显示**（v92 曾缩为 16 字符）。截图 `logs/scl-v93-string-24.png`。
  - 悬停 `#sConcat` 截断框：日志 `SCL_TIP_SHOW ... font=Siemens Sans 9`；tooltip 尺寸从默认字体的 `343x40` 变为 `272x26`，提示显示完整原生文本 `值: 'HELLO TIA PLCSCL STRING TEST'`。截图 `logs/scl-v93-tip-font.png`；鼠标移开后 tooltip 消失。
  - 数值类型宽度算法本次未改；沿用 v91 的稳定验证。STL 不受影响。
- 运行现场：TIA PID 15192 / HWND 66972；SCL `FB_TIA_MON_TEST_SCL [FB3]` 在线监控开启；STL v48 未改；截图/像素扫描用图片保存在本机临时目录，关键逐框对比结果已记录于本节与 `GRAPH_与混合块_测试记录.md`。
- 说明：v86 阶段宽度规则与验证记录（第 3 节）保留为历史过程；最终运行规则以 v91 为准。
- v94 起 `STRING/WSTRING` 行内上限由 24 字符放宽为 **30 字符**（27 字符 + `...`），详见第 10 节。

## 9. v95–v96 解除 SCL 自绘提示钩子，恢复 TIA 官方 Tooltip（2026-12-27 01:39–01:47）

> 更正说明：本节最初把热注入后遗留在屏幕上的旧自定义 `PopupTipForm`（hwnd 920176）误判为官方提示，已在第 10 节更正；真实官方提示见本节 hwnd 5573224（UIA `ToolTip` / `PEToolTip;Cascade:Automatic`）。最终结论以第 10 节为准。

- **用户要求**：SCL 截断的过长值“鼠标放上去用官方的”，并明确“解除掉我们写的提示，要不然官方的不显示”；此前“值上移到中间”的需求作废，只改这一项。
- **v95/v96 修改**：
  - `src/v20-scl/Paint.cs`（v95 起）：SCL 不再创建 `ValueHover.HoverBox`，不再调用 `ValueHover.Publish`；只有 GRAPH 的 `GraphOverlay` 仍发布自己的框。
  - `src/v20-scl/EditorInline.cs`（v96）：删除 `ValueHover.EnsureHooks(harmony)`，不再挂载 `PLITextView.OnMouseMove/OnMouseLeave` 的 `ValueHover` 钩子；旧钩子由 `UnpatchAll(Session.PatchId)` 撤销。v96 当时暂未删除 `ValueHover.cs`，v97 已将该文件从 `src/v20-scl/` 彻底删除（见第 10 节）；STL 的提示原本在 `StlOverlay.cs` 内独立实现，不依赖该文件；STL v49 起也已删除自建提示；v52 起行内“变量信息”框悬停也借用 TIA 原生 Tooltip（见 `STL_测试记录.md` 第 22、23 节）。
  - `Session.Version=editor-v20-port-96-scl-native-tooltip`；`build/scl-v96.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v96.dll`，01:41:53 注入 TIA PID 15192。日志 `START ... version=editor-v20-port-96-scl-native-tooltip enabled=true`、`PATCHED ...`，无 `SCL_HOVER hooked`；01:41 之后日志无任何 `SCL_TIP|SCL_HOVER|SCL_MOUSE`。
- **官方 Tooltip 现场验证**（SCL `FB_TIA_MON_TEST_SCL [FB3]`，在线监控开启）：
  - 悬停物理 (450,1170)（`#sLongMid` 行内值框区域）：屏幕上见到旧版自绘 `PopupTipForm` hwnd 920176（0xE0A70，bounds (231,1092,404×41)，子文本 `值: 'ABCDEFGHIJKLMNOPQRSTUVWXYZ_012…`）。该文本格式（`值: ...`）与旧 `ValueHover` 一致，是 v94/v95 注入时创建后未被关闭的残留窗体；v96 只是热注入新 DLL，旧程序集仍在进程内，旧窗体继续停留，并非 TIA 官方 Tooltip。v97 已在 01:53:36 通过 `WM_CLOSE` 关闭该窗口，v98 在入口增加旧 `ValueHover.ClearAll` 反射清理。
  - 悬停物理 (450,1080)（`#sLong` 行内值框本身）：无提示窗口；自绘值框不承载官方 Tooltip。
  - 悬停物理 (240,1170)（`#sLongMid` 源变量名）：出现 TIA 官方 tooltip hwnd 5573224，bounds (240,1185,483×69)，UIA name=`ToolTip`、helpText=`PEToolTip;Cascade:Automatic`；OCR 内容 `#sLongMid = 'TIJVW>CYZ 0123456789 LONG STRING'`（实际值前缀 `TUVWXYZ_`，OCR 略误）。已保存截图 `logs/scl-v96-official-tooltip.png`。
  - 悬停物理 (1560,1170)（右侧原生 Value 列）：无提示窗口。
- **结论（经第 10 节更正）**：v96 解除自绘提示钩子后，TIA 官方 Tooltip 在原生源变量 token 上恢复显示（hwnd 5573224）；SCL 自绘提示程序在 v97 才被删除（`ValueHover.cs` 已不存在），v98 增加旧残留窗口清理。官方提示不覆盖行内自绘框本身和右侧原生 Value 列；需要查看完整值时悬停原始变量名。SCL 当前截断上限以 v94 的 STRING/WSTRING 30 字符、普通类型 36 字符为准；STL v48 当时仍保留自定义悬停提示，STL v49 起已删除自绘提示并改为 TIA 官方 Tooltip；v52 起行内“变量信息”框悬停也借用 TIA 原生 Tooltip（见 `STL_测试记录.md` 第 22、23 节）。

## 10. v94 字符串上限 30、v97/v98 删除自绘提示程序并清理旧残留窗体（2026-12-27 01:19–01:55）

- **v94 字符串上限调整**：用户在 v93 后反馈 24 字符上限“还是太短”，`src/v20-scl/Layout.cs` 的 `MaxInlineStringChars` 从 24 改为 **30**（超长显示 27 字符 + `...`）；普通类型仍为 36。此前 v94 还临时增加过“变量源 token 区域显示 `值: ...`”的自绘悬停，随后按用户“用官方提示、删掉自写提示程序”要求全部移除。
- **旧自绘窗体残留问题**：v96 注释掉 `ValueHover.EnsureHooks` 后，之前注入创建的 `PopupTipForm`（hwnd 920176/0xE0A70）不会自动消失，屏幕上一直保留旧提示；用户反馈“老版的提示一直在也不消失”。01:53:36 用 `PostMessage(WM_CLOSE)` 关闭该遗留窗体，随后 `IsWindow` 为 false，`list_windows` 不再列出该小窗。
- **v97 删除源码与钩子**：删除 `src/v20-scl/ValueHover.cs`；`src/v20-scl/Session.cs` 删除两处 `ValueHover.ClearAll()` 调用；`Session.Version=editor-v20-port-97-no-scl-tip-program`。`build/scl-v97.rsp` 从 v96 rsp 移除 `ValueHover.cs`；csc 编译成功，`bin/TiaStMonitor.EditorPrototype.V20.Scl.v97.dll`（112640 bytes）。01:54:21 注入 TIA PID 15192，日志 `START ... version=editor-v20-port-97-no-scl-tip-program enabled=true`，无 `SCL_HOVER hooked`/`SCL_TIP`。
- **v98 增加旧遗留清理**：`src/v20-scl/EditorInline.cs` 在 `ClearPreviousGraphOverlays();` 后调用 `ClearLegacyHoverTips()`，遍历 AppDomain 已加载程序集中的 `TiaStMonitor.V20.ValueHover` 并反射调用静态 `ClearAll`，使热注入前旧程序集留下的自定义提示窗体也被清掉；`Session.Version=editor-v20-port-98-no-scl-tip-program`。`build/scl-v98.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v98.dll`，01:55:27 注入，日志 `START ... version=editor-v20-port-98-no-scl-tip-program enabled=true`；`list_windows` 确认没有遗留的 WinForms 小提示窗。
- **官方 Tooltip 真实行为复核**：TIA 官方提示（hwnd 5573224，UIA `ToolTip`，`PEToolTip;Cascade:Automatic`）只在原生源变量 token（如 `#sLongMid`）上显示，内容为 `#sLongMid = '…'`；TIA 对过长文本本身用 `...` 截断。行内橙框、右侧原生 Value 列均不会触发该官方提示。`PLIToolTipExtender` 通过 `ToolTipInfoRequest`/`TipInfo` 走官方绘制，`PLIToolTipStrategy` 只根据光标处原生节点取文本；后续若要完整长文本，只能在此原生通路扩展，禁止恢复自绘 PopupTipForm（规范 13.8）。
- **最新规则**：新增/优化功能必须先检查博途原生能力，优先借用或最小扩展，不要多写一套程序/窗体；已补充到 `spec/规范-v2-合并版.md` 13.8 和 README“设计约束”。
- 当时现场：TIA PID 15192 / HWND 66972；SCL v98 已注入、在线监控开启；STL v48 未改（后续 STL v49 变更见 `STL_测试记录.md` 第 22 节）。

## 11. v99–v105 宽度规则封顶与 IF 结果框落地（2026-12-28，2026-12-29 同步）

- **规则更新**：`src/v20-scl/Layout.cs` 与 `src/v20-scl/ValueFormat.cs` 落实 §13.1 新规则——按已见最大实时显示文本 + 2 字符余量增长、高水位只增不减，封顶于固定格式类型（BOOL / 整数 / 位串 / CHAR / WCHAR）的合法最大显示宽度；BOOL 首帧固定 `FALSE` 宽度且不额外 +2；实际显示超过参考宽度时不截字、按实际宽度绘制并记 `SCL_WIDTH_OVER`；`STRING/WSTRING` 行内上限由 30 提高为 `MaxInlineStringChars = 36`，REAL/LREAL、时间日期族沿用 `MaxInlineChars = 36`。
- **IF/ELSIF 结果框**：`Layout.cs` 通过 `SCLDebugItemStatement`（`IF`/`ELSIF`/`ELSEIF`）与 `FindThenTarget` 定位 `THEN` 行右边界，显示值由 `ResolveDisplayValue` 从原生调试数据读取，源码文本仅用于定位。

## 12. SCL 测试块注释与指令扩充（2026-12-29 16:00–16:07）

- **用户要求**：`scl也要更新注释,scl.stl.gr都使劲加指令,...每个变量后面也要加上注释,但是不用标数据类型`。
- **文本源**：`test-plc/typed/FB_TIA_MON_TEST_SCL_typed.scl` 共 **1260 行、1157 行含 `//` 注释**；声明区每个变量行尾都有中文注释（不标数据类型），程序段逐行中文注释；第十批（47 个 CHAR/WCHAR/STRING/WSTRING 与数值显式转换 / `S_CONV` / `STRG_VAL` / `VAL_STRG` / BCD）与第十一批扩充均已就位，`FORMAT` 使用 S7-1500 合法 `WORD#16#0000` / `WORD#16#0004` 常量。
- **XML 同步**：`test-plc/typed/FB_TIA_MON_TEST_SCL.xml` 顶层 `Member` 注释已按 `.scl` 声明行尾同步，新增 **203 条** `<Comment><MultiLanguageText Lang="zh-CN">…</MultiLanguageText></Comment>`，原有 89 条保留，共 292 条；4 个无源码映射成员（`mTod_Time_Of_Day`、`stOuter_Struct`、`stRuntime_Struct`、`uWrap_Struct`）保持原样。按行级处理保留原 XML 缩进，解析校验通过。
- **日志与产物**：`build/scl-v105.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v105.dll`；10:57:44 注入 TIA PID 12332，`START pid=12332 version=editor-v20-port-105-toolbar-fixed enabled=true`。`SCL_IF_ITEM` 1120 条、`SCL_IF_STMT` 120 条、`SCL_IF_THEN` 90 条；`SCL_WIDTH_OVER` 48 条，例如 `14:17:02.134 SCL_WIDTH_OVER kind=Int text=ProcessStep display=[16#0000] reference=[-32768] baseInk=60 capInk=53 chars=7/6`（比例字体下实际墨迹宽于参考，未截断）。用户确认在线显示正常。
- **状态**：仅文本写入，未连接/导入 TIA Portal；待导入独立测试项目执行编译确认 0 error。

## 13. S7-1500 / V20 标准核查与权威文件定稿（2026-12-29 16:16）

- 按 V20 本机 S7-1500 官方帮助核查，SCL 156 个函数调用全部命中；**唯一不合规项 `LREAL_TO_REAL` 已修复**：`FB_TIA_MON_TEST_SCL_typed.scl:815` 改为官方隐式赋值 `#rFromLReal_Real := #lrB_LReal;`（依据「LREAL 显式转换 (S7-1500)」无此函数、「LREAL 隐式转换 (S7-1500)」REAL 行标 X）。程序体无未声明 `#变量` 引用。
- **重要更正**：`FB_TIA_MON_TEST_SCL.xml` 仅为旧版接口快照（296 顶层成员、NetworkSource 为极简旧 AST），不是最新 SCL 程序；权威导入源为 `FB_TIA_MON_TEST_SCL_typed.scl`（431 变量、1260 行）。三套最新程序清单见 `typed/README.md`。
