# 测试块变量类型后缀版

本目录是 2026-12-27 对独立测试项目中的 4 个测试块做变量名类型后缀后的版本。

## 命名规则

变量名后追加 `_<数据类型>`，例：

- `iCycles : Int` → `iCycles_Int`
- `mString : String[32]` → `mString_String32`
- `aValues : Array[1..3] of Int` → `aValues_ArrayInt`
- `stRuntime.iValue : Int` → `stRuntime_Struct.iValue_Int`
- `uRuntime : "UDT_TIA_MON_TEST"` → `uRuntime_UDT_TIA_MON_TEST`

UDT 定义内部的字段（`iValue/rValue/bFlag/sText`）不在此次改名范围内；系统数据类型（`TON_TIME` 等）内部成员同样保持原样。

## 文件

- `FB_TIA_MON_TEST_SCL.xml`：从 TIA 导出的当前 SCL 块（296 个顶层变量 + 结构体内字段已改名）
- `FB_TIA_MON_TEST_STL.xml`：当前 STL 块（41 个变量已改名）
- `FB_TIA_MON_TEST_MIXED.xml`：混合块唯一最新权威文件（原 7 个变量已改名，2026-12-29 扩充为 16 成员全注释 + SCL 63 行 + STL 103 条；LAD 段未改）
- `FB_TIA_MON_TEST_GRAPH.xml`：当前 GRAPH 块（2 个用户变量已改名，GRAPH 内部系统成员未改）
- `FB_TIA_MON_TEST_SCL_typed.scl`、`FB_TIA_MON_TEST_STL_typed.awl`：由文本源生成的对应改名版本

## 验证

已将 4 个 XML 通过 Openness `Import(..., Override)` 导入 TIA 项目并执行 PLC 编译：

```text
fb_tia_mon_test_graph: success
fb_tia_mon_test_scl:   success (仅既有精度告警)
fb_tia_mon_test_stl:   success
fb_tia_mon_test_mixed: success
errors: 0
```

原始文件备份位于 `backup/rename-20261227-0218/`。

## 2026-12-29 注释与指令扩充状态

- `FB_TIA_MON_TEST_SCL_typed.scl`：1260 行、1157 行含 `//` 注释，431 个声明变量全带行尾中文注释；已修复唯一 S7-1500 不兼容写法 `LREAL_TO_REAL`（改为官方隐式赋值）。
- `FB_TIA_MON_TEST_STL_typed.awl`：568 行、16 NETWORK / 400 程序行全部逐行注释，110 个声明变量行尾中文注释（不标数据类型）；根目录 `../FB_TIA_MON_TEST_STL.awl` 已同步同一套程序（变量名不带类型后缀，保留原 41 条长备注）。
- `FB_TIA_MON_TEST_GRAPH.xml`：2748 行，顶层 24 个成员全带中文注释，6 Step / 53 条带行尾中文注释的动作；系统成员与 6 Transition / 12 Connection 不变。
- `FB_TIA_MON_TEST_MIXED.xml`：3025 行，16 个 Interface 成员全带中文注释；LAD 段原文未变，SCL 段 63 行全注释（41 次函数调用），STL 段 103 条 `StlStatement` 全注释（含 6 条纯注释分段行）；全部指令命中 V20 S7-1500 已核对白名单。

## 三套最新程序权威清单（2026-12-29 S7-1500 / TIA V20 Update 7 标准定稿）

| 语言 | **唯一应导入的最新程序** | 导入方式 | 过时/非最新文件（勿导入） |
|---|---|---|---|
| SCL | `FB_TIA_MON_TEST_SCL_typed.scl`（1260 行 / 431 变量 / 全注释） | TIA Portal「外部源文件 → 导入」生成 FB，再编译 | `FB_TIA_MON_TEST_SCL.xml`（296 顶层变量、NetworkSource 为旧版极简 AST，缺第十、十一批）、`../FB_TIA_MON_TEST_import_v21/v22/v23.scl` |
| STL | `FB_TIA_MON_TEST_STL_typed.awl`（带 `<类型>` 后缀，568 行）；或 `../FB_TIA_MON_TEST_STL.awl`（无后缀，同一套 16 段程序） | TIA Portal「外部源文件 → 导入」生成 FB，再编译 | `FB_TIA_MON_TEST_STL.xml`（12/27 的 41 变量 / 6 程序段快照） |
| GRAPH | `FB_TIA_MON_TEST_GRAPH.xml`（2748 行 / 6 Step / 59 Action / 24 成员全注释） | Openness `Import(..., Override)` 或 TIA「外部块 → 导入」，再编译 | `../FB_TIA_MON_TEST_GRAPH_openness.xml`（12/26 单 Token 原型） |
| 混合（LAD+STL+SCL） | `FB_TIA_MON_TEST_MIXED.xml`（3025 行 / 16 成员全注释 / SCL 63 行 + STL 103 条 / LAD 未改） | Openness `Import(..., Override)` 或 TIA「外部块 → 导入」，再编译 | `../FB_TIA_MON_TEST_MIXED_openness.xml`（12/26 早期原型） |

**S7-1500 / V20 标准核查结论**：按本机 TIA Portal V20 Update 7（V20 UPDATE7）官方帮助逐项核对——SCL 156 个函数调用（含 `S_CONV` / `STRG_VAL` / `VAL_STRG`、显式转换、BCD）、STL 67 个助记符（含 `RND+` / `RND-` / S5 定时器 / IEC 多实例 `TON` / `CTU` / `CTUD`）、GRAPH 18 个动作函数全部命中；仅发现并修复了 SCL `LREAL_TO_REAL` 一项（官方显式转换表无此函数，LREAL→REAL 为允许隐式转换）。STL 按 S7-1500 限制不含 `XW` / `SA`。SCL 程序体无未声明 `#变量` 引用。混合块新增 SCL 34 个唯一函数、STL 36 个唯一助记符全部命中已核对白名单（0 缺失）。

**待执行**：本轮为文本定稿，尚未在 TIA Portal 中导入/编译；如有需要，可导入上述四套最新程序执行 PLC 编译确认 0 error，并由 Openness 重新导出与之对应的 SCL/STL XML。
