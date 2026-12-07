using System;
using System.Text;

namespace Typper
{
    internal static class Ui
    {
        private const string Esc = "\u001b[";
        private const string Reset = "\u001b[0m";

        public static string Dim(string s) => Esc + "2m" + s + Reset;
        public static string Cyan(string s) => Esc + "36m" + s + Reset;
        public static string Yellow(string s) => Esc + "33m" + s + Reset;
        public static string Red(string s) => Esc + "31m" + s + Reset;
        public static string Green(string s) => Esc + "32m" + s + Reset;

        public static void EnableAnsi()
        {
            try
            {
                IntPtr handle = Native.GetStdHandle(Native.STD_OUTPUT_HANDLE);
                if (Native.GetConsoleMode(handle, out uint mode))
                    Native.SetConsoleMode(handle, mode | Native.ENABLE_VIRTUAL_TERMINAL_PROCESSING);
            }
            catch
            {
            }
        }

        public static void Clear()
        {
            try
            {
                Console.Clear();
            }
            catch
            {
            }
        }

        public static void Header(Config cfg)
        {
            Console.WriteLine();
            Console.WriteLine("  " + Cyan("typper") + Dim("   авто-ввод для тестов скорости печати"));
            Console.WriteLine();
            Row("скорость", string.Format("{0:0} WPM", cfg.Wpm));
            Row("опечатки", cfg.Errors == 0 ? "выкл" : cfg.Errors.ToString());
            Row("язык", cfg.Lang == "ru" ? "Русский" : "English");
            Row("источник", cfg.Source == "clipboard" ? "буфер обмена" : "OCR области экрана");
            Row("режим", cfg.Source == "clipboard"
                ? "один проход"
                : cfg.Continuous ? "непрерывный — до повторного бинда" : "один проход");
            Row("область", cfg.Region.Width > 0
                ? string.Format("{0},{1}  {2}x{3}", cfg.Region.X, cfg.Region.Y, cfg.Region.Width, cfg.Region.Height)
                : "не задана");
            Row("бинд", HotkeyUtil.Format(cfg.HotkeyMods, cfg.HotkeyVk));
            Row("показ консоли", "F9");
            Console.WriteLine();
        }

        private static void Row(string label, string value)
        {
            Console.WriteLine("  " + Dim(label.PadRight(12)) + "  " + value);
        }

        public static void Menu()
        {
            Console.WriteLine("  1  скорость");
            Console.WriteLine("  2  опечатки");
            Console.WriteLine("  3  язык");
            Console.WriteLine("  4  область OCR");
            Console.WriteLine("  5  проверить OCR");
            Console.WriteLine("  6  бинд");
            Console.WriteLine("  7  источник текста");
            Console.WriteLine("  8  режим ввода");
            Console.WriteLine();
            Console.WriteLine("  Enter  ждать бинд      " + Dim("q  выход"));
        }

        public static void Pause(string message = null)
        {
            if (message != null) Console.WriteLine(message);
            Console.WriteLine(Dim("  Enter — назад"));
            Console.ReadLine();
        }

        public static void Error(string message)
        {
            Console.WriteLine("  " + Red(message));
        }

        public static void Wrapped(string text, int indent, int width)
        {
            string pad = new string(' ', indent);
            if (width < 20) width = 20;
            var sb = new StringBuilder();
            int lineLength = 0;
            foreach (string word in text.Split(' '))
            {
                if (lineLength > 0 && lineLength + 1 + word.Length > width)
                {
                    sb.Append('\n').Append(pad);
                    lineLength = 0;
                }
                if (lineLength > 0)
                {
                    sb.Append(' ');
                    lineLength++;
                }
                sb.Append(word);
                lineLength += word.Length;
            }
            Console.WriteLine(pad + sb);
        }

        public static int BodyWidth()
        {
            try
            {
                return Math.Max(40, Console.WindowWidth - 6);
            }
            catch
            {
                return 100;
            }
        }
    }
}
