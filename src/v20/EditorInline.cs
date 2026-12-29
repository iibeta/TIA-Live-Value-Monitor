using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using HarmonyLib;

namespace TiaStMonitor.V20
{
    public static class EditorInline
    {
        [ThreadStatic] static FrameInfo pending;
        static Harmony harmony;

        public static int Entry(string arg)
        {
            try
            {
                string dir = Path.GetFullPath(arg);
                Directory.CreateDirectory(dir);
                Session.StateDir = dir;
                Log.Init(dir);
                Session.Enabled = File.Exists(Path.Combine(dir, "enabled.flag"));
                pending = null;
                Log.Write("START pid=" + System.Diagnostics.Process.GetCurrentProcess().Id
                    + " version=" + Session.Version + " enabled=" + (Session.Enabled ? "true" : "false"));

                Assembly ted = FindTextEditorAssembly();
                if (ted == null) throw new InvalidOperationException("TextEditor assembly not loaded");
                Type overlayType = ted.GetType("Siemens.Automation.CommonServices.TextEditor.View.EditOverlay", true);
                MethodInfo draw = overlayType.GetMethod("DrawStringBuffer",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Graphics) }, null);
                if (draw == null) throw new MissingMethodException("EditOverlay.DrawStringBuffer(Graphics)");

                try { new Harmony(Session.PatchId).UnpatchAll(Session.PatchId); } catch { }
                harmony = new Harmony(Session.PatchId);
                PatchMethod(draw, "OnDrawPrefix", "OnDrawPostfix");

                Type handlerType = ted.GetType("Siemens.Automation.CommonServices.TextEditor.View.PLICaretHandler", true);
                MethodInfo forward = handlerType.GetMethod("VirtualRCToPX",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Point) }, null);
                MethodInfo inverse = handlerType.GetMethod("PXToVirtualRC",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Point), typeof(bool), typeof(int).MakeByRefType() }, null);
                if (forward == null) throw new MissingMethodException("PLICaretHandler.VirtualRCToPX(Point)");
                if (inverse == null) throw new MissingMethodException("PLICaretHandler.PXToVirtualRC(Point,bool,out int)");
                PatchMethod(forward, null, "OnCaretForwardPostfix");
                PatchMethod(inverse, "OnCaretInversePrefix", null);

                MethodInfo background = overlayType.GetMethod("DrawBackgroundSelectionBuffer",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (background == null) throw new MissingMethodException("EditOverlay.DrawBackgroundSelectionBuffer");
                PatchMethod(background, "OnSelectionPrefix", "OnSelectionPostfix");

                Log.Write("PATCHED draw=" + draw.Name + " forward=" + forward.Name + " inverse=" + inverse.Name
                    + " mode=readonly");
                MonitorHub.RegisterScl(typeof(EditorInline).Assembly);
                DispatchUi(CleanupLegacyInlineEditors);
                DispatchUi(ToolbarButton.Attach);
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("entry", ex);
                try { new Harmony(Session.PatchId).UnpatchAll(Session.PatchId); } catch { }
                return 1;
            }
        }

        public static int Rollback(string arg)
        {
            try
            {
                try { new Harmony(Session.PatchId).UnpatchAll(Session.PatchId); } catch { }
                CaretMapper.RestoreGlyphs();
                CaretMapper.RestoreSelectionRects();
                pending = null;
                DispatchUi(ToolbarButton.Detach);
                MonitorHub.ClearScl(typeof(EditorInline).Assembly);
                Session.Reset();
                Log.Write("ROLLBACK");
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("rollback", ex);
                return 1;
            }
        }

        static Assembly FindTextEditorAssembly()
        {
            return FindAssembly("Siemens.Automation.CommonServices.TextEditor");
        }

        static Assembly FindAssembly(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name) return a;
            return null;
        }

        static void PatchMethod(MethodInfo target, string prefixName, string postfixName)
        {
            MethodInfo prefix = prefixName == null ? null : typeof(EditorInline).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo postfix = postfixName == null ? null : typeof(EditorInline).GetMethod(postfixName, BindingFlags.Static | BindingFlags.NonPublic);
            HarmonyMethod pre = prefix == null ? null : new HarmonyMethod(prefix);
            HarmonyMethod post = postfix == null ? null : new HarmonyMethod(postfix);
            harmony.Patch(target, prefix: pre, postfix: post);
        }

        static void DispatchUi(System.Windows.Forms.MethodInvoker action)
        {
            try
            {
                Control ui = Control.FromHandle(System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle);
                if (ui == null) { Log.Write("UI_HANDLE_UNAVAILABLE"); return; }
                if (ui.InvokeRequired) ui.BeginInvoke(action);
                else action();
            }
            catch (Exception ex) { Log.Error("dispatch-ui", ex); }
        }

        static void CleanupLegacyInlineEditors()
        {
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    if (f == null) continue;
                    for (int i = f.Controls.Count - 1; i >= 0; i--)
                    {
                        Control c = f.Controls[i];
                        object tag = c == null ? null : c.Tag;
                        if (c is TextBox && tag != null &&
                            string.Equals(tag.GetType().FullName, "TiaStMonitor.V20.InlineEditor+ActiveEditor", StringComparison.Ordinal))
                        {
                            try { f.Controls.RemoveAt(i); c.Dispose(); } catch { }
                        }
                    }
                }
            }
            catch { }
        }

        static void OnDrawPrefix(Graphics grfx, object __instance)
        {
#if PERF
            long t0 = Perf.Now();
            long a0 = Perf.Alloc();
            try
            {
                OnDrawPrefixCore(grfx, __instance);
            }
            finally
            {
                Perf.RecordPre(Perf.Now() - t0, Perf.Alloc() - a0);
            }
#else
            OnDrawPrefixCore(grfx, __instance);
#endif
        }

        static void OnDrawPrefixCore(Graphics grfx, object __instance)
        {
            pending = null;
            CaretMapper.RestoreGlyphs();
            ToolbarButton.EnsureAttached();
            if (!Session.Enabled)
            {
                Session.ClearLayouts();
                return;
            }
            if (grfx == null || __instance == null) return;
            ViewState st = null;
            try
            {
                VisualContext ctx;
                if (!VisualContext.TryResolve(__instance, out ctx)) return;
                st = Session.StateForView(ctx.View);
#if PERF
                long aStep = Perf.Alloc();
#endif
                if (!LayoutEngine.SyncTypography(ctx.View, st)) return;
#if PERF
                Perf.A_Typo = Perf.Alloc() - aStep;
#endif
                if (ctx.DebugManager == null)
                {
                    st.Spans = new List<SpanInfo>();
                    st.LastClip = Rectangle.Empty;
                    return;
                }

                Rectangle paintClip = Rectangle.Round(grfx.ClipBounds);
                Control viewControl = ctx.View as Control;
                Rectangle viewClient = Rectangle.Empty;
                if (viewControl != null)
                {
                    try { viewClient = viewControl.ClientRectangle; } catch { }
                }

                bool partialClip = viewControl != null && !viewClient.IsEmpty
                    && (paintClip.Width < viewClient.Width - 2 || paintClip.Height < viewClient.Height - 2);
                bool clippedFirst = st.Spans.Count == 0 && st.LastClip.IsEmpty && partialClip;
                if (clippedFirst) return;

                IEnumerable normal = NativeReflection.Field(__instance, "m_StringBufferNonFixedFont") as IEnumerable;
                IEnumerable selected = NativeReflection.Field(__instance, "m_StringBufferNonFixedFontSel") as IEnumerable;
                if (normal == null) normal = new ArrayList();
                if (selected == null) selected = new ArrayList();
                if (!LayoutEngine.HasTextGlyph(normal, selected)) return;

                if (partialClip && st.Spans.Count > 0)
                {
                    // During selection/caret invalidation TIA calls this with a
                    // clipped glyph buffer (a subset of the visible text). Reuse
                    // the last complete layout so those glyphs keep the same
                    // insertion offsets and the boxes are repainted in the clip.
                    CaretMapper.ShiftGlyphBuffers(normal, selected, st.Spans);
                    pending = MakeFrame(grfx, st, __instance, st.Spans);
                    return;
                }

                List<SpanInfo> built = LayoutEngine.BuildSpans(ctx, grfx, normal, selected, st);
                if (st.BuildFailures > 0)
                {
                    if (st.Spans.Count > 0)
                    {
                        // TIA also performs dirty-line/caret redraws with only a
                        // subset of glyphs in the buffers. Those frames cannot
                        // rebuild anchors, so reuse the last complete layout to
                        // keep glyph offsets and live boxes stable while the
                        // caret blinks or a selection is dragged.
                        CaretMapper.ShiftGlyphBuffers(normal, selected, st.Spans);
                        pending = MakeFrame(grfx, st, __instance, st.Spans);
                        return;
                    }
                    st.Spans = new List<SpanInfo>();
                    st.LastClip = Rectangle.Empty;
                    Log.Write("INCOMPLETE_FRAME failures=" + st.BuildFailures
                        + " anchors=" + st.BuildAnchorFailures + " details={" + st.FailureDetails + "}");
                    return;
                }

                Dictionary<int, int> rowShift = st.RowShift;
                rowShift.Clear();
                List<SpanInfo> accepted = st.AcceptedSpans;
                accepted.Clear();
                for (int i = 0; i < built.Count; i++)
                {
                    SpanInfo s = built[i];
                    int before;
                    rowShift.TryGetValue(s.RowY, out before);
                    int gap = Math.Max(3, st.LinePx / 5);
                    int drawX = s.EndX + before + gap;
                    int drawnRight = drawX + s.Width;
                    s.DrawX = drawX;
                    rowShift[s.RowY] = before + s.Advance;
                    accepted.Add(s);
                }

                System.Drawing.Drawing2D.Matrix paintTransform = grfx.Transform;
                foreach (SpanInfo s in accepted)
                {
                    s.GfxM11 = paintTransform.Elements[0];
                    s.GfxM12 = paintTransform.Elements[1];
                    s.GfxM21 = paintTransform.Elements[2];
                    s.GfxM22 = paintTransform.Elements[3];
                    s.GfxDx = paintTransform.Elements[4];
                    s.GfxDy = paintTransform.Elements[5];
                }

#if PERF
                aStep = Perf.Alloc();
#endif
                if (accepted.Count > 0) CaretMapper.ShiftGlyphBuffers(normal, selected, accepted);
#if PERF
                Perf.A_Shift = Perf.Alloc() - aStep;
                aStep = Perf.Alloc();
#endif
                st.Spans = accepted;
                st.CurrentPool = st.BuildPool;
                st.LastClip = paintClip;
                if (accepted.Count > 0) pending = MakeFrame(grfx, st, __instance, accepted);
#if PERF
                Perf.A_Frame = Perf.Alloc() - aStep;
#endif
            }
            catch (Exception ex)
            {
                if (st != null)
                {
                    st.Spans = new List<SpanInfo>();
                    st.LastClip = Rectangle.Empty;
                }
                pending = null;
                CaretMapper.RestoreGlyphs();
                Log.Error("prefix", ex);
            }
        }

        static FrameInfo MakeFrame(Graphics g, ViewState st, object overlay, List<SpanInfo> spans)
        {
            FrameInfo frame = st.Frame;
            if (frame == null) { frame = new FrameInfo(); st.Frame = frame; }
            frame.Graphics = g;
            frame.Font = st.Font;
            frame.LinePx = st.LinePx;
            frame.Spans.Clear();
            frame.Spans.AddRange(spans);
            frame.Selected.Clear();
            IList rects = NativeReflection.Field(overlay, "m_BackgroundSelectionBuffer") as IList;
            if (rects != null)
                foreach (object item in rects) if (item is Rectangle) frame.Selected.Add((Rectangle)item);
            return frame;
        }

        static void OnDrawPostfix(Graphics grfx, object __instance)
        {
#if PERF
            long t0 = Perf.Now();
            long a0 = Perf.Alloc();
            try
            {
                OnDrawPostfixCore(grfx, __instance);
            }
            finally
            {
                Perf.RecordPost(Perf.Now() - t0, Perf.Alloc() - a0);
            }
#else
            OnDrawPostfixCore(grfx, __instance);
#endif
        }

        static void OnDrawPostfixCore(Graphics grfx, object __instance)
        {
            try
            {
                CaretMapper.RestoreGlyphs();
                FrameInfo frame = pending;
                pending = null;
                if (frame != null) ValuePainter.Paint(grfx, frame);
            }
            catch (Exception ex) { Log.Error("postfix", ex); }
        }

        static void OnSelectionPrefix(object __instance)
        {
            try { CaretMapper.ExtendSelectionRects(__instance); }
            catch (Exception ex) { Log.Error("selection", ex); }
        }

        static void OnSelectionPostfix(object __instance)
        {
            try { CaretMapper.RestoreSelectionRects(); }
            catch (Exception ex) { Log.Error("selection-postfix", ex); }
        }

        static void OnCaretForwardPostfix(object __instance, ref Point __result)
        {
            try { CaretMapper.Forward(__instance, ref __result); }
            catch (Exception ex) { Log.Error("caret-forward", ex); }
        }

        static void OnCaretInversePrefix(object __instance, ref Point ptPX, bool leftPosition, ref int lineOffsetPX)
        {
            try { CaretMapper.Inverse(__instance, ref ptPX); }
            catch (Exception ex) { Log.Error("caret-inverse", ex); }
        }

    }
}
