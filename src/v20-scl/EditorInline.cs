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
        // 记录当前绘制线程对应的 GRAPH ActionList 视图，供 postfix 在监控关闭、无新帧时清除其自绘框缓存
        [ThreadStatic] static object pendingGraphView;
        static Harmony harmony;
        static bool patchesApplied;
        static bool assemblyLoadHooked;
        static AssemblyLoadEventHandler assemblyLoadHandler;
        static int TraceLogs;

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

                patchesApplied = false;
                HookAssemblyLoad();
                if (!TryApplyTextEditorPatches("entry"))
                    Log.Write("SCL_DEFERRED waiting=Siemens.Automation.CommonServices.TextEditor");
                OfflineGate.EnsurePatched();
                ClearPreviousGraphOverlays();
                ClearLegacyHoverTips();
                MonitorHub.RegisterScl(typeof(EditorInline).Assembly);
                MonitorHub.RequestTakeover();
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
                if (assemblyLoadHooked)
                {
                    try { AppDomain.CurrentDomain.AssemblyLoad -= assemblyLoadHandler; } catch { }
                    assemblyLoadHooked = false;
                    assemblyLoadHandler = null;
                }
                patchesApplied = false;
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

        static void ClearPreviousGraphOverlays()
        {
            // GRAPH's native ActionList already shows online values. Older
            // injected SCL builds may still have cached custom graph boxes and
            // their OnPaint postfix would keep drawing duplicates; clear them.
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type t = a.GetType("TiaStMonitor.V20.GraphOverlay", false);
                    if (t == null) continue;
                    MethodInfo m = t.GetMethod("ClearAll",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (m != null) m.Invoke(null, null);
                }
                catch { }
            }
        }

        static void HookAssemblyLoad()
        {
            if (assemblyLoadHooked) return;
            assemblyLoadHandler = OnAssemblyLoaded;
            AppDomain.CurrentDomain.AssemblyLoad += assemblyLoadHandler;
            assemblyLoadHooked = true;
        }

        static void ClearLegacyHoverTips()
        {
            // Older SCL builds (<= v95) still loaded in this TIA process may
            // have a visible custom PopupTipForm that is no longer hooked.
            // Ask every loaded legacy ValueHover type to clear/hide it.
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type t = a.GetType("TiaStMonitor.V20.ValueHover", false);
                    if (t == null) continue;
                    MethodInfo m = t.GetMethod("ClearAll",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (m != null) m.Invoke(null, null);
                }
                catch { }
            }
        }

        static void OnAssemblyLoaded(object sender, AssemblyLoadEventArgs e)
        {
            try
            {
                if (patchesApplied || e == null || e.LoadedAssembly == null) return;
                AssemblyName name = e.LoadedAssembly.GetName();
                if (name == null || !string.Equals(name.Name,
                    "Siemens.Automation.CommonServices.TextEditor", StringComparison.Ordinal)) return;
                DispatchUi(delegate
                {
                    try
                    {
                        if (TryApplyTextEditorPatches("assembly-load"))
                            Log.Write("SCL_ASSEMBLY_LOADER name=" + name.Name);
                    }
                    catch (Exception ex) { Log.Error("assembly-load", ex); }
                });
            }
            catch { }
        }

        // SCL is patched in the common TextEditor overlay. GRAPH may be the
        // first editor shown after TIA starts, so TextEditor can load later
        // than this module. Keep a deferred hook and patch as soon as the
        // assembly appears instead of failing the whole injection.
        static bool TryApplyTextEditorPatches(string trigger)
        {
            if (patchesApplied) return true;
            try
            {
                Assembly ted = FindTextEditorAssembly();
                if (ted == null) return false;
                Type overlayType = ted.GetType("Siemens.Automation.CommonServices.TextEditor.View.EditOverlay", true);
                MethodInfo draw = overlayType.GetMethod("DrawStringBuffer",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Graphics) }, null);
                if (draw == null) throw new MissingMethodException("EditOverlay.DrawStringBuffer(Graphics)");

                Type handlerType = ted.GetType("Siemens.Automation.CommonServices.TextEditor.View.PLICaretHandler", true);
                MethodInfo forward = handlerType.GetMethod("VirtualRCToPX",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Point) }, null);
                MethodInfo inverse = handlerType.GetMethod("PXToVirtualRC",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Point), typeof(bool), typeof(int).MakeByRefType() }, null);
                if (forward == null) throw new MissingMethodException("PLICaretHandler.VirtualRCToPX(Point)");
                if (inverse == null) throw new MissingMethodException("PLICaretHandler.PXToVirtualRC(Point,bool,out int)");

                MethodInfo background = overlayType.GetMethod("DrawBackgroundSelectionBuffer",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (background == null) throw new MissingMethodException("EditOverlay.DrawBackgroundSelectionBuffer");

                // GRAPH ActionList paints its grid/content before
                // OverlayManager.Postdraw. Draw in a prefix of Postdraw so the
                // grid is already present but the native monitoring panel
                // (another postdraw overlay) is still painted afterwards and
                // naturally covers our boxes where they overlap.
                MethodInfo overlayPostdraw = null;
                Type overlayManagerType = ted.GetType("Siemens.Automation.CommonServices.TextEditor.View.OverlayManager", false);
                if (overlayManagerType != null)
                {
                    overlayPostdraw = overlayManagerType.GetMethod("Postdraw",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                        new Type[] { typeof(Graphics) }, null);
                }

                try { new Harmony(Session.PatchId).UnpatchAll(Session.PatchId); } catch { }
                harmony = new Harmony(Session.PatchId);
                PatchMethod(draw, "OnDrawPrefix", "OnDrawPostfix");
                PatchMethod(forward, null, "OnCaretForwardPostfix");
                PatchMethod(inverse, "OnCaretInversePrefix", null);
                PatchMethod(background, "OnSelectionPrefix", "OnSelectionPostfix");
                if (overlayPostdraw != null)
                {
                    MethodInfo graphPaint = typeof(GraphOverlay).GetMethod("OnOverlayManagerPostdrawPrefix",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    harmony.Patch(overlayPostdraw, prefix: new HarmonyMethod(graphPaint));
                }
                patchesApplied = true;
                Log.Write("PATCHED trigger=" + trigger + " draw=" + draw.Name
                    + " forward=" + forward.Name + " inverse=" + inverse.Name
                    + " graphPaint=" + (overlayPostdraw != null ? "OverlayManager.Postdraw" : "none") + " mode=readonly");
                // SCL no longer owns a custom WinForms tooltip. TIA's own
                // PLITextView tooltip must be free to appear on hover.
                DispatchUi(CleanupLegacyInlineEditors);
                return true;
            }
            catch (Exception ex)
            {
                patchesApplied = false;
                Log.Error("patch-text-editor", ex);
                try { new Harmony(Session.PatchId).UnpatchAll(Session.PatchId); } catch { }
                return false;
            }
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
            pendingGraphView = null;
            // 在任何早退之前探测 GRAPH 视图，确保监控关闭导致无新帧时 postfix 仍能清空该视图的残留框
            try
            {
                VisualContext probe;
                if (VisualContext.TryResolve(__instance, out probe)
                    && GraphOverlay.IsActionListView(probe.View))
                    pendingGraphView = probe.View;
            }
            catch { }
            CaretMapper.RestoreGlyphs();
            ToolbarButton.EnsureAttached();
            if (!Session.Enabled)
            {
                Session.ClearLayouts();
                return;
            }
            if (MonitorHub.IsTiaOffline())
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
                if (!Session.CheckVisible(ctx.View, st))
                {
                    st.Spans = new List<SpanInfo>();
                    st.LastClip = Rectangle.Empty;
                    pending = null;
                    return;
                }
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
                    CaretMapper.ShiftGlyphBuffers(normal, selected, st.Spans, ctx.View);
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
                        CaretMapper.ShiftGlyphBuffers(normal, selected, st.Spans, ctx.View);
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
                    s.SourceRightX = drawX - gap;
                    s.SourceLeftX = s.SourceRightX - Math.Max(0, s.SourceWidth);
                    rowShift[s.RowY] = before + s.Advance;
                    accepted.Add(s);
                }

                if (TraceLogs < 12 && (accepted.Count > 0 || st.BuildFailures > 0))
                {
                    if (TraceLogs < 12) TraceLogs++;
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    sb.Append("SCL_TRACE view=").Append(ctx.View == null ? "null" : ctx.View.GetType().FullName)
                        .Append(" clip=").Append(paintClip)
                        .Append(" built=").Append(built.Count)
                        .Append(" accepted=").Append(accepted.Count)
                        .Append(" failures=").Append(st.BuildFailures)
                        .Append(" anchors=").Append(st.BuildAnchorFailures)
                        .Append(" spans=");
                    for (int i = 0; i < accepted.Count && i < 8; i++)
                    {
                        SpanInfo s = accepted[i];
                        sb.Append("[").Append(s.Text).Append("|").Append(s.Kind)
                            .Append("|").Append(s.Value).Append("|x=").Append(s.EndX)
                            .Append(",y=").Append(s.RowY).Append(",dx=").Append(s.DrawX)
                            .Append(",w=").Append(s.Width).Append("]");
                    }
                    Log.Write(sb.ToString());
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
                if (accepted.Count > 0) CaretMapper.ShiftGlyphBuffers(normal, selected, accepted, ctx.View);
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
            frame.View = st.View;
            frame.Spans.Clear();
            frame.Spans.AddRange(spans);
            frame.Selected.Clear();
            IList rects = NativeReflection.Field(overlay, "m_BackgroundSelectionBuffer") as IList;
            if (rects != null)
                foreach (object item in rects) if (item is Rectangle) frame.Selected.Add((Rectangle)item);
            return frame;
        }

        static bool ContainsGraphSpan(List<SpanInfo> spans)
        {
            if (spans == null) return false;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i] != null && spans[i].IsGraph) return true;
            }
            return false;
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
                object graphView = pendingGraphView;
                pendingGraphView = null;
                if (frame != null) ValuePainter.Paint(grfx, frame);
                else if (graphView != null) GraphOverlay.Publish(graphView, null);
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
