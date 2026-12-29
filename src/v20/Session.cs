using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace TiaStMonitor.V20
{
    internal sealed class ViewRefComparer : IEqualityComparer<object>
    {
        public new bool Equals(object a, object b) { return object.ReferenceEquals(a, b); }
        public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
    }

    internal static class Session
    {
        public const string PatchId = "tia-st-monitor.editor.v20";
        public const string Version = "editor-v20-port-13-common-toolbar";
        public static volatile bool Enabled;
        public static string StateDir = "";
        static readonly object Gate = new object();
        static readonly Dictionary<object, ViewState> Views = new Dictionary<object, ViewState>(new ViewRefComparer());

        public static ViewState StateForView(object view)
        {
            lock (Gate)
            {
                ViewState st;
                if (!Views.TryGetValue(view, out st))
                {
                    st = new ViewState();
                    Views[view] = st;
                }
                return st;
            }
        }

        public static List<SpanInfo> SpansForView(object view)
        {
            lock (Gate)
            {
                ViewState st;
                return Views.TryGetValue(view, out st) ? st.Spans : null;
            }
        }

        public static bool HasFocusedTextView()
        {
            lock (Gate)
            {
                foreach (object view in Views.Keys)
                {
                    Control c = view as Control;
                    if (c == null || c.IsDisposed) continue;
                    try { if (c.ContainsFocus) return true; }
                    catch { }
                }
            }
            return false;
        }

        public static void ClearLayouts()
        {
            lock (Gate)
            {
                foreach (ViewState st in Views.Values)
                {
                    st.Spans = new List<SpanInfo>();
                    st.LastClip = System.Drawing.Rectangle.Empty;
                }
            }
        }

        public static void Reset()
        {
            lock (Gate)
            {
                foreach (ViewState st in Views.Values)
                {
                    if (st.Font != null) { try { st.Font.Dispose(); } catch { } }
                }
                Views.Clear();
            }
        }
    }
}
