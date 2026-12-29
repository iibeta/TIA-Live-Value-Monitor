FB_TIA_MON_TEST_v11.scl 导入说明
================================
1. 文件为 UTF-8 带 BOM 的 SCL 外部源，含 FB_TIA_MON_TEST 及全部中文备注。
2. 导入前先在目标项目建立 UDT：UDT_TIA_MON_TEST，成员：iValue:Int；rValue:Real；bFlag:Bool；sText:String[16]。
3. 同一项目需要先建立以下系统指令背景 DB（不建则编译会报找不到 DB）：
   IEC_Timer_TON_DB、IEC_Timer_TOF_DB、IEC_Timer_TP_DB、IEC_Timer_TONR_DB、
   IEC_Counter_CTU_DB、IEC_Counter_CTD_DB、IEC_Counter_CTUD_DB、IEC_Timer_FOR_DB。
4. 在 TIA Portal 中：项目树 → 外部源文件 → 添加新外部文件 → 选择本 scl → 右键 → 从源生成块；然后编译。
5. 再把 FB_TIA_MON_TEST 实例拖到 OB1/Main 中即可运行测试。测试块仅用于观察变量与指令行为，不要带到生产逻辑。
6. 当前块已在 S7-1500 / TIA Portal V20 的独立测试项目中验证：编译 0 error，下载 0 error/0 warning，并在线上运行。
7. v11 新增 FOR 可见进度测试：iForVisIdx 每 250 次扫描从 1 推进到 8 再回 1；iForVisSum 按 1、3、6、10...36 循环变化，在线监控可直接看到它在“走”。
