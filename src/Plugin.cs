using BepInEx;
using HarmonyLib;

namespace ABM
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.azerilla.abm";
        public const string Name = "Azerilla's BodyTracking Mod (ABM)";
        public const string Version = "1.3.0";

        void Awake()
        {
            Settings.Bind(Config);
            new Harmony(Guid).PatchAll();
        }
    }
}
