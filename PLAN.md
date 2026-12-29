# 当前问题与实施计划

> 更新日期：2026-12-29 16:37  
> 当前状态：TIA Portal **V20 Update 7（V20 UPDATE7）** 仍在测试中；SCL/GRAPH 基线 `v106`（GRAPH 取消监控残留已修复，待注入实机复测），STL 基线 `v71`；GitHub 仓库未归档。四套公开测试块已完成注释与指令扩充的文本定稿及静态核查，**导入 TIA Portal 编译与在线验证仍待执行**。  
> 第 1、2 节为已解决并实机确认的问题记录；第 3 节为 12/29 测试程序扩充成果与剩余待办；详细口径见 `spec/规范-v2-合并版.md` §20。

## 1. 已解决问题（2026-12-28 完成，2026-12-29 同步记录）

以下四项对应原 `PLAN.md` 第 1–4 项，已在 TIA Portal V20 Update 7（V20 UPDATE7）在线确认正常；实现细节、日志证据与产物见 [`CHANGELOG.md`](CHANGELOG.md) 的 v99–v105 / STL v67–v71 章节。

### 1.1 SCL：IF 条件结果框（已解决）

- 原现象：`IF #ioManual.Mode THEN` 行内只显示 `#ioManual.Mode` 的 `TRUE` 框，缺少原生监控面板里的“结果 TRUE”框。
- 实现：`Layout.cs` 按原生 `SCLDebugItemStatement`（`IF` / `ELSIF` / `ELSEIF`）与 `FindThenTarget` 定位 `THEN` 行右边界，结果值由 `ResolveDisplayValue` 从原生调试数据读取；源码文本只用于定位，不自行推算。
- 验证：`SCL_IF_ITEM` 1120 条、`SCL_IF_STMT` 120 条、`SCL_IF_THEN` 90 条；用户确认在线显示正常。

### 1.2 值框宽度规则（已解决）

- **总规则**：按已见最大实时显示文本 + 2 字符余量增长，不超过该数据类型合法最大显示宽度；高水位只增不减。
- **BOOL**：最大显示值是 `FALSE`，从第一帧起固定为 `FALSE` 宽度，不再额外 +2。
- **超限处理**：实际显示超过类型参考宽度时不截文字，按实际宽度显示并记录 `SCL_WIDTH_OVER`。
- **类型范围**：启用固定格式类型（BOOL、SINT/INT/DINT/LINT、USINT/UINT/UDINT/ULINT、BYTE/WORD/DWORD/LWORD、CHAR/WCHAR）；REAL/LREAL、时间日期族沿用 36 字符显示上限。
- **STRING/WSTRING**：行内显示上限统一为 36 字符，不按 254/16382 类型总长度计算。
- **像素内边距**：保留 `pad`/`slotW` 的视觉留白，只限制文本余量。
- 验证：`SCL_WIDTH_OVER` 日志确认比例字体下 `16#0000`（60px）宽于参考 `16#FFFF`（53px）时按实际宽度显示、未截断。

### 1.3–1.4 GRAPH：层级与带注释动作行（已解决）

- 原现象：自绘框高于原生监控面板；动作表达式后的 `FALSE` 框压住绿色注释。
- 实现：挂点改到 `OverlayManager.Postdraw` 前缀（原生监控面板之前），`GraphOverlay` 按 `m_View` 映射 ActionList 视图并做视口裁剪；值框使用原生 `Edge` 锚点，注释由 `CaretMapper.ShiftGlyphBuffers` 整体往后排。本轮未实现超长注释的截断/隐藏。
- 验证：`GRAPH_PUBLISH` / `GRAPH_PAINT_LAYER` 日志与 `logs/graph-v105-layer-comment-overview.png`、`-false.png`、`-true.png`；用户确认在线显示正常。

### 1.5 SCL/STL 注释重叠验证（保留待补测项）

- STL 框从整行所有文本段的最大右边界之后绘制，SCL 通过 `ShiftGlyphBuffers` 将框后字形右移，常规注释不重叠。
- 2026-12-29 已在四套测试程序中逐行补齐中文注释并做静态核查（XML 解析、注释覆盖率、UId 唯一性、指令白名单）；行尾 `//`、块注释和多行注释与自绘框的实际重叠仍待导入后在线实测。

### 1.6 STL：部分有地址的行未显示地址（已解决）

- 原现象：`CALL #ton10s` 参数行 `IN :="Tag_17"`、`PT :=...`、`Q :="Tag_18"` 等原生地址列有 `%M1000.0` / `%M1000.1`，行内无地址框。
- 原根因：地址曾通过 `ExtractAddress(lineText)` 从源码解析，带引号全局符号仅硬编码 `"Tag_0"`～`"Tag_2"`。
- 实现：改从 TIA 行模型 `GetNativeLineString(line, "GetAdditionalAbsoluteInformation")` 直接读取绝对地址；`ExtractAddress` 已停用，不再有硬编码映射；原生无地址时不画框。
- **硬规则（持续有效）**：地址、RLO、值、额外、变量信息、IF 条件结果等所有显示内容，必须全部来自 TIA Portal 原生在线监控/调试接口；禁止解析源码推算地址或值、禁止硬编码映射、禁止沿用旧值；原生没有地址或值时不显示、不占位。源码文本只能用于定位/排版。
- 验证：`editor-v20-stl.log` 中 240 条 `STL_ADDR`；用户确认在线显示正常。

## 2. 实施顺序（均已完成）

1. ~~**宽度规则**：先在 SCL/GRAPH 共用宽度逻辑实现并验证。~~ → v99–v105 完成。
2. ~~**GRAPH**：层级修复 + 注释行位置调整（超长注释截断/隐藏暂缓）。~~ → v105 完成。
3. ~~**IF 结果框**：先诊断原生结果项，再修复 `IF`/`ELSIF`/多行条件。~~ → v105 完成。
4. ~~**STL 地址修复**：先只读确认原生地址字段，再移除源码解析路径；原生无地址则隐藏。~~ → STL v71 完成。

## 3. 测试程序扩充（2026-12-29 文本定稿已完成）

在原有公开测试程序块中补充，不新建独立测试块；不修改真实项目或生产程序。本轮按用户要求为**每个变量加行尾中文注释（不标数据类型）、每行程序加中文注释**，并尽可能多加 S7-1500 合法指令以便覆盖测试；规范见 `spec/规范-v2-合并版.md` §20，权威清单见 `test-plc/typed/README.md`。

### 3.0 唯一应导入的最新程序（其余均为过时文件）

| 语言 | 唯一权威文件 | 规模 |
| --- | --- | --- |
| SCL | `test-plc/typed/FB_TIA_MON_TEST_SCL_typed.scl` | 1260 行 / 431 变量全注释 / 1157 行含 `//` |
| STL | `test-plc/typed/FB_TIA_MON_TEST_STL_typed.awl`（或 `test-plc/FB_TIA_MON_TEST_STL.awl`） | 568 行 / 16 NETWORK / 400 程序行 + 110 声明变量全注释 |
| GRAPH | `test-plc/typed/FB_TIA_MON_TEST_GRAPH.xml` | 2748 行 / 6 Step / 59 Action / 24 顶层成员全注释 |
| 混合 | `test-plc/typed/FB_TIA_MON_TEST_MIXED.xml` | 3025 行 / 16 成员全注释 / SCL 63 行 + STL 103 条 / LAD 原文未改 |

过时文件勿导入：`typed/FB_TIA_MON_TEST_SCL.xml`、`typed/FB_TIA_MON_TEST_STL.xml`、`FB_TIA_MON_TEST_GRAPH_openness.xml`、`FB_TIA_MON_TEST_MIXED_openness.xml`、`FB_TIA_MON_TEST_import_v21/v22/v23.scl`。

### 3.1 SCL 测试块（已完成）

- 已完成第十、十一批扩充：字符/宽字符/字符串互转（`CHAR_TO_STRING`、`STRING_TO_CHAR`、`WCHAR_TO_WSTRING`、`WSTRING_TO_WCHAR`、`CHAR_TO_WCHAR`、`WCHAR_TO_CHAR`、`BYTE_TO_CHAR/CHAR_TO_BYTE`、`WORD_TO_WCHAR/WCHAR_TO_WORD` 等）、S7-1500 兼容 S5 定时器（`S_PULSE`、`S_PEXT`、`S_ODT`、`S_ODTS`、`S_OFFDT`）、`CONVERT`、`VARIANT_TO_DB_ANY/DB_ANY_TO_VARIANT`、`ReadFromArrayDB/WriteToArrayDB`、`SCATTER_BLK/GATHER_BLK`、`S_CONV/STRG_VAL/VAL_STRG`、BCD 转换及各类显式转换，合计 156 个函数调用全部命中 V20 S7-1500 官方帮助。
- **唯一修复**：`typed/FB_TIA_MON_TEST_SCL_typed.scl:815` 的 `LREAL_TO_REAL` 在官方显式转换表中不存在，已改为允许的标准隐式赋值 `#rFromLReal_Real := #lrB_LReal;`。程序体无未声明 `#变量` 引用。
- 431 个声明变量行尾中文注释（不标类型），1157 行含 `//` 注释。

### 3.2 STL 测试块（已完成）

- 16 个 NETWORK / 400 程序行覆盖基础位逻辑、整数/双整数/实数四则、字逻辑与双字移位循环、比较、`ITD/+D/DTR`、`RND+/RND-`、`BTI/ITB/BTD/DTB`、`INVI/INVD`、`NEGI/NEGD`、S5 定时器 `SD/SE/SP/SS/SF`、IEC 定时器 `TP/TON/TOF/TONR` 与 `RESET_TIMER/PRESET_TIMER`、计数器 `CTU/CTD/CTUD`、跳转与 `LOOP`；67 个助记符全部命中 V20 S7-1500 官方帮助，按限制不含 `XW` / `SA`。
- 400 程序行全部逐行中文注释，110 个声明变量行尾中文注释（不标类型）；`typed/FB_TIA_MON_TEST_STL_typed.awl` 与 `FB_TIA_MON_TEST_STL.awl` 去类型后缀后 432 条程序行一致。

### 3.3 GRAPH 测试块（已完成）

- 保留 6 Step / 6 Transition / 12 Connection / 系统成员 `RT_DATA` 与 LAD 条件、互锁、监控结构；动作扩充为 53 条有代码动作（共 59 个 `<Action>` 双 Token 节点），覆盖算术与 MOD、移位、位逻辑、转换、字符串、`SQRT/ABS/SQR/TRUNC/ROUND/MIN/MAX` 与边界比较；18 个动作函数全部命中 V20 S7-1500 官方帮助。
- 顶层 24 个成员（含 11 个用户动作变量）全带中文 `<Comment>`（不标类型），每条动作在换行 Token 前附 ` // 中文说明`。

### 3.4 混合测试块（已完成）

- 严格遵守「梯形图不用增加，只增加 SCL/STL」：`ID="5"` LAD 段逐字未改。
- `ID="E"` STL 段 4 → 103 条 `StlStatement`（103 条注释，含 6 条纯注释分段行），`ID="17"` SCL 段 4 → 63 行（63 条注释、41 次函数调用）；Interface 7 → 16 个成员全带中文注释（不标类型）。
- SCL 34 个唯一函数、STL 36 个唯一助记符全部命中已核对白名单；STL/SCL 段 UId 各 309/1123 个均唯一；XML 解析通过。

### 3.5 剩余待办

- 将上述四套最新程序通过 Openness 或 TIA 导入独立测试项目并编译，确认 0 error；再下载并在线检查实时框位置/宽度/注释不重叠、离线清框、共享工具栏开关与滚动缩放稳定性。
- 编译通过后由 Openness 重新导出与最新 `.scl` / `.awl` 一致的 `typed/FB_TIA_MON_TEST_SCL.xml` 与 `typed/FB_TIA_MON_TEST_STL.xml`，替换过时快照。
- SCL 中 BOOL FALSE 橙色、TRUE 绿色的配色经复核决定**暂时不改**（见 `spec/规范-v2-合并版.md` §9.2、§20.3）。

## 4. 验收与记录

- 每条新增指令先对照本机 TIA Portal V20 Update 7（V20 UPDATE7）官方帮助；帮助中没有或当前 CPU 不支持的，记录到“不支持/已排除”清单。
- 通过 Openness 在独立测试项目导入、编译、下载并在线检查；补充测试记录和 `CHANGELOG.md`。
- 2026-12-29 静态核查已完成：XML 语法解析、LAD 未变比对、注释覆盖率 100%、指令白名单 0 缺失、UId 唯一性与禁用指令扫描；**导入编译与在线验证尚未执行**。
- 验证项：实时框位置/宽度/注释不重叠、离线/隐藏页签清框、共享工具栏开关、滚动与缩放稳定性。
- 保持只读边界：不修改 TIA 安装目录、生产程序块或 PLC 变量。

## 5. 已删除、不再加入的要求

- 实时框双击原位编辑。
- 按程序块分别记忆开关。
- GRAPH 动作表点击/双击/拖选/复制修复要求，以及“不得回退”条款。
