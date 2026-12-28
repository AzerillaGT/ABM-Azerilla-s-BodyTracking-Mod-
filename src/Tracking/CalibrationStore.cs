using System.Globalization;

namespace ABM
{
    static class CalibrationStore
    {
        const int Length = 14;

        public static void Save(float[] values)
        {
            string[] text = new string[values.Length];
            for (int i = 0; i < values.Length; i++) text[i] = values[i].ToString("R", CultureInfo.InvariantCulture);
            Settings.SavedCalibration.Value = string.Join(";", text);
        }

        public static bool TryLoad(out float[] values)
        {
            values = new float[Length];
            string[] parts = Settings.SavedCalibration.Value.Split(';');
            if (parts.Length != Length) return false;
            for (int i = 0; i < Length; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return false;
            return true;
        }

        public static void Clear()
        {
            Settings.SavedCalibration.Value = "";
        }
    }
}
