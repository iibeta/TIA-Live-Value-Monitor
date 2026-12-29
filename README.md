# TIA Portal（博途）实时值监视器

**TIA-Live-Value-Monitor** · 面向 TIA Portal 的编辑器内联在线值监视工具。

在 SCL / STL 编辑器和 GRAPH 动作表中，把变量的原生在线实时值直接显示在代码或动作旁边；只读显示，不修改 PLC 程序与变量。

> **项目状态**：V20 版本仍在测试中，功能与实现持续完善，尚未归档冻结。当前基线为 **TIA Portal V20 Update 7（V20 UPDATE7）**；V20 载荷（SCL / STL / GRAPH）以 V20 Update 7 的程序集和方法为基准，**不保证可直接用于其他 TIA 版本或 V20 其他更新级别**。

| 项目 | 当前状态 |
| --- | --- |
| 唯一验证基线 | TIA Portal V20 Update 7（V20 UPDATE7） |
| 项目状态 | 测试中（持续完善） |
| 支持视图 | SCL 编辑器、STL 编辑器、GRAPH 动作表、混合语言块中的 SCL / STL 视图 |
| 当前版本 | SCL/GRAPH 模块 `v106`；STL 模块 `v71` |
| 公开仓库范围 | 工具源码、构建产物、四类公开测试块及测试记录；不包含生产 PLC 程序 |

**快速导航**：[核心特性](#核心特性) · [效果截图](#效果截图) · [快速开始](#快速开始) · [功能范围](#功能范围) · [技术说明](#技术说明) · [仓库结构](#仓库结构) · [测试块与文档](#测试块与文档) · [兼容性与基线](#兼容性与基线) · [常见问题](#常见问题)

> 已确认的宽度规则与四项问题的实施方案见 [`PLAN.md`](PLAN.md) 第 1–2 节；四类公开测试块的最新注释与指令扩充成果、唯一权威清单见 [`PLAN.md`](PLAN.md) 第 3 节与 [`spec/规范-v2-合并版.md`](spec/规范-v2-合并版.md) §20；v99–v105 / STL v67–v71 的修复与验证记录见 [`CHANGELOG.md`](CHANGELOG.md)。

## 核心特性

- **原生在线值内联显示**：SCL、GRAPH 动作表和 STL 视图在变量/表达式旁显示当前在线值；所有读数来自 TIA 原生在线调试代理（`DebugManager.GetDebugDetailNodes` 的 `OutputString`）。
- **SCL / GRAPH**：SCL 编辑器显示变量、表达式和 `IF` 结果值框；GRAPH 在动作表逐项叠加值框（主流程画布不叠加）；值框宽度按当前显示文本自适应，同信号只增不减，避免刷新时左右跳动。
- **STL**：语句右侧显示 RLO、值、额外、地址和原生“变量信息:”注释框；注释读取 TIA 原生 `STXViewTagInfo.GetLineComment(line)`，灰色注释框随视口裁剪，长备注可使用 TIA 官方 Tooltip 查看。
- **共用工具栏开关**：SCL / STL / GRAPH 编辑器与混合语言块的工具栏右侧均显示“实时值显示”按钮（眼镜 + 代码行 + 绿色箭头），始终可点击、不依赖编辑器焦点；蓝色外框表示已开启。点击一次同时开启或关闭 **SCL/GRAPH** 与 **STL** 两套监控。
- **自动隐藏与恢复**：TIA 转离线或连接断开时，SCL/GRAPH/STL 行内框与悬停提示自动清除，重新上线后自动恢复；程序块切到后台、隐藏页签或不在当前界面时停止取值、排版和绘制，重新显示后自动恢复；工具栏开关状态保持不变。
- **重启自动注入**：`Watch-EditorInline.ps1` / `.vbs` 监视 TIA 进程；TIA 重启后按已保存状态自动注入 SCL/STL 模块。
- **只读、可回滚**：监控运行时不写 PLC 变量、不修改生产程序块；SCL/STL 分别具有独立 DLL、PatchId、日志和回滚脚本。

## 效果截图

以下程序块截图使用 SCL/GRAPH v98、STL v66 基线在最大化 TIA Portal V20 窗口中截取，仅使用四个公开测试块，已裁去项目标题、项目树、工具栏和底部状态栏，以保护项目信息。当前代码与产物已推进到 SCL/GRAPH v106、STL v71（见 [`CHANGELOG.md`](CHANGELOG.md)），截图尚未按新版本重截；截图保留 TIA 原生监控值列（变量信息 / 结果），工具栏上的开启按钮见下文“工具栏开启按钮”小节。

### SCL 编辑器

![SCL 编辑器行内实时值框](preview/readme-scl.png)

SCL 测试块 `FB_TIA_MON_TEST_SCL`：变量和表达式右侧显示橙色实时值框（BOOL TRUE 为绿色），右侧为 TIA 原生测试值列。

### STL 编辑器

![STL 编辑器行内实时值与变量信息](preview/readme-stl.png)

STL 测试块 `FB_TIA_MON_TEST_STL`：语句右侧依次显示 RLO、值、额外、地址和灰色“变量信息:”原生注释框；空字段不占位，长注释完整显示并在程序段视口边界裁剪。

### 原生变量悬停提示（TIA 官方）

![STL 原生变量悬停提示](preview/readme-tooltip.png)

鼠标移到行内“变量信息”框或原生变量 token 上时，由 TIA 官方 Tooltip 显示类型和完整原生注释；项目不创建自绘悬停窗体。

### GRAPH 动作表

![GRAPH 动作表行内实时值](preview/readme-graph.png)

GRAPH 测试块 `FB_TIA_MON_TEST_GRAPH`：动作表每个变量/表达式右侧叠加当前在线值框（BOOL TRUE 为绿色，其余为橙色），右侧保留 TIA 原生监视值列。

### 混合语言块（LAD + STL + SCL）

![混合语言块行内实时值](preview/readme-mixed.png)

混合测试块 `FB_TIA_MON_TEST_MIXED`：同一 FB 内含 LAD、STL、SCL 三段程序。LAD 网络不叠加自绘框，只保留原生监控列；STL 段显示 RLO / 值 / 额外 / 地址 / 变量信息；SCL 段显示变量与表达式值框。各语言按当前视图分别处理。

### 工具栏开启按钮

![工具栏长条截图：SCL、STL、GRAPH 与混合语言块上的实时值显示按钮](preview/readme-toolbar.png)

<p align="center">
  <img src="assets/readme-toolbar-button.png" width="128" height="128" alt="实时值显示按钮大图标">
</p>

<p align="center"><sub>实时值显示按钮 · 放大图标</sub></p>

SCL、STL、GRAPH 编辑器以及混合语言块的工具栏右侧均显示“实时值显示”按钮（眼镜 + 代码行 + 绿色箭头）。按钮始终可点击、不依赖编辑器焦点；点击一次同时开启或关闭 **SCL/GRAPH** 与 **STL** 两套监控。

## 快速开始

### 环境要求

- Windows 10 / 11 64 位
- TIA Portal **V20 Update 7（V20 UPDATE7）**，已打开工程和测试块
- 工程处于在线状态并开启程序状态监控
- PowerShell（Windows 自带）；无需 Node.js、Python 或额外运行时

### 获取与注入

```powershell
git clone https://github.com/iibeta/TIA-Live-Value-Monitor.git
cd TIA-Live-Value-Monitor

# 打开 TIA V20 工程并进入在线监控后：
.\Start-EditorInline.ps1 -Module Both -EnableMonitor
```

若系统 PowerShell 执行策略禁止直接运行脚本，请使用：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Start-EditorInline.ps1 -Module Both -EnableMonitor
```

注入后，SCL、STL、GRAPH 与混合语言块的工具栏右侧会出现“实时值显示”按钮；开启时按钮带蓝色选中外框。

### 常用命令

```powershell
# 仅 SCL / GRAPH（自动选用 bin 下最新 Scl DLL）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Start-EditorInline.ps1 -Module Scl -EnableMonitor

# 仅 STL，可显式指定 TIA 进程与版本
powershell -NoProfile -ExecutionPolicy Bypass -File .\Start-EditorInline.ps1 -Module Stl -TiaPid <PID> -StlPayload .\bin\TiaStMonitor.EditorPrototype.V20.Stl.v71.dll -EnableMonitor

# 回滚（全部或单模块）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Stop-EditorInline.ps1 -Module Both

# 启动自动注入守护
powershell -NoProfile -ExecutionPolicy Bypass -File .\Watch-EditorInline.ps1
```

未指定 `-SclPayload` / `-StlPayload` 时，注入脚本会选用 `bin` 下对应模块的最新 DLL。开发期同一 TIA 进程会锁定已加载的旧 DLL；重新编译后可显式指定新构建，或关闭 TIA 后再替换默认 DLL。

### 自动注入

将 `Watch-EditorInline.vbs` 的快捷方式放入 Windows 启动文件夹，即可在登录后自动监视 TIA 进程。守护进程默认每 10 秒检查一次；发现 TIA 且模块就绪后等待其退出，再进入下一轮。重启后沿用 `enabled.flag` / `stl-enabled.flag` 的开关状态，不会主动改变监控开关。

### 日志

| 日志 | 路径 |
| --- | --- |
| SCL / GRAPH | `%LOCALAPPDATA%\TiaStMonitor\EditorInlineV20\state\editor-v20.log` |
| STL | `%LOCALAPPDATA%\TiaStMonitor\EditorInlineV20\state\editor-v20-stl.log` |
| 自动注入守护 | `%LOCALAPPDATA%\TiaStMonitor\EditorInlineV20\state\watch.log` |

## 功能范围

| 视图 / 程序块类型 | 行内实时值 | 说明 |
| --- | --- | --- |
| SCL 编辑器 | 支持 | 变量、表达式、`IF`/`ELSIF` 原生结果；固定格式类型按合法最大显示宽度封顶且不截字，超限按实际宽度显示并记异常；`STRING/WSTRING` 与其他类型超过 36 字符时行内显示省略号 |
| STL 编辑器 | 支持 | RLO、值、额外、地址、原生变量信息注释框 |
| GRAPH 动作表 | 支持 | 每个动作变量/表达式独立叠加；GRAPH 主流程画布不叠加 |
| 混合语言块 | 按视图支持 | 同一 FB 内 SCL / STL 视图正常叠加；LAD 网络不叠加自绘框 |
| LAD 网络 | 不叠加 | 仅保留 TIA 原生监控显示 |

## 技术说明

- **模块划分**：`src/v20-scl/` 负责 SCL 编辑器和 GRAPH 动作表，当前产物 `bin/TiaStMonitor.EditorPrototype.V20.Scl.v106.dll`；`src/v20-stl/StlOverlay.cs` 负责 STL，当前产物 `bin/TiaStMonitor.EditorPrototype.V20.Stl.v71.dll`；`src/v20-common/` 为共用日志、反射与离线门控。
- **启用状态**：`enabled.flag` 控制 SCL / GRAPH 模块，`stl-enabled.flag` 控制 STL 模块；两套模块各自有独立日志和 PatchId，回滚只撤销对应模块。
- **值框宽度**：以当前显示文本墨迹宽度加 2 个字符余量为基础，同类型/同信号按已见最宽值只增不减，封顶于类型合法最大显示宽度（BOOL 首帧固定 `FALSE` 宽度）；实际显示超过参考宽度时不截字、按实际宽度绘制并记录 `SCL_WIDTH_OVER`，避免比例字体下数值框左右跳动。
- **原生优先**：SCL/GRAPH/STL 不创建自绘提示窗体；悬停提示复用 TIA 官方 Tooltip 管线。
- **层序与裁剪**：STL 自绘框在 `STXViewChildrenManager.OnPaint` 前缀绘制，位于程序文本之后、原生监控面板之前；原生监控面板自然覆盖重叠部分，自绘框同时裁剪到 STXView 编辑器视口，避免溢出程序段范围。

<details>
<summary><b>实现细节（维护者）</b></summary>

- **SCL / GRAPH 补丁**：SCL 入口挂接 `EditOverlay.DrawStringBuffer`、`PLICaretHandler.VirtualRCToPX` / `PXToVirtualRC` 与 `DrawBackgroundSelectionBuffer`；`IF`/`ELSIF` 结果框按 `SCLDebugItemStatement` 与 `THEN` 行右边界定位，结果值来自原生调试项；GRAPH 动作表通过 `GraphOverlay.cs` 挂在 `OverlayManager.Postdraw` 前缀（原生监控面板之前）、按原生 `Edge` 锚点逐项叠加并视口裁剪，注释由 `ShiftGlyphBuffers` 整体往后排。SCL 不绘制注释框；TIA 主流程画布不叠加。
- **STL 补丁**：`STXViewChildrenManager.OnPaint` 前缀绘制自绘框（v65 起），PatchId 为 `tia-st-monitor.editor.v20.stl`。行内顺序固定为 `RLO → 值 → 额外 → 地址 → 变量信息`，空字段不占位；地址由 TIA 行模型 `GetAdditionalAbsoluteInformation` 直接读取（v71 起，不再解析源码）；注释框背景为 `RGB(240,240,240)`，v66 起 `Kind=3` 注释框高度为 `max(12, boxH - 2)` 并垂直居中。
- **原生注释与 Tooltip**：STL 注释来自 `STXViewTagInfo.GetLineComment(line)`；悬停热区通过 `STXView.UpdateHoverObjects` / `STXToolTipExtender.GetRectFromHoverObjects` 接入 TIA 原生 Tooltip。v49 起已删除 STL 自绘 `PopupTipForm` 与鼠标钩子；v52 起保留官方 Tooltip 通路的行内热区。
- **层序（z-order）**：自绘层必须位于 TIA 内置监控面板及其原生调试/测试面板之下；重叠时以原生面板优先。STL 自绘框与悬停热区均以 `STXView` 编辑器视口矩形（`0,0,Width,Height`）与当前 Graphics clip 的交集裁剪，不依赖面板边界来缩宽。
- **缓存边界**：STL v65 起已移除整帧 `BoxesByView` 缓存，只保留宽度高水位 `Dictionary<string,int>`、字体、视图引用与悬停几何/原生引用；实时值、注释文本每帧从 TIA 原生接口重新读取，不进入帧间缓存。
- **可见性门控**：`NativeReflection.IsViewVisible` 在每次绘制或鼠标处理前判断编辑器视口及宿主父链是否可见；隐藏页签或后台块不构建实时框、不弹提示，重新显示后自动恢复。
- **编译**：使用 .NET Framework 4.x `csc.exe` 与响应文件，例如：
  ```powershell
  C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe @build\scl-v106.rsp
  C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe @build\stl-v71.rsp
  ```
- **历史基线**：`src/v20/` 为旧 SCL 基线副本，不随 `src/v20-scl/` 最新改动同步；V57 原始四份文档和原型源码原样保存在 `source/tia-editor-inline-v57-four-parts/`，仅作历史参考。

</details>

## 仓库结构

| 路径 | 内容 |
| --- | --- |
| `src/v20-scl/` | SCL 与 GRAPH 载荷源码（`EditorInline.cs`、`Layout.cs`、`GraphOverlay.cs`、`Paint.cs`、`Caret.cs`、`Toolbar.cs`、`ValueFormat.cs` 等） |
| `src/v20-stl/` | STL 载荷源码（`StlOverlay.cs`） |
| `src/v20-common/` | 共用代码（`Logging.cs`、`NativeReflection.cs`、`OfflineGate.cs`） |
| `src/v20/` | 旧 SCL 基线副本，仅作参考 |
| `bin/` | 各版本 DLL、`Injector.exe`、`Bootstrap.dll`、`0Harmony.dll` |
| `build/` | 编译响应文件和 `Build-v20.cmd` |
| `lib/` | 编译引用库（`0Harmony.dll`） |
| `Start-EditorInline.ps1` / `Stop-EditorInline.ps1` | 注入 / 回滚脚本 |
| `Watch-EditorInline.ps1` / `Watch-EditorInline.vbs` | TIA 进程监视与自动注入 |
| `assets/` | 项目图标（SVG）与 README 按钮放大图标（PNG） |
| `spec/` | 合并设计规范 |
| `test-plc/` | 公开测试块、类型后缀导入文件与测试记录 |
| `preview/` | README 截图、图标预览与指令帮助摘录 |
| `tools/v20-inspect/` | TIA V20 程序集/类型/IL 探测工具与记录 |
| `export/` | 测试块导入说明与 UDT 成员清单 |
| `source/tia-editor-inline-v57-four-parts/` | V57 历史原型、文档与证据（原样保留） |
| `logs/` / `backup/` | 脱敏稳定性记录 / 开发期备份快照 |

## 测试块与文档

`test-plc/` 只包含公开测试块与测试记录，不包含其他 PLC 程序：

| 文件 | 说明 |
| --- | --- |
| `typed/FB_TIA_MON_TEST_SCL_typed.scl` | **SCL 唯一最新权威源码**（1260 行 / 431 变量全注释） |
| `typed/FB_TIA_MON_TEST_STL_typed.awl` | **STL 唯一最新权威源码**（568 行 / 16 NETWORK 逐行注释）；与 `FB_TIA_MON_TEST_STL.awl` 去类型后缀后一致 |
| `typed/FB_TIA_MON_TEST_GRAPH.xml` | **GRAPH 唯一最新权威块**（2748 行 / 6 Step / 59 Action / 24 成员全注释） |
| `typed/FB_TIA_MON_TEST_MIXED.xml` | **混合块唯一最新权威文件**（3025 行 / 16 成员全注释 / SCL 63 行 + STL 103 条，LAD 原文未改） |
| `typed/` | 变量名追加数据类型后缀的测试块导入文件及说明 |
| `typed/README.md` | 四套最新程序权威清单、过时文件排除规则与 S7-1500 核查结论 |
| `STL_测试记录.md` | STL 改动、编译/下载和实机验证记录 |
| `SCL_实时框宽度_测试记录.md` | SCL 值框宽度规则与实测记录 |
| `指令测试完成项.md` | SCL 已完成 / 未支持指令清单 |
| `GRAPH_与混合块_测试记录.md` | GRAPH / 混合块导入要点、OB1 调用条件和在线验证记录 |
| `变量类型后缀_测试记录.md` | 测试块变量类型后缀命名规则与验证记录 |

过时原型（`FB_TIA_MON_TEST_GRAPH_openness.xml`、`FB_TIA_MON_TEST_MIXED_openness.xml`、`typed/FB_TIA_MON_TEST_SCL.xml`、`typed/FB_TIA_MON_TEST_STL.xml`、`FB_TIA_MON_TEST_import_v21/v22/v23.scl`）仅作历史留存，**勿导入**。公开范围仅包含上述测试块及其导入文件、`typed/` 类型后缀版本和对应测试记录；不包含其他 PLC 程序、设备配置、项目归档或生产源程序。

## 兼容性与基线

**当前唯一已实现并验证的基线：TIA Portal V20 Update 7（测试中）。** SCL / STL / GRAPH 载荷依赖 TIA V20 Update 7 内部编辑器程序集、方法签名和原生调试接口，跨版本及 V20 其他更新级别均不能保证兼容。

| TIA Portal 版本 | 当前状态 |
| --- | --- |
| **V20（Update 7 / UPDATE7）** | **当前唯一实现并验证的基线**（SCL / STL / GRAPH 动作表；实测版本为 V20 Update 7） |
| V16、V17、V18、V19 | 未适配；如需支持，需逐版本探测、适配并独立成包 |
| V21、V21.1 及后续 V21.x | 未适配、未验证；需独立探测和实测，不自动继承 V20 结论 |
| V22+（如未来发布） | 未适配；按新主版本单独立项，重新探测内部接口并验证 |

其他版本需遵循“先探测、后适配、再实测”的原则，各自使用独立的运行时模块和安装包，不通过硬编码字段名盲试。具体条款见 [`spec/规范-v2-合并版.md`](spec/规范-v2-合并版.md)。

<details>
<summary><b>历史版本调研（2026-12-26，仅供背景参考）</b></summary>

- **V21.1 已发布**：Siemens 于 2026-11-19 发布 TIA Portal V21.1，作为 V21 连续版本线的更新；官方采用“连续版本线”，V21.1 与后续 V21.x 在 V21 环境下持续提供更新。本工具尚未支持 V21.1。
- **V22 未发布**：截至 2026-12-26，官方主线为 V21.x；Siemens 产品页 FAQ 说明“为什么没有 TIA Portal V22”。本文保留 V22+ 列仅用于说明兼容边界。
- **历史原型来源**：`source/tia-editor-inline-v57-four-parts/` 基于 TIA Portal V21.1 实测，仅作为历史基线原样保留；当前 V20 实现是按 V20 接口重新适配的版本，不是把 V21.1 原型直接改版本号。
- **官方参考**：
  - [Siemens TIA Portal 产品页 FAQ](https://www.siemens.com/en-us/products/tia-portal/)
  - [Siemens 新闻稿：Continuous access to new software: Siemens ends project upgrades in TIA Portal within the V21 line（2026-11-19）](https://press.siemens.com/global/en/pressrelease/continuous-access-new-software-siemens-ends-project-upgrades-tia-portal-within-v21)
  - [TIA Portal V21.1 官方安装文档：General software and hardware requirements](https://docs.tia.siemens.cloud/r/en-us/v21.1/installation/system-requirements-for-installation/general-software-and-hardware-requirements)
  - [TIA Portal V21.1 Sales and Delivery Release（ID 110004176）](https://support.industry.siemens.com/cs/document/110004176/vertriebs-und-lieferfreigabe-tia-portal-v21-1?dti=0&lc=de-ZC)

</details>

## 设计约束

- 监控运行时不修改 TIA 安装目录、不改生产程序块或工程文本、不写 PLC 变量；实时值仅来自 TIA 原生在线调试代理，不使用 Openness 轮询、S7、OPC UA 或自造值。
- 原生无当前值的项不画框、不占位；不沿用上一帧残留值。
- 原生优先：优先复用 TIA 已有控件、事件、提示与工具栏；确认原生能力不足时才编写最小必要的补充代码。不创建自绘悬停窗体。
- 自绘层始终位于 TIA 内置监控面板之下，且限制在编辑器视口内；不覆盖、不接管、不重画原生面板，也不因监控层抢占焦点。
- 程序内部状态按原生编辑器视口隔离，回滚只撤销自己的 PatchId；隐藏/未打开的程序块不消耗取值、排版或绘制资源。
- 后续新增功能与改动说明统一记录在 `CHANGELOG.md`；版本兼容性结论以实际探测和实机验证为准。

## 常见问题

### 重新打开 TIA 后，工具栏按钮消失或实时框不出现？

监控层只存在于当前 TIA 进程内，TIA 重启后不会自动保留上一次的 DLL 注入。这不是监控开关被关闭——`enabled.flag` / `stl-enabled.flag` 中的状态仍然保留。

**处理**：重新运行 `Start-EditorInline.ps1 -Module Both -EnableMonitor`，或运行 `Watch-EditorInline.ps1` / `Watch-EditorInline.vbs`，让守护进程在发现新的 TIA 进程时自动注入并沿用已保存的开关状态。

### 实时值框什么时候会自动隐藏？

- **TIA 转离线或连接断开**：`OfflineGate` 监听 TIA 的 `GoOnline` / `GoOffline` / `SetDisconnected`；离线时自动清除 SCL/GRAPH/STL 的行内框与悬停提示，重新在线后自动恢复。监控开关状态保持不变。
- **程序块不在当前界面**：程序块切到后台、所在页签隐藏或视图不可见时，停止实时取值、排版和绘制，不残留旧框；重新显示后自动恢复。
- **关闭“实时值显示”开关**：SCL/GRAPH 与 STL 两套行内框立即隐藏并清除；开关状态保存到 `enabled.flag` / `stl-enabled.flag`，重启后由自动注入守护沿用。
- **没有有效原生值**：当前没有原生在线值的项不画框、不占位，不沿用上一帧的旧值。

### 为什么没有自绘的鼠标悬停提示框？

为了不抢焦点、不遮挡 TIA 原生界面，项目已删除自绘 `PopupTipForm` 与 STL 自绘悬停钩子；悬停提示统一使用 TIA 官方 Tooltip。SCL 原生变量 token 的悬停提示也由 TIA 自身提供，超长文本可能由 TIA 再次以省略号截断。

### SCL 和 STL 的实时值框为什么宽度可能不同？

两者都采用“当前显示文本 + 2 字符余量、按信号只增不减”的规则，但文本布局、注释框和原生锚点不同。SCL 不显示注释框；STL 会额外显示 RLO、额外、地址和原生变量信息注释框。

## 文档索引

| 文档 | 内容 |
| --- | --- |
| [`README.md`](README.md) | 项目介绍、快速开始、功能范围、仓库结构与兼容性说明 |
| [`CHANGELOG.md`](CHANGELOG.md) | 版本变更记录与各版本实机验证摘要 |
| [`PLAN.md`](PLAN.md) | 当前问题、已确认规则、实施顺序、测试指令扩充成果与剩余待办 |
| [`OPTIMIZATION.md`](OPTIMIZATION.md) | 历史优化清单（部分已实现，已标注为历史记录） |
| [`spec/规范-v2-合并版.md`](spec/规范-v2-合并版.md) | 合并设计规范 v2，含原生监控面板一致性等条款 |
| [`export/README-导入说明.txt`](export/README-导入说明.txt) | 测试块导入说明与 UDT 成员清单 |
| [`source/tia-editor-inline-v57-four-parts/`](source/tia-editor-inline-v57-four-parts/) | V57 原始四份文档、原型源码、构建脚本和历史证据 |

**命名说明**：对外名称为“TIA Portal（博途）实时值监视器”和英文名 `TIA-Live-Value-Monitor`；内部程序集、命名空间（`TiaStMonitor`）、入口类型、状态目录与脚本保留原名，以兼容既有注入配置。

> TIA Portal、SIMATIC 和 Siemens 是 Siemens AG 的商标。本项目为独立第三方工具，与 Siemens 无关联。
