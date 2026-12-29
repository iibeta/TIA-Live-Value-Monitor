using System;
using System.Reflection;
using HarmonyLib;

namespace TiaStMonitor.V20
{
    /// <summary>
    /// Watches TIA's online/offline transitions.  The overlay state is kept in
    /// an AppDomain slot, so every loaded SCL/STL assembly sees the same value.
    /// </summary>
    internal static class OfflineGate
    {
        const string PatchedSlot = "TiaStMonitor.V20.OnlineStatePatched";
        const string HarmonyId = "tia-st-monitor.online-state";

        public static void EnsurePatched()
        {
            try
            {
                if (string.Equals(AppDomain.CurrentDomain.GetData(PatchedSlot) as string, "1", StringComparison.Ordinal))
                    return;
                Type stateType = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { stateType = a.GetType("Siemens.Automation.FrameApplication.Services.OnlineState", false); }
                    catch { stateType = null; }
                    if (stateType != null) break;
                }
                if (stateType == null)
                {
                    Log.Write("OFFLINE_GATE missing=OnlineState");
                    return;
                }
                Harmony harmony = new Harmony(HarmonyId);
                MethodInfo postfix = typeof(OfflineGate).GetMethod("StateChangedPostfix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                int patched = 0;
                foreach (string name in new string[] { "GoOnline", "GoOffline", "SetDisconnected" })
                {
                    MethodInfo m = stateType.GetMethod(name,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (m == null) continue;
                    try
                    {
                        harmony.Patch(m, postfix: new HarmonyMethod(postfix));
                        patched++;
                    }
                    catch (Exception ex) { Log.Error("offline-patch", ex); }
                }
                if (patched > 0)
                {
                    AppDomain.CurrentDomain.SetData(PatchedSlot, "1");
                    Log.Write("OFFLINE_GATE patched=" + patched);
                }
            }
            catch (Exception ex) { Log.Error("offline-gate", ex); }
        }

        static void StateChangedPostfix(object __instance)
        {
            try
            {
                bool offline = false;
                if (__instance != null)
                {
                    object off = NativeReflection.Prop(__instance, "IsOffline");
                    if (off is bool) offline = (bool)off;
                    else
                    {
                        object on = NativeReflection.Prop(__instance, "IsOnline");
                        if (on is bool) offline = !(bool)on;
                    }
                }
                MonitorHub.SetTiaOffline(offline);
            }
            catch (Exception ex) { Log.Error("offline-state", ex); }
        }
    }
}
