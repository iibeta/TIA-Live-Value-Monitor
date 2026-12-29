#if PERF
using System;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;

namespace TiaStMonitor.V20
{
    // 仅用于性能验收的临时采样器（/define:PERF 编译）。
    // 每 128 帧在日志中输出一次 P50/P95/P99/峰值与线程分配，不参与正式运行包。
    internal static class Perf
    {
        const int Cap = 32;
        static readonly long[] pre = new long[Cap];
        static readonly long[] post = new long[Cap];
        static readonly long[] preAlloc = new long[Cap];
        static readonly long[] postAlloc = new long[Cap];
        static int n;
        public static int Tokens, Rows, Items, Spans;
        public static int ProxyFallback, DisplayRefresh;
        public static int DisplayDebug;
        public static int DetailRebuilds;
        public static long A_Typo, A_Glyph, A_Detail, A_Items, A_Shift, A_Frame;
        public static long A_Resolve, A_Edge;
        public static long A_Match, A_Measure, A_Span, A_Sort;
        public static long A_Type, A_Node, A_Text, A_Valid, A_Out, A_Uid;
        static readonly MethodInfo AllocMethod = typeof(GC).GetMethod(
            "GetAllocatedBytesForCurrentThread", BindingFlags.Static | BindingFlags.Public);
        delegate long AllocGetter();
        static readonly AllocGetter AllocFn = BuildAllocGetter();
        static AllocGetter BuildAllocGetter()
        {
            try
            {
                if (AllocMethod == null) return null;
                DynamicMethod dm = new DynamicMethod("perf_alloc", typeof(long), Type.EmptyTypes, typeof(Perf).Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Call, AllocMethod);
                il.Emit(OpCodes.Ret);
                return (AllocGetter)dm.CreateDelegate(typeof(AllocGetter));
            }
            catch { return null; }
        }
        static double ticksToMs = 1000.0 / Stopwatch.Frequency;

        public static long Now() { return Stopwatch.GetTimestamp(); }

        public static long Alloc()
        {
            if (AllocFn == null) return 0;
            try { return AllocFn(); } catch { return 0; }
        }

        public static void RecordPre(long ticks, long alloc)
        {
            if (n < 0 || n >= Cap) return;
            pre[n] = ticks;
            preAlloc[n] = alloc < 0 ? 0 : alloc;
        }

        public static void RecordPost(long ticks, long alloc)
        {
            if (n < 0 || n >= Cap) return;
            post[n] = ticks;
            postAlloc[n] = alloc < 0 ? 0 : alloc;
            n++;
            if (n >= Cap) Flush();
        }

        static string Stats(long[] values, bool alloc)
        {
            long[] copy = (long[])values.Clone();
            Array.Sort(copy);
            int len = copy.Length;
            double scale = alloc ? 1.0 : ticksToMs;
            string unit = alloc ? "B" : "ms";
            return string.Format("{0:0.###}/{1:0.###}/{2:0.###}/{3:0.###}{4}",
                copy[(int)(len * 0.50)] * scale,
                copy[(int)(len * 0.95)] * scale,
                copy[(int)(len * 0.99)] * scale,
                copy[len - 1] * scale, unit);
        }

        static void Flush()
        {
            try
            {
                Log.Write("PERF n=" + n + " tokens=" + Tokens + " rows=" + Rows + " items=" + Items + " spans=" + Spans
                    + " nf=" + NativeReflection.CompiledCalls + "/" + NativeReflection.FallbackCalls + "/" + NativeReflection.MissCalls
                    + " allocSec typo=" + A_Typo + " glyph=" + A_Glyph + " detail=" + A_Detail + " items=" + A_Items
                    + " resolve=" + A_Resolve + " edge=" + A_Edge + " shift=" + A_Shift + " frame=" + A_Frame
                    + " match=" + A_Match + " measure=" + A_Measure + " span=" + A_Span + " sort=" + A_Sort
                    + " preParts=" + A_Type + "/" + A_Node + "/" + A_Text + "/" + A_Valid + "/" + A_Out + "/" + A_Uid
                    + " proxyFallback=" + ProxyFallback + " displayRefresh=" + DisplayRefresh
                    + " detailRebuilds=" + DetailRebuilds
                    + " edgeFast=" + VisualContext.EdgeFast + "/" + VisualContext.EdgeSlow
                    + " pre=" + Stats(pre, false) + " post=" + Stats(post, false)
                    + " preAlloc=" + Stats(preAlloc, true) + " postAlloc=" + Stats(postAlloc, true));
            }
            catch { }
            n = 0;
            NativeReflection.CompiledCalls = NativeReflection.FallbackCalls = NativeReflection.MissCalls = 0;
            VisualContext.EdgeFast = VisualContext.EdgeSlow = 0;
            ProxyFallback = DisplayRefresh = 0;
            DetailRebuilds = 0;
        }
    }
}
#endif
