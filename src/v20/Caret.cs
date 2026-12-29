using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;

namespace TiaStMonitor.V20
{
    internal static class CaretMapper
    {
        delegate Point PosGetter(object target);
        delegate void PosSetter(object target, Point value);
        sealed class PosAccessor
        {
            public PropertyInfo Property;
            public PosGetter Getter;
            public PosSetter Setter;
            public Point Get(object target)
            {
                if (Getter != null) return Getter(target);
                return (Point)Property.GetValue(target, null);
            }
            public void Set(object target, Point value)
            {
                if (Setter != null) Setter(target, value);
                else Property.SetValue(target, value, null);
            }
        }
        static readonly ConcurrentDictionary<Type, PosAccessor> PosAccessors = new ConcurrentDictionary<Type, PosAccessor>();

        static PosAccessor GetPosAccessor(Type type)
        {
            PosAccessor acc;
            if (PosAccessors.TryGetValue(type, out acc)) return acc;
            acc = null;
            try
            {
                PropertyInfo p = type.GetProperty("DrawLocationPX", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null && p.CanRead && p.CanWrite && p.PropertyType == typeof(Point))
                {
                    acc = new PosAccessor();
                    acc.Property = p;
                    MethodInfo get = p.GetGetMethod(true);
                    MethodInfo set = p.GetSetMethod(true);
                    if (get != null)
                    {
                        DynamicMethod dm = new DynamicMethod("get_pos_" + type.Name, typeof(Point),
                            new Type[] { typeof(object) }, type.Module, true);
                        ILGenerator il = dm.GetILGenerator();
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Castclass, type);
                        il.Emit(OpCodes.Callvirt, get);
                        il.Emit(OpCodes.Ret);
                        acc.Getter = (PosGetter)dm.CreateDelegate(typeof(PosGetter));
                    }
                    if (set != null)
                    {
                        DynamicMethod dm = new DynamicMethod("set_pos_" + type.Name, typeof(void),
                            new Type[] { typeof(object), typeof(Point) }, type.Module, true);
                        ILGenerator il = dm.GetILGenerator();
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Castclass, type);
                        il.Emit(OpCodes.Ldarg_1);
                        il.Emit(OpCodes.Callvirt, set);
                        il.Emit(OpCodes.Ret);
                        acc.Setter = (PosSetter)dm.CreateDelegate(typeof(PosSetter));
                    }
                }
            }
            catch { acc = null; }
            if (acc != null) PosAccessors[type] = acc;
            return acc;
        }

        sealed class GlyphRestore
        {
            public object Item;
            public PosAccessor Accessor;
            public Point Original;
        }

        sealed class RefComparer : IEqualityComparer<object>
        {
            public static readonly RefComparer Instance = new RefComparer();
            public new bool Equals(object a, object b) { return object.ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }

        sealed class SelectionRestore
        {
            public IList Rects;
            public int Index;
            public Rectangle Original;
        }

        [ThreadStatic] static List<GlyphRestore> restores;
        [ThreadStatic] static int restoreCount;
        [ThreadStatic] static HashSet<object> shiftedThisPaint;
        [ThreadStatic] static List<SelectionRestore> selectionRestores;

        public static void RestoreGlyphs()
        {
            if (restores != null)
            {
                for (int i = 0; i < restoreCount; i++)
                {
                    GlyphRestore r = restores[i];
                    try { if (r.Item != null && r.Accessor != null) r.Accessor.Set(r.Item, r.Original); }
                    catch { }
                }
            }
            restoreCount = 0;
            if (shiftedThisPaint != null) shiftedThisPaint.Clear();
        }

        public static void ShiftGlyphBuffers(object normalBuffers, object selectedBuffers, List<SpanInfo> spans)
        {
            ShiftOne(normalBuffers, spans);
            ShiftOne(selectedBuffers, spans);
        }

        public static void RestoreSelectionRects()
        {
            if (selectionRestores != null)
            {
                for (int i = 0; i < selectionRestores.Count; i++)
                {
                    SelectionRestore r = selectionRestores[i];
                    try
                    {
                        if (r.Rects != null && r.Index >= 0 && r.Index < r.Rects.Count)
                            r.Rects[r.Index] = r.Original;
                    }
                    catch { }
                }
                selectionRestores.Clear();
            }
        }

        public static void DumpRowTokens(object normalBuffers, object selectedBuffers, int rowY)
        {
            DumpOne("N", normalBuffers, rowY);
            DumpOne("S", selectedBuffers, rowY);
        }

        static void DumpOne(string side, object buffers, int rowY)
        {
            IEnumerable outer = buffers as IEnumerable;
            if (outer == null) return;
            int idx = 0;
            foreach (object styleList in outer)
            {
                IEnumerable list = styleList as IEnumerable;
                if (list != null)
                {
                    foreach (object item in list)
                    {
                        if (item == null) continue;
                        PropertyInfo posProp = item.GetType().GetProperty("DrawLocationPX");
                        PropertyInfo strProp = item.GetType().GetProperty("StringToDraw");
                        if (posProp == null || strProp == null) continue;
                        Point p = (Point)posProp.GetValue(item, null);
                        if (Math.Abs(p.Y - rowY) > 1 || p.X > 500) continue;
                        string s = strProp.GetValue(item, null) as string;
                        Log.Write("GLYPHSIDE side=" + side + " list=" + idx + " x=" + p.X + " y=" + p.Y + " text=" + s);
                    }
                }
                idx++;
            }
        }

        static void ShiftOne(object buffers, List<SpanInfo> spans)
        {
            if (buffers == null) return;
            if (restores == null) restores = new List<GlyphRestore>();
            if (shiftedThisPaint == null) shiftedThisPaint = new HashSet<object>(RefComparer.Instance);
            IList outerList = buffers as IList;
            if (outerList != null)
            {
                for (int oi = 0; oi < outerList.Count; oi++)
                {
                    IList list = outerList[oi] as IList;
                    if (list == null) continue;
                    for (int gi = 0; gi < list.Count; gi++) ShiftToken(list[gi], spans);
                }
                return;
            }
            IEnumerable outer = buffers as IEnumerable;
            if (outer == null) return;
            foreach (object styleList in outer)
            {
                IList list = styleList as IList;
                if (list == null) continue;
                for (int gi = 0; gi < list.Count; gi++) ShiftToken(list[gi], spans);
            }
        }

        static void ShiftToken(object item, List<SpanInfo> spans)
        {
            if (item == null) return;
            if (shiftedThisPaint.Contains(item)) return;
            PosAccessor accessor = GetPosAccessor(item.GetType());
            if (accessor == null) return;
            Point p = accessor.Get(item);
            int delta = 0;
            if (spans != null)
            {
                for (int i = 0; i < spans.Count; i++)
                {
                    SpanInfo s = spans[i];
                    if (s.RowY == p.Y && s.EndX <= p.X) delta += s.Advance;
                }
            }
            if (delta == 0) return;
            GlyphRestore gr;
            if (restoreCount < restores.Count) gr = restores[restoreCount];
            else { gr = new GlyphRestore(); restores.Add(gr); }
            gr.Item = item;
            gr.Accessor = accessor;
            gr.Original = p;
            restoreCount++;
            shiftedThisPaint.Add(item);
            accessor.Set(item, new Point(p.X + delta, p.Y));
        }

        public static List<SpanInfo> ForView(object view)
        {
            List<SpanInfo> spans = Session.SpansForView(view);
            return spans == null ? new List<SpanInfo>() : new List<SpanInfo>(spans);
        }

        static int OverlayBase(object textView, string prop, string padding)
        {
            object overlay = NativeReflection.Prop(textView, "EditOverlay");
            if (overlay == null) return 0;
            object a = NativeReflection.Prop(overlay, prop);
            object b = NativeReflection.Prop(overlay, padding);
            return (a == null ? 0 : Convert.ToInt32(a, CultureInfo.InvariantCulture))
                + (b == null ? 0 : Convert.ToInt32(b, CultureInfo.InvariantCulture));
        }

        public static void Forward(object handler, ref Point result)
        {
            object tv = NativeReflection.Field(handler, "m_TextViewCtrl");
            if (tv == null) return;
            List<SpanInfo> spans = ForView(tv);
            if (spans.Count == 0) return;
            int baseX = OverlayBase(tv, "LeftPX", "PaddingLeftPX");
            int baseY = OverlayBase(tv, "TopPX", "PaddingTopPX");
            int bx = result.X - baseX, by = result.Y - baseY, delta = 0;
            for (int i = 0; i < spans.Count; i++)
            {
                SpanInfo s = spans[i];
                if (Math.Abs(s.RowY - by) <= 1 && bx >= s.EndX) delta += s.Advance;
            }
            if (delta != 0) result = new Point(result.X + delta, result.Y);
        }

        public static void Inverse(object handler, ref Point pixel)
        {
            object tv = NativeReflection.Field(handler, "m_TextViewCtrl");
            if (tv == null) return;
            List<SpanInfo> spans = ForView(tv);
            if (spans.Count == 0) return;
            int baseX = OverlayBase(tv, "LeftPX", "PaddingLeftPX");
            int baseY = OverlayBase(tv, "TopPX", "PaddingTopPX");
            int bx = pixel.X - baseX, by = pixel.Y - baseY;
            int shifted = 0;
            bool onRow = false, hit = false;
            for (int i = 0; i < spans.Count; i++)
            {
                SpanInfo s = spans[i];
                int rowHeight = s.RowHeight > 0 ? s.RowHeight : 17;
                if (by < s.RowY || by >= s.RowY + rowHeight) continue;
                onRow = true;
                int start = s.EndX + shifted;
                if (bx < start) break;
                if (bx < start + s.Advance) { bx = s.EndX; hit = true; break; }
                shifted += s.Advance;
            }
            if (!onRow || hit)
            {
                if (hit) pixel = new Point(baseX + bx, pixel.Y);
                return;
            }
            if (shifted != 0) pixel = new Point(baseX + bx - shifted, pixel.Y);
        }

        // Native selection backgrounds are measured from the unmodified text
        // and painted before text. Extend only rectangles which span an inline
        // reservation, so the highlight follows the moved characters too.
        public static void ExtendSelectionRects(object overlay)
        {
            RestoreSelectionRects();
            if (overlay == null) return;
            object view = NativeReflection.Field(overlay, "m_TextViewCtrl");
            if (view == null) view = NativeReflection.Field(overlay, "m_TextView");
            if (view == null) return;
            List<SpanInfo> spans = ForView(view);
            if (spans.Count == 0) return;
            IList rects = NativeReflection.Field(overlay, "m_BackgroundSelectionBuffer") as IList;
            if (rects == null) return;
            for (int i = 0; i < rects.Count; i++)
            {
                Rectangle r = (Rectangle)rects[i];
                int origStart = r.X;
                for (int k = 0; k < spans.Count; k++)
                {
                    SpanInfo s = spans[k];
                    if (s.RowY == r.Y && origStart > s.EndX) origStart -= s.Advance;
                }
                int origEnd = origStart + r.Width, add = 0;
                for (int k = 0; k < spans.Count; k++)
                {
                    SpanInfo s = spans[k];
                    if (s.RowY == r.Y && origStart <= s.EndX && origEnd > s.EndX) add += s.Advance;
                }
                if (add != 0)
                {
                    if (selectionRestores == null) selectionRestores = new List<SelectionRestore>();
                    selectionRestores.Add(new SelectionRestore { Rects = rects, Index = i, Original = r });
                    r.Width += add;
                    rects[i] = r;
                }
            }
        }
    }
}
