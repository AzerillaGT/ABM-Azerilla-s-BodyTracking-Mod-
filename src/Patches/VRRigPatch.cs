using HarmonyLib;

namespace ABM
{
    [HarmonyPatch(typeof(VRRig), "PostTick")]
    static class VRRigPatch
    {
        static void Postfix(VRRig __instance)
        {
            if (__instance.isOfflineVRRig) BodyTracker.Tick(__instance);
            else ElbowSync.Apply(__instance);
        }
    }
}
