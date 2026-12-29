using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace TiaStMonitor.V20
{
    /// <summary>
    /// Process-wide bridge between the independently loaded SCL and STL
    /// assemblies. The toolbar is shared UI: one owner, two monitor switches.
    /// </summary>
    internal static class MonitorHub
    {
        public const string SclSlot = "TiaStMonitor.V20.ActiveSclAssembly";
        public const string StlSlot = "TiaStMonitor.V20.ActiveStlAssembly";
        const string OwnerSlot = "TiaStMonitor.V20.ToolbarOwner";
        const string TakeoverSlot = "TiaStMonitor.V20.ToolbarTakeover";
        const string Inactive = "<inactive>";
        const string SclPrefix = "TiaStMonitor.EditorPrototype.V20.Scl";
        const string StlPrefix = "TiaStMonitor.EditorPrototype.V20.Stl";
        const string SclSessionType = "TiaStMonitor.V20.Session";
        const string StlSessionType = "TiaStMonitor.V20.StlSession";
        const string StlOverlayType = "TiaStMonitor.V20.StlOverlay";

        public static string SelfKey()
        {
            Assembly a = typeof(MonitorHub).Assembly;
            return (a.FullName ?? a.GetName().Name) + "|" + a.GetHashCode().ToString();
        }

        public static string CurrentOwnerKey()
        {
            return (AppDomain.CurrentDomain.GetData(OwnerSlot) as string) ?? "";
        }

        public static void SetOwnerKey(string key)
        {
            AppDomain.CurrentDomain.SetData(OwnerSlot, key);
        }

        public static bool IsOwner()
        {
            return string.Equals(CurrentOwnerKey(), SelfKey(), StringComparison.Ordinal);
        }

        public static void ClearOwnerKeyIfSelf()
        {
            if (IsOwner()) AppDomain.CurrentDomain.SetData(OwnerSlot, null);
        }

        // Called from a freshly injected assembly so it supersedes the old
        // toolbar owner still pinned in memory by the CLR.
        public static void RequestTakeover()
        {
            string self = SelfKey();
            AppDomain.CurrentDomain.SetData(OwnerSlot, self);
            AppDomain.CurrentDomain.SetData(TakeoverSlot, self);
        }

        public static bool ConsumeTakeover()
        {
            string pending = AppDomain.CurrentDomain.GetData(TakeoverSlot) as string;
            if (!string.Equals(pending, SelfKey(), StringComparison.Ordinal)) return false;
            AppDomain.CurrentDomain.SetData(TakeoverSlot, null);
            return true;
        }

        public static void RegisterScl(Assembly a)
        {
            AppDomain.CurrentDomain.SetData(SclSlot, a.FullName);
        }

        public static void ClearScl(Assembly a)
        {
            string cur = AppDomain.CurrentDomain.GetData(SclSlot) as string;
            if (string.IsNullOrEmpty(cur) || string.Equals(cur, a.FullName, StringComparison.Ordinal))
                AppDomain.CurrentDomain.SetData(SclSlot, Inactive);
        }

        public static void RegisterStl(Assembly a)
        {
            AppDomain.CurrentDomain.SetData(StlSlot, a.FullName);
        }

        public static void ClearStl(Assembly a)
        {
            string cur = AppDomain.CurrentDomain.GetData(StlSlot) as string;
            if (string.IsNullOrEmpty(cur) || string.Equals(cur, a.FullName, StringComparison.Ordinal))
                AppDomain.CurrentDomain.SetData(StlSlot, Inactive);
        }

        static Type ActiveType(string slot, string prefix, string fullType)
        {
            object raw = AppDomain.CurrentDomain.GetData(slot);
            string full = raw as string;
            if (string.Equals(full, Inactive, StringComparison.Ordinal)) return null;
            if (!string.IsNullOrEmpty(full))
            {
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(a.FullName, full, StringComparison.Ordinal)) continue;
                    Type t = a.GetType(fullType, false);
                    if (t != null) return t;
                }
            }
            // Legacy injection (before the active-slot registration existed):
            // fall back to the most recently loaded matching assembly.
            Type fallback = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n = a.GetName().Name ?? "";
                if (!n.StartsWith(prefix, StringComparison.Ordinal)) continue;
                Type t = a.GetType(fullType, false);
                if (t != null) fallback = t;
            }
            return fallback;
        }

        static List<Type> AllTypes(string prefix, string fullType)
        {
            List<Type> result = new List<Type>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n = a.GetName().Name ?? "";
                if (!n.StartsWith(prefix, StringComparison.Ordinal)) continue;
                Type t = a.GetType(fullType, false);
                if (t != null) result.Add(t);
            }
            return result;
        }

        static FieldInfo StaticField(Type t, string name)
        {
            if (t == null) return null;
            return t.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }

        static bool ReadBool(Type t, string name)
        {
            try
            {
                FieldInfo f = StaticField(t, name);
                return f != null && Convert.ToBoolean(f.GetValue(null));
            }
            catch { return false; }
        }

        static string ReadString(Type t, string name)
        {
            try
            {
                FieldInfo f = StaticField(t, name);
                return f == null ? null : f.GetValue(null) as string;
            }
            catch { return null; }
        }

        static void SetBool(Type t, string name, bool value)
        {
            try
            {
                FieldInfo f = StaticField(t, name);
                if (f != null) f.SetValue(null, value);
            }
            catch { }
        }

        static void InvokeStatic(Type t, string name)
        {
            try
            {
                if (t == null) return;
                MethodInfo m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null) m.Invoke(null, null);
            }
            catch { }
        }

        static Type ActiveScl()
        {
            return ActiveType(SclSlot, SclPrefix, SclSessionType);
        }

        static Type ActiveStl()
        {
            return ActiveType(StlSlot, StlPrefix, StlSessionType);
        }

        public static bool AnyEnabled()
        {
            return ReadBool(ActiveScl(), "Enabled") || ReadBool(ActiveStl(), "Enabled");
        }

        static string GetStateDir()
        {
            string dir = ReadString(ActiveScl(), "StateDir");
            if (string.IsNullOrEmpty(dir)) dir = ReadString(ActiveStl(), "StateDir");
            if (string.IsNullOrEmpty(dir))
            {
                foreach (Type t in AllTypes(SclPrefix, SclSessionType))
                {
                    dir = ReadString(t, "StateDir");
                    if (!string.IsNullOrEmpty(dir)) break;
                }
            }
            if (string.IsNullOrEmpty(dir))
            {
                foreach (Type t in AllTypes(StlPrefix, StlSessionType))
                {
                    dir = ReadString(t, "StateDir");
                    if (!string.IsNullOrEmpty(dir)) break;
                }
            }
            return dir ?? "";
        }

        static void WriteFlag(string dir, string fileName, bool enabled)
        {
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                string path = Path.Combine(dir, fileName);
                if (enabled) File.WriteAllText(path, "enabled", Encoding.ASCII);
                else if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) { Log.Write("MONITOR_FLAG_NOTE " + fileName + " " + ex.Message); }
        }

        public static bool Toggle(out bool sclBefore, out bool stlBefore,
            out int sclCount, out int stlCount)
        {
            Type aScl = ActiveScl();
            Type aStl = ActiveStl();
            sclBefore = ReadBool(aScl, "Enabled");
            stlBefore = ReadBool(aStl, "Enabled");
            bool target = !(sclBefore || stlBefore);

            List<Type> sclTypes = AllTypes(SclPrefix, SclSessionType);
            List<Type> stlTypes = AllTypes(StlPrefix, StlSessionType);
            List<Type> overlays = AllTypes(StlPrefix, StlOverlayType);
            sclCount = sclTypes.Count;
            stlCount = stlTypes.Count;
            foreach (Type t in sclTypes) SetBool(t, "Enabled", target);
            foreach (Type t in stlTypes) SetBool(t, "Enabled", target);
            foreach (Type t in sclTypes) InvokeStatic(t, "ClearLayouts");
            // 工具栏开关同样清理 GRAPH 自绘缓存，与 SetTiaOffline 的处理保持一致
            List<Type> graphs = AllTypes(SclPrefix, "TiaStMonitor.V20.GraphOverlay");
            foreach (Type t in graphs) InvokeStatic(t, "ClearAll");
            foreach (Type t in overlays)
            {
                InvokeStatic(t, "HideTip");
                InvokeStatic(t, "ResetWidths");
            }
            foreach (Type t in sclTypes) InvokeStatic(t, "RepaintViews");
            foreach (Type t in overlays) InvokeStatic(t, "RepaintAll");

            string dir = GetStateDir();
            WriteFlag(dir, "enabled.flag", target);
            WriteFlag(dir, "stl-enabled.flag", target);
            Log.Write("MONITOR_HUB target=" + (target ? "true" : "false")
                + " sclBefore=" + (sclBefore ? "true" : "false")
                + " stlBefore=" + (stlBefore ? "true" : "false")
                + " sclTypes=" + sclCount + " stlTypes=" + stlCount
                + " stateDir=" + dir);
            return target;
        }

        const string OfflineSlot = "TiaStMonitor.V20.TiaOffline";

        public static bool IsTiaOffline()
        {
            return string.Equals(AppDomain.CurrentDomain.GetData(OfflineSlot) as string, "1", StringComparison.Ordinal);
        }

        public static void SetTiaOffline(bool offline)
        {
            string next = offline ? "1" : "0";
            string prev = AppDomain.CurrentDomain.GetData(OfflineSlot) as string;
            if (string.Equals(prev, next, StringComparison.Ordinal)) return;
            AppDomain.CurrentDomain.SetData(OfflineSlot, next);
            Log.Write("TIA_ONLINE_STATE offline=" + (offline ? "true" : "false"));
            try
            {
                List<Type> sclTypes = AllTypes(SclPrefix, SclSessionType);
                List<Type> stlOverlays = AllTypes(StlPrefix, StlOverlayType);
                List<Type> graphs = AllTypes(SclPrefix, "TiaStMonitor.V20.GraphOverlay");
                foreach (Type t in sclTypes) InvokeStatic(t, "ClearLayouts");
                foreach (Type t in graphs) InvokeStatic(t, "ClearAll");
                foreach (Type t in stlOverlays)
                {
                    InvokeStatic(t, "HideTip");
                    InvokeStatic(t, "ClearBoxes");
                }
                foreach (Type t in sclTypes) InvokeStatic(t, "RepaintViews");
                foreach (Type t in stlOverlays) InvokeStatic(t, "RepaintAll");
            }
            catch (Exception ex) { Log.Error("offline-clear", ex); }
        }

        // ---------- active editor language gate ----------
        // SCL and STL overlays are attached to shared TIA windowless text
        // controls.  Keep the feature only while the active editor belongs to
        // SCL/STL; other languages (LAD, FBD, ...) must not show live boxes.
        static object ReadProperty(object target, string name)
        {
            if (target == null) return null;
            object value = NativeReflection.Prop(target, name);
            if (value != null) return value;
            try
            {
                Type t = target.GetType();
                foreach (Type iface in t.GetInterfaces())
                {
                    PropertyInfo pi = iface.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                    if (pi == null || pi.GetIndexParameters().Length != 0) continue;
                    try { return pi.GetValue(target, null); } catch { }
                }
                PropertyInfo own = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (own != null && own.GetIndexParameters().Length == 0)
                {
                    try { return own.GetValue(target, null); } catch { }
                }
            }
            catch { }
            return null;
        }

        static object FindActiveViewService()
        {
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    if (f == null) continue;
                    object svc = NativeReflection.Field(f, "m_ActiveViewService");
                    if (svc != null) return svc;
                }
                Control c = Control.FromHandle(Process.GetCurrentProcess().MainWindowHandle);
                for (int depth = 0; c != null && depth < 16; depth++)
                {
                    object svc = NativeReflection.Field(c, "m_ActiveViewService");
                    if (svc != null) return svc;
                    c = c.Parent;
                }
            }
            catch { }
            return null;
        }

        static string TypeName(object value)
        {
            return value == null ? "null" : (value.GetType().FullName ?? value.GetType().Name);
        }

        static string ActiveEditorInfo(out bool supported)
        {
            supported = false;
            try
            {
                object svc = FindActiveViewService();
                object view = ReadProperty(svc, "ActiveView");
                object editor = ReadProperty(svc, "ActiveEditor");
                object control = ReadProperty(view, "Control");
                object frame = ReadProperty(view, "ViewFrame");
                object viewId = ReadProperty(frame, "ViewId");
                object editorFrame = ReadProperty(editor, "ActiveViewFrame");
                object editorViewId = ReadProperty(editorFrame, "ViewId");
                object editorName = ReadProperty(editor, "EditorName");
                object editorContext = ReadProperty(editor, "EditorContext");
                string blockLang = null;
                string langSource = "none";
                try
                {
                    object logic = ReadProperty(view, "PLBlockEditorLogic");
                    if (logic == null) logic = ReadProperty(view, "BlockEditorLogicBase");
                    object codeBlock = logic != null ? ReadProperty(logic, "CodeBlock") : null;
                    if (codeBlock == null) codeBlock = ReadProperty(view, "CodeBlock");
                    if (logic != null)
                    {
                        object networkLogics = NativeReflection.Call(logic, "GetAllNetworkLogics");
                        IEnumerable networks = networkLogics as IEnumerable;
                        string found = "";
                        if (networks != null)
                        {
                            foreach (object network in networks)
                            {
                                object compileUnit = ReadProperty(network, "CompileUnit");
                                if (compileUnit == null) continue;
                                object lang = ReadProperty(compileUnit, "ProgrammingLanguage");
                                if (lang == null) continue;
                                string langText = Convert.ToString(lang);
                                if (string.IsNullOrEmpty(langText)) continue;
                                found += (found.Length == 0 ? "" : ",") + langText;
                                if (blockLang == null) blockLang = langText;
                            }
                        }
                        langSource = "logic=" + TypeName(logic) + " codeBlock=" + TypeName(codeBlock)
                            + " networks=" + (networks != null ? found : "null");
                    }
                    else langSource = "logic=null codeBlock=" + TypeName(codeBlock);
                }
                catch (Exception ex) { langSource = "ERR " + ex.Message; }
                string sig = TypeName(view) + " | " + TypeName(control) + " | " + TypeName(frame) + " | "
                    + Convert.ToString(viewId) + " | " + TypeName(editor) + " | " + TypeName(editorFrame) + " | "
                    + Convert.ToString(editorViewId) + " | " + Convert.ToString(editorName) + " | " + Convert.ToString(editorContext);
                string s = "view=" + TypeName(view)
                    + " control=" + TypeName(control)
                    + " frame=" + TypeName(frame)
                    + " viewId=" + Convert.ToString(viewId)
                    + " editor=" + TypeName(editor)
                    + " editorViewId=" + Convert.ToString(editorViewId)
                    + " editorName=" + Convert.ToString(editorName)
                    + " editorContext=" + Convert.ToString(editorContext)
                    + " blockLang=" + (blockLang ?? "null")
                    + " langSource={" + langSource + "}"
                    + " service=" + TypeName(svc);
                string low = sig.ToLowerInvariant();
                supported = low.Contains("scl") || low.Contains("stx") || low.Contains("statementtext")
                    || string.Equals(blockLang, "STL", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(blockLang, "SCL", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(blockLang, "F_STL", StringComparison.OrdinalIgnoreCase);
                return s;
            }
            catch (Exception ex) { return "ERR " + ex.Message; }
        }

        static string lastActiveInfo;
        static bool lastActiveSupported;
        static int lastActiveTick;
        static bool activeInfoValid;

        static void RefreshActiveEditorInfo()
        {
            int now = Environment.TickCount;
            if (activeInfoValid && unchecked(now - lastActiveTick) < 250) return;
            bool supported;
            string info = ActiveEditorInfo(out supported);
            lastActiveTick = now;
            activeInfoValid = true;
            if (!string.Equals(info, lastActiveInfo, StringComparison.Ordinal)
                || supported != lastActiveSupported)
            {
                bool changed = lastActiveInfo != null && supported != lastActiveSupported;
                lastActiveInfo = info;
                lastActiveSupported = supported;
                Log.Write("ACTIVE_EDITOR supported=" + (supported ? "True" : "False") + " " + info);
                if (changed) RepaintMonitoredViews();
            }
        }

        static void RepaintMonitoredViews()
        {
            List<Type> sclTypes = AllTypes(SclPrefix, SclSessionType);
            List<Type> overlays = AllTypes(StlPrefix, StlOverlayType);
            foreach (Type t in overlays) InvokeStatic(t, "HideTip");
            foreach (Type t in sclTypes) InvokeStatic(t, "RepaintViews");
            foreach (Type t in overlays) InvokeStatic(t, "RepaintAll");
        }

        public static bool IsActiveEditorSupported()
        {
            RefreshActiveEditorInfo();
            return lastActiveSupported;
        }

        public static void PollActiveEditor()
        {
            RefreshActiveEditorInfo();
        }
    }

    internal static class ToolbarButton
{
    sealed class Host
    {
        public Control Bar;
        public object Internal;
        public object Action;
        public object Item;
        public EventHandler SizeHandler;
    }
    static readonly List<Host> extraHosts = new List<Host>();
    static readonly HashSet<string> loggedToolbarIds = new HashSet<string>(StringComparer.Ordinal);
    static readonly HashSet<string> extraNotes = new HashSet<string>(StringComparer.Ordinal);
    static int lastHostScan;
    static bool hostScanInit;
    static bool idleWatching;
    static bool loggedNotFound;
    static int lastStateTick;
    static bool stateTickInit;
    static Control sclToolbar;
    static IEnumerable nativeItemsSource;
    static object internalBar;
    static object nativeAction;
    static object nativeBarItem;
    static Image nativeIcon;
    static bool iconChecked;
    static readonly Dictionary<int, Image> compositeIcons = new Dictionary<int, Image>();

        public static void Attach()
        {
            try
            {
                EnsureIdleWatcher();
                string owner = MonitorHub.CurrentOwnerKey();
                string self = MonitorHub.SelfKey();
                if (string.IsNullOrEmpty(owner))
                {
                    MonitorHub.SetOwnerKey(self);
                    DetachOtherCopies();
                    Log.Write("TOOLBAR_OWNER source=" + typeof(ToolbarButton).Assembly.GetName().Name
                        + " self=" + self);
                }
                else if (!string.Equals(owner, self, StringComparison.Ordinal))
                {
                    return;
                }
                else if (MonitorHub.ConsumeTakeover())
                {
                    // A hot-injected assembly already claimed the owner slot in
                    // its entry point. Retire the previous owner's native buttons
                    // before this assembly installs its own.
                    DetachOtherCopies();
                    Log.Write("TOOLBAR_OWNER_TAKEOVER self=" + self);
                }
                int now = Environment.TickCount;
                if (hostScanInit && unchecked(now - lastHostScan) < 1000) return;
                hostScanInit = true;
                lastHostScan = now;
                if (sclToolbar == null || sclToolbar.IsDisposed || !IsEffectivelyVisible(sclToolbar))
                {
                    if (sclToolbar != null)
                    {
                        try { sclToolbar.SizeChanged -= OnToolbarSizeChanged; } catch { }
                    }
                    sclToolbar = null;
                    foreach (Form f in Application.OpenForms)
                    {
                        FindSclToolbar(f);
                        if (sclToolbar != null) break;
                    }
                    if (sclToolbar == null)
                    {
                        if (!loggedNotFound) { loggedNotFound = true; Log.Write("TOOLBAR_NOT_FOUND"); }
                        AttachExtraToolbars();
                        return;
                    }
                    loggedNotFound = false;
                    internalBar = NativeReflection.Field(sclToolbar, "m_ToolBarInternal");
                    if (internalBar == null)
                    {
                        Log.Write("TOOLBAR_NO_INTERNAL_BAR");
                        return;
                    }
                    PurgeMonitorButtons(sclToolbar);
                    sclToolbar.SizeChanged -= OnToolbarSizeChanged;
                    sclToolbar.SizeChanged += OnToolbarSizeChanged;
                    bool added = InstallNativeButton();
                    NativeReflection.Call(sclToolbar, "PerformLayout");
                    sclToolbar.Invalidate();
                    Log.Write("TOOLBAR_ATTACHED id=" + BarId(sclToolbar) + " native=" + added + " client=" + sclToolbar.ClientSize);
                    try
                    {
                        Control primary = sclToolbar;
                        primary.BeginInvoke((MethodInvoker)delegate
                        {
                            try
                            {
                                if (ReferenceEquals(sclToolbar, primary))
                                {
                                    FixOverflowPlacement();
                                    if (!primary.IsDisposed) primary.Invalidate();
                                }
                            }
                            catch (Exception ex) { Log.Write("TBMOVED initialError " + ex.GetType().Name + ": " + ex.Message); }
                        });
                    }
                    catch { }
                }
                AttachExtraToolbars();
            }
            catch (Exception ex) { Log.Error("toolbar-attach", ex); }
        }

        public static void EnsureAttached()
        {
            try
            {
                string owner = MonitorHub.CurrentOwnerKey();
                if (!string.IsNullOrEmpty(owner)
                    && !string.Equals(owner, MonitorHub.SelfKey(), StringComparison.Ordinal)) return;
                if (sclToolbar == null || sclToolbar.IsDisposed
                    || unchecked(Environment.TickCount - lastHostScan) >= 1000)
                    Attach();
            }
            catch { }
        }

        static void EnsureIdleWatcher()
        {
            if (idleWatching) return;
            idleWatching = true;
            Application.Idle += OnApplicationIdle;
        }

        static void OnApplicationIdle(object sender, EventArgs e)
        {
            try
            {
                EnsureAttached();
                int now = Environment.TickCount;
                if (stateTickInit && unchecked(now - lastStateTick) < 500) return;
                stateTickInit = true;
                lastStateTick = now;
                UpdateButtonStates();
            }
            catch { }
        }

        static void UpdateButtonStates()
        {
            if (!MonitorHub.IsOwner()) return;
            // The toolbar is shared by SCL and STL. Capturing a text editor must
            // never disable it: clicking a toolbar removes focus from the editor
            // before the native Click handler runs.
            bool enabled = true;
            bool check = MonitorHub.AnyEnabled();
            try
            {
                if (nativeAction != null)
                {
                    SetProperty(nativeAction, "Enabled", enabled);
                    SetProperty(nativeAction, "Checked", check);
                    NativeReflection.Call(nativeAction, "UpdateBarItems");
                    SetProperty(nativeAction, "Enabled", enabled);
                    NativeReflection.Call(nativeAction, "InvalidateItems");
                }
            }
            catch { }
            List<Host> copy = new List<Host>(extraHosts);
            foreach (Host host in copy)
            {
                try
                {
                    WithHost(host, delegate
                    {
                        if (nativeAction != null)
                        {
                            SetProperty(nativeAction, "Enabled", enabled);
                            SetProperty(nativeAction, "Checked", check);
                            NativeReflection.Call(nativeAction, "UpdateBarItems");
                            SetProperty(nativeAction, "Enabled", enabled);
                            NativeReflection.Call(nativeAction, "InvalidateItems");
                        }
                        if (host.Bar != null && !host.Bar.IsDisposed) host.Bar.Invalidate();
                    });
                }
                catch { }
            }
        }

        static void AttachExtraToolbars()
        {
            List<Control> bars = new List<Control>();
            foreach (Form f in Application.OpenForms)
            {
                if (f == null || f.IsDisposed) continue;
                FindAllSclToolbars(f, bars);
            }
            foreach (Control bar in bars)
            {
                if (bar == null || bar.IsDisposed) continue;
                if (!IsEffectivelyVisible(bar) || bar.ClientSize.Width < 80)
                {
                    string hiddenId = BarId(bar);
                    if (extraNotes.Add("hidden:" + hiddenId))
                        Log.Write("TOOLBAR_EXTRA_SKIP id=" + hiddenId + " reason=hidden visible=" + IsEffectivelyVisible(bar)
                            + " width=" + bar.ClientSize.Width);
                    object hiddenInternal = NativeReflection.Field(bar, "m_ToolBarInternal");
                    if (hiddenInternal != null) PurgeMonitorButtons(hiddenInternal);
                    for (int i = extraHosts.Count - 1; i >= 0; i--)
                    {
                        Host old = extraHosts[i];
                        if (old.Bar == null || old.Bar.IsDisposed || object.ReferenceEquals(old.Bar, bar))
                        {
                            if (old.Bar != null && old.SizeHandler != null) { try { old.Bar.SizeChanged -= old.SizeHandler; } catch { } }
                            extraHosts.RemoveAt(i);
                        }
                    }
                    continue;
                }
                if (sclToolbar != null && object.ReferenceEquals(bar, sclToolbar)) continue;
                object candidateInternal = NativeReflection.Field(bar, "m_ToolBarInternal");
                if (sclToolbar != null && !sclToolbar.IsDisposed
                    && object.ReferenceEquals(NativeReflection.Field(sclToolbar, "m_ToolBarInternal"), candidateInternal))
                {
                    string sameId = BarId(bar);
                    if (extraNotes.Add("same:" + sameId))
                        Log.Write("TOOLBAR_EXTRA_SKIP id=" + sameId + " reason=sameInternal");
                    continue;
                }
                bool exists = false;
                bool internalExists = false;
                for (int i = extraHosts.Count - 1; i >= 0; i--)
                {
                    Host old = extraHosts[i];
                    if (old.Bar == null || old.Bar.IsDisposed) { extraHosts.RemoveAt(i); continue; }
                    if (object.ReferenceEquals(old.Bar, bar)) exists = true;
                    if (candidateInternal != null && object.ReferenceEquals(old.Internal, candidateInternal)) internalExists = true;
                }
                if (exists || internalExists) continue;
                AttachExtra(bar);
            }
        }

        static void AttachExtra(Control bar)
        {
            object ib = NativeReflection.Field(bar, "m_ToolBarInternal");
            IEnumerable items = ib as IEnumerable;
            if (ib == null || items == null) return;
            Control savedBar = sclToolbar;
            IEnumerable savedItems = nativeItemsSource;
            object savedInternal = internalBar, savedAction = nativeAction, savedItem = nativeBarItem;
            try
            {
                sclToolbar = bar;
                nativeItemsSource = items;
                internalBar = ib;
                nativeAction = null;
                nativeBarItem = null;
                DetachOldCopies(bar);
                PurgeMonitorButtons(bar);
                bool added = InstallNativeButton();
                Host host = new Host { Bar = bar, Internal = ib, Action = nativeAction, Item = nativeBarItem };
                extraHosts.Add(host);
                NativeReflection.Call(bar, "PerformLayout");
                if (!bar.IsDisposed) bar.Invalidate();
                Log.Write("TOOLBAR_EXTRA_ATTACHED id=" + BarId(bar) + " native=" + added + " client=" + bar.ClientSize);
                EventHandler sizeHandler = null;
                sizeHandler = delegate
                {
                    try
                    {
                        if (host.Bar != null && !host.Bar.IsDisposed)
                            host.Bar.BeginInvoke((MethodInvoker)delegate { WithHost(host, delegate { FixOverflowPlacement(); if (!host.Bar.IsDisposed) host.Bar.Invalidate(); }); });
                    }
                    catch { }
                };
                host.SizeHandler = sizeHandler;
                bar.SizeChanged += sizeHandler;
                try
                {
                    bar.BeginInvoke((MethodInvoker)delegate
                    {
                        WithHost(host, delegate
                        {
                            try { FixOverflowPlacement(); if (!host.Bar.IsDisposed) host.Bar.Invalidate(); }
                            catch { }
                        });
                    });
                }
                catch { }
            }
            catch (Exception ex) { Log.Write("TOOLBAR_EXTRA_ATTACH_NOTE " + ex.Message); }
            finally
            {
                sclToolbar = savedBar;
                nativeItemsSource = savedItems;
                internalBar = savedInternal;
                nativeAction = savedAction;
                nativeBarItem = savedItem;
            }
        }

        static void WithHost(Host host, Action body)
        {
            if (host == null || body == null) return;
            Control savedBar = sclToolbar;
            IEnumerable savedItems = nativeItemsSource;
            object savedInternal = internalBar, savedAction = nativeAction, savedItem = nativeBarItem;
            try
            {
                sclToolbar = host.Bar;
                nativeItemsSource = host.Internal as IEnumerable;
                internalBar = host.Internal;
                nativeAction = host.Action;
                nativeBarItem = host.Item;
                body();
            }
            finally
            {
                sclToolbar = savedBar;
                nativeItemsSource = savedItems;
                internalBar = savedInternal;
                nativeAction = savedAction;
                nativeBarItem = savedItem;
            }
        }

        // 热更新：旧版本 DLL 无法从当前 AppDomain 卸载，但它的工具栏事件和
        // 按钮还在。新 owner 接管时让每个旧 ToolbarButton 自己完整退场。
        static void DetachOtherCopies()
        {
            Assembly self = typeof(ToolbarButton).Assembly;
            foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (candidate == self) continue;
                string an = candidate.GetName().Name ?? "";
                if (!an.StartsWith("TiaStMonitor.EditorPrototype.V20", StringComparison.Ordinal)) continue;
                try
                {
                    Type ot = candidate.GetType("TiaStMonitor.V20.ToolbarButton", false);
                    if (ot == null) continue;
                    MethodInfo dm = ot.GetMethod("Detach",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (dm == null) continue;
                    dm.Invoke(null, null);
                    Log.Write("TOOLBAR_OWNER_DETACHED_OTHER " + an);
                }
                catch (Exception dex) { Log.Write("TOOLBAR_OWNER_DETACH_NOTE " + an + " " + dex.Message); }
            }
        }

        // 热更新：旧版本 DLL 无法从当前 AppDomain 卸载，但它的按钮还在
        // 原生工具栏集合里。先调用旧版本自己的 Detach() 移除，再添加新按钮。
        static void DetachOldCopies(Control bar)
        {
            foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
            {
                string an = candidate.GetName().Name ?? "";
                if (!an.StartsWith("TiaStMonitor.EditorPrototype.V20", StringComparison.Ordinal)
                    || candidate == typeof(ToolbarButton).Assembly) continue;
                try
                {
                    Type ot = candidate.GetType("TiaStMonitor.V20.ToolbarButton", false);
                    if (ot == null) continue;
                    FieldInfo sf = ot.GetField("sclToolbar", BindingFlags.Static | BindingFlags.NonPublic);
                    if (sf == null || !object.ReferenceEquals(sf.GetValue(null), bar)) continue;
                    MethodInfo dm = ot.GetMethod("Detach", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (dm == null) continue;
                    dm.Invoke(null, null);
                    Log.Write("TOOLBAR_DETACHED_OLD " + an);
                }
                catch (Exception dex) { Log.Write("TOOLBAR_DETACH_OLD_NOTE " + dex.Message); }
            }
        }

        public static void Detach()
        {
            if (idleWatching)
            {
                idleWatching = false;
                Application.Idle -= OnApplicationIdle;
            }
            loggedNotFound = false;
            try { RemoveNativeButton(); }
            catch (Exception ex) { Log.Write("TOOLBAR_REMOVE_NOTE " + ex.Message); }
            Control bar = sclToolbar;
            if (bar != null) bar.SizeChanged -= OnToolbarSizeChanged;
            if (bar != null && !bar.IsDisposed)
            {
                try
                {
                    NativeReflection.Call(bar, "PerformLayout");
                    bar.Invalidate();
                }
                catch { }
            }
            List<Host> copy = new List<Host>(extraHosts);
            extraHosts.Clear();
            foreach (Host host in copy)
            {
                try
                {
                    if (host.Bar != null && host.SizeHandler != null) host.Bar.SizeChanged -= host.SizeHandler;
                    WithHost(host, RemoveNativeButton);
                    if (host.Bar != null && !host.Bar.IsDisposed)
                    {
                        NativeReflection.Call(host.Bar, "PerformLayout");
                        host.Bar.Invalidate();
                    }
                }
                catch { }
            }
            sclToolbar = null;
            nativeItemsSource = null;
            internalBar = null;
            nativeAction = null;
            nativeBarItem = null;
            nativeIcon = null;
            iconChecked = false;
            compositeIcons.Clear();
            MonitorHub.ClearOwnerKeyIfSelf();
        }

        static void FindSclToolbar(Control c)
        {
            try
            {
                if (sclToolbar != null) return;
                if (c.GetType().FullName == "Siemens.Automation.FrameApplication.WorkbenchFrame.Toolbar"
                    && IsEffectivelyVisible(c))
                {
                    string id = Convert.ToString(NativeReflection.Field(c, "m_Id")) ?? "";
                    // SCL and STL editors expose different editor toolbars underneath
                    // the same PLC editor toolbar family. Let the visible one be primary.
                    bool plcBar = id.StartsWith("Siemens.Simatic.PlcLanguages.", StringComparison.Ordinal)
                        && id.EndsWith("ToolBar", StringComparison.OrdinalIgnoreCase);
                    if (plcBar)
                    {
                        object bar = NativeReflection.Field(c, "m_ToolBarInternal");
                        nativeItemsSource = bar as IEnumerable;
                        if (nativeItemsSource != null) { sclToolbar = c; return; }
                    }
                }
                foreach (Control child in c.Controls) FindSclToolbar(child);
            }
            catch (Exception ex) { Log.Error("toolbar-find", ex); }
        }

        static void FindAllSclToolbars(Control c, List<Control> result)
        {
            try
            {
                if (c == null || result == null) return;
                if (c.GetType().FullName == "Siemens.Automation.FrameApplication.WorkbenchFrame.Toolbar")
                {
                    string id = Convert.ToString(NativeReflection.Field(c, "m_Id")) ?? "(null)";
                    if (loggedToolbarIds.Add(id)) Log.Write("TOOLBAR_SEEN id=" + id);
                    if (id.StartsWith("Siemens.Simatic.PlcLanguages.", StringComparison.Ordinal)
                        && id.EndsWith("ToolBar", StringComparison.OrdinalIgnoreCase))
                    {
                        object bar = NativeReflection.Field(c, "m_ToolBarInternal");
                        if (bar is IEnumerable) result.Add(c);
                    }
                }
                foreach (Control child in c.Controls) FindAllSclToolbars(child, result);
            }
            catch { }
        }

        static bool IsEffectivelyVisible(Control c)
        {
            try
            {
                for (Control p = c; p != null; p = p.Parent)
                    if (!p.Visible) return false;
                return c.IsHandleCreated;
            }
            catch { return false; }
        }

        static string BarId(Control bar)
        {
            if (bar == null) return "(null)";
            try { return Convert.ToString(NativeReflection.Field(bar, "m_Id")) ?? "(empty)"; }
            catch { return "(error)"; }
        }

        static bool InstallNativeButton()
        {
            if (nativeItemsSource == null) { Log.Write("TOOLBAR_NO_ITEMS"); return false; }
            object sample = null;
            object sampleRenderer = null;
            object sampleController = null;
            foreach (object item in nativeItemsSource)
            {
                if (item == null) continue;
                object renderer = NativeReflection.Field(item, "m_Renderer");
                object controller = NativeReflection.Field(item, "m_Controller");
                object existingAction = NativeReflection.Field(item, "m_Action");
                if (renderer != null && controller != null && existingAction != null)
                {
                    sample = item; sampleRenderer = renderer; sampleController = controller; break;
                }
            }
            if (sample == null) { Log.Write("TOOLBAR_NO_SAMPLE_ITEM"); return false; }

            Type barItemType = sample.GetType();
            Assembly controlsAssembly = barItemType.Assembly;
            Type actionType = controlsAssembly.GetType("Siemens.Automation.UI.Controls.DefaultActionItem", false);
            if (actionType == null) { Log.Write("TOOLBAR_NO_ACTION_TYPE"); return false; }

            object action = Activator.CreateInstance(actionType);
            SetProperty(action, "Text", "实时值显示");
            SetProperty(action, "LongText", "实时值显示（SCL / STL 共用；点击开启或关闭两套监控）");
            SetProperty(action, "Visible", true);
            SetProperty(action, "Enabled", true);
            SetProperty(action, "Checked", MonitorHub.AnyEnabled());

            Image largeIcon = BuildCompositeIcon(48);
            Image smallIcon = BuildCompositeIcon(24);
            if (largeIcon != null)
            {
                SetProperty(action, "LargeImage", largeIcon);
                SetProperty(action, "SmallImage", smallIcon ?? largeIcon);
                SetProperty(action, "LargeDisabledImage", largeIcon);
            }

            EventInfo clickEvent = actionType.GetEvent("Click", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (clickEvent == null) { Log.Write("TOOLBAR_NO_CLICK_EVENT"); return false; }
            MethodInfo handlerMethod = typeof(ToolbarButton).GetMethod("OnNativeActionClick", BindingFlags.Static | BindingFlags.NonPublic);
            Delegate handler = Delegate.CreateDelegate(clickEvent.EventHandlerType, handlerMethod);
            clickEvent.AddEventHandler(action, handler);

            ConstructorInfo ctor = null;
            foreach (ConstructorInfo ci in barItemType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                ParameterInfo[] ps = ci.GetParameters();
                if (ps.Length == 3
                    && ps[0].ParameterType.IsInstanceOfType(action)
                    && ps[1].ParameterType.IsInstanceOfType(sampleRenderer)
                    && ps[2].ParameterType.IsInstanceOfType(sampleController))
                {
                    ctor = ci; break;
                }
            }
            if (ctor == null) { Log.Write("TOOLBAR_NO_BARITEM_CTOR"); return false; }
            object barItem = ctor.Invoke(new object[] { action, sampleRenderer, sampleController });
            SetProperty(barItem, "Tag", "TiaStMonitor.Monitor");

            object addTarget = internalBar;
            MethodInfo addMethod = FindCollectionMethod(addTarget.GetType(), "Add", barItem);
            if (addMethod == null)
            {
                object collection = NativeReflection.Field(internalBar, "m_BarItems");
                if (collection != null)
                {
                    addTarget = collection;
                    addMethod = FindCollectionMethod(collection.GetType(), "Add", barItem);
                }
            }
            if (addMethod == null) { Log.Write("TOOLBAR_NO_ADD_METHOD"); return false; }
            object index = null;
            IList targetList = addTarget as IList;
            if (targetList != null && !targetList.IsReadOnly)
            {
                targetList.Insert(0, barItem);
                index = 0;
            }
            else
            {
                MethodInfo insertMethod = FindInsertMethod(addTarget.GetType(), barItem);
                if (insertMethod != null)
                {
                    insertMethod.Invoke(addTarget, new object[] { 0, barItem });
                    index = 0;
                }
                else
                {
                    index = addMethod.Invoke(addTarget, new object[] { barItem });
                }
            }
            nativeAction = action;
            nativeBarItem = barItem;
            NativeReflection.Call(internalBar, "OnUpdateBarState");
            Log.Write("TOOLBAR_NATIVE_ADDED index=" + Convert.ToString(index) + " action=" + action.GetType().FullName + " item=" + barItem.GetType().FullName);
            return true;
        }

        static void RemoveNativeButton()
        {
            object barItem = nativeBarItem;
            object action = nativeAction;
            object target = internalBar;
            if (target == null && sclToolbar != null)
                target = NativeReflection.Field(sclToolbar, "m_ToolBarInternal");
            if (target != null && barItem != null)
            {
                MethodInfo removeMethod = FindCollectionMethod(target.GetType(), "Remove", barItem);
                object removeTarget = target;
                if (removeMethod == null)
                {
                    object collection = NativeReflection.Field(target, "m_BarItems");
                    if (collection != null)
                    {
                        removeTarget = collection;
                        removeMethod = FindCollectionMethod(collection.GetType(), "Remove", barItem);
                    }
                }
                if (removeMethod != null)
                {
                    try { removeMethod.Invoke(removeTarget, new object[] { barItem }); }
                    catch (Exception ex) { Log.Write("TOOLBAR_REMOVE_FAILED " + ex.Message); }
                }
                try
                {
                    IDisposable disposable = action as IDisposable;
                    if (disposable != null) disposable.Dispose();
                }
                catch { }
                NativeReflection.Call(target, "OnUpdateBarState");
            }
            nativeBarItem = null;
            nativeAction = null;
        }

        static bool IsMonitorBarItem(object item)
        {
            if (item == null) return false;
            try
            {
                object tag = NativeReflection.Prop(item, "Tag");
                if (tag != null)
                {
                    string ts = Convert.ToString(tag) ?? "";
                    if (ts.StartsWith("TiaStMonitor.SCLMonitor", StringComparison.Ordinal)
                        || ts.StartsWith("TiaStMonitor.Monitor", StringComparison.Ordinal))
                        return true;
                }
                // 只按我们自己的 Tag 识别按钮。TIA 原生“实时值显示/监视”按钮也用同样的标题，
                // 不能再按标题清理，否则会把 TIA 原生眼镜监视按钮从工具栏移除。
                return false;
            }
            catch { return false; }
        }

        static void PurgeCollection(object collection)
        {
            if (collection == null) return;
            try
            {
                IList list = collection as IList;
                if (list != null && !list.IsReadOnly)
                {
                    for (int i = list.Count - 1; i >= 0; i--)
                        if (IsMonitorBarItem(list[i])) list.RemoveAt(i);
                    return;
                }
                IEnumerable en = collection as IEnumerable;
                if (en == null) return;
                List<object> hits = null;
                foreach (object it in en)
                    if (IsMonitorBarItem(it)) { if (hits == null) hits = new List<object>(); hits.Add(it); }
                if (hits == null) return;
                foreach (object hit in hits)
                {
                    MethodInfo rm = FindCollectionMethod(collection.GetType(), "Remove", hit);
                    if (rm != null) rm.Invoke(collection, new object[] { hit });
                }
            }
            catch { }
        }

        static void PurgeMonitorButtons(object internalBar)
        {
            if (internalBar == null) return;
            try
            {
                PurgeCollection(internalBar);
                PurgeCollection(NativeReflection.Field(internalBar, "m_BarItems"));
                object visible = NativeReflection.Prop(internalBar, "VisibleItemCollection");
                if (visible != null)
                {
                    IEnumerable items = visible as IEnumerable;
                    if (items != null)
                    {
                        List<object> arrows = new List<object>();
                        foreach (object it in items)
                        {
                            object act = NativeReflection.Prop(it, "ActionItem");
                            string txt = act == null ? "" : Convert.ToString(NativeReflection.Prop(act, "Text"));
                            if (string.Equals(txt, "ExtensionArrow", StringComparison.Ordinal)) arrows.Add(it);
                        }
                        foreach (object arrow in arrows) PurgeCollection(NativeReflection.Field(arrow, "m_BarItems"));
                    }
                    PurgeCollection(visible);
                }
                object expanded = NativeReflection.Prop(internalBar, "ExpandedContainerItem");
                if (expanded != null) PurgeCollection(NativeReflection.Field(expanded, "m_BarItems"));
            }
            catch (Exception ex) { Log.Write("TOOLBAR_PURGE_NOTE " + ex.Message); }
        }

        static MethodInfo FindCollectionMethod(Type type, string name, object argument)
        {
            for (Type t = type; t != null; t = t.BaseType)
            {
                MethodInfo[] methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                foreach (MethodInfo m in methods)
                {
                    if (!string.Equals(m.Name, name, StringComparison.Ordinal)) continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType.IsInstanceOfType(argument)) return m;
                }
            }
            return null;
        }

        static MethodInfo FindInsertMethod(Type type, object argument)
        {
            for (Type t = type; t != null; t = t.BaseType)
            {
                MethodInfo[] methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                foreach (MethodInfo m in methods)
                {
                    if (!string.Equals(m.Name, "Insert", StringComparison.Ordinal)) continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 2 && ps[0].ParameterType == typeof(int) && ps[1].ParameterType.IsInstanceOfType(argument))
                        return m;
                }
            }
            return null;
        }

        static void SetProperty(object target, string name, object value)
        {
            if (target == null) return;
            for (Type t = target.GetType(); t != null; t = t.BaseType)
            {
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (p != null)
                {
                    if (p.CanWrite) p.SetValue(target, value, null);
                    return;
                }
            }
        }

        static Image EnsureNativeIcon()
        {
            if (iconChecked) return nativeIcon;
            iconChecked = true;
            try
            {
                Assembly asm = null;
                foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (string.Equals(candidate.GetName().Name, "Siemens.Simatic.Lang.BlockEditorFrame", StringComparison.OrdinalIgnoreCase))
                    { asm = candidate; break; }
                }
                if (asm == null)
                {
                    try { asm = Assembly.Load("Siemens.Simatic.Lang.BlockEditorFrame"); }
                    catch { }
                }
                if (asm == null) return null;
                Type gr = asm.GetType("Siemens.Simatic.PlcLanguages.BlockEditorFrame.Resources.GeneralResources", false);
                if (gr == null) return null;
                string[] names = new string[] { "ICO_PE_TbMonitor", "ICO_IECPL_TbMonitorfromhere" };
                foreach (string name in names)
                {
                    PropertyInfo pi = gr.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (pi == null) continue;
                    object value = null;
                    try { value = pi.GetValue(null, null); } catch { }
                    if (value is Icon)
                    {
                        nativeIcon = ((Icon)value).ToBitmap();
                        Log.Write("TBICON " + name + " icon " + nativeIcon.Width + "x" + nativeIcon.Height);
                        break;
                    }
                    if (value is Image)
                    {
                        nativeIcon = (Image)value;
                        Log.Write("TBICON " + name + " " + nativeIcon.Width + "x" + nativeIcon.Height);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("TBICON error " + ex.GetType().Name + ": " + ex.Message);
            }
            return nativeIcon;
        }

        // 组合图标：完整保留原生眼睛和绿色小箭头，左下徽标为三条无底色的
        // 深蓝缩进代码行。所有几何以 48px 为基准，按目标尺寸等比生成，
        // 由 LargeImage(48) / SmallImage(24) 两档资源适配不同显示尺寸。
        static Image BuildCompositeIcon(int size)
        {
            Image cached;
            if (compositeIcons.TryGetValue(size, out cached)) return cached;
            Image eye = EnsureNativeIcon();
            if (eye == null) return null;
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // 原生眼睛与绿色箭头保持 r116 的位置/比例不变：
                // 在 36px 基准中占 (3,0,30,30)，按目标尺寸等比换算。
                // 只放大左下角自绘的三条代码行，不再移动原生眼睛或箭头。
                g.DrawImage(eye, new RectangleF(3f * size / 36f, 0, 30f * size / 36f, 30f * size / 36f));

                // 左下角徽标：无底色，三条逐级缩进的深蓝代码行（与原生眼镜图标同色系）。
                // 按 48px 基准等比缩放，保证高 DPI 与不同尺寸下比例一致。
                float k = size / 48f;
                using (SolidBrush navy = new SolidBrush(Color.FromArgb(38, 52, 120)))
                {
                    using (GraphicsPath l1 = RoundedRectPath(new RectangleF(4.8f * k, 22.88f * k, 11.52f * k, 3.68f * k), 1.84f * k))
                        g.FillPath(navy, l1);
                    using (GraphicsPath l2 = RoundedRectPath(new RectangleF(8.16f * k, 29.76f * k, 13.12f * k, 3.68f * k), 1.84f * k))
                        g.FillPath(navy, l2);
                    using (GraphicsPath l3 = RoundedRectPath(new RectangleF(11.36f * k, 36.64f * k, 8.64f * k, 3.68f * k), 1.84f * k))
                        g.FillPath(navy, l3);
                }
            }
            compositeIcons[size] = bmp;
            return bmp;
        }

        static GraphicsPath RoundedRectPath(RectangleF rc, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(rc.X, rc.Y, d, d, 180, 90);
            path.AddArc(rc.Right - d, rc.Y, d, d, 270, 90);
            path.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90);
            path.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        static void FixOverflowPlacement()
        {
            // The shared SCL/STL monitor switch must stay directly clickable
            // in the toolbar.  Do not move it into the native overflow arrow:
            // TIA's overflow collection removes it from the visible toolbar.
        }

        static void LogLayoutState(string tag)
        {
            try
            {
                object visible = NativeReflection.Prop(internalBar, "VisibleItemCollection");
                IEnumerable visibleItems = visible as IEnumerable;
                int count = 0;
                bool contains = false;
                int ourX = -1;
                if (visibleItems != null)
                {
                    foreach (object it in visibleItems)
                    {
                        count++;
                        if (ReferenceEquals(it, nativeBarItem))
                        {
                            contains = true;
                            object b = NativeReflection.Field(it, "m_Bounds");
                            if (b is Rectangle) ourX = ((Rectangle)b).X;
                        }
                    }
                }
                object extObj = NativeReflection.Prop(internalBar, "ExtendedItemIndices");
                int[] ext = extObj as int[];
                string extText = "";
                if (ext != null)
                {
                    for (int i = 0; i < ext.Length; i++)
                    {
                        if (i > 0) extText += ",";
                        extText += ext[i].ToString();
                    }
                }
                object ourBounds = nativeBarItem == null ? null : NativeReflection.Field(nativeBarItem, "m_Bounds");
                object owner = nativeBarItem == null ? null : NativeReflection.Prop(nativeBarItem, "Owner");
                object hostedBar = sclToolbar == null ? null : NativeReflection.Prop(sclToolbar, "Bar");
                bool hostedIsInternal = object.ReferenceEquals(hostedBar, internalBar);
                object split = sclToolbar == null ? null : NativeReflection.Prop(sclToolbar, "SplitToolBar");
                string sample = "";
                if (visibleItems != null)
                {
                    int vi = 0;
                    foreach (object it in visibleItems)
                    {
                        object b = NativeReflection.Field(it, "m_Bounds");
                        object act = NativeReflection.Prop(it, "ActionItem");
                        object txt = act == null ? null : NativeReflection.Prop(act, "Text");
                        object win = NativeReflection.Prop(it, "Window");
                        if (txt != null && txt.ToString() == "ExtensionArrow")
                        {
                            object cbi = NativeReflection.Field(it, "m_BarItems");
                            IEnumerable citems = cbi as IEnumerable;
                            int cc = 0; bool ours = false; string cts = "";
                            if (citems != null)
                            {
                                foreach (object ct in citems)
                                {
                                    cc++;
                                    if (ReferenceEquals(ct, nativeBarItem)) ours = true;
                                    object cact = NativeReflection.Prop(ct, "ActionItem");
                                    object ctxt = cact == null ? null : NativeReflection.Prop(cact, "Text");
                                    if (cc <= 20) cts += "[" + (ctxt ?? "?") + "]";
                                }
                            }
                            Log.Write("TBDIAG arrowContainer count=" + cc + " containsOurs=" + ours + " items=" + cts);
                        }
                        if (vi >= 18 || ReferenceEquals(it, nativeBarItem))
                            sample += "[" + vi + ":" + (txt ?? "?") + "@" + (b ?? "?") + " w=" + (win != null ? "y" : "n") + "]";
                        vi++;
                    }
                }
                object container = NativeReflection.Prop(internalBar, "ExpandedContainerItem");
                int ccount = 0; string csample = "";
                bool containerHasOurs = false;
                if (container != null)
                {
                    IEnumerable citems = NativeReflection.Field(container, "m_BarItems") as IEnumerable;
                    if (citems != null)
                    {
                        foreach (object it in citems)
                        {
                            ccount++;
                            if (ReferenceEquals(it, nativeBarItem)) containerHasOurs = true;
                            if (ccount <= 15)
                            {
                                object act = NativeReflection.Prop(it, "ActionItem");
                                object txt = act == null ? null : NativeReflection.Prop(act, "Text");
                                csample += "[" + (txt ?? "?") + "]";
                            }
                        }
                    }
                }
                Log.Write("TBDIAG " + tag + " visible=" + count + " containsOurs=" + contains
                    + " ext=[" + extText + "] ourBounds=" + (ourBounds ?? "null")
                    + " ownerIsInternal=" + object.ReferenceEquals(owner, internalBar)
                    + " hostedIsInternal=" + hostedIsInternal
                    + " split=" + (split ?? "null")
                    + " width=" + (sclToolbar == null ? 0 : sclToolbar.ClientSize.Width)
                    + " containerCount=" + ccount + " containerHasOurs=" + containerHasOurs + " container=" + csample
                    + " visibleSample=" + sample);
            }
            catch (Exception ex) { Log.Write("TBDIAG error " + ex.Message); }
        }

        static void OnNativeActionClick(object sender, EventArgs e)
        {
            try
            {
                // No focus guard here: clicking the toolbar necessarily moves
                // focus off the editor, which is exactly the old failure mode.
                // The switch is process-wide and toggles SCL + STL together.
                bool sclBefore, stlBefore;
                int sclCount, stlCount;
                bool enabled = MonitorHub.Toggle(out sclBefore, out stlBefore,
                    out sclCount, out stlCount);
                if (nativeAction != null)
                {
                    SetProperty(nativeAction, "Enabled", true);
                    SetProperty(nativeAction, "Checked", enabled);
                    NativeReflection.Call(nativeAction, "UpdateBarItems");
                    SetProperty(nativeAction, "Enabled", true);
                    NativeReflection.Call(nativeAction, "InvalidateItems");
                }
                Control bar = sclToolbar;
                if (bar != null && !bar.IsDisposed) bar.Invalidate();
                List<Host> copy = new List<Host>(extraHosts);
                foreach (Host host in copy)
                {
                    try
                    {
                        WithHost(host, delegate
                        {
                            if (nativeAction != null)
                            {
                                SetProperty(nativeAction, "Enabled", true);
                                SetProperty(nativeAction, "Checked", enabled);
                                NativeReflection.Call(nativeAction, "UpdateBarItems");
                                SetProperty(nativeAction, "Enabled", true);
                                NativeReflection.Call(nativeAction, "InvalidateItems");
                            }
                            if (host.Bar != null && !host.Bar.IsDisposed) host.Bar.Invalidate();
                        });
                    }
                    catch { }
                }
                RepaintNative(bar);
                UpdateButtonStates();
                Log.Write("MONITOR_TOGGLE source=" + typeof(ToolbarButton).Assembly.GetName().Name
                    + " enabled=" + (enabled ? "true" : "false")
                    + " sclBefore=" + (sclBefore ? "true" : "false")
                    + " stlBefore=" + (stlBefore ? "true" : "false")
                    + " sclTypes=" + sclCount + " stlTypes=" + stlCount);
            }
            catch (Exception ex) { Log.Error("monitor-toggle", ex); }
        }

        static void OnToolbarSizeChanged(object sender, EventArgs e)
        {
            try
            {
                Control bar = sclToolbar;
                if (bar == null || bar.IsDisposed) return;
                bar.BeginInvoke((MethodInvoker)delegate
                {
                    try
                    {
                        FixOverflowPlacement();
                        if (!bar.IsDisposed) bar.Invalidate();
                    }
                    catch (Exception ex) { Log.Write("TBMOVED resizeError " + ex.Message); }
                });
            }
            catch (Exception ex) { Log.Write("TBMOVED resizeError " + ex.Message); }
        }

        static void RepaintNative(Control bar)
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form.IsDisposed) continue;
                try { form.Invalidate(true); form.Update(); } catch { }
            }
            if (bar != null && !bar.IsDisposed) bar.Invalidate();
        }
    }
}
