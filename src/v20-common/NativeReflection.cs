using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace TiaStMonitor.V20
{
    internal delegate object ObjectGetter(object target);
    internal delegate object ObjectCaller(object target);
    internal delegate Point PointGetter(object target);
    internal delegate bool BoolGetter(object target);
    internal delegate int IntGetter(object target);
    internal delegate string StringGetter(object target);
    internal delegate object NodeCreator(object node, int offset, object right, object visible);
    internal delegate object PositionInvoker(object tree, object changeNode);
    internal delegate Point PixelInvoker(object handler, Point rc);

    internal sealed class MemberAccessor
    {
        public bool Found;
        public FieldInfo Field;
        public PropertyInfo Property;
        public MethodInfo Method;
        public ObjectGetter Getter;
        public ObjectCaller Caller;
        public PointGetter PointGetter;
        public BoolGetter BoolGetter;
        public IntGetter IntGetter;
        public StringGetter StringGetter;
    }

    internal sealed class TypeMemberCache
    {
        public readonly ConcurrentDictionary<string, MemberAccessor> Fields = new ConcurrentDictionary<string, MemberAccessor>(StringComparer.Ordinal);
        public readonly ConcurrentDictionary<string, MemberAccessor> Properties = new ConcurrentDictionary<string, MemberAccessor>(StringComparer.Ordinal);
        public readonly ConcurrentDictionary<string, MemberAccessor> Calls = new ConcurrentDictionary<string, MemberAccessor>(StringComparer.Ordinal);
    }

    internal static class NativeReflection
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static readonly ConcurrentDictionary<Type, TypeMemberCache> Cache = new ConcurrentDictionary<Type, TypeMemberCache>();
#if PERF
        public static long CompiledCalls, FallbackCalls, MissCalls;
#endif

        static TypeMemberCache CacheFor(Type t)
        {
            return Cache.GetOrAdd(t, delegate(Type x) { return new TypeMemberCache(); });
        }

        static ObjectGetter CompileGetter(MemberInfo member)
        {
            try
            {
                DynamicMethod dm = new DynamicMethod("get_" + member.Name, typeof(object),
                    new Type[] { typeof(object) }, member.DeclaringType.Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, member.DeclaringType);
                if (member is FieldInfo)
                {
                    FieldInfo f = (FieldInfo)member;
                    il.Emit(OpCodes.Ldfld, f);
                    if (f.FieldType.IsValueType) il.Emit(OpCodes.Box, f.FieldType);
                }
                else
                {
                    PropertyInfo p = (PropertyInfo)member;
                    MethodInfo get = p.GetGetMethod(true);
                    if (get == null) return null;
                    il.Emit(OpCodes.Callvirt, get);
                    if (get.ReturnType.IsValueType) il.Emit(OpCodes.Box, get.ReturnType);
                }
                il.Emit(OpCodes.Ret);
                return (ObjectGetter)dm.CreateDelegate(typeof(ObjectGetter));
            }
            catch { return null; }
        }

        static ObjectCaller CompileCaller(MethodInfo method)
        {
            try
            {
                DynamicMethod dm = new DynamicMethod("call_" + method.Name, typeof(object),
                    new Type[] { typeof(object) }, method.DeclaringType.Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, method.DeclaringType);
                il.Emit(OpCodes.Callvirt, method);
                if (method.ReturnType == typeof(void))
                    il.Emit(OpCodes.Ldnull);
                else if (method.ReturnType.IsValueType)
                    il.Emit(OpCodes.Box, method.ReturnType);
                il.Emit(OpCodes.Ret);
                return (ObjectCaller)dm.CreateDelegate(typeof(ObjectCaller));
            }
            catch { return null; }
        }

        static Delegate CompileTypedGetter(MemberInfo member, Type valueType, Type delegateType)
        {
            try
            {
                DynamicMethod dm = new DynamicMethod("get_" + member.Name, valueType,
                    new Type[] { typeof(object) }, member.DeclaringType.Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, member.DeclaringType);
                if (member is FieldInfo) il.Emit(OpCodes.Ldfld, (FieldInfo)member);
                else
                {
                    MethodInfo get = ((PropertyInfo)member).GetGetMethod(true);
                    if (get == null) return null;
                    il.Emit(OpCodes.Callvirt, get);
                }
                il.Emit(OpCodes.Ret);
                return dm.CreateDelegate(delegateType);
            }
            catch { return null; }
        }

        static void AttachTypedGetters(MemberAccessor a, MemberInfo member, Type valueType)
        {
            if (valueType == typeof(Point)) a.PointGetter = (PointGetter)CompileTypedGetter(member, valueType, typeof(PointGetter));
            else if (valueType == typeof(bool)) a.BoolGetter = (BoolGetter)CompileTypedGetter(member, valueType, typeof(BoolGetter));
            else if (valueType == typeof(int)) a.IntGetter = (IntGetter)CompileTypedGetter(member, valueType, typeof(IntGetter));
            else if (valueType == typeof(string)) a.StringGetter = (StringGetter)CompileTypedGetter(member, valueType, typeof(StringGetter));
        }

        static MemberAccessor GetFieldAccessor(object target, string name)
        {
            if (target == null) return null;
            TypeMemberCache tc = CacheFor(target.GetType());
            MemberAccessor a;
            if (!tc.Fields.TryGetValue(name, out a))
            {
                a = new MemberAccessor();
                for (Type t = target.GetType(); t != null; t = t.BaseType)
                {
                    FieldInfo f = t.GetField(name, All);
                    if (f != null)
                    {
                        a.Found = true;
                        a.Field = f;
                        a.Getter = CompileGetter(f);
                        AttachTypedGetters(a, f, f.FieldType);
                        break;
                    }
                }
                tc.Fields[name] = a;
            }
            return a;
        }

        public static object Field(object target, string name)
        {
            MemberAccessor a = GetFieldAccessor(target, name);
            if (a == null || !a.Found) return null;
#if PERF
            MissCalls++;
            if (a.Getter != null)
            {
                try { object v = a.Getter(target); CompiledCalls++; return v; }
                catch { FallbackCalls++; return null; }
            }
            FallbackCalls++;
#else
            if (a.Getter != null)
            {
                try { return a.Getter(target); } catch { return null; }
            }
#endif
            try { return a.Field.GetValue(target); } catch { return null; }
        }

        public static bool FieldString(object target, string name, out string value)
        {
            value = null;
            MemberAccessor a = GetFieldAccessor(target, name);
            if (a == null || !a.Found || a.StringGetter == null) return false;
            try { value = a.StringGetter(target); return true; } catch { return false; }
        }

        static MemberAccessor GetPropAccessor(object target, string name)
        {
            if (target == null) return null;
            TypeMemberCache tc = CacheFor(target.GetType());
            MemberAccessor a;
            if (!tc.Properties.TryGetValue(name, out a))
            {
                a = new MemberAccessor();
                for (Type t = target.GetType(); t != null; t = t.BaseType)
                {
                    PropertyInfo p = t.GetProperty(name, All);
                    if (p != null && p.CanRead && p.GetIndexParameters().Length == 0)
                    {
                        a.Found = true;
                        a.Property = p;
                        a.Getter = CompileGetter(p);
                        AttachTypedGetters(a, p, p.PropertyType);
                        break;
                    }
                }
                tc.Properties[name] = a;
            }
            return a;
        }

        public static object Prop(object target, string name)
        {
            MemberAccessor a = GetPropAccessor(target, name);
            if (a == null || !a.Found) return null;
#if PERF
            MissCalls++;
            if (a.Getter != null)
            {
                try { object v = a.Getter(target); CompiledCalls++; return v; }
                catch { FallbackCalls++; return null; }
            }
            FallbackCalls++;
#else
            if (a.Getter != null)
            {
                try { return a.Getter(target); } catch { return null; }
            }
#endif
            try { return a.Property.GetValue(target, null); } catch { return null; }
        }

        public static bool PropPoint(object target, string name, out Point value)
        {
            value = default(Point);
            MemberAccessor a = GetPropAccessor(target, name);
            if (a == null || !a.Found || a.PointGetter == null) return false;
            try { value = a.PointGetter(target); return true; } catch { return false; }
        }

        public static bool PropString(object target, string name, out string value)
        {
            value = null;
            MemberAccessor a = GetPropAccessor(target, name);
            if (a == null || !a.Found || a.StringGetter == null) return false;
            try { value = a.StringGetter(target); return true; } catch { return false; }
        }

        public static bool PropBool(object target, string name, out bool value)
        {
            value = false;
            MemberAccessor a = GetPropAccessor(target, name);
            if (a == null || !a.Found || a.BoolGetter == null) return false;
            try { value = a.BoolGetter(target); return true; } catch { return false; }
        }

        public static bool PropInt(object target, string name, out int value)
        {
            value = 0;
            MemberAccessor a = GetPropAccessor(target, name);
            if (a == null || !a.Found || a.IntGetter == null) return false;
            try { value = a.IntGetter(target); return true; } catch { return false; }
        }

        public static object Call(object target, string name, params object[] args)
        {
            if (target == null) return null;
            TypeMemberCache tc = CacheFor(target.GetType());
            MemberAccessor a;
            if (!tc.Calls.TryGetValue(name, out a))
            {
                a = new MemberAccessor();
                for (Type t = target.GetType(); t != null; t = t.BaseType)
                {
                    MethodInfo m = t.GetMethod(name, All, null, Type.EmptyTypes, null);
                    if (m != null)
                    {
                        a.Found = true;
                        a.Method = m;
                        a.Caller = CompileCaller(m);
                        break;
                    }
                }
                tc.Calls[name] = a;
            }
            if (!a.Found) return null;
#if PERF
            MissCalls++;
            if (a.Caller != null)
            {
                try { object v = a.Caller(target); CompiledCalls++; return v; }
                catch { FallbackCalls++; return null; }
            }
            FallbackCalls++;
#else
            if (a.Caller != null)
            {
                try { return a.Caller(target); } catch { return null; }
            }
#endif
            try { return a.Method.Invoke(target, args); } catch { return null; }
        }

        public static string ViewId(object view)
        {
            Control c = view as Control;
            return c == null ? RuntimeHelpers.GetHashCode(view).ToString("X8") : c.Handle.ToString("X");
        }

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hWnd);

        // TIA's editors are windowless UI elements, not WinForms Controls.
        // Walk both the UIElement parent chain and its WinForms host chain so
        // an editor in a hidden tab / closed pane never receives monitor work.
        public static bool IsViewVisible(object view)
        {
            if (view == null) return false;
            object current = view;
            for (int depth = 0; current != null && depth < 64; depth++)
            {
                Control control = current as Control;
                if (control != null) return IsControlChainVisible(control);

                object visible = Prop(current, "Visible");
                if (visible is bool && !(bool)visible) return false;
                object disposed = Prop(current, "IsDisposed");
                if (disposed is bool && (bool)disposed) return false;

                object host = Prop(current, "ParentControl");
                if (!(host is Control)) host = Prop(current, "HostSite");
                if (host is Control) return IsControlChainVisible((Control)host);

                object hostElement = Call(current, "FindHostElement");
                if (hostElement != null && !object.ReferenceEquals(hostElement, current))
                {
                    object container = Prop(hostElement, "ParentContainer");
                    if (container is Control) return IsControlChainVisible((Control)container);
                    current = hostElement;
                    continue;
                }

                object parent = Prop(current, "Parent");
                if (parent != null && !object.ReferenceEquals(parent, current))
                {
                    current = parent;
                    continue;
                }

                object parentContainer = Prop(current, "ParentContainer");
                if (parentContainer is Control) return IsControlChainVisible((Control)parentContainer);
                return true;
            }
            return true;
        }

        // Force TIA's windowless editor host to schedule a repaint.  The
        // shared monitor switch lives in a popup overflow menu, so clicking
        // it does not move focus back into the editor and therefore no
        // automatic editor redraw happens.  Without this, turning monitoring
        // off/on would leave stale boxes on screen until the next edit/scroll.
        public static void RepaintView(object view)
        {
            if (view == null) return;
            try
            {
                // PLITextView (the base of both the SCL editor control and
                // STXView) owns the real invalidation bookkeeping for its
                // windowless hosted surface.  Calling it directly is what
                // makes TIA repaint the editor; invalidating only HostSite
                // does not reach the view's own line cache.
                MethodInfo ownInvalidate = view.GetType().GetMethod("Invalidate",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                if (ownInvalidate != null)
                {
                    if (ownInvalidate.GetParameters().Length == 0)
                        ownInvalidate.Invoke(view, null);
                }
                Control control = null;
                object current = view;
                for (int depth = 0; current != null && depth < 32 && control == null; depth++)
                {
                    control = current as Control;
                    if (control != null) break;
                    object host = Prop(current, "ParentControl");
                    if (!(host is Control)) host = Prop(current, "HostSite");
                    if (host is Control) { control = (Control)host; break; }
                    object parent = Prop(current, "Parent");
                    if (parent == null || object.ReferenceEquals(parent, current)) break;
                    current = parent;
                }
                if (control != null)
                {
                    if (control.IsDisposed || control.Disposing) return;
                    if (control.InvokeRequired)
                    {
                        control.BeginInvoke((MethodInvoker)delegate
                        {
                            try { if (!control.IsDisposed) { control.Invalidate(true); control.Update(); } }
                            catch { }
                        });
                    }
                    else
                    {
                        control.Invalidate(true);
                        control.Update();
                    }
                    return;
                }
            }
            catch { }
        }

        static bool IsControlChainVisible(Control control)
        {
            if (control == null) return false;
            for (Control c = control; c != null; c = c.Parent)
            {
                if (c.IsDisposed || c.Disposing) return false;
                if (!c.Visible) return false;
            }
            try
            {
                if (control.IsHandleCreated)
                {
                    IntPtr handle = control.Handle;
                    if (handle != IntPtr.Zero && !IsWindowVisible(handle)) return false;
                }
            }
            catch { }
            return true;
        }
    }

    internal static class RefComparer
    {
        public static new bool Equals(object a, object b) { return object.ReferenceEquals(a, b); }
        public static int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
    }

    internal sealed class VisualContext
    {
        public object Overlay;
        public object View;
        public object Tree;
        public object Handler;
        public object DebugManager;

        static Type changeNodeType;
        static ConstructorInfo[] changeNodeCtors;
        static MethodInfo getPositionMethod;
        static MethodInfo virtualToPixelMethod;
        static PositionInvoker positionInvoker;
        static PixelInvoker pixelInvoker;
#if PERF
        public static long EdgeFast, EdgeSlow;
#endif
        static readonly ConditionalWeakTable<object, VisualContext> Contexts = new ConditionalWeakTable<object, VisualContext>();
        static readonly ConcurrentDictionary<Type, EdgeTypeInfo> EdgeTypes = new ConcurrentDictionary<Type, EdgeTypeInfo>();

        sealed class EdgeTypeInfo
        {
            public ConstructorInfo Ctor;
            public object Right;
            public object Visible;
            public NodeCreator Create;
        }

        static NodeCreator BuildNodeCreator(ConstructorInfo ctor)
        {
            try
            {
                ParameterInfo[] p = ctor.GetParameters();
                DynamicMethod dm = new DynamicMethod("newChangeNode", typeof(object),
                    new Type[] { typeof(object), typeof(int), typeof(object), typeof(object) }, ctor.DeclaringType.Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, p[0].ParameterType);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldarg_2);
                il.Emit(OpCodes.Unbox_Any, p[2].ParameterType);
                il.Emit(OpCodes.Ldarg_3);
                il.Emit(OpCodes.Unbox_Any, p[3].ParameterType);
                il.Emit(OpCodes.Newobj, ctor);
                il.Emit(OpCodes.Ret);
                return (NodeCreator)dm.CreateDelegate(typeof(NodeCreator));
            }
            catch { return null; }
        }

        static PositionInvoker BuildPositionInvoker(MethodInfo method)
        {
            try
            {
                ParameterInfo[] p = method.GetParameters();
                if (p.Length != 3) return null;
                DynamicMethod dm = new DynamicMethod("getRC", typeof(object),
                    new Type[] { typeof(object), typeof(object) }, method.DeclaringType.Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, method.DeclaringType);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Castclass, p[0].ParameterType);
                if (p[1].ParameterType == typeof(bool) || p[1].ParameterType == typeof(int))
                    il.Emit(OpCodes.Ldc_I4_1);
                else return null;
                if (p[2].ParameterType.IsByRef)
                {
                    LocalBuilder local = il.DeclareLocal(p[2].ParameterType.GetElementType());
                    il.Emit(OpCodes.Ldloca, local);
                }
                else if (p[2].ParameterType.IsValueType) return null;
                else il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Callvirt, method);
                if (method.ReturnType == typeof(void)) il.Emit(OpCodes.Ldnull);
                else if (method.ReturnType.IsValueType) il.Emit(OpCodes.Box, method.ReturnType);
                il.Emit(OpCodes.Ret);
                return (PositionInvoker)dm.CreateDelegate(typeof(PositionInvoker));
            }
            catch { return null; }
        }

        static PixelInvoker BuildPixelInvoker(MethodInfo method)
        {
            try
            {
                if (method.ReturnType != typeof(Point)) return null;
                DynamicMethod dm = new DynamicMethod("virtualToPx", typeof(Point),
                    new Type[] { typeof(object), typeof(Point) }, method.DeclaringType.Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, method.DeclaringType);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Callvirt, method);
                il.Emit(OpCodes.Ret);
                return (PixelInvoker)dm.CreateDelegate(typeof(PixelInvoker));
            }
            catch { return null; }
        }

        public static bool TryResolve(object overlay, out VisualContext context)
        {
            context = null;
            if (overlay == null) return false;
            if (Contexts.TryGetValue(overlay, out context) && context != null)
            {
                context.DebugManager = NativeReflection.Field(context.View, "m_DebugManager");
                return context.View != null && context.Tree != null && context.Handler != null
                    && getPositionMethod != null && virtualToPixelMethod != null;
            }
            object view = NativeReflection.Field(overlay, "m_TextViewCtrl");
            if (view == null) view = NativeReflection.Field(overlay, "m_TextView");
            object logic = NativeReflection.Prop(view, "ViewLogic");
            object tree = NativeReflection.Prop(logic, "PLTree");
            object handler = NativeReflection.Prop(view, "CaretHandler");
            if (view == null || tree == null || handler == null) return false;

            if (changeNodeType == null)
            {
                Assembly asm = tree.GetType().Assembly;
                changeNodeType = asm.GetType("Siemens.Automation.CommonServices.TextEditor.ChangeNode", true);
                changeNodeCtors = changeNodeType.GetConstructors();
                getPositionMethod = tree.GetType().GetMethod("GetPositionRCFromRangeNode",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                virtualToPixelMethod = handler.GetType().GetMethod("VirtualRCToPX",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Point) }, null);
                if (getPositionMethod != null) positionInvoker = BuildPositionInvoker(getPositionMethod);
                if (virtualToPixelMethod != null) pixelInvoker = BuildPixelInvoker(virtualToPixelMethod);
            }
            if (getPositionMethod == null || virtualToPixelMethod == null) return false;

            context = new VisualContext();
            context.Overlay = overlay;
            context.View = view;
            context.Tree = tree;
            context.Handler = handler;
            context.DebugManager = NativeReflection.Field(view, "m_DebugManager");
            Contexts.Add(overlay, context);
            return true;
        }

        public Point Edge(object node, int offset, string orientation, string granularity)
        {
            if (node == null || changeNodeType == null) return Point.Empty;
            EdgeTypeInfo info;
            if (!EdgeTypes.TryGetValue(node.GetType(), out info))
            {
                info = null;
                for (int i = 0; i < changeNodeCtors.Length; i++)
                {
                    ParameterInfo[] p = changeNodeCtors[i].GetParameters();
                    if (p.Length == 4 && p[0].ParameterType.IsAssignableFrom(node.GetType()))
                    {
                        info = new EdgeTypeInfo();
                        info.Ctor = changeNodeCtors[i];
                        info.Right = Enum.Parse(p[2].ParameterType, orientation);
                        info.Visible = Enum.Parse(p[3].ParameterType, granularity);
                        info.Create = BuildNodeCreator(info.Ctor);
                        break;
                    }
                }
                EdgeTypes[node.GetType()] = info;
            }
            if (info == null) return Point.Empty;
            bool fast = info.Create != null && positionInvoker != null && pixelInvoker != null;
#if PERF
            if (fast) EdgeFast++; else EdgeSlow++;
#endif
            object changeNode = info.Create != null
                ? info.Create(node, offset, info.Right, info.Visible)
                : info.Ctor.Invoke(new object[] { node, offset, info.Right, info.Visible });
            object rc = positionInvoker != null
                ? positionInvoker(Tree, changeNode)
                : getPositionMethod.Invoke(Tree, new object[] { changeNode, true, null });
            if (!(rc is Point)) return Point.Empty;
            if (pixelInvoker != null) return pixelInvoker(Handler, (Point)rc);
            object px = virtualToPixelMethod.Invoke(Handler, new object[] { (Point)rc });
            return px is Point ? (Point)px : Point.Empty;
        }
    }
}
