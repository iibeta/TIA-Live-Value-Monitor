# V20 STL 监控与测试记录（2026-12-25）

## 1. 本次改动文件

- `src/v20-common/`
  - `Logging.cs`：支持独立日志文件名。
  - `NativeReflection.cs`：共享反射访问。
- `src/v20-scl/`：原 SCL 监控程序副本 + `SclEntry.cs`；生成
  `bin/TiaStMonitor.EditorPrototype.V20.Scl.dll`（80384 B，18:53:07）。本次只拆分封装，SCL 业务逻辑和块未改。
- `src/v20-stl/StlOverlay.cs`：新增独立 STL 监控模块（仅补丁 `STXView.Redraw(PaintEventArgs)`；PatchId `tia-st-monitor.editor.v20.stl`）。
  - 通过 `DebugValueStorage.GetDebugValueIdentifier(line)`、`DebugManager.GetDebugDisplayString(...)` 读取当前可见 STL 行的原生调试值。
  - 在行尾绘制圆角值框（TRUE 绿、其余橙黄）；首帧日志 `STL_VIEW`，首次拿到有效值日志 `STL_LIVE`。
- `bin/TiaStMonitor.EditorPrototype.V20.Stl.dll`（24576 B，初版）、`...Stl.v2.dll`（24576 B，18:54:30）、`...Stl.v3.dll`（24576 B，19:04:45，带 `STL_LIVE` 日志；当前注入版本）。
- `Start-EditorInline.ps1` / `Stop-EditorInline.ps1`：支持 `-Module Scl|Stl|Both`、`-SclPayload/-StlPayload`；SCL 开关 `enabled.flag`，STL 开关 `stl-enabled.flag` 独立控制；分别写 `editor-v20.log` / `editor-v20-stl.log`。
- `test-plc/FB_TIA_MON_TEST_STL.awl`：本次新增/修改的 STL 测试块源文件（UTF-8 BOM）。
- `test-plc/STL_测试记录.md`：本记录。

> 未改动：`test-plc/FB_TIA_MON_TEST_import.scl`、`FB_TIA_MON_TEST`（SCL）及原 `src/v20/` 旧目录。SCL 源文件和 SCL 块保持原样。

## 2. STL 测试程序块

块：`FB_TIA_MON_TEST_STL`（FB4，OB1 调用，实例 `FB_TIA_MON_TEST_STL_DB` / DB4）。当前源文件约 190 行，覆盖：
- bit logic：A/AN/O/=/SET/RESET；
- integer arithmetic：L/T、+I/-I/*I//I、比较 `>=I`/`<I`/`>I`/`<=I`/`==I`/`<>I`；
- word logic：AW/OW/SLW/SRW；
- DInt/Real 转换：ITD/+D/DTR；
- 上升/下降沿：`A/AN` 与 `FP/FN` 两套（`bEdgeRise`/`bEdgeFall`/`bPulseRise`/`bPulseFall`）；
- S5 定时器：`SD T1`、`SE T2`、`SP T3`、`SS T4`、`SF T5`（TIA 自动显示为 `"Tag_0"` 等全局定时器名）；
- 内部测试波形：静态 `iScan` 自增，低 6 位循环产生 `bTestPulse`，供沿与定时器测试用；S5 定时器由 `bTestPulse` 门控。
- 接口新增输出：`bEdgeRise,bEdgeFall,bPulseRise,bPulseFall,bCompareGE,bCompareLT,wOr,wXor,wShiftL,wShiftR,diTemp,diResult,rResult,bTimerPulse,bTimerExt,bTimerSp,bTimerSs,bTimerSf`；静态：`bEdgeMem,bEdgeMem2,bTestPulse,iScan`。`wXor` 当前未赋值（见下）。

### 已验证/受限指令
- `XW`：V20 STL 导入报“设定值 XW 无效”，已移除该网络；`wXor` 仅保留接口未使用。
- `SA`：V20 STL 导入报“设定值 SA 无效”，已移除该定时器，当前只保留 SD/SE/SP/SS/SF。
- `SD/SE/SP/SS/SF` 与 `FP/FN` 等均通过编译、下载和在线显示。
- `TON`/`TOF`/`TP`/`TONR`（IEC 定时器）尚未加入 STL 测试块；后续如需要可用 SCL 块或 CALL 实例实现。

## 3. 导入/编译/下载记录（Openness）

工具：Openness 测试脚本，独立测试项目，TIA Portal V20。

- 18:56:22 GoOffline 成功；删除旧的 `FB_TIA_MON_TEST_STL.awl` 外部源成功。
- 18:56:4x 首次扩展版导入：`行000097 语法错误：设定值“XW”无效`；源被自动脱开；移除 XW 网络后重新写入 UTF-8 BOM 文件。
- 18:57:08 重新导入成功：`updated 1 (FB_TIA_MON_TEST_STL)`，接口新增上述沿/字逻辑/转换输出；实例 DB 重新初始化；调用者 `01_OB1`；SCL 块未在更新列表。
- 18:57:13 CompileAndDiagnosePlc：0 errors，1 warning（仅 `08_HW_INT0 (OB40) 尚未定义硬件中断触发器`，与测试块无关）。
- 18:57:27 SaveProject 成功；18:57:53 DownloadToPlc 0 errors / 0 warnings；18:57:57 SaveProject 成功；GoOnline 成功。
- 18:59:34 Ctrl+T 后验证：17 行 STL 实时框出现，`STL_VIEW` 由 boxes=0 更新为实际绘制；截图确认。
- 19:00:0x 增加 SD/SE 后再次导入编译成功；再加入 SP/SS/SF，第一次 `SA` 报错（行149 设定值 SA 无效），移除 SA 后 19:01:39 导入成功、19:01:44 编译 0 errors/1 warning（OB40）；19:01:55 Save、19:02:10 Download 0/0、19:02:13 Save、GoOnline 成功。
- 19:02:24 Ctrl+T 监视；截图确认 SD/SE/SP/SS/SF 实时框与原生 RLO/值/额外列同时显示。
- 19:04:45 构建并注入 `Stl.v3.dll`（增加 `STL_LIVE` 日志）；日志确认 SF 三列：`RLO=1 | 值=S5T#0MS`，与原生值列一致（之前对截图的误读已由日志排除）。
- 19:05:11 新增内部波形网络和 `bTestPulse` 门控定时器后，19:05:30 离线、删除外部源、19:05:40 重新导入（新增静态 `bTestPulse,iScan`；DB4 重新初始化）、19:05:45 编译 0 errors/1 warning（OB40）、19:05:56 Save、19:06:10 Download 0/0、19:06:14 Save、19:06:20 GoOnline 成功。
- 19:06:25 `STL_LIVE` 日志：`iScan=13555`、`AW=16#0033`、`bTestPulse=1`，动态自增正常。
- 19:06:51 `STL_LIVE` 日志：`A #bTestPulse=(1|1)`、`= #bOut=(1|1)`、`A/AN #bPrev`、`FP/FN`、各沿位与 RLO 均显示原生值；说明实时框随扫描周期刷新。
- 19:07:01 截图确认算术、字逻辑、转换、沿和定时器各网络的值框位置/宽度正常，未遮挡原生“地址/RLO/值/额外”列。
- 19:08:05 继续扩充 STL 测试：增加 `O`、`S`、`R` 位逻辑输出 `bOr/bSet/bReset`，以及 `>I/<=I/==I/<>I` 比较输出 `bCompareGt/bCompareLe/bCompareEq/bCompareNe`。
- 19:08:17 GoOffline 成功，删除外部源成功；19:08:27 导入成功（`updated 1 FB_TIA_MON_TEST_STL`，接口新增上述 7 个输出，DB4 重新初始化）；19:08:32 编译 0 errors / 1 warning（仅 OB40 中断触发警告）；19:08:44 Save 成功；19:08:58 Download 0 errors / 0 warnings；19:09:01 Save 成功；19:09:08 GoOnline 成功。

## 4. 当前状态与待办

- 当前 TIA 在线，`FB_TIA_MON_TEST_STL` 已下载并开启监视；`TiaStMonitor.EditorPrototype.V20.Stl.v3.dll` 已注入。
- `FB_TIA_MON_TEST_STL.awl` 是最新测试源；与 `FB_TIA_MON_TEST_import.scl` 分开、互不引用。
- 当前 SCL 侧仍使用 `TiaStMonitor.EditorPrototype.V20.Scl.dll`，未做任何 SCL 源/块修改。
- 待办：若继续扩展 STL，可加入更多指令（注意 XW/SA 不支持）；可在 STL 侧补 IEC 定时器或强制/写入验证；可在项目规范中补充“STL 独立 DLL/实时框/测试块”章节。

## 5. STL 实时框显示样式 v4（2026-12-25 19:46）

- 依据用户要求调整 `src/v20-stl/StlOverlay.cs`：每行按原生调试列分别绘制标签框，不再只画“值”列。
  - `RLO 1`：绿色底（RGB 198,255,214）。
  - `RLO 0`：紫色底（RGB 218,198,255）。
  - `值 ...`：橙色底（RGB 255,200,100）。
  - `额外 ...`：浅蓝色底（RGB 214,234,248），例如 `额外 CC1=0, CC0=1, OV=0`；没有额外信息时不画。
  - 文本均黑色，标签分别为 `RLO`、`值`、`额外`；超出列宽时自动截断并加省略号。
- 重新编译：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v4.dll`（19:46:42 构建成功），已注入 TIA PID 10412；本次仅更换显示 DLL，不需要重新下载 PLC。
- 验证：19:46:43 `STL_LIVE` 日志：`boxes=44`（算术段 20 行三列约 44 个框）；19:47 截图确认 `RLO 1` 绿色、`RLO 0` 紫色、`值` 橙色、`额外` 浅蓝色，行尾排列不遮挡原生“地址 / RLO / 值 / 额外”列。
- 语义说明：`RLO` 是当前逻辑结果位（0/1），`值` 是当前指令的操作数/运算结果/定时器值等主值，`额外` 是 `CC1/CC0/OV/OS` 等状态信息；`L/T` 等非位逻辑指令的 RLO 可能沿用当前逻辑链，不等于该指令的“值”。

## 6. STL 实时框显示样式 v5（2026-12-25 19:50）

- 应用户要求：增加灰色 `变量 xxx` 框（仅对带 `#变量`、`"Tag"` 等符号操作数的行显示；常数 `1`/`W#16#...`、`+I` 等无变量名行不显示）；保留 `RLO`、`值`、`额外` 三色框。
- 字号由原来的 6–11px 放大到约 11–14px（按行高 `lineH*0.62` 计算，框高 `lineH-1`），与 TIA 原生状态面板更接近；标签框带 `变量/RLO/值/额外` 文字。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v5.dll`（19:50:37 构建），已注入 TIA PID 10412；`STL_LIVE` 日志显示算术段 20 行 boxes=55。
- 19:50 截图确认：`变量 #bTestPulse` 灰色、`RLO 1` 绿色、`RLO 0` 紫色、`值` 橙色、`额外` 浅蓝色，字号清晰，未遮挡原生地址/RLO/值/额外列。

## 7. STL 实时框 v6 排序与宽度（2026-12-25 19:57）

- 按用户要求调整顺序：`变量` → `地址` → `RLO` → `值` → `额外`。
- `变量` 框来自 STL 源码行操作数解析（`#iScan`、`#bTestPulse`、`"Tag_0"` 等），**不是** TIA 原生“变量信息”列；原生变量信息为空时该框仍显示，因为它只是源码操作数名。若要严格等同原生列可改标签为“操作数”或隐藏该框。
- `地址` 框按源码可解析的字面量/定时器标签补出：`L 1` → `地址 1`，`L W#16#003F` → `地址 W#16#003F`，`Tag_0/1/2` → `%T1/%T2/%T3`；局部变量无绝对地址不显示地址框。
- `值` 框复用 SCL 的 `ValueFormat.WidthReference` 宽度基准（按显示值格式推断 bool/int/dint/real/word/dword/S5T/TOD），并与实际文本测量宽度取最大值，再绘制；RLO/额外/变量/地址仍按实际文本测量。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v6.dll`（19:57:02 构建并注入），TIA PID 10412；19:57 截图确认行内顺序、灰色变量/地址框、彩色 RLO/值/额外框及字号均正常。

## 8. STL 实时框 v7 字号与间距（2026-12-25 20:04）

- 字号继续放大：由约 11–14px 提升到约 12–16px（按行高 `lineH*0.72` 计算，上限 16px），框高 `lineH-1` 且最小 14px；`GetFont` 上限提高到 24px，绘制时使用同一字号。
- 每个框之间按当前字体测量两个空格的实际宽度作为间距（至少 5px），取代原来固定 4px；代码末尾到第一个框之间也使用相同两空格间距。
- 变量名为空的行不画变量框（如 `+I`、`AW`、`>=I`、`L 1`、`L W#16#...`）；地址、RLO、值、额外仍按是否有原生内容独立显示。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v7.dll`（20:03:50 构建并注入），TIA PID 10412；20:04 截图确认字号更大、框间距为两空格、空白变量不显示、与原生列不重叠。

## 9. STL 实时框 v8 空值隐藏与自适应字号（2026-12-25 20:06）

- 空值处理：`AddBox` 对 `null`/空白字符串直接返回；变量名、地址、RLO、值、额外各自独立判断，谁为空就不绘制对应框，不再显示占位框。
- 字号回调为和变量名/源码行一致的自适应尺寸：约 `lineH * 0.56`（本机约为 12px，限制 10–13px），比 v7 的 12–16px 小；框高 `lineH - 2`（最小 12px）。
- 每个 `StlBox` 记录自己的 `FontPx`，绘制时复用同一字号，保证测量和最终文字一致；框间仍按两个空格宽度留白。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v8.dll`（20:06:30 构建并注入），TIA PID 10412；20:06 截图确认空字段隐藏、字号与源码变量名接近、框间距正常。

## 10. STL 实时框 v9 固定类型宽度（2026-12-25 20:10）

- 问题：v8 的 `InferKind` 依据当前值内容推断类型（例如 `1` 被当作 bool、`20403` 被当作 int），数值变化时类型判断变化导致值框宽度跳动。
- 修复：`InferKind(lineText, value)` 改为优先按 STL 指令/操作数固定推断类型：
  - 位逻辑 `A/AN/O/ON/=/S/R/FP/FN` → bool
  - `+I/-I/*I//I` → int；`+D/-D/*D//D/ITD` → dint；`DTR` → real
  - `AW/OW/SLW/SRW` → word；`SD/SE/SP/SS/SF` → s5time
  - `L/T` 按操作数：`S5T#`/`"Tag_..."` → s5time，`W#/B#/16#` → word，`DW#` → dword，`#i...` → int，`#b...` → bool，`#w...` → word，`#di.../#d...` → dint，`#r...` → real，其余默认 int
  - 只有完全无法从指令/操作数判断时才回退到值格式，且回退只作为未知指令兜底。
- 宽度仍复用 SCL `ValueFormat.WidthReference`，与当前文本测量宽度取最大值；由于同类型参考宽度固定（如 int=`-32768`、bool=`FALSE`、s5time=`S5T#2H46M30S`），数值在范围内变化时框宽保持不变。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v9.dll`（20:10:03 构建并注入），TIA PID 10412；20:10 截图确认 `iScan` 从 20403 变到 17855 时值框宽度不变，bool 行保持窄框，不再随数值抖动。

## 11. STL 实时框 v10 地址文本防重叠（2026-12-25 20:12）

- 用户反馈第 6 行 `地址 W#16#003F` 末尾字符与后框贴得太近/叠字。
- 将 `AddBox` 的宽度余量从 `measured.Width + 12` 提高到 `+24`，中文标签与十六进制字面量右侧保留更多空间；绘制仍用同一个 `FontPx` 和居中格式。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v10.dll`（20:12:11 构建并注入），TIA PID 10412；20:12 截图/放大裁剪确认 `地址 W#16#003F` 完整显示，末尾 `3F` 不再叠字，且与 RLO/值框保持两个空格间距。

## 12. STL 实时框 v12 抖动与间距修复（2026-12-25 20:16）

- 用户反馈 RLO/值框随数值变化来回动、首框离源码太近、地址末尾 3F 仍重叠。
- 根因：框内文字使用居中排版，值长度变化时字符在固定框内左右移动；首框到源码只留 2 个空格；地址框中英文混排测量余量仍偏小。
- 修改：
  - 框内文本改为左对齐（`StringFormat` Near + VerticalCenter，GDI+ `DrawString`，保持 TIA 视图坐标变换正确），框宽仍按指令/操作数类型固定，文本起点不随数值长度移动。
  - 首框与源码之间改为约 6 个字符宽度（最低 18px），框间仍保持 2 个空格宽度。
  - 框宽余量保持 `measured.Width + 24`，并继续用同字体的 `MeasureString` 与 `DrawString` 配套，保证 `地址 W#16#003F` 末尾完整。
- 说明：v11 曾短暂改用 TextRenderer，因不遵循 TIA 视图变换造成坐标错位，已回退；v12 使用 GDI+ 左对齐版本。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v12.dll`（20:16:35 构建并注入），TIA PID 10412；20:16 截图确认框内文字左对齐、数值变化时不再来回移动，首框与源码明显分开，第 6 行地址 `W#16#003F` 显示完整。

## 13. STL 实时框 v13 冒号标签与居中（2026-12-25 20:18）

- 根据用户要求：所有框内文字改回居中显示；标签统一加冒号并后跟一个空格：
  - `变量: #iScan`
  - `地址: W#16#003F`
  - `RLO: 1`
  - `值: 17118`
  - `额外: CC1=1, CC0=0, OV=0`
- 保留 v12 的首框约 6 字符间距、框间两空格、空字段隐藏、按指令/操作数固定类型宽度（避免数值变化导致框宽抖动）、框宽余量 +24px。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v13.dll`（20:18:36 构建并注入），TIA PID 10412；20:18 截图确认带冒号标签、居中文字、首框间距及地址框显示正常。

## 14. STL 实时框 v14 固定 RLO/额外宽度（2026-12-25 20:19）

- 问题：RLO 在 `0/1` 切换时，比例字体的 `0` 与 `1` 宽度不同，导致 RLO 框宽/后续框位置变化；额外状态 `CC1/CC0/OV` 数字变化也会有同样轻微宽度抖动。
- 修复：
  - RLO 框增加 SCL bool 参考宽度：`"RLO: " + ValueFormat.WidthReference("bool", colRlo)`（即按 `FALSE` 宽度），固定框宽，数值只在框内居中切换。
  - 额外框用数字归一化参考串（所有 `0-9` 替换为 `0`）作为最小宽度，避免 `0/1` 切换时框宽变化。
  - 值框仍按指令/操作数类型固定宽度；文字居中、标签带冒号。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v14.dll`（20:19:40 构建并注入），TIA PID 10412；20:19 截图确认 RLO 框变宽并保持固定，值/额外框位置不再跳动。

## 15. STL 实时框 v15 隐藏变量信息与紧凑 RLO（2026-12-25 20:23）

- 按用户澄清：官方“变量信息”列本身为空，不再显示由源码操作数解析得到的灰色 `变量:` 框；行内只保留实际非空的 `地址:`、`RLO:`、`值:`、`额外:`。`ExtractVariableName` 方法保留但未调用。
- RLO 框宽度不再使用 `FALSE` 参考（过长），改为在 `RLO: 0` 与 `RLO: 1` 中取较宽者作为固定最小宽度（实际约等于 `RLO: 0` 宽度），切换 0/1 时框宽不变但仍紧凑。
- 框高由 `lineH-2` 改为 `lineH`，框起点 y 改为 `screenY`（不再 +1），使框整体与源码行上下居中；文字继续居中、标签带冒号。
- 值框仍按指令/操作数固定类型宽度（SCL `ValueFormat.WidthReference`），额外框按数字 0 归一化参考宽度；空值仍隐藏。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v15.dll`（20:23:17 构建并注入），TIA PID 10412；20:23 截图确认 `变量:` 框已消失，RLO 框较短且固定，行内框与源码行对齐。

## 16. STL 实时框 v16 减少配色（2026-12-25 20:25）

- 用户反馈地址/变量名灰色不醒目，但蓝/灰/绿/紫/橙多色背景太花眼。
- 调整：变量框继续保持隐藏；`地址:` 与 `额外:` 不再使用灰色/浅蓝填充，改为**白底 + 细灰边框**（仅描边，不抢色）；仅保留 RLO（绿=1、紫=0）和值（橙）两个彩色数据框。
- 保留：居中文字、冒号标签、空值隐藏、首框约 6 字符间距、框间两空格、固定类型宽度（RLO 紧凑 0/1 宽度，值按指令/操作数类型，额外归一化数字宽度）。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v16.dll`（20:25:12 构建并注入），TIA PID 10412；20:25 截图确认地址/额外白底描边、只有 RLO/值为彩色，整体不再花眼。

## 17. 长中文备注显示测试 v17（2026-12-25 20:27）

- 通过状态目录开关 `long-comment-test.flag` 启用测试（当前已启用）：对有操作数的行增加 `变量信息: #变量 中文备注：这是一个很长的变量说明用于测试显示效果`，对地址框追加 `（地址中文备注：测试长中文备注显示效果）`。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v17.dll`（20:27:18 构建并注入），TIA PID 10412。
- 实测结果：长中文备注可完整显示，变量/地址框自动按文本变宽，文字未溢出不重叠；但会把同一行后续 RLO/值框向右推，使行内框延伸进原生“地址/RLO/值”列区域，视觉较拥挤；若再长会触发 `AddBox` 的 viewW 边界判断而隐藏后续框。
- 变量信息框当前仍来源于源码操作数 + 测试中文备注，不是 TIA 原生变量信息列；关闭测试可删除 `long-comment-test.flag` 后重新注入 v16/关闭 flag 只显示常规框（v17 在 flag 不存在时与 v16 等价）。

## 18. 给变量加真实中文注释测试（2026-12-25 20:32）

- 在 `test-plc/FB_TIA_MON_TEST_STL.awl` 的接口声明区给变量加 `// 中文注释`，例如：
  - `iScan : Int; // 内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`
  - `bTestPulse : Bool; // 内部测试方波：驱动边沿和定时器测试`
- Openness 操作：20:31:33 GoOffline；删除旧外部源；20:31:47 重新导入 `FB_TIA_MON_TEST_STL`（中文注释被接受，无接口变更警告）；20:32:00 编译 0 errors / 1 warning（仅 OB40）；20:32:05 保存；20:32:33 下载 0/0；GoOnline 成功。
- 结果：TIA 原生 STL“变量信息”列现在显示变量注释，例如 `内部扫描计数:这是一...`、`内部测试方波:驱动边...`；长注释被 TIA 原生列自动截断显示。
- 结论：**给 FB 接口变量/全局变量添加注释后，TIA 原生变量信息列会有内容**；当前 STL 实时框 Overlay 仍没有读取该原生列，所以 Overlay 自身不会自动显示这些注释；如需在 Overlay 中显示真实变量信息，需要再接入原生变量信息列或符号表注释读取。

## 19. STL 实时框读取原生变量注释 v18（2026-12-25 20:37）

- 在 `StlOverlay` 中增加原生注释读取：从 `STXView.m_STXViewTagInfo` 取 `STXViewTagInfo` 对象，反射调用 `GetLineComment(ISTXDisplayObjectLine line)`；返回非空时在行内框最前面显示 `变量信息: ...`（并替换换行、截断到 26 字符加省略号）。
- 行内顺序恢复为：`变量信息:` → `地址:` → `RLO:` → `值:` → `额外:`；空注释/空地址/空字段仍不显示。变量信息现在来自 TIA 原生 `GetLineComment`，不是源码操作数名或测试字符串。
- 新 DLL：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v18.dll`（20:36:52 构建并注入），TIA PID 10412；20:37 截图确认实时框已显示原生注释（如 `变量信息: 内部扫描计数:这是一个很长的变量中文备注用于测...`、`变量信息: 内部测试方波:驱动边沿和定时器测试`），原生变量信息列与实时框内容一致（实时框截断长度按 26 字符控制）。
- 预览截图：该版本截图包含真实项目环境信息，已从公开仓库移除，不再随归档版本发布。

## 20. SCL/STL 实时框后续改进汇总（2026-12-25 22:00–23:00）

- **SCL 值框固定宽度（v8，`editor-v20-port-9` 之后）**：把 `src/v20-scl/ValueFormat.cs` 的 `WidthReference` 从最大长度改为紧凑固定参考（LINT 20→17 字符、LWORD 22→17、LTIME 37→21 等）；按关联值取 `max(实际文本, 参考文本)`，因此同类型不抖动、超长值仍可自然扩展。实测 TIA PID 10412 中 LINT 框宽约 107px 并连续刷新保持稳定，旧版同位置约 128px（归一化后）；截图 `logs/scl-v8-fixed-widths.png`。SCL 仍未包含注释框代码。
- **STL 原生变量信息悬停（v29→v33，历史；v49 已删除自建提示）**：`变量信息:` 框的 tooltip 传完整原生 `GetLineComment(line)`；截断显示 26 字符+省略号。提示窗采用自定义无边框 `PopupTipForm` + `WS_EX_NOACTIVATE/TOOLWINDOW`，首次显示时把前台窗口归还 TIA 并用 `ShowWindow(SW_SHOWNOACTIVATE)`/`SetWindowPos(HWND_TOPMOST, SWP_NOACTIVATE|SWP_SHOWWINDOW)` 置顶；实测悬停显示完整两行备注且焦点仍在 TIA，移开隐藏。证据：`logs/stl-tooltip-full-v33.png`、`logs/stl-tooltip-hidden-v33.png`。v49 起上述自建提示已全部删除，悬停改用 TIA 官方 Tooltip（见第 22 节）。
- **STL 变量信息淡灰背景（v34）**：`StlOverlay.cs` 新增 `CommentFill = RGB(240,240,240)`，仅 `Kind==3` 的注释框使用；RLO 绿/紫、值橙、地址/额外白底细灰边不变。像素采样确认注释区出现大量精确 `#F0F0F0` 矩形；截图 `logs/stl-v34-comment-gray.png`。
- **共用工具栏（v6/v33，当前已包含于 v9/v35）**：`Toolbar.cs` 的 `MonitorHub` 支持任意一侧点击“实时值显示”同时切换 SCL/STL 两套 `Enabled`，写/删两个 flag，清理 SCL 布局、隐藏 STL 提示；按钮 `Enabled=true` 不再依赖焦点，`FixOverflowPlacement` 置空防止按钮被移入溢出菜单。新旧 owner 通过 takeover slot 去重，实测左右双栏各仅一个按钮且两侧点击都能同时开关。关键日志 `MONITOR_HUB target=... sclBefore=... stlBefore=...`、`MONITOR_TOGGLE ... enabled=...`。
- **隐藏/未打开程序块门控（v9/v35）**：`NativeReflection.IsViewVisible` 检查 windowless `UIElement` 的 `Visible/IsDisposed`、WinForms 宿主父链 `Visible/IsWindowVisible`、`ParentControl/HostSite/FindHostElement().ParentContainer/Parent`。SCL `OnDrawPrefixCore` 不可见时清空 scopes 并 return；STL `OnRedrawPostfix`/`OnMouseMovePostfix` 不可见时移除该视口 box 缓存、隐藏该视口提示并 return。监控总开关仍保持开启。
- **门控验证**：注入 v9/v35 后日志分别出现 `SCL_VISIBLE view=02A4D9FB visible=True`、`STL_VISIBLE view=00699CC5 visible=True`、`STL_VISIBLE view=00778094 visible=True`，双栏实时框正常。将右侧切到项目总览（原 STL 两程序段都不在当前界面）时，右侧不再显示 STL 实时框；从总览双击 `FB_TIA_MON_TEST_STL` 切回后，两段 STL 实时框恢复（截图 `windows-computer-use-676e1098108c4836849f62301327fd8b.png`）。另用独立 .NET Framework 探针验证 helper：隐藏对象/隐藏父链（含隐藏 WinForms 父容器）返回 `False`，可见对象/可见按钮返回 `True`。
- **当前运行状态（23:00）**：TIA PID 10412 / 主窗口 66568；SCL v9、STL v35 已注入；`enabled.flag` 与 `stl-enabled.flag` 均存在（监控开启）；工具栏 owner 为 STL v35；左侧 SCL 实时框正常且无注释框，右侧 STL 实时框/淡灰注释框正常。新增源码改动已同步记录于 `README.md` 与 `spec/规范-v2-合并版.md` 第 13 节。

## 21. SCL/GRAPH 宽度规则更新与 STL 回归（2026-12-27 00:45）

- 说明：第 20 节记录的“SCL 值框固定宽度”是 2026-12-25 的历史状态；2026-12-27 用户确认 SCL 也改为自适应：**当前显示文本 + 2 个字符余量，按 `(source|kind)` 高位只增不减，禁止按当前帧/类型上限向下钳制**；TIA Help 合法最大显示文本仅作核对参考（详见 `test-plc/SCL_实时框宽度_测试记录.md` 与 `spec/规范-v2-合并版.md` 13.1）。
- 本次源码改动仅在 `src/v20-scl/Layout.cs`、`src/v20-scl/ValueFormat.cs`、`src/v20-scl/Session.cs`；`src/v20/ValueFormat.cs` 和 `src/v20-stl/StlOverlay.cs` 未修改，STL 值框宽度策略不变。
- 当时 STL 最新产物为 `bin/TiaStMonitor.EditorPrototype.V20.Stl.v48.dll`（`stl-v20-port-48-offline-clear`）；后续 v49 变更见第 22 节。
- 回归：在 SCL v86 注入后，GRAPH 动作表中间变量双击 + Ctrl+C 仍复制出 `#iGraphCount`（长度 12），动作表框/原生值列正常；SCL 截图、宽度像素与 `SCL_TRACE` 日志见 SCL 测试记录。TIA PID 15192 / HWND 66972。
- 结论：本次宽度/上限调整不影响 STL 模块及共享工具栏开关；SCL/GRAPH 的 `+2` 截断 bug 和 Help 上限冲突已记录在规范与测试文档中。

## 22. STL v49 删除自建悬停提示，改用 TIA 官方 Tooltip（2026-12-27 13:34–13:42）

- **用户要求**：STL 行内变量信息框保留，但悬停提示改用博途原生 Tooltip，不再自建一套提示程序；规范等文档同步更新。
- **源码修改（`src/v20-stl/StlOverlay.cs`）**：删除 `PopupTipForm` 类、`ShowTip`/`HideTip`、鼠标位置与悬停窗体的 Win32 互操作、`StlBox.Tooltip`、`ShowTip` 钩子与 `BoxesByView` 的悬停缓存；`AddBox` 不再传入 tooltip；保留行内 `变量信息:` 框、原生 `STXViewTagInfo.GetLineComment(line)` 读取、淡灰背景和 `STL_VIEW`/`STL_LIVE` 绘制。`StlSession.Version = stl-v20-port-49-native-tooltip-only`；`StlEntry.Entry` 只挂 `STXView.Redraw` 补丁，不再挂 `OnMouseMove`/`OnMouseLeave`。
- **构建与注入**：`build/stl-v48.rsp` → `build/stl-v49.rsp`；`bin/TiaStMonitor.EditorPrototype.V20.Stl.v49.dll` 构建成功（约 46KB，13:34），注入 TIA PID 15192；日志 `STL_START ... version=stl-v20-port-49-native-tooltip-only enabled=true`、`STL_PATCHED ... STXView method=Redraw`、`STL_VIEW lines=24 boxes=60`、`lines=10 boxes=28`，无 `STL_HOVER/STL_MOUSE` 相关日志。
- **原生 Tooltip 验证**：CUA 批量/后台程序移动不稳定，最终用 PowerShell + `SetForegroundWindow`/`mouse_event` 真实移动鼠标到 STL 第一行原生变量 token（物理约 `326,556`），1.5 秒后截屏 `logs/stl-v49-real-mouse.png`，裁切 `logs/stl-v49-real-mouse-crop.png`；Windows OCR 识别出 `static: Int / 内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`（完整注释）。确认提示为 TIA 原生样式而非自建 `PopupTipForm`；行内淡灰“变量信息”框仍截断显示，实时值/RLO 框正常。
- **对照**：旧版本自建提示为浅黄 `PopupTipForm`、`变量信息: ` 前缀、悬停在行内灰框；v49 后该窗体不再创建/显示。
- **现场**：TIA PID 15192 / HWND 66972；SCL v98 未改，STL v49 运行中。预览图 `preview/readme-tooltip.png` 已替换为原生提示截图。

## 23. STL v50~v52 行内框重排并接回 TIA 原生 Tooltip（2026-12-27 13:50–14:06）

- **用户要求**：① 行内框顺序改为 `RLO → 值 → 额外 → 地址 → 变量信息`；② 悬停提示不要自建程序，改用博途原生 Tooltip（鼠标放在行内“变量信息”框上也要能显示完整原生注释）；规范、README 同步更新。
- **v50 行内重排**：`StlOverlay.AddBox` 调用顺序改为 RLO → 值 → 额外 → 地址 → 变量信息；空字段在 `AddBox` 直接返回、不占位，后续框依次前移。`StlSession.Version = stl-v20-port-50-reorder-native-tip`；`bin/TiaStMonitor.EditorPrototype.V20.Stl.v50.dll` 13:55:46 构建，13:55:52 注入 TIA PID 15192。像素扫描确认首行 `#iScan_Int` 后依次为绿色 RLO（x355..413）、橙色值（x420..500）、灰色变量信息（x509..860），无空地址/额外占位；日志 `STL_LIVE lines=24 boxes=60` / `lines=10 boxes=28`。
- **v51 原生提示定位诊断（临时）**：`STL_PATCHED_HOVER update=True rect=True extender=True`；补丁 `STXView.UpdateHoverObjects(Point)` 与 `STXToolTipExtender.GetRectFromHoverObjects()` 后置。日志确认鼠标进入灰框时 `pt=674,40 hit=True`、`lineSet=True segSet=True rect=501,23,394,24`；临时版本 `stl-v20-port-51-native-tip-diag`，后续 v52 清理诊断日志。
- **v52 最终实现**：`STXView.UpdateHoverObjects` 后置在鼠标命中当前注释框时，把原生 `m_HoverObjLine`/`m_HoverObjSegment` 指向该行原生变量段，保存该点；`STXToolTipExtender.GetRectFromHoverObjects` 后置将官方 Tooltip 热区改为注释框矩形。其余原生 `ToolTipInfoRequest`/`ToolTipInfo` 文本和窗体全部沿用 TIA，不再创建 `PopupTipForm`、悬停钩子或额外提示程序。`StlSession.Version = stl-v20-port-52-reorder-native-tip`，`bin/TiaStMonitor.EditorPrototype.V20.Stl.v52.dll` 14:05:09 构建、14:05:10 注入；日志 `STL_START ... version=stl-v20-port-52-reorder-native-tip`、`STL_PATCHED_HOVER update=True rect=True extender=True`、`STL_NATIVE_TIP view=037511A0 rect=501,23,394,24`（8 次封顶日志），无自定义窗体创建记录。
- **鼠标定位经验**：CUA 调用间隙焦点会回到 DSH；PowerShell 脚本需先 `SetProcessDPIAware()`（否则整屏变成逻辑坐标 1707x960），并用 `AttachThreadInput`+`SetForegroundWindow` 强制 TIA 前台；用 `mouse_event` 绝对移动先移到框外、再经 2~3 步进入灰框并等待约 1 秒（TIA 官方 Tooltip 约 500ms 延迟）；仅 `SetCursorPos` 不产生 TIA 的 WM_MOUSEMOVE，不会触发。复用脚本 `logs/hover_capture.ps1`。
- **验证**：对行内第 1 条注释框（窗口内坐标 `501,23,394,24`，屏幕物理约 `736,569`）悬停，全屏 OCR 识别出 TIA 官方提示：`static: Int / 内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`；界面显示淡灰“变量信息:”截断框、官方无标题栏 Tooltip，非浅黄自建窗体。截图 `logs/stl-v52-native-tooltip.png`、`logs/stl-v52-native-tooltip-crop.png`、`logs/stl-v51-hover.png`。
- **行内顺序与字段**：`RLO:` 绿=1/紫=0，`值:` 橙色，`额外:` 浅色/白底描边（仅非空），`地址:` 白底细灰边（仅非空），`变量信息:` 淡灰 `#F0F0F0`（仅原生注释非空）。任何空字段直接跳过，不保留空框/间距。
- **现场**：TIA PID 15192 / HWND 66972 在线监控中；STL v52 生效，SCL v98 未改。

## 24. STL v53~v56 完整注释显示、统一自适应宽度与原生 Tooltip 最终态（2026-12-27 14:11–14:31）

- **用户要求**：行内“变量信息”框完整显示原生注释、不截断；STL 值框也改为“当前文本 + 2 字符余量”、只增不减，范围上限仅作核对参考、不得把框宽向下钳制；保留 TIA 官方 Tooltip，不再自建提示。
- **v53 完整注释**：`StlOverlay` 的 `变量信息:` 行内框去掉 `Shorten(lineComment, 26)`，直接绘制 `"变量信息: " + lineComment`；空注释仍不绘制、不占位。截图 `logs/stl-v53-comment-full.png`/`logs/stl-v53-comment-full-zoom.png`：行 1 的 42 字符原生注释完整显示为两行折返内容 `内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`，浅灰框宽度随之增长；原生变量 token 及行内灰框悬停仍由 TIA 官方 Tooltip 显示 `static: Int / ...`。`StlSession.Version = stl-v20-port-53-display-full-comment`。
- **v54/v55 宽度与原生 Tooltip 诊断**：
  - 值框宽度键 `i|kind|lineText`（`StlOverlay.AddBox` 新重载），`ValueFormat.MaxWidthReference` 作上限、`ValueFormat.WidthReference` 作初始宽度；高水位只增不减。v54 首次注入时值框最初按参考宽度显示（如 `12914` 预留 5 位），需高水位积累后才逐步稳定；v55 改为首帧即按当前值 + 2 字符余量并继续只增不减。
  - 行内其他框（RLO/额外/地址/变量信息）在 v54/v55 仍为固定/截断；v56 起全部改高水位自适应（RLO 12、值 36/30、额外 46、地址 24、注释完整、空字段不占位）。
  - 官方 Tooltip 日志诊断：v54/v55 临时对 `STXToolTipExtender.HandleToolTipInfoRequest` 挂 postfix，最初用 `as string` 读 `ToolTipText` 得空串导致误判；改用 `Convert.ToString(...)` 后 14:30:11 日志 `STL_TIP_REQ cancel=False text=Static: Bool / FN 指令边沿记忆位`，确认 TIA 官方 `ToolTipInfoRequest` 回调触发并得到完整注释文本（`ToolTipText` 实际是 `MultiLanguageString`），官方 Tooltip 管线有效。临时补丁与日志均已移除。
- **v56 最终实现**：
  - `StlSession.Version = stl-v20-port-56-adaptive-width-full-comment`；`bin/TiaStMonitor.EditorPrototype.V20.Stl.v56.dll`。
  - 2026-12-27 14:30:42 注入 TIA PID 15192/HWND 66972；日志 `STL_START pid=15192 version=stl-v20-port-56-adaptive-width-full-comment enabled=true`、`STL_PATCHED_HOVER update=True rect=True extender=True`；在线监控继续，SCL v98 未改。
  - 行内顺序 `RLO → 值 → 额外 → 地址 → 变量信息`；空字段不占位；注释完整显示；RLO 绿/紫、值橙、额外/地址白底灰边、注释淡灰 `#F0F0F0`；所有框自适应宽度只增不减、禁止向下钳制。
- **回归/限制**：仅修改 STL 模块；SCL 的 30 字符截断、`ValueHover` 删除、官方 Tooltip 逻辑与 GRAPH v83 选择/复制修复均未回退。当前运行状态：TIA PID 15192 / HWND 66972，在线监控中，STL v56、SCL v98。

## 25. STL v57~v62 原生监控面板左边界修正（2026-12-27 14:32~15:01）

- **问题**：v56 完整显示长注释后，自绘框越过右侧原生监控面板并遮住“地址”列；v60 改用 `STXView.GetViewAreaBorders(ViewArea.DebugOverlay)` 左值（863）裁剪，用户实测仍与原生“地址”列重叠。
- **根因**：`GetViewAreaBorders(DebugOverlay)` 返回的是 debug overlay 子项的内偏移位置，不是右侧整块原生监控面板的左边界。v61 一次性诊断日志：`mgrLeft=784`、`leftBorder=75`、`view.PointToScreen(0,0)={62,529}`、`GetViewAreaBorders(DebugOverlay) left=863`；按 view 原点 62 计算，863 对应屏幕约 925px，而原生面板实际自屏幕约 848px 开始（地址列约 848..930）。
- **v62 修复**：`StlOverlay.GetContentRight` 优先返回 `STXView.m_STXViewChildrenManager.Left`（784），所有自绘框限制在 `rightLimit-2` 左侧；注释框 Kind=3 在该边界内按可用宽度以 `...` 截断；v61 诊断字段已移除。
- **构建/注入**：`build/stl-v62.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Stl.v62.dll`；15:00:37 注入 TIA PID 15192/HWND 66972，日志 `STL_START ... version=stl-v20-port-62-panel-manager-left enabled=true`、`STL_VIEW lines=24 boxes=60 viewW=1872 rightLimit=784`、`STL_VIEW lines=10 boxes=28 viewW=1872 rightLimit=784`。
- **像素/OCR 验证**：行 1 自绘注释框止于屏幕约 842px，原生地址列背景自约 848px 开始，中间有间隙；截断文本为“变量信息: 内部扫描计数: 这是一个很”（后接省略号），不再覆盖地址列。证据 `logs/stl-v62-no-overlap-row1.png`。
- **原生 Tooltip 回归**：鼠标移到截断注释框（物理 700,562）后桌面 OCR 识别到 TIA 原生提示 `static: Int / 内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`，完整备注可见；证据 `logs/stl-v62-hover.png`。
- **范围**：仅修改 `src/v20-stl/StlOverlay.cs` 与 README/CHANGELOG/规范/OPTIMIZATION；SCL v98 未改，共用工具栏未回退；当前 TIA 在线监控开启，STL v62 运行中。

## 26. STL v63 行内框高度微调（2026-12-27 15:04~15:05）

- **问题**：v62 行内框高度等于 `lineH`，相邻两行的 RLO/值/额外/地址/注释框上下贴合，视觉上像两行重叠。
- **修复**：`src/v20-stl/StlOverlay.cs` 中 `boxH` 由 `Math.Max(12, lineH)` 改为 `Math.Max(12, lineH - 2)`，字号与宽度规则不变；`StlSession.Version = stl-v20-port-63-compact-box-height`。
- **构建/注入**：`build/stl-v63.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Stl.v63.dll`；15:05:03 注入 TIA PID 15192；日志 `STL_START ... version=stl-v20-port-63-compact-box-height enabled=true`，`STL_LIVE lines=24 boxes=60` / `lines=10 boxes=28`。
- **像素验证**：左栏色块由“前两行 24px 高、相接成 48px 大块”变为每行 22px 高、行距 24px，行间 2px 间隙（屏幕行 1 约 y=553..574，行 2 约 y=577..598），不再重叠。证据 `logs/stl-v63-compact-row-gap.png`。
- **范围**：仅 STL 高度微调，原生面板裁剪、原生 Tooltip 完整备注、SCL v98 均未回退；文档 README/CHANGELOG/规范/OPTIMIZATION 同步为 v63。

## 27. STL v64~v65 原生层序、程序段视口裁剪与只缓存宽度（2026-12-27 15:15~16:18）

- **用户要求**：内置监控面板永远高于程序文本和自绘框；不再按面板左边界缩框；自绘框必须按程序段/编辑器视口边界裁剪兜底；所有缓存只保存显示宽度，不缓存实时值。
- **SCL 对照**：`PLITextView.OnPaint` 末尾 `OverlayManager.DrawAll` 按 `Predraw → ContentDraw（EditOverlay）→ Postdraw（m_PostDraws）` 绘制；`DebugManager.UpdateOverlayBounds` 通过 `AddPostDraws(m_DebugOverlay)` 和 `AddPostDraws(DetailsOverlay)` 挂原生监控面板，AbsolutInfo/Comment 叠加层同样在 Postdraw。SCL 自绘框在 `EditOverlay.DrawStringBuffer` postfix（Content 层），因此位于原生面板之下，不依赖按面板裁剪。
- **STL 绘制点**：补丁由 `STXView.Redraw` 后置改为 `STXViewChildrenManager.OnPaint` 前缀（`mode=prefix-zorder`）。`STXView.Redraw` 先 `DrawBackground/DrawLines/DrawBorder/DrawCaretRect` 等，再调用 `m_STXViewChildrenManager.OnPaint`；该 OnPaint 循环先保存/平移每个子叠加层并调用 `Draw`。前缀处 Graphics 未平移，自绘框直接使用 STXView 坐标；之后 `DebugOverlay`（监控面板）等原生子叠加层绘制并覆盖自绘框。
- **移除面板缩宽**：删除 `GetContentRight`、`FitWithEllipsis` 及 `AddBox` 的 `rightLimit` 水平裁剪；`boxH = lineH - 2` 保留。
- **程序段视口裁剪**：`OnChildrenPaintPrefix` 解析 `m_Context.m_View` 得 STXView；`Save` Graphics 后 `SetClip(new Rectangle(0,0,viewW,viewH), CombineMode.Intersect)`，绘制自绘框，`finally` 恢复；悬停热区 `HoverTarget.Rect` 同样与视口求交。该裁剪边界是 STXView 编辑器视口，不是原生监控面板左边界。
- **缓存收紧**：删除 `BoxesByView`（含实时值文本的 `List<StlBox>`）；新增 `HoverByView`（仅 `HoverTarget { RectangleF Rect, NativeLine, NativeSegment, NativePointX }`），`PaintedViews` 仅存视图引用；`WidthStates` 仍只存 `Dictionary<string,int>` 宽度。实时值和注释在每帧 `OnChildrenPaintPrefix` 内重新从 TIA 原生接口读取，`StlBox` 仅本次绘制局部对象。
- **v64 中间问题**：先切到 OnPaint 前缀但 `GetNativeLineComment` 误传 `__instance`（children manager）而非 `view`，日志 boxes 降为 24 行/38 个、10 行/24 个，注释框全部消失；v65 改为 `GetNativeLineComment(view, line)` 修复。
- **构建/注入**：`build/stl-v65.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Stl.v65.dll`；16:09:55 注入 TIA PID 15192/HWND 66972。日志确认 `STL_START ... version=stl-v20-port-65-zorder-viewport-clip enabled=true`、`STL_PATCHED ... method=STXViewChildrenManager.OnPaint mode=prefix-zorder`；`STL_VIEW lines=24 boxes=62 viewW=2321 viewH=601`、`lines=10 boxes=28 viewW=2321 viewH=265`，无 FAULT。
- **层序/重叠验证**：正常截图 `logs/stl-v65-normal-full.png` 显示 RLO/值/额外/地址/变量信息框与原生面板；设置 `long-comment-test.flag` 使长注释框延伸到原生监控面板下方，截图 `logs/stl-v65-zorder-overlap-zoom.png`（全图 `logs/stl-v65-zorder-overlap-full.png`）显示灰色注释框在原生面板左缘被原生列背景截断，未画到“地址/RLO/值/额外/变量信息”列上；移除 flag 后恢复 `logs/stl-v65-normal-full.png`，无残留。
- **悬停验证**：v65 日志出现 `STL_NATIVE_TIP view=037511A0 rect=522,23,539,22`（多次，上限 8 条），证明 `UpdateHoverObjects`/`GetRectFromHoverObjects` 新 `HoverTarget` 命中正常；TIA 官方 Tooltip 的显示内容在 v52–v63 已目视验证，v65 未改动其文本/管线。由于桌面截图工具调用间隔超过原生 Tooltip 显示时长，本轮未再截到提示框画面。
- **范围**：仅修改 `src/v20-stl/StlOverlay.cs` 及 README/CHANGELOG/规范/OPTIMIZATION/本记录；SCL v98、共用工具栏、GRAPH v98 均未改；当前 TIA PID 15192/HWND 66972，STL v65、SCL v98，在线监控开启。

## 28. STL v66 灰色变量信息框高度再收紧（2026-12-27 16:19~16:22）

- **问题**：用户反馈“只要是灰色框上下高度还是有点重叠”。v65 注释框与其他行内框同高（`boxH = lineH - 2` 即 22px），相邻行注释框视觉上仍偏满。
- **修改**：仅对灰色变量信息框（`Kind == 3`）使用 `commentBoxH = Math.Max(12, boxH - 2)`，并令 `commentY = screenY + Math.Max(0, (boxH - commentBoxH) / 2)` 垂直居中；两处 `Kind=3` 的 `AddBox` 调用改为传 `commentBoxH, commentY`。其他 RLO/值/额外/地址框仍为 `boxH = lineH - 2`，字号不变；悬停 `HoverTarget.Rect` 随框体自然同步缩小。
- **构建/注入**：`build/stl-v66.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Stl.v66.dll`；16:20:04 注入 TIA PID 15192/HWND 66972。日志 `STL_START ... version=stl-v20-port-66-gray-comment-height enabled=true`、`STL_PATCHED ... STXViewChildrenManager.OnPaint mode=prefix-zorder`、`STL_VIEW lines=24 boxes=62 viewW=2321 viewH=601`、`lines=10 boxes=28`；`STL_NATIVE_TIP view=037511A0 rect=515,96,539,20`，无 FAULT。
- **像素验证**：1:1 桌面截图裁剪（物理 300,470,1100x300）中，灰色注释框填充行由 v65 的 20px 降为 18px（含细边约 20px），`RGB(240,240,240)` 填充行范围：首行 y=55..72、下一带注释行 y=127..144、紧邻的下一行 y=151..168；上下相邻带注释行之间填充间隙由 4px 扩至 6px。证据 `logs/stl-v66-gray-gap.png`。
- **范围**：仅 STL 灰色变量信息框高度/垂直位置；v65 原生层序、视口裁剪、只缓存宽度不缓存实时值、SCL v98、共用工具栏均保持。

## 29. 2026-12-28 已解决的地址问题与测试扩充计划（2026-12-29 同步）

- **用户反馈**：`CALL #ton10s` 的 `IN :="Tag_17"`、`PT :=...`、`Q :="Tag_18"` 等参数行原生地址列显示 `%M1000.0` / `%M1000.1`，行内没有“地址:”框。
- **原根因**：STL 地址曾通过 `ExtractAddress(lineText)` 从源码文本解析；`CALL` 参数行的第一个空格后是 `:=`，带引号的全局符号只硬编码了 `"Tag_0"`～`"Tag_2"`，其他地址无法从源码得到。
- **已解决（STL v71）**：`src/v20-stl/StlOverlay.cs` 改由 TIA 行模型 `GetNativeLineString(line, "GetAdditionalAbsoluteInformation")` 直接读取绝对地址，`CALL` 参数行与全局符号均能显示；`ExtractAddress` 已停用，硬编码映射已移除；原生无地址时不画框、不占位。产物 `build/stl-v71.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Stl.v71.dll`；日志 `STL_START pid=12332 version=stl-v20-port-71-adaptive-width-all enabled=true` 与 240 条 `STL_ADDR`（如 `STL_ADDR line=25 val=[50]`）；用户确认在线显示正常。
- **硬规则**：地址、RLO、值、额外、变量信息等显示数据必须全部来自 TIA 原生在线监控/调试接口；禁止源码解析推算、硬编码映射和旧值缓存；原生无地址/值时不显示。源码文本只用于定位/排版。
- **原生数据来源审计**：SCL/GRAPH/STL 所有显示内容持续遵循硬规则，源码文本只用于定位/排版。
- **待补测试计划（按 TIA Portal V20 官方帮助）**：IEC 定时器 `TP/TON/TOF/TONR`、`RESET_TIMER/PRESET_TIMER`；计数器 `CTU/CTD/CTUD`；双字移位/循环 `SLD/SRD/RLD/RRD/RLDA/RRDA`；转换/取反/取整 `BTI/ITB/BTD/DTB/INVI/INVD/NEGI/NEGD/NEGR/RND/TRUNC/RND+/RND-`；跳转/循环 `JU/JC/JCN/JCB/JNB/LOOP`；已有 S5 定时器 `SD/SE/SP/SS/SF` 保留，`SA/XW` 不加入。
- 上述待补测试计划尚未修改 STL 测试程序块。

## 30. STL 测试块全指令与逐行注释扩充（2026-12-29 16:00–16:07）

- **用户要求**：`stl和gr也要添加,每行程序也要有注释,因为有时候自绘框和注释重复`、`scl也要更新注释,scl.stl.gr都使劲加指令,好测试,...每个变量后面也要加上注释,但是不用标数据类型`。
- **权威文本源**：`test-plc/typed/FB_TIA_MON_TEST_STL_typed.awl` 由 196 行扩充到 **568 行**：110 个声明变量（93 Output + 16 Static + 1 Input，含 `TON` / `CTU_INT` / `CTUD_INT` 三个多实例）全部在声明行尾 ` // 中文注释`，注释不标数据类型；**16 个 NETWORK、400 条程序行**，每行均带 ` // 中文说明`；全文件 525 行含 `//`。
- **同步根目录**：`test-plc/FB_TIA_MON_TEST_STL.awl` 由 196 行同步为同一套 16 段程序与逐行注释，变量名去掉 `<类型>` 后缀（110 个映射），并恢复原文件 41 条变量注释（含 `iScan` 长备注测试串，供原生 Tooltip 回归）；备份 `FB_TIA_MON_TEST_STL.awl.bak-expand`。
- **指令覆盖（按 16 个 NETWORK）**：内部波形、位逻辑与 FP/FN 边沿、INT 计数与四则、比较与 WAND/WOR/WXOR/SLW/SRW、DINT/REAL 转换、S5 定时器 SD/SE/SP/SS/SF、DWord 四则与 MOD、双字移位/循环 SLD/SRD/RLD/RRD/RLDA/RRDA、字与累加器（CAW/TAK/PUSH/POP/SAVE/SET/CLR/NOP）、BCD 转换 BTI/ITB/BTD/DTB、REAL 四则与 ABS/SQR/SQRT/RND/RND+/RND-/TRUNC、DINT/REAL 比较、S7 计数器 CU/CD/FR 与位异或、跳转 JU/JC/JCN 与 LOOP 循环、IEC 多实例 `TON`/`CTU`/`CTUD`、复杂循环校验。按 S7-1500 STL 限制未加入 `XW` / `SA`。
- **XML 状态与注意**：`test-plc/typed/FB_TIA_MON_TEST_STL.xml` 仍为 2026-12-27 改名导出的 41 变量 / 6 程序段快照（Openness StatementList v5 逐行注释格式未见官方 XML 示例，未手工重建）。**当前 STL 权威导入源为 `.awl` 外部源**；如需同步 XML，应通过 Openness 导入 `.awl` 后重新导出（需用户确认后再执行）。
- **静态校验**：两份 `.awl` 均为 568 行、525 行含注释，变量名映射 110 个无冲突，原有 41 条注释全部保留；未连接/导入 TIA Portal，待导入博途后编译验证 0 error。
- **S7-1500 / V20 标准核查（16:16）**：67 个实际助记符（含 `RND+` / `RND-` / `FR` / S5 定时器 / IEC 多实例 `TON` / `CTU` / `CTUD`）在 V20 官方 S7-1500 STL 帮助中全部命中；两份 `.awl` 去掉 `<类型>` 后缀后 432 条程序指令行完全一致，零差异。`typed/FB_TIA_MON_TEST_STL.xml` 已确认为 12/27 历史快照，权威导入源为 `.awl`。
