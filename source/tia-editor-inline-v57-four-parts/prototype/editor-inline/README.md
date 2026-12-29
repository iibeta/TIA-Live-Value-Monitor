# TIA ST Monitor — SCL 编辑器行内实值隔离原型 V57

更新：2026-12-20 22:48（Asia/Shanghai）。V57 是 `prototype/editor-inline/` 下的隔离开发原型，不是正式发布版；`release/`、`release-native/` 和 TIA 安装目录没有升级。它只读取 TIA 原生已发布的调试值并在编辑器内存中绘制，不改工程文本、不写 PLC。目标值功能按用户决定保持取消，只显示实际值。

## 当前交付

- **运行二进制**：`bin/TiaStMonitor.EditorPrototype.V57.dll`，65,024 字节，SHA-256 `5F4E74ECA16C6FDDB0D86E2366D5D044871D9ADB31752831ACD7E25E999F40CD`。版本字符串 `editor-inline-v57-native-array-readout-wired`，Harmony Patch ID `tia-st-monitor.editor.inline-prototype.v57`。
- **源码**：`src/NativeInlinePrototype.cs`，115,206 字节，SHA-256 `BE0E108DFEF5CD249BD161F39F9AC1F868CCDE896FCD5636E6DADFC244BE109A`。源码和 Build/Start/Stop 三份脚本均为 UTF-8 BOM；Windows PowerShell 5.1 可从源码在全新目录重建，实测构建目录 `build-dev/inline-v57/build-2231/`。
- **实测形态**：真实 TIA Portal V21.1，PID `11212`，在线工程 `项目1` 的 `ApiInstrSuite [FC2]`，100% 缩放、Courier New 9 pt、行高 17 px；`Responding=True`。先热替换掉 V56，再由 CUA 实际滚动并实拍。旧 V50–V56 二进制只留作开发追溯，不当作交付入口。
- **使用**：`Start-EditorInline.ps1 -TiaPid 11212 -StateDir <新状态目录> -EnableMonitor` 只在当前会话启用；同一状态目录调用 `Stop-EditorInline.ps1 -TiaPid 11212 -StateDir <同一目录>` 回滚。普通显示不需要打开全量诊断。

## V55–V57 针对用户反馈的改动

1. **行内实值框改为较浅的金黄底、深色字**。普通值自绘填充 RGB `255,184,0`（`#FFB800`），1 px 边 RGB `203,132,0`，黑字，避免 V54 的深橙底显得比 TIA 官方在线监视读数更暗。像素统计实测 `#FFB800` 为当前自绘主色；截图中仍可见 TIA 自身的原生橙表与 UI 橙色，两者没有混为自绘读数。
2. **BOOL 语义色加深**：`TRUE` 使用浅绿底 RGB `187,226,201`、深绿字 RGB `0,66,32`、绿边 RGB `0,94,47`；`FALSE` 使用浅红底 RGB `248,196,202`、深红字 RGB `122,10,22`、红边 RGB `151,20,32`。顶部实拍可见 TRUE/FALSE 成对辨色，不再接近白色药丸。布尔语义色与普通数值的金黄底是两类样式。
3. **数组元素旁显示真实元素值**。TIA 标量调试值通常以下标节点的 `UId` 为键；静态数组元素的下标节点本身不是发布键，其父链为 `SCLSymVar → 下标 SCLExpression → 值 SCLExpression`，值挂在**祖父 SCLExpression 的 UId** 的 `m_DebugValues` 原生代理上。V57 只在常规按键未命中、且节点的 `ToolTipText` 以 `Array[` 开头或 `Symbol` 含 `Type=Array[` 时，查这名祖父的原生代理；不自行求和或合成缺失项。本地完整探针还发现外层排序为 `arrInt` 值 `11,22,44,55`；`arrReal` 值 `0.5,1.25,2.25,4.0`（最后一项为聚合和）。实机底部实拍确认行 169–180 的数组元素值框。
4. 保留 V32 后沿用的只读约束：未取得原生值的可见项不猜值；非文本辅助绘制不清空合法布局；重排使用真实字形度量与动态字体/行高；窗口截图是主证据，OCR 只是辅助。

## 实机验证与证据

- `evidence/v57-arrays-bottom.png`：底部实拍。行 169–172 `arrInt` 的静态元素值 `11/22/44/55` 在各自元素符号后；行 177–180 `arrReal` 的 `0.5/1.25/2.25` 与聚合和 `4.0` 可见；下方字符串、WSTRING、CHAR、TIME、DATE、TOD 与最终累计 `208` 同时显示。`arrSum` 的本机原生代理给出 `0`（不是原型自行推算的期望和）；自绘只复现原生调试器实际发布值 `0`，不冒充正确运行时求和。`arrRealSum` 原生值 `4.0`。
- `evidence/v57-boolean-colors.png`：顶部实拍。BOOL TRUE/FALSE 的绿/红语义字框与普通 INT/DINT/LINT/UDINT 等的金黄值框同屏；最终 `/InstrTestDB/.` 的普通值框不再呈现旧深橙底。
- `evidence/v57-live-editor-proto.log`：V57 真实轨迹。全日志 51 行，故障/异常匹配 0；底部完整布局记录 `spans=59, valFail=5, arrayValues=12, clipReject=3, anchorFail=0, badRun=0`，证明 12 个数组/表达式读取由新祖父键路径成功取得。顶部完整布局 `spans=76, valFail=0, arrayValues=0`（顶部视口无数组变量）。启动首帧处在窗口切换中的异常裁剪几何不计作可用布局。
- 大量滚轮连续输入时有一次瞬态 `spans=0`（此时新视口值尚未发布、37 项失败），随后恢复 `spans=76` 完整顶部。没有把该瞬间写成“零闪烁保证”；视觉稳定验证据是停稳后的真实截图，不能据调试计数声称性能 SLA。
- **交付脚本回滚已实测**：打包前发现旧 `Stop-EditorInline.ps1` 仍调用 V53 的回滚入口，已改为 V57、补回 UTF-8 BOM 并通过 PowerShell 语法检查。用交付版脚本对真实 PID 11212 执行 Stop：退出码 0，日志依次 `ROLLBACK_OWNER …v57`、`ROLLBACK_DONE`；累计 1,939 次前缀调用、100,127 次读值、绘制 145,608 个字形，`errors=0`。TIA 退出隔离原型并回到原生显示，进程 `Responding=True`。回滚后原始日志留档 `evidence/v57-rollback.log`；延迟/中途裁剪统计只作健康遥测，不当作视觉稳定性或性能 SLA。

完整运行日志副本：`evidence/v57-live-editor-proto.log` 与 `evidence/v57-rollback.log`。数组 `arrSum` 旁读数放大图 `evidence/v57-row173-zoom.png` 也一并保留。更早 V32–V43 的原型说明与截图现在只保留历史价值，其中的旧配色、旧限制和旧计数不代表 V57。

## 仍需遵守的限制

- 这是依赖本机 TIA V21.1 内部程序集/对象模型的**开发原型**；不是可跨 TIA 版本直接发布的稳定产品。全类型极值、所有 SCL/ST 指令、所有 DPI/缩放、编辑/撤销/选择/折行、多视图、长稳和安装级分发测试没有全量验收。用户要求的官方按钮图标与完整官方 UI 统一仍未实现，不因本轮值框配色而有进展。
- 已目视核对本次一屏：普通值、BOOL 两种语义色、数组静态元素值和聚合、字符串/宽字符串原生读数显示。未覆盖屏幕外的每一类型；也未声称所有动态索引表达式都有代理值，只有父链存在有效原生值且键命中时才画。
- 数组回退基于观察到的 TIA 原生代理几何，不向 PLC 写入、不更动编译后的程序；若未来 TIA 版本改变父链，应通过 `ArrayFieldProbe` 再测，不可把静态键硬编码进正式版。
- 本轮没有 git commit/push；正式 `release/`、`release-native/` 没有改动。
