using BepInEx.Configuration;

namespace ABM
{
    static class Settings
    {
        public static ConfigEntry<float> Strength, ShoulderReach, NeckLimit, Smooth;
        public static ConfigEntry<bool> Enabled, GlassesFix, SyncElbows;
        public static ConfigEntry<string> SavedCalibration;

        public static void Bind(ConfigFile config)
        {
            Enabled = config.Bind("General", "Enabled", true, "Body tracking (F3 or OPTION 3 on the ITEMS page)");
            GlassesFix = config.Bind("General", "GlassesFix", true, "Keep face cosmetics on the head (key 7)");
            SyncElbows = config.Bind("Network", "SyncElbows", true, "Send arm pose to other ABM users in the room");
            Strength = config.Bind("Tuning", "Strength", 1f, "Body motion strength");
            ShoulderReach = config.Bind("Tuning", "ShoulderReach", 0.15f, "Shoulder reach");
            NeckLimit = config.Bind("Tuning", "NeckLimit", 75f, "Neck limit, degrees");
            Smooth = config.Bind("Tuning", "Smooth", 0.1f, "Smoothing, seconds");
            SavedCalibration = config.Bind("Calibration", "Saved", "", "Saved calibration");
        }
    }
}
