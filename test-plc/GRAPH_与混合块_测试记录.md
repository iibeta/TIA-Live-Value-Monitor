# GRAPH 与混合语言测试块记录（2026-12-26）

本目录新增两个公开测试块，用于验证编辑器的在线值/叠加绘制能力。测试块只使用普通 `Bool/Int/DInt` 局部变量，不引用项目 UDT 或生产程序。

## 文件

- `FB_TIA_MON_TEST_GRAPH_openness.xml`：GRAPH 测试块 `FB_TIA_MON_TEST_GRAPH`（编号 9101），SimaticML/Openness V20 导入文件，含 3 个步骤、3 个转换的循环流程与动作表。
- `FB_TIA_MON_TEST_MIXED_openness.xml`：混合语言测试块 `FB_TIA_MON_TEST_MIXED`（编号 9102），一个 FB 内依次包含 LAD、STL、SCL 三个程序段。

## 测试块设计

### `FB_TIA_MON_TEST_GRAPH`（GRAPH，编号 9101）

接口（静态变量）：

- `iGraphCount : DInt`：每轮计数。
- `iGraphFlag : Bool`：轮换标志。

流程：

- Step 1 `Init`（初始步，`Init=true`）：`#iGraphFlag := TRUE`
- Transition 1 `Trans1`：恒 TRUE
- Step 2 `Count`：`#iGraphCount := #iGraphCount + 1`
- Transition 2 `Trans2`：恒 TRUE
- Step 3 `Flag`：`#iGraphFlag := FALSE`
- Transition 3 `Trans3`：恒 TRUE，通过 `LinkType=Jump` 跳回 Step 2，形成 Step 2/3 之间的循环。

测试目的：动作表中动作表达式旁能否显示 TIA 原生在线值叠加框，并确认 GRAPH 主流程步骤区不会被错误叠加 SCL/STL 框。

导入要点（SimaticML `Graph/v6`）：

- `Graph` 节点需要 `PreOperations`、`Sequence`、`PostOperations`、`AlarmsSettings`；顺序不满足时 Openness 导入会报缺少元素。
- GRAPH FB 接口的 `Base` 中需要 `Sections Datatype="GRAPH_BASE" Version="1.0"`，并带 `OFF_SQ_BASE : Bool`。
- 第一个 Step 必须是 `Init=true`，且不能有入边；循环返回只能指向非初始步，并使用 `Jump` 连接（直接连接会报“已有入连接”）。
- 每个 Step 都要有 `Actions`（每条 Action 后带换行 Token）、`Supervisions` 和 `Interlocks`（可用空 LAD 线圈）。
- 循环若回到初始步，会报 `The "... " sequencer does not start with a step`。

### `FB_TIA_MON_TEST_MIXED`（混合语言，编号 9102）

接口：

- Input：`iRun : Bool`
- Static：`iA : Int`、`iB : Int`、`iCycles : Int`、`iSCLSum : Int`、`iSTLSum : Int`、`iLadOut : Bool`

程序段：

1. **LAD**：`iRun` 常开触点驱动 `iLadOut` 线圈。
2. **STL**：
   - `L iA`
   - `L iB`
   - `ADD_I`
   - `T iSTLSum`
3. **SCL**：
   - `#iSCLSum := #iA + #iB;`
   - `#iA := #iA + 1;`
   - `#iB := #iB + 1;`
   - `#iCycles := #iCycles + 1;`

测试目的：同一 FB 中混排 LAD/STL/SCL 时，STL 网络显示值框、SCL 网络显示值框、LAD 网络不叠加值框，并且不互相干扰。

导入要点：混合块 SCL 程序段的 `UId` 必须是十进制 Int32（使用十六进制字符串会遇到 Openness 报错 `UId ... 不是有效的 Int32`）；LAD/STL 网络保持原生 FlgNet/StatementList 结构。

## 执行条件（重要）

- 新 FB 导入后不会自动被执行；必须在循环执行的 `OB1` 中以 LAD/SCL/STL 方式调用（自动生成或使用已有背景 DB），再编译、下载到 PLC/PLCSIM 并切换在线监视；否则在线监视器不会刷新测试值。
- 本次测试的 OB1 调用由 TIA 界面完成，`FB_TIA_MON_TEST_GRAPH_DB` 和 `FB_TIA_MON_TEST_MIXED_DB` 由 TIA 生成。
- Openness 导入和导出必须在离线状态执行；在线状态调用会报 `This function is not supported in online mode.`。

## 验证结果（TIA Portal V20）

- 两个测试块均通过 Openness 导入，并在 OB1 调用、编译下载后进入在线监视。
- SCL 侧 v52（`editor-v20-port-52-graph-overlay`）在 GRAPH 动作表中识别 `GraphEditor.ActionList.View.ActionListControl`，动作行在原生网格之后叠加显示橙色在线值框；步骤区不叠加 SCL/STL 框。
- `FB_TIA_MON_TEST_MIXED` 在线时：STL 网络显示 RLO/值，SCL 网络显示表达式值，LAD 网络不叠加框。
- GRAPH 测试块当前验证范围为动作表（ActionList）；Graph 主流程画布上的步骤/转换值不在本次实现范围内（主画布本身不含文本表达式）。

## 2026-12-27 GRAPH 动作表值框恢复与点击/选择/宽度修复（v63–v91）

- **v54 停用原因**：动作表曾出现重复值框/覆盖、后续步骤错位、关闭监控后残留；v54 暂时停止 GRAPH 动作表叠加，只保留 TIA 原生在线值列。
- **v63 恢复**：`ActionListControl` 改为按动作项取原生 `Edge` 右端锚点，`ShiftGlyphBuffers` 使用动作表原生矩形偏移移动原始字形；同一动作行的多个变量分别显示、每个值框紧跟对应变量，后续步骤不再错位。第三段及以后动作行也正常显示；关闭监控/离线清理无残留。
- **v63–v83 点击/双击/选择修复**：
  - 根因 1：`CaretMapper.Forward/Inverse` 对 Graph 用错坐标基准（Graph 的 span 是视图坐标，原生 handler 会自行减 `OverlayBase`；基准确认为 0 会导致二次/漏减）。修复：Graph 与 SCL 统一使用 `OverlayBase = (LeftPX+PaddingLeftPX, TopPX+PaddingTopPX)` 做换算，span 的 `EndX/RowY` 相对化后比较，输出前加回基准。
  - 根因 2：构建 Graph `Edge` 时会触发 `VirtualRCToPX`，布局期间污染原始字形位置。修复：`CaretMapper.SuppressForward` 在 Graph `Edge` 调用前临时禁止 `Forward` 修正，返回后恢复。
  - 根因 3：Graph 选区缓冲区的 `Rectangle` 已经做过右移；此前按 SCL 逻辑再次按 `Advance` 外扩，导致选区越界/覆盖错误。修复：`ExtendSelectionRects` 的 Graph 分支保留原矩形；SCL 继续使用独立的外扩分支。
- **宽度**：Graph 使用 `GraphWidths` 高位表，与 SCL 共用“当前显示文本 + 2 字符余量、高水位只增不减、禁止向下钳制”规则；Help 合法最大值仅作核对参考。v63 修正了旧固定宽度导致大值/小值框过宽的问题，v84–v86 同步 Help 最大值（含 REAL/LREAL/TIME/LTIME/DT/DTL/LTOD/LDT 等）；v90/v91 删除 `if (high > capInk) high = capInk` 的每帧回缩逻辑，修复了 Byte/Int/DInt/Word 等比例字体下宽度和位置 1px 来回跳的问题（SCL 与 GRAPH 同步生效）。
- **验证（v83/v86）**：
  - S2 行单击左/右变量、双击中间 `#iGraphCount`、从左向右和从右向左拖选，选中时文字不再消失、光标定位正确；`Ctrl+C` 分别复制到 `#iGraphCount`（长度 12）和 `#iGraphCount := #iGraphCount + 1`（长度 32），`Ctrl+V` 可粘贴；点击空白清除选区。
  - v86 注入后现场在 `FB_TIA_MON_TEST_GRAPH [FB9101]` 再次双击中间变量并 `Ctrl+C`，剪贴板得到 `#iGraphCount`；`GRAPH_PAINT n=3/2` 正常，无错误日志；截图 `logs/graph-v86-regression.png`。
- **v86 现场**：TIA PID 15192 / HWND 66972；SCL v86（`editor-v20-port-86-scl-adaptive-margin`）+ STL v48 已启用；动作表自绘值框和原生在线值列可同时看到但不重复叠加（自绘框位于动作表达式内，原生值列位于右侧表格列）；主流程步骤/转换画布不叠加。
- **v90/v91 最终现场**：TIA PID 15192 / HWND 66972；SCL v91（`editor-v20-port-91-scl-width-stable`）已注入并开启监控，STL v48 未改动；v90 连续三张截图（01:01:27–01:01:53）框宽稳定，v91 截至 01:05:45 的多次截图逐框比较 `shrunk count=0`（仅首次遇到更宽值增长，完整计数循环后增长到最大并稳定），无任何框变窄或左移；SCL 视图运行 `FB_TIA_MON_TEST_SCL`。GRAPH 的 v86 点击/选择/复制回归仍见 `logs/graph-v86-regression.png`；v91 改动仅涉及共用宽度算法的去钳制与诊断清理，当时未重新打开 GRAPH 块复测。
- 构建与日志：v91 `bin/TiaStMonitor.EditorPrototype.V20.Scl.v91.dll`（119296 bytes，2026-12-27 01:02:33）；v86 历史构建同目录 `Scl.v86.dll`；日志 `%LOCALAPPDATA%\TiaStMonitor\EditorInlineV20\state\editor-v20.log`；SCL 宽度详细测试见 `test-plc/SCL_实时框宽度_测试记录.md`。

## 2026-12-28 已解决问题与测试扩充计划（2026-12-29 同步）

- **问题 1（层序，已解决）**：原 `GraphOverlay` 在 `PLITextView.OnPaint` 后缀绘制，晚于原生 `Postdraw` 监控面板；v105 已改为挂在 `OverlayManager.Postdraw` 前缀，按 `m_View` 映射 `ActionListControl` 并做视口与 Graphics clip 交集裁剪，自绘框位于原生监控面板之下。
- **问题 2（注释重叠，已解决）**：带绿色注释动作行中 `FALSE` 框曾压住注释；v105 使用原生 `Edge` 右边界作为值框锚点，后续注释由 `CaretMapper.ShiftGlyphBuffers` 整体往后排。本轮未实现超长注释截断/隐藏，待实测后再定。
- **v105 在线验证（2026-12-28）**：`build/scl-v105.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v105.dll`，`START pid=12332 version=editor-v20-port-105-toolbar-fixed enabled=true`；日志 `GRAPH_PUBLISH` / `GRAPH_PAINT_LAYER`（`clip={X=495,Y=22,Width=370,Height=90} rect0=293,23,49,16`）；证据截图 `logs/graph-v105-layer-comment-overview.png`、`logs/graph-v105-layer-comment-false.png`、`logs/graph-v105-layer-comment-true.png`；用户确认显示正常。
- **硬规则**：GRAPH/SCL/STL 所有地址、RLO、值、额外、注释和 IF 结果等显示数据必须来自 TIA 原生在线监控；禁止源码解析推算、硬编码映射或旧值缓存；源码文本只用于定位/排版。
- **待补测试计划（按 TIA Portal V20 官方帮助）**：GRAPH 原生定时器动作 `TL/TD/TR/TF`；计数器动作 `CS/CU/CD/CR`；标准/事件动作 `N/S/R`、`S1/S0/L1/L0/V1/V0/A1/R1`；带互锁条件动作；块调用动作；转换条件、互锁/监控条件、简单分支和步时间条件；带注释动作行。GRAPH 内部条件只用 LAD/FBD，不在动作表写 STL。
- 上述待补测试计划尚未修改 GRAPH 或混合块测试程序块。

## 2026-12-29 GRAPH 测试块动作与注释扩充（16:00–16:07）

- **用户要求**：`stl和gr也要添加,每行程序也要有注释,因为有时候自绘框和注释重复`、`每个变量后面也要加上注释,但是不用标数据类型`。
- **文件**：`test-plc/typed/FB_TIA_MON_TEST_GRAPH.xml` 由 1581 行扩充到 **2748 行**，解析校验通过；保留 6 个 Step、6 个 Transition、12 条 Connection、系统成员 `RT_DATA` 及原有 Interlocks/Supervisions 结构不变。
- **变量注释**：Static 中新增 9 个用户动作变量（`gGraphStepNo_Int`、`gGraphResult_DInt`、`gGraphAcc_Real`、`gGraphBitWord_Word`、`gGraphDiag_DWord`、`gGraphCounter_Int`、`gGraphText_String32`、`gGraphFlagA_Bool`、`gGraphFlagB_Bool`），连同原有 `iGraphCount_DInt` / `iGraphFlag_Bool` 共 **11 个用户变量全部带中文注释**（不标类型）。
- **动作指令**：6 个 Step 的动作从 11 条扩充到 **53 条有代码动作**（共 59 个 `<Action>` 节点，含空动作），覆盖四则与 MOD、SHL/SHR/ROL/ROR、AND/OR/XOR/NOT、INT_TO_REAL / REAL_TO_DINT / DINT_TO_STRING / INT_TO_STRING、CONCAT/LEN、SQRT/ABS/SQR/TRUNC/ROUND/MIN/MAX、多层括号与边界比较；每条动作在 `<Token Text="&#xA;"/>` 之前附独立 `<Token Text=" // 中文说明" />`，缺注释 0。
- **范围与状态**：按 GRAPH 动作表语法实现，条件/互锁/监控仍用原 LAD；未连接/导入 TIA Portal，待导入后编译与在线验证。混合块 `FB_TIA_MON_TEST_MIXED.xml` 本轮未改。
- **S7-1500 / V20 标准核查（16:16）**：18 个动作函数在 V20 官方 S7-1500 帮助中全部命中；59 个 `<Action>` 保持 TIA V20 原生双 Token 结构，顶层 24 个成员全部带中文注释。确认为 GRAPH 唯一最新权威文件；`../FB_TIA_MON_TEST_GRAPH_openness.xml`（12/26 单 Token 原型）为过时文件，勿导入。

## 2026-12-29 混合块 SCL/STL 段与变量注释扩充（16:18–16:25）

- **用户要求**：`我记得还有梯形图 scl和stl 组合测试程序块,别忘了补充,梯形图不用增加,只增加scl stl`；注释沿用 `每个变量后面也要加上注释,但是不用标数据类型`、`每行程序也要有注释`。
- **文件**：`test-plc/typed/FB_TIA_MON_TEST_MIXED.xml` 由 490 行扩充到 **3025 行**，XML 解析校验通过。同一 FB（编号 9102）内三个 CompileUnit：`ID="5"` LAD 段**逐字未改**（严格遵守「梯形图不用增加」）；`ID="E"` STL 段由 4 条扩充为 **103 条 `StlStatement`（103 条 LineComment，含 6 条纯注释分段行）**，覆盖整数/双整数/字位/BCD/实数四则与比较；`ID="17"` SCL 段由 4 行扩充为 **63 行（63 条 LineComment、41 次函数调用）**，覆盖 IF/ELSIF/FOR、位运算移位、显式转换、BCD、字符串、LIMIT/SEL/MAX/MIN/BITSUM/SWAP/DECO/ENCO/NORM_X/SCALE_X。
- **变量注释**：Interface 由 7 个成员扩为 16 个（1 Input + 15 Static），新增 9 个混合测试变量，**16/16 全部带中文 `<Comment>` 且不标数据类型**。
- **标准与结构校验**：SCL 34 个唯一函数名、STL 36 个唯一助记符全部命中 V20 S7-1500 已核对白名单（0 缺失）；不含 `LREAL_TO_REAL`、`XW`、`SA`；STL `LineComment` 按官方示例置于 `StlToken` 之前；STL/SCL 段 UId 各 309/1123 个且全部唯一。`FB_TIA_MON_TEST_MIXED.xml` 现为混合块唯一最新权威文件；`../FB_TIA_MON_TEST_MIXED_openness.xml` 为早期原型，勿导入。未连接/导入 TIA Portal，待导入后编译与在线验证。

## 2026-12-30 v106：GRAPH 取消监控后自绘框残留修复（V20 Update 7 口径）

- **现象与定位**：开启 GRAPH 原生监控后再取消监控，自绘框仍在、未同步消失。`editor-v20.log` 13:12:34 的 `GRAPH_PUBLISH`（.729、.781）后有 8 次 `GRAPH_PAINT_LAYER`（.797–.856）无对应 `GRAPH_PUBLISH`；日志中无 `MONITOR_HUB` / `MONITOR_TOGGLE`，说明用户点的是 TIA 原生 GRAPH 监控开关，既不经过 `MonitorHub.Toggle` 也不触发 `OfflineGate.GoOffline`。取消监控后 `OnDrawPostfixCore` 因 `pending == null` 不再调用 `ValuePainter.Paint` → `GraphOverlay.Publish` 不再更新，`GraphOverlay.Boxes` 保留旧框，`OverlayManager.Postdraw` 继续触发并把旧框反复重画。
- **修复**：`src/v20-scl/GraphOverlay.cs` 的 `OnOverlayManagerPostdrawPrefix` 改为一次性消费（取出即 `Boxes.Remove(view)`）；`src/v20-scl/EditorInline.cs` 新增 `[ThreadStatic] pendingGraphView`，`OnDrawPrefixCore` 早退前探测 GRAPH 视图、`OnDrawPostfixCore` 在无帧时 `GraphOverlay.Publish(graphView, null)` 清缓存；`src/v20-scl/Toolbar.cs` 的 `MonitorHub.Toggle` 关闭时对所有 `GraphOverlay` 调 `ClearAll()`。
- **产物与验证**：`build/scl-v106.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v106.dll`（115712 bytes，csc 编译 0 error / 0 warning，版本字符串 `editor-v20-port-106-graph-monitor-off-fix` 校验通过）。**待执行**：注入运行中的 TIA Portal V20 Update 7 实机复测「开启 GRAPH 监控 → 取消监控」，确认自绘框同步消失且 `GRAPH_PAINT_LAYER` 与 `GRAPH_PUBLISH n>0` 一一对应。
