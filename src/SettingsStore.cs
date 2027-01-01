using System;
using System.Globalization;
using Microsoft.Win32;

namespace ZeroDepCursorCompanion
{
    internal enum CompanionMode { Follow = 0, Pinned = 1, Perch = 2 }

    // User settings persisted in HKCU\Software\ZeroDepCursorCompanion.
    // No external config files. Pinned position is stored normalized
    // (0..1 across the work area) so it survives resolution / monitor changes.
    internal sealed class Settings
    {
        public CompanionMode Mode = CompanionMode.Follow;
        public double PinNormX = 0.8;
        public double PinNormY = 0.8;
        public int FpsCap = 0; // 0 = auto, 120, 60

        private const string KeyPath = @"Software\ZeroDepCursorCompanion";

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    if (k == null) return s;
                    object mode = k.GetValue("Mode");
                    if (mode != null)
                    {
                        int m = Convert.ToInt32(mode, CultureInfo.InvariantCulture);
                        if (m >= 0 && m <= 2) s.Mode = (CompanionMode)m;
                    }
                    s.PinNormX = ReadDouble(k, "PinNormX", s.PinNormX);
                    s.PinNormY = ReadDouble(k, "PinNormY", s.PinNormY);
                    object cap = k.GetValue("FpsCap");
                    if (cap != null)
                    {
                        int c = Convert.ToInt32(cap, CultureInfo.InvariantCulture);
                        if (c == 0 || c == 60 || c == 120) s.FpsCap = c;
                    }
                }
            }
            catch { /* corrupt / unavailable registry: fall back to defaults */ }
            s.PinNormX = Clamp01(s.PinNormX);
            s.PinNormY = Clamp01(s.PinNormY);
            return s;
        }

        public void Save()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KeyPath))
                {
                    if (k == null) return;
                    k.SetValue("Mode", (int)Mode, RegistryValueKind.DWord);
                    k.SetValue("PinNormX", PinNormX.ToString("R", CultureInfo.InvariantCulture), RegistryValueKind.String);
                    k.SetValue("PinNormY", PinNormY.ToString("R", CultureInfo.InvariantCulture), RegistryValueKind.String);
                    k.SetValue("FpsCap", FpsCap, RegistryValueKind.DWord);
                }
            }
            catch { /* best effort: never crash the companion over settings */ }
        }

        private static double ReadDouble(RegistryKey k, string name, double fallback)
        {
            object v = k.GetValue(name);
            if (v == null) return fallback;
            double d;
            if (double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                return d;
            return fallback;
        }

        private static double Clamp01(double v)
        {
            if (v < 0) return 0;
            if (v > 1) return 1;
            return v;
        }
    }
}
