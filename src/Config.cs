using System;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace Typper
{
    internal sealed class Config
    {
        public double Wpm = 100;
        public int Errors = 3;
        public string Lang = "en";
        public string Source = "ocr";
        public bool Continuous = true;
        public Rectangle Region = Rectangle.Empty;
        public uint HotkeyMods = 0;
        public uint HotkeyVk = 0x77;

        public static Config Load(string path)
        {
            var cfg = new Config();
            if (!File.Exists(path)) return cfg;

            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string value = line.Substring(eq + 1).Trim();
                try
                {
                    switch (key)
                    {
                        case "wpm":
                            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double w))
                                cfg.Wpm = Math.Clamp(w, 20, 300);
                            break;
                        case "errors":
                            if (int.TryParse(value, out int e))
                                cfg.Errors = Math.Clamp(e, 0, 10);
                            break;
                        case "lang":
                            cfg.Lang = value.Equals("ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";
                            break;
                        case "source":
                            cfg.Source = value.Equals("clipboard", StringComparison.OrdinalIgnoreCase) ? "clipboard" : "ocr";
                            break;
                        case "continuous":
                            cfg.Continuous = value.Equals("1") || value.Equals("on", StringComparison.OrdinalIgnoreCase) ||
                                             value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                                             value.Equals("yes", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "region":
                            cfg.Region = ParseRect(value);
                            break;
                        case "hotkey_mods":
                            if (uint.TryParse(value, out uint m)) cfg.HotkeyMods = m & 0x000F;
                            break;
                        case "hotkey_vk":
                            if (uint.TryParse(value, out uint k) && k > 7 && k < 255) cfg.HotkeyVk = k;
                            break;
                    }
                }
                catch
                {
                }
            }
            return cfg;
        }

        public void Save(string path)
        {
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "# typper",
                    "wpm=" + Wpm.ToString("0.##", CultureInfo.InvariantCulture),
                    "errors=" + Errors,
                    "lang=" + Lang,
                    "source=" + Source,
                    "continuous=" + (Continuous ? "1" : "0"),
                    "region=" + string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", Region.X, Region.Y, Region.Width, Region.Height),
                    "hotkey_mods=" + HotkeyMods,
                    "hotkey_vk=" + HotkeyVk,
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine("  не удалось сохранить конфиг: " + ex.Message);
            }
        }

        private static Rectangle ParseRect(string value)
        {
            string[] parts = value.Split(',');
            if (parts.Length != 4) return Rectangle.Empty;
            if (int.TryParse(parts[0], out int x) &&
                int.TryParse(parts[1], out int y) &&
                int.TryParse(parts[2], out int w) &&
                int.TryParse(parts[3], out int h) && w > 0 && h > 0)
            {
                return new Rectangle(x, y, w, h);
            }
            return Rectangle.Empty;
        }
    }
}
