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
        [ThreadStatic] internal static bool SuppressForward;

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

        static int graphOffsetLogs;
        static void GetGraphOffsets(object view, int rowHeight, out int xOffset, out int yOffset)
        {
            xOffset = 0;
            yOffset = rowHeight + 5;
            try
            {
                if (view == null) return;
                Type vt = view.GetType();
                Type ht = vt.GetNestedType("HeaderType", BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo gm = vt.GetMethod("GetRectangleFromHeaderType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ht == null || gm == null) return;
                object action = Enum.Parse(ht, "Action");
                Rectangle r = (Rectangle)gm.Invoke(view, new object[] { action });
                if (r.Left > 0) xOffset = r.Left;
                if (r.Height > 0) yOffset = r.Height;
                if (graphOffsetLogs < 4)
                {
                    graphOffsetLogs++;
                    Log.Write("GRAPH_OFFSET rect=" + r + " x=" + xOffset + " y=" + yOffset);
                }
            }
            catch (Exception ex) { Log.Error("graph-offset", ex); }
        }

        public static void ShiftGlyphBuffers(object normalBuffers, object selectedBuffers, List<SpanInfo> spans, object view = null)
        {
            int graphX = 0, graphY = 0;
            if (spans != null && spans.Count > 0 && spans[0].IsGraph)
                GetGraphOffsets(view, spans[0].RowHeight, out graphX, out graphY);
            ShiftOne(normalBuffers, spans, graphX, graphY);
            ShiftOne(selectedBuffers, spans, graphX, graphY);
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

        static void ShiftOne(object buffers, List<SpanInfo> spans, int graphX, int graphY)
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
                    for (int gi = 0; gi < list.Count; gi++) ShiftToken(list[gi], spans, graphX, graphY);
                }
                return;
            }
            IEnumerable outer = buffers as IEnumerable;
            if (outer == null) return;
            foreach (object styleList in outer)
            {
                IList list = styleList as IList;
                if (list == null) continue;
                for (int gi = 0; gi < list.Count; gi++) ShiftToken(list[gi], spans, graphX, graphY);
            }
        }

        static void ShiftToken(object item, List<SpanInfo> spans, int graphX, int graphY)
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
                    if (s.RowY == p.Y + graphY && s.EndX - graphX <= p.X) delta += s.Advance;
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
            if (spans == null) return new List<SpanInfo>();
            return spans;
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
            if (SuppressForward) return;
            object tv = NativeReflection.Field(handler, "m_TextViewCtrl");
            if (tv == null) return;
            List<SpanInfo> spans = ForView(tv);
            if (spans.Count == 0) return;
            bool graph = spans[0].IsGraph;
            int baseX = OverlayBase(tv, "LeftPX", "PaddingLeftPX");
            int baseY = OverlayBase(tv, "TopPX", "PaddingTopPX");
            int bx = result.X - baseX, by = result.Y - baseY, delta = 0;
            for (int i = 0; i < spans.Count; i++)
            {
                SpanInfo s = spans[i];
                // Graph spans come from the native debug edge in view
                // coordinates, while the caret handler works in EditOverlay
                // relative coordinates. SCL spans are already relative.
                int endX = graph ? s.EndX - baseX : s.EndX;
                int rowY = graph ? s.RowY - baseY : s.RowY;
                if (Math.Abs(rowY - by) <= 1 && bx >= endX) delta += s.Advance;
            }
            if (delta != 0) result = new Point(result.X + delta, result.Y);
        }

        public static void Inverse(object handler, ref Point pixel)
        {
            object tv = NativeReflection.Field(handler, "m_TextViewCtrl");
            if (tv == null) return;
            List<SpanInfo> spans = ForView(tv);
            if (spans.Count == 0) return;
            bool graph = spans[0].IsGraph;
            int baseX = OverlayBase(tv, "LeftPX", "PaddingLeftPX");
            int baseY = OverlayBase(tv, "TopPX", "PaddingTopPX");
            int bx = pixel.X - baseX, by = pixel.Y - baseY;
            int shifted = 0;
            bool onRow = false, hit = false;
            for (int i = 0; i < spans.Count; i++)
            {
                SpanInfo s = spans[i];
                int rowHeight = s.RowHeight > 0 ? s.RowHeight : 17;
                int endX = graph ? s.EndX - baseX : s.EndX;
                int rowY = graph ? s.RowY - baseY : s.RowY;
                if (by < rowY || by >= rowY + rowHeight) continue;
                onRow = true;
                int start = endX + shifted;
                if (bx < start) break;
                if (bx < start + s.Advance) { bx = endX; hit = true; break; }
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
            int graphX = 0, graphY = 0;
            if (spans[0].IsGraph)
                GetGraphOffsets(view, spans[0].RowHeight, out graphX, out graphY);
            IList rects = NativeReflection.Field(overlay, "m_BackgroundSelectionBuffer") as IList;
            if (rects == null) return;
            bool graph = spans[0].IsGraph;
            for (int i = 0; i < rects.Count; i++)
            {
                Rectangle r = (Rectangle)rects[i];
                int rowY = r.Y + graphY;
                if (graph)
                {
                    // GRAPH selection rectangles already contain the shift of
                    // the selection start, but not the inline boxes crossed
                    // by the selection. Remove the start shift to get back to
                    // native coordinates, count boxes strictly inside, and
                    // extend the right edge by their advances.
                    int startShift = 0;
                    for (int k = 0; k < spans.Count; k++)
                    {
                        SpanInfo s = spans[k];
                        if (s.RowY != rowY) continue;
                        int ex = s.EndX - graphX;
                        if (ex + startShift <= r.X) startShift += s.Advance;
                        else break;
                    }
                    int nativeStart = r.X - startShift;
                    int nativeEnd = nativeStart + r.Width, graphAdd = 0;
                    for (int k = 0; k < spans.Count; k++)
                    {
                        SpanInfo s = spans[k];
                        if (s.RowY != rowY) continue;
                        int ex = s.EndX - graphX;
                        if (ex > nativeStart && ex < nativeEnd) graphAdd += s.Advance;
                    }
                    if (graphAdd != 0)
                    {
                        if (selectionRestores == null) selectionRestores = new List<SelectionRestore>();
                        selectionRestores.Add(new SelectionRestore { Rects = rects, Index = i, Original = r });
                        r.Width += graphAdd;
                        rects[i] = r;
                    }
                    continue;
                }
                int origStart = r.X;
                for (int k = 0; k < spans.Count; k++)
                {
                    SpanInfo s = spans[k];
                    if (s.RowY == rowY && origStart > s.EndX - graphX) origStart -= s.Advance;
                }
                int origEnd = origStart + r.Width, add = 0;
                for (int k = 0; k < spans.Count; k++)
                {
                    SpanInfo s = spans[k];
                    int endX = s.EndX - graphX;
                    if (s.RowY == rowY && origStart <= endX && origEnd > endX) add += s.Advance;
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
