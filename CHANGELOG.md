# 版本说明（更新记录）

> 当前对外版本：SCL/GRAPH 模块 **v106**（`editor-v20-port-106-graph-monitor-off-fix`），STL 模块 **v71**（`stl-v20-port-71-adaptive-width-all`）。
> 对外日期：2026-12-30（GRAPH 监控残留修复）。内部程序集名、入口类型与命名空间继续保留 `TiaStMonitor` 前缀，以兼容既有注入配置。
> 实测与验证基线：**TIA Portal V20 Update 7（V20 UPDATE7）**；V20 载荷以该更新级别的编辑器程序集和方法签名为准，不自动兼容 V20 其他更新级别或 V21/V21.1 等版本。

## v106：GRAPH 取消监控后自绘框残留修复（2026-12-30，TIA Portal V20 Update 7 口径）

- **现象与根因**：开启 GRAPH 原生监控后再取消监控，自绘值框未消失。日志 `editor-v20.log` 13:12:34 显示 `GRAPH_PUBLISH` 之后有连续 8 次 `GRAPH_PAINT_LAYER` 而无新 `GRAPH_PUBLISH`；TIA GRAPH 原生监控开关不经过 `MonitorHub.Toggle` / `OfflineGate`，停止监控后 `OnDrawPostfixCore` 因 `pending == null` 不再调用 `ValuePainter.Paint` → `GraphOverlay.Publish` 不再更新，`GraphOverlay.Boxes` 持久缓存保留最后一帧，而 `OverlayManager.Postdraw` 继续触发，`OnOverlayManagerPostdrawPrefix` 每次重画旧框。
- **修复（三处）**：
  1. `src/v20-scl/GraphOverlay.cs`：`OnOverlayManagerPostdrawPrefix` 取出 boxes 后立即 `Boxes.Remove(view)`，改为一次性消费，仅绘制本轮新发布的帧。
  2. `src/v20-scl/EditorInline.cs`：新增 `[ThreadStatic] pendingGraphView`，`OnDrawPrefixCore` 在任何早退前探测 GRAPH 视图；`OnDrawPostfixCore` 在 `frame == null` 时调用 `GraphOverlay.Publish(graphView, null)` 清除缓存，覆盖监控停止、离线、无 DebugManager 等路径。
  3. `src/v20-scl/Toolbar.cs`：`MonitorHub.Toggle` 对所有 `GraphOverlay` 调用 `ClearAll()`，与 `SetTiaOffline` 对齐。
- **产物与验证**：`build/scl-v106.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v106.dll`（115712 bytes），`csc.exe` 编译 0 error / 0 warning，版本字符串校验通过。**待执行**：注入运行中的 TIA Portal V20 Update 7 实机复测「开启 GRAPH 监控 → 取消监控」，确认 `GRAPH_PAINT_LAYER` 与 `GRAPH_PUBLISH n>0` 一一对应且自绘框同步消失。

## 文档与公开测试程序扩充定稿（2026-12-29，未改注入模块代码）

> 当前注入模块仍为 SCL/GRAPH `v105`、STL `v71`；本轮仅扩充四套公开测试块与同步规范/计划/测试记录，未修改程序源码或配色。

- **四套唯一应导入的最新程序**：`test-plc/typed/FB_TIA_MON_TEST_SCL_typed.scl`（1260 行 / 431 变量全注释 / 1157 行含 `//`）、`test-plc/typed/FB_TIA_MON_TEST_STL_typed.awl`（568 行 / 16 NETWORK / 400 程序行逐行注释 / 110 声明变量注释；与 `test-plc/FB_TIA_MON_TEST_STL.awl` 去类型后缀后一致）、`test-plc/typed/FB_TIA_MON_TEST_GRAPH.xml`（2748 行 / 6 Step / 59 Action / 24 成员全注释）、`test-plc/typed/FB_TIA_MON_TEST_MIXED.xml`（3025 行 / 16 成员全注释 / SCL 63 行 + STL 103 条 / LAD 原文未改）。权威清单与过时文件排除规则见 `test-plc/typed/README.md`、`PLAN.md` §3.0 与 `spec/规范-v2-合并版.md` §20.1。
- **注释硬规则落地**：每个变量行尾中文注释且不标数据类型，每行程序中文注释（GRAPH 动作在换行 Token 前附 ` // 中文说明`）；混合块按用户要求仅扩充 SCL/STL，LAD 段逐字未改。详见 `spec/规范-v2-合并版.md` §20.2。
- **S7-1500 / V20 标准核查**：SCL 156 个函数调用、STL 67 个助记符、GRAPH 18 个动作函数及混合块新增指令全部对照本机 TIA Portal V20 Update 7（V20 UPDATE7）官方帮助核验通过；修复唯一不兼容写法 `LREAL_TO_REAL`（`typed/FB_TIA_MON_TEST_SCL_typed.scl:815` 改为隐式赋值）；禁用项 `XW`、`SA` 未出现；XML 解析、注释覆盖率、UId 唯一性与白名单静态校验通过。
- **配色决定**：用户复核 SCL Bool「FALSE 橙 / TRUE 绿」现象后确认暂时不改，`src/v20-scl/Paint.cs` 与 §9.2 保持现状，不引入红色 FALSE 主题。
- **文档同步**：`spec/规范-v2-合并版.md` 新增 §20 与 §9.2 决定；`PLAN.md` 第 3 节改为扩充成果与剩余待办；`test-plc/` 下四份测试记录与 `typed/README.md` 同步最新权威清单。**待执行**：四套程序导入 TIA Portal 编译确认 0 error 并由 Openness 重导出对应的 SCL/STL XML。

## v99–v105 / STL v67–v71：四项问题修复与实机确认（2026-12-28，2026-12-29 同步记录）

> `PLAN.md` 第 1–4 项已全部修复，并在 TIA Portal V20 在线确认正常；以下按问题汇总实现与证据，中间版本 v99–v104 / v67–v70 为迭代过程，最终产物为 v105 / v71。

- **1. SCL IF/ELSIF 结果框**：`src/v20-scl/Layout.cs` 通过原生调试项的语句类型（`SCLDebugItemStatement`，`IF` / `ELSIF` / `ELSEIF`）与 `FindThenTarget` 定位 `THEN` 行右边界作为结果框锚点，显示值仍由 `ResolveDisplayValue` 从原生调试数据解析，源码文本只用于定位/排版，不自行推算结果。证据：`editor-v20.log` 中 `SCL_IF_ITEM` 1120 条、`SCL_IF_STMT` 120 条、`SCL_IF_THEN` 90 条。
- **2. 值框宽度规则（SCL/GRAPH 共用）**：`src/v20-scl/Layout.cs` 与 `src/v20-scl/ValueFormat.cs`（`UsesLegalMaxWidth` / `MaxWidthReference`）落地“已见最大实时显示文本 + 2 字符余量、高水位只增不减、封顶于类型合法最大显示宽度”；BOOL 首帧固定 `FALSE` 宽度（不额外 +2）；固定格式类型（BOOL / 整数 / 位串 / CHAR / WCHAR）不截字，实际显示超过参考宽度时按实际宽度绘制并记录 `SCL_WIDTH_OVER`；REAL/LREAL/时间日期族沿用 36 字符显示上限；`STRING/WSTRING` 行内上限由 30 提高至 36 字符（`MaxInlineStringChars = 36`）。证据：`editor-v20.log` 14:17 的 `SCL_WIDTH_OVER kind=Int text=ProcessStep display=[16#0000] reference=[-32768] baseInk=60 capInk=53 chars=7/6`，说明比例字体下 `16#0000` 宽于 `16#FFFF` 时未截断。
- **3. GRAPH 自绘层层级与带注释动作行**：`src/v20-scl/EditorInline.cs` 将 GRAPH 挂点从 `PLITextView.OnPaint` 后缀改为 `OverlayManager.Postdraw` 前缀（原生监控面板之前）；`src/v20-scl/GraphOverlay.cs` 的 `OnOverlayManagerPostdrawPrefix` 按 `m_View` 映射 `ActionListControl`，按视口与 Graphics clip 交集裁剪；值框锚点取原生调试项右边界 `Edge`，后续文本与绿色注释由 `CaretMapper.ShiftGlyphBuffers` 整体往后排，本轮未实现超长注释截断/隐藏。证据：`editor-v20.log` 14:46 的 `GRAPH_PUBLISH` / `GRAPH_PAINT_LAYER`（`clip={X=495,Y=22,Width=370,Height=90} rect0=293,23,49,16`）与截图 `logs/graph-v105-layer-comment-overview.png`、`logs/graph-v105-layer-comment-false.png`、`logs/graph-v105-layer-comment-true.png`。
- **4. STL 原生地址列**：`src/v20-stl/StlOverlay.cs` 改为从 TIA 原生行模型 `GetNativeLineString(line, "GetAdditionalAbsoluteInformation")` 读取绝对地址，`CALL` 参数行与全局符号恢复显示；源码解析函数 `ExtractAddress` 已停用（保留为未调用代码），不再使用 `"Tag_0"`～`"Tag_2"` 硬编码映射；原生无地址时不画框、不占位。证据：`editor-v20-stl.log` 中 240 条 `STL_ADDR`（如 `STL_ADDR line=25 val=[50]`）。
- **产物与现场**：`build/scl-v105.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Scl.v105.dll`；`build/stl-v71.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Stl.v71.dll`。10:57:44 / 10:57:46 注入 TIA PID 12332，日志 `START pid=12332 version=editor-v20-port-105-toolbar-fixed enabled=true`、`STL_START pid=12332 version=stl-v20-port-71-adaptive-width-all enabled=true`；用户确认四项在线显示正常。`preview/` 中 README 截图仍为 v98/v66 基线拍摄，尚未重截。

## 文档同步：程序规范、问题点、测试与功能说明（2026-12-28）

- **规范更新**：`spec/规范-v2-合并版.md` 在 §13.1 标注“2026-12-28 已确认待实现的新宽度规则”、在 §13.7/§13.9 与 §14 前标注 GRAPH 层级/注释重叠、STL 地址缺失的已知问题，并在 §19 增加“全语言原生数据硬约束”：SCL/GRAPH/STL 所有显示数据必须来自 TIA 原生在线监控，禁止源码推算、硬编码或旧值缓存。
- **功能与问题说明**：README 顶部增加当前问题、已确认规则与测试扩容计划入口；`PLAN.md` 保持为问题点、方案、实施顺序与测试扩充的唯一计划入口。
- **测试记录更新**：`test-plc/指令测试完成项.md` 增加 SCL 字符/宽字符/字符串互转、S7-1500 兼容定时器及高级指令的待补测清单；`test-plc/STL_测试记录.md` 增加 STL 地址缺失问题和 IEC 定时器/计数器/移位/转换/跳转扩容计划；`test-plc/GRAPH_与混合块_测试记录.md` 增加 GRAPH 层级/注释重叠问题、原生定时器/计数器动作和更多条件用例计划。
- 本次仅更新文档与测试计划，不修改程序代码。

## 问题与方案记录（2026-12-28）

- 新增 [`PLAN.md`](PLAN.md)：汇总当前待处理问题（SCL IF 条件结果框、值框宽度规则、GRAPH 自绘层层级、GRAPH 带注释动作行重叠）、待验证项（SCL/STL 注释重叠），以及已确认的宽度规则、实施顺序（宽度 → GRAPH → IF）和 SCL/STL/GRAPH 测试指令扩充计划。
- 测试扩充计划依据本机 TIA Portal V20 官方帮助整理；所有计划尚未修改代码，项目仍处于测试中。
- 补充 STL 地址缺失问题（`CALL` 参数行与全局符号的原生地址未显示）；明确硬规则：SCL/GRAPH/STL 所有地址、RLO、值、额外、注释和 IF 结果都必须来自 TIA 原生在线监控，禁止源码解析推算或硬编码映射；后续计划同步更新到 `PLAN.md` 和规范 §19。

## 范围精简（2026-12-28）

- **删除两项未实现需求**：不再把“实时框双击原位编辑”和“按程序块分别记忆开关”作为功能要求；规范移除“按程序块记住开关”小节（原 §13.5）及未完成项中的双击原位编辑表述，保持 V20 只读监控范围更简单明确。
- **GRAPH 交互要求精简**：从规范 §13.7 删除 GRAPH 动作表“点击/双击/拖选/复制修复”要求及“点击/选区/复制修复不得回退”约束，仅保留 GRAPH 动作表值框显示、锚点、宽度、离线清理和启动延迟等当前要求。

## 隐私清理与状态说明（2026-12-27）

- **项目状态**：项目仍在测试中，V20 版本继续维护和验证，尚未归档冻结；当前基线保持 SCL/GRAPH v98、STL v66，后续继续按测试计划完善。
- **公开仓库隐私清理**：删除 3 张旧版 STL 预览截图 `preview/stl-long-comment-v17.png`、`preview/stl-variable-comment-overlay-v18.png`、`preview/stl-variable-comments-native.png`（含真实项目路径、项目名称与内网 IP），并重写 Git 历史从全部提交和对象中移除；`test-plc/STL_测试记录.md` 中的旧截图引用改为脱敏说明。
- **本地开发清理**：本地 `logs/` 清理为仅保留脱敏稳定性 CSV，删除真实项目 OB1 导出和含个人路径的 `Save-TiaProject.ps1`；公开前重新执行文本、二进制与截图检查。
- **规范更新**：`spec/规范-v2-合并版.md` 同步“测试中”状态、公开测试块范围和隐私清理流程（图片/截图检查、历史重写与强制推送验证）。

## 文档与截图更新（2026-12-27）

- **README 信息架构优化**：按常见开源项目 README 组织方式重组为“项目简介 / 核心特性 / 效果截图 / 快速开始 / 功能范围 / 技术说明 / 仓库结构 / 测试块与文档 / 兼容性与基线 / 常见问题 / 文档索引”；`test-plc/` 文件说明改为逐项表格，技术实现与历史版本调研折叠到 `<details>` 中；补充 `typed/`、Watch 脚本和日志说明，修正 STL 示例版本为 v66。
- **GitHub 仓库 About 同步**：仓库描述更新为简洁的一句话（包含 GRAPH 与 V20 基线），topics 增加 `graph`、`tia-portal-v20`；随后将 README 副标题和 GitHub About 改为不绑定具体版本的通用描述，V20 基线保留在 README 的“当前基线”和“兼容性与基线”章节中。
- **四个公开测试块重新截图**：使用当前 SCL/GRAPH v98、STL v66 在最大化 TIA Portal V20 窗口中重新截取 `FB_TIA_MON_TEST_SCL`、`FB_TIA_MON_TEST_STL`、`FB_TIA_MON_TEST_GRAPH`、`FB_TIA_MON_TEST_MIXED`，并裁剪掉窗口标题、项目路径/项目树、工具栏和底部状态栏。新截图保存为 `preview/readme-scl.png`、`preview/readme-stl.png`、`preview/readme-graph.png`、`preview/readme-mixed.png`。
- **README 补充**：截图章节新增“混合语言块（LAD + STL + SCL）”小节，说明同一 FB 内 LAD 不叠加自绘框、STL 显示 RLO/值/额外/地址/变量信息框、SCL 显示变量/表达式值框；更新 SCL/STL 截图说明，移除“预览图可能仍为旧版本样式”的旧提示；补充 v65 取消整帧框缓存、只保留宽度高水位与悬停几何的说明。
- **在线状态**：截图前将 `FB_TIA_MON_TEST_MIXED` 切换为在线监控（面包屑恢复橙色），四个块均在在线状态下截取；仅使用公开测试块，不涉及生产程序块。
- **工具栏按钮与自动隐藏说明**：`preview/readme-toolbar.png` 更新为保留全部左侧工具栏按钮、仅保留中间少量空白并缩短红箭头的拼接长图；在“工具栏开启按钮”小节下方新增 `assets/readme-toolbar-button.png` 放大图标（128px 显示），沿用 TIA 原生 `ICO_PE_TbMonitor` 眼镜/箭头资源与工具栏实际的深蓝三行代码组合，匹配博图内按钮图标；README 明确按钮同时控制 SCL/GRAPH 与 STL 两套监控，并补充离线/断连自动清框恢复、隐藏页签/后台块暂停绘制、关闭开关后清框等行为说明。

## STL v66（2026-12-27）

- **灰色变量信息框再降高度**：用户反馈灰色框上下仍略显重叠。`StlOverlay` 对 `Kind=3` 单独使用 `commentBoxH = Math.Max(12, boxH - 2)`、`commentY = screenY + (boxH - commentBoxH)/2`（垂直居中）；其他 RLO/值/额外/地址框仍为 `boxH = lineH - 2`。实测注释框背景高由 20px 降为 18px（含边框约 22px→20px），相邻行间隙进一步增大。
- **版本/产物**：`stl-v20-port-66-gray-comment-height`，`bin/TiaStMonitor.EditorPrototype.V20.Stl.v66.dll`；`build/stl-v66.rsp`。16:20:04 注入 TIA PID 15192/HWND 66972；日志 `STL_START ... version=stl-v20-port-66-gray-comment-height enabled=true`、`STL_PATCHED ... STXViewChildrenManager.OnPaint mode=prefix-zorder`、`STL_NATIVE_TIP view=037511A0 rect=515,96,539,20`（热区高度同步降为 20），无 FAULT；截图 `logs/stl-v66-gray-gap.png`。SCL v98 未改。

## STL v64–v65（2026-12-27）

- **改为原生层序（v65）**：STL 补丁从 `STXView.Redraw` 后置改为 `STXViewChildrenManager.OnPaint` 前缀（`mode=prefix-zorder`）。`STXView.Redraw` 先画背景、程序文本、边框和光标，随后进入 `OnPaint`：自绘框在前缀绘制，再画 `DebugOverlay`（原生监控面板）等子叠加层；原生面板不透明，自然覆盖重叠的程序文本与自绘框，与 SCL 的 `ContentDraw → Postdraw` 层序一致。
- **去掉按面板左边界缩宽**：删除 `GetContentRight`、`FitWithEllipsis` 与 `AddBox` 的 `rightLimit` 水平裁剪；长注释恢复完整显示，不再因面板左边界产生 `...` 截断；v63 的 `boxH = lineH - 2` 高度规则保留。
- **程序段视口硬裁剪**：在 `OnPaint` 前缀 `Save` Graphics，`SetClip(new Rectangle(0, 0, viewW, viewH), CombineMode.Intersect)` 后绘制自绘框，`finally` 恢复；裁剪边界是 `STXView` 编辑器视口（程序段范围），不是原生监控面板左边界。悬停热区同样与视口求交，防止被面板覆盖的框仍触发悬停。即使原生面板透明、隐藏或拖动时序异常，自绘框也不会越出程序编辑区。
- **缓存边界收紧**：帧间只保留宽度高水位 `Dictionary<string,int>`（`WidthStates`）、字体、视图引用，以及悬停几何/原生 line+segment 引用（`HoverTarget`）；删除带实时值文本的 `BoxesByView` 缓存。实时值和注释文本每帧重新从 TIA 原生接口读取，绘制用的 `StlBox` 仅为本次 `OnPaint` 的局部对象；`ClearBoxes` 只清悬停状态，`PaintedViews` 仅记录视图引用用于重绘。
- **v64 中间版本**：先切到 `OnPaint` 前缀但注释读取误传了 children manager 而非 `view`，导致注释框消失（boxes 38/24）；v65 修正 `GetNativeLineComment(view, line)`，注释框恢复（boxes 62/28）。
- **构建/注入/验证**：`build/stl-v65.rsp` → `bin/TiaStMonitor.EditorPrototype.V20.Stl.v65.dll`；16:09:55 注入 TIA PID 15192/HWND 66972。日志 `STL_START ... version=stl-v20-port-65-zorder-viewport-clip enabled=true`、`STL_PATCHED ... STXViewChildrenManager.OnPaint mode=prefix-zorder`、`STL_VIEW lines=24 boxes=62 viewW=2321 viewH=601` / `lines=10 boxes=28 viewW=2321 viewH=265`，无 FAULT。截图确认自定义 RLO/值/额外/地址/变量信息框与原生面板同时正常，完整灰底注释框在原生面板左侧可见、无覆盖冲突；v65 日志仍有 `STL_NATIVE_TIP view=037511A0 rect=522,23,539,22`（悬停管线命中）。SCL v98 未改。

## STL v57–v63（2026-12-27）

- **v60 原生面板裁剪（曾误用边界）**：通过 `GetViewAreaBorders(ViewArea.DebugOverlay)` 得到 863，但该值含 DebugOverlay 子项内偏移；实际原生监控面板从 `STXView.m_STXViewChildrenManager.Left`（784）开始，导致长注释框仍盖住“地址”列。
- **v61 诊断**：一次性日志确认 `leftBorder=75`、`m_LeftBorder=75`、`mgrLeft=784`、`GetViewAreaBorders(DebugOverlay) left=863`，并记录 `view.PointToScreen(0,0)={62,529}`；诊断字段随后从 `STL_VIEW` 日志移除。
- **v62 修复**：`StlOverlay.GetContentRight` 优先返回 `m_STXViewChildrenManager.Left`（784），所有行内框限制在 `rightLimit-2` 左侧；注释框（Kind=3）按可用宽度以 `...` 截断，完整备注继续走 TIA 官方 Tooltip。实测第一行注释框止于屏幕约 842px，原生地址列自约 848px 开始，无重叠；悬停 OCR 仍识别到 `static: Int / 内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`。
- **版本**：`stl-v20-port-62-panel-manager-left`，`bin/TiaStMonitor.EditorPrototype.V20.Stl.v62.dll`；仅修改 STL，SCL v98 未动。
- **v63 行高微调**：用户反馈行内框略大、上下两行贴合；`boxH` 由 `lineH` 改为 `lineH - 2`（`Math.Max(12, lineH - 2)`），文字字号不变。像素验证左栏每行色块高度 22px、行距 24px，垂直间隙约 2px；版本 `stl-v20-port-63-compact-box-height`，产物 `bin\TiaStMonitor.EditorPrototype.V20.Stl.v63.dll`，15:05 注入 TIA PID 15192，SCL 未改。

## STL v53–v56（2026-12-27）

- **变量信息完整显示**：`StlOverlay` 的行内 `变量信息:` 框不再调用 `Shorten` 截断，直接显示 TIA 原生 `GetLineComment(line)` 全文（空注释不绘制、不占位）。
- **统一自适应宽度**：v54/v55 将 STL 值框改为高水位只增不减（键 `i|kind|lineText`，普通类型 36 字符、`STRING/WSTRING` 30 字符行内上限）；v56 进一步把 RLO、值、额外、地址、变量信息全部统一为“当前文本 + 2 字符余量、只增不减、禁止向下钳制”，值框用 `(i|kind|lineText)` 高水位，其余按行高水位。
- **原生 Tooltip 管线**：保留 v49–v52 的官方 Tooltip 接入（v52 `STXView.UpdateHoverObjects` + `STXToolTipExtender.GetRectFromHoverObjects`），不恢复自绘提示窗体；v54/v55 临时调用文本诊断已移除。
- **版本**：`stl-v20-port-56-adaptive-width-full-comment`，`bin/TiaStMonitor.EditorPrototype.V20.Stl.v56.dll`。

## v98（2026-12-27）

- **SCL 提示程序清理**：入口在热注入后清理旧程序集残留的自绘提示窗体；SCL 不再创建自绘提示，悬停提示统一交给 TIA 官方 Tooltip。
- **SCL/GRAPH 宽度规则**：值框宽度为“当前显示文本墨迹宽度 + 2 个字符余量”，按 `(source|kind)` 记录已见最宽值并只增不减；去掉按当前帧或类型上限向下钳制的逻辑，修复 Byte/Int/DInt/Word 等比例字体宽度和位置来回抖动。
- **显示长度**：`STRING/WSTRING` 行内显示超过 30 字符时截断为省略号；其余类型超过 36 字符时截断。截断只影响行内显示，不改数据。
- **GRAPH 动作表**：按动作变量/表达式逐项使用 TIA 原生 `Edge` 锚点叠加值框；修复点击、双击、拖选、复制中间变量时文字消失或光标跳到行尾的问题。
- **测试程序**：SCL、STL、GRAPH、MIXED 四个公开测试块的用户变量统一追加 `_<数据类型>` 后缀（如 `#iGraphCount_DInt`、`#iGraphFlag_Bool`），便于识别类型和维护；四个块已重新导入、编译并保存。

## v97

- 删除 `src/v20-scl/ValueHover.cs` 及 SCL 侧自绘提示窗体实现。
- 清理相关入口；STL 仅保留原生变量信息注释框（STL v49 起其悬停提示也已删除，改走 TIA 官方 Tooltip）。

## v96

- 移除 SCL 自定义提示挂接；SCL 悬停改走 TIA 原生 Tooltip，避免自绘提示抢焦点或覆盖官方提示。

## v93–v94

- 调整 `STRING/WSTRING` 行内显示长度与提示字体（该阶段版本已被 v97–v98 的原生 Tooltip 方案取代）。

## v91

- 统一 SCL/GRAPH 宽度规则：在当前显示文本墨迹宽度基础上加 2 个字符余量，只增不减，不再向下钳制；参考宽度改为仅用于 TIA Help 数据类型范围核对。
- 修复 LINT、DINT、INT、WORD、BYTE 等类型框过宽或实时刷新时位置抖动的问题。

## v83

- 修复 GRAPH 动作表鼠标交互：修正原生光标坐标基准与选区的相对坐标处理，避免拖选时覆盖/丢失变量文字；支持选中后复制。

## v77–v82

- GRAPH 值框改为按每个动作项取原生锚点并自动扩展；补齐点击、双击、拖选、复制验证。
- GRAPH 宽度与 SCL 统一为自适应规则。

## STL v49（2026-12-27）

- **STL 悬停提示改走 TIA 原生**：删除 `StlOverlay.cs` 内的自建 `PopupTipForm`、无边框置顶提示窗、全部悬停鼠标钩子及 `StlBox.Tooltip` 字段；保留行内实时值、RLO、淡灰“变量信息”框与原生注释读取。
- **实测**：鼠标悬停原生变量 token 时 TIA 官方 Tooltip 显示 `static: Int / 内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`（完整注释）；行内框继续截断显示；TIA 不再出现自绘提示小窗。截图 `logs/stl-v49-real-mouse-crop.png`、`preview/readme-tooltip.png`。
- **版本**：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v49.dll`（`stl-v20-port-49-native-tooltip-only`）。

## STL v50–v52（2026-12-27）

- **行内顺序调整**：STL 行内框顺序改为 `RLO → 值 → 额外 → 地址 → 变量信息`；空字段不占位，后续框依次前移。`StlBox` 不再自建提示字段，注释框仍使用淡灰 `RGB(240,240,240)` 背景。
- **原生 Tooltip 接管**：在 `STXView.UpdateHoverObjects` 与 `STXToolTipExtender.GetRectFromHoverObjects` 后置中，鼠标进入行内“变量信息”框时把 TIA 原生 `m_HoverObjLine`/`m_HoverObjSegment` 指向该行变量段，并将官方热区替换为注释框矩形；提示文本、样式、延时和关闭全部沿用 TIA 原生 `ToolTipInfoRequest`/`ToolTipInfo` 管线，不再创建自绘提示窗体或鼠标提示程序。
- **实测**：对行内第 1 条注释框悬停，TIA 官方 Tooltip 显示 `static: Int / 内部扫描计数：这是一个很长的变量中文备注用于测试原生变量信息列显示效果`；行内框继续截断显示。日志 `STL_PATCHED_HOVER update=True rect=True extender=True`、`STL_NATIVE_TIP view=037511A0 rect=501,23,394,24`；截图 `logs/stl-v52-native-tooltip.png`、`logs/stl-v52-native-tooltip-crop.png`。
- **版本**：`bin/TiaStMonitor.EditorPrototype.V20.Stl.v52.dll`（`stl-v20-port-52-reorder-native-tip`）。

## STL v48

- STL 保持独立模块；实时值、RLO、原生变量信息注释正常；支持离线清框，隐藏/未打开块停止绘制。（自建悬停提示为历史行为，v49 已删除。）

## 早期版本

- `source/tia-editor-inline-v57-four-parts/` 保留 V57 历史基线与原始资料；当前 V20 实现为重新适配版本。
