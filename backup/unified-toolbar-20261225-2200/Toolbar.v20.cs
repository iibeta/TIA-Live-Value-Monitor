using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace TiaStMonitor.V20
{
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
                    DetachOldCopies(sclToolbar);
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
                    Log.Write("TOOLBAR_ATTACHED native=" + added + " client=" + sclToolbar.ClientSize);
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
            bool capable = Session.HasFocusedTextView();
            bool enabled = capable;
            bool check = Session.Enabled && capable;
            try
            {
                if (nativeAction != null)
                {
                    SetProperty(nativeAction, "Enabled", enabled);
                    SetProperty(nativeAction, "Checked", check);
                    NativeReflection.Call(nativeAction, "UpdateBarItems");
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
                    continue;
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
                Log.Write("TOOLBAR_EXTRA_ATTACHED native=" + added + " client=" + bar.ClientSize);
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
        }

        static void FindSclToolbar(Control c)
        {
            try
            {
                if (sclToolbar != null) return;
                if (c.GetType().FullName == "Siemens.Automation.FrameApplication.WorkbenchFrame.Toolbar"
                    && string.Equals(Convert.ToString(NativeReflection.Field(c, "m_Id")),
                        "Siemens.Simatic.PlcLanguages.SCLEditor.ToolBar", StringComparison.Ordinal)
                    && IsEffectivelyVisible(c))
                {
                    object bar = NativeReflection.Field(c, "m_ToolBarInternal");
                    nativeItemsSource = bar as IEnumerable;
                    if (nativeItemsSource != null) { sclToolbar = c; return; }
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
            SetProperty(action, "LongText", "实时值显示（SCL 监控）");
            SetProperty(action, "Visible", true);
            SetProperty(action, "Enabled", true);
            SetProperty(action, "Checked", Session.Enabled);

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
            SetProperty(barItem, "Tag", "TiaStMonitor.SCLMonitor");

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
                if (tag != null && Convert.ToString(tag).StartsWith("TiaStMonitor.SCLMonitor", StringComparison.Ordinal))
                    return true;
                object act = NativeReflection.Prop(item, "ActionItem");
                if (act == null) return false;
                string text = Convert.ToString(NativeReflection.Prop(act, "Text"));
                return string.Equals(text, "实时值显示", StringComparison.Ordinal)
                    || string.Equals(text, "实时值显示（SCL 监控）", StringComparison.Ordinal);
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
            try
            {
                if (internalBar == null || nativeBarItem == null) return;
                object visibleObj = NativeReflection.Prop(internalBar, "VisibleItemCollection");
                if (visibleObj == null) return;
                object arrow = null;
                bool oursInVisible = false;
                bool oursAfterArrow = false;
                IEnumerable vis = visibleObj as IEnumerable;
                if (vis != null)
                {
                    foreach (object it in vis)
                    {
                        object act = NativeReflection.Prop(it, "ActionItem");
                        string txt = act == null ? "" : Convert.ToString(NativeReflection.Prop(act, "Text"));
                        if (txt == "ExtensionArrow") arrow = it;
                        if (ReferenceEquals(it, nativeBarItem))
                        {
                            oursInVisible = true;
                            if (arrow != null) oursAfterArrow = true;
                        }
                    }
                }
                if (arrow == null || !oursInVisible || !oursAfterArrow) return;
                object arrowItems = NativeReflection.Field(arrow, "m_BarItems");
                if (arrowItems == null) { Log.Write("TBMOVED noArrowCollection"); return; }
                bool inContainer = false;
                IEnumerable ai = arrowItems as IEnumerable;
                if (ai != null)
                {
                    foreach (object it in ai)
                        if (ReferenceEquals(it, nativeBarItem)) { inContainer = true; break; }
                }
                if (!inContainer)
                {
                    MethodInfo add = FindCollectionMethod(arrowItems.GetType(), "Add", nativeBarItem);
                    if (add == null) add = FindCollectionMethod(arrow.GetType(), "Add", nativeBarItem);
                    if (add == null) { Log.Write("TBMOVED noArrowAdd"); return; }
                    add.Invoke(arrowItems, new object[] { nativeBarItem });
                }
                MethodInfo rem = FindCollectionMethod(visibleObj.GetType(), "Remove", nativeBarItem);
                if (rem != null)
                    rem.Invoke(visibleObj, new object[] { nativeBarItem });
                else
                {
                    IList list = visibleObj as IList;
                    if (list != null) list.Remove(nativeBarItem);
                }
                Log.Write("TBMOVED toArrow inContainer=" + inContainer);
            }
            catch (Exception ex) { Log.Write("TBMOVED error " + ex.GetType().Name + ": " + ex.Message); }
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
                if (!Session.HasFocusedTextView())
                {
                    Log.Write("MONITOR_TOGGLE_SKIP no-scl-text-view");
                    UpdateButtonStates();
                    return;
                }
                Session.Enabled = !Session.Enabled;
                Session.ClearLayouts();
                if (nativeAction != null)
                {
                    SetProperty(nativeAction, "Checked", Session.Enabled);
                    NativeReflection.Call(nativeAction, "UpdateBarItems");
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
                                SetProperty(nativeAction, "Checked", Session.Enabled);
                                NativeReflection.Call(nativeAction, "UpdateBarItems");
                                NativeReflection.Call(nativeAction, "InvalidateItems");
                            }
                            if (host.Bar != null && !host.Bar.IsDisposed) host.Bar.Invalidate();
                        });
                    }
                    catch { }
                }
                RepaintNative(bar);
                UpdateButtonStates();
                Log.Write("MONITOR_TOGGLE enabled=" + (Session.Enabled ? "true" : "false"));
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
