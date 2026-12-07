using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Typper
{
    internal sealed class TypingStats
    {
        public int Chars;
        public int Mistakes;
        public double Seconds;
        public double Wpm;
        public bool Aborted;
        public string Note;
    }

    internal static class Typer
    {
        private const ushort VkBack = 0x08;
        private const ushort VkShift = 0x10;
        private const ushort VkControl = 0x11;
        private const ushort VkMenu = 0x12;

        private static readonly Dictionary<char, string> LatinNeighbors = BuildLatinNeighbors();
        private static readonly Dictionary<char, string> CyrillicNeighbors = BuildCyrillicNeighbors();

        public static TypingStats Run(string text, double wpm, int mistakes, ManualResetEvent abort)
        {
            Native.timeBeginPeriod(1);
            try
            {
                using (LayoutSession layout = LayoutSession.Acquire(text))
                {
                    return RunCore(text, wpm, mistakes, abort, layout);
                }
            }
            finally
            {
                Native.timeEndPeriod(1);
            }
        }

        private static TypingStats RunCore(string text, double wpm, int mistakes, ManualResetEvent abort, LayoutSession layout)
        {
            var rnd = new Random();
            var clock = Stopwatch.StartNew();
            HashSet<int> mistakePositions = PlanMistakes(text, mistakes, rnd);

            double baseMs = (12000.0 / Math.Clamp(wpm, 20, 400)) * 0.92;
            int typed = 0;
            int doneMistakes = 0;
            bool aborted = false;

            for (int i = 0; i < text.Length; i++)
            {
                if (abort.WaitOne(0))
                {
                    aborted = true;
                    break;
                }

                char c = text[i];
                int hold;
                if (mistakePositions.Contains(i))
                {
                    if (!TypeMistake(c, layout, rnd, abort))
                    {
                        aborted = true;
                        break;
                    }
                    doneMistakes++;
                    hold = 0;
                }
                else
                {
                    if (!TypeChar(c, layout, rnd, abort, out hold))
                    {
                        aborted = true;
                        break;
                    }
                }

                typed++;
                if (i == text.Length - 1) break;

                int delay = NextDelay(c, baseMs, rnd);
                if (abort.WaitOne(Math.Max(5, delay - hold)))
                {
                    aborted = true;
                    break;
                }
            }

            clock.Stop();
            double seconds = Math.Max(clock.Elapsed.TotalSeconds, 0.001);
            return new TypingStats
            {
                Chars = typed,
                Mistakes = doneMistakes,
                Seconds = seconds,
                Wpm = typed / 5.0 / (seconds / 60.0),
                Aborted = aborted,
            };
        }

        private static bool TypeChar(char c, LayoutSession layout, Random rnd, ManualResetEvent abort, out int hold)
        {
            hold = Math.Clamp(26 + (int)(NextGauss(rnd) * 10.0), 8, 65);
            return SendChar(c, layout, hold, abort);
        }

        private static bool SendChar(char c, LayoutSession layout, int hold, ManualResetEvent abort)
        {
            short scanInfo = layout.Hkl == IntPtr.Zero ? (short)-1 : Native.VkKeyScanEx(c, layout.Hkl);
            if (scanInfo == -1)
            {
                SendUnicode(c, false);
                if (abort.WaitOne(hold))
                {
                    SendUnicode(c, true);
                    return false;
                }
                SendUnicode(c, true);
                return true;
            }

            ushort vk = (ushort)(scanInfo & 0xFF);
            int state = (scanInfo >> 8) & 0xFF;
            bool shift = (state & 1) != 0;
            bool ctrl = (state & 2) != 0;
            bool alt = (state & 4) != 0;
            if (vk >= 'A' && vk <= 'Z' && layout.CapsOn) shift = !shift;
            ushort scan = (ushort)(Native.MapVirtualKeyEx(vk, 0, layout.Hkl) & 0xFF);

            if (ctrl) SendVk(VkControl, 0x1D, false);
            if (alt) SendVk(VkMenu, 0x38, false);
            if (shift) SendVk(VkShift, 0x2A, false);
            SendVk(vk, scan, false);

            bool completed = !abort.WaitOne(hold);
            SendVk(vk, scan, true);
            if (shift) SendVk(VkShift, 0x2A, true);
            if (alt) SendVk(VkMenu, 0x38, true);
            if (ctrl) SendVk(VkControl, 0x1D, true);
            return completed;
        }

        private static bool TypeMistake(char correct, LayoutSession layout, Random rnd, ManualResetEvent abort)
        {
            char wrong = WrongChar(correct, rnd);
            if (!TypeChar(wrong, layout, rnd, abort, out _)) return false;
            if (abort.WaitOne(80 + rnd.Next(180))) return false;

            SendVk(VkBack, 0x0E, false);
            if (abort.WaitOne(18))
            {
                SendVk(VkBack, 0x0E, true);
                return false;
            }
            SendVk(VkBack, 0x0E, true);

            if (abort.WaitOne(70 + rnd.Next(140))) return false;
            return TypeChar(correct, layout, rnd, abort, out _);
        }

        private static int NextDelay(char c, double baseMs, Random rnd)
        {
            double multiplier = Math.Exp(NextGauss(rnd) * 0.30);
            multiplier = Math.Clamp(multiplier, 0.35, 3.2);
            double ms = baseMs * multiplier;

            if (c == ' ')
                ms += Math.Clamp(38 + NextGauss(rnd) * 30, 0, 180);

            if (".,;:!?".IndexOf(c) >= 0)
                ms += Math.Clamp(110 + NextGauss(rnd) * 90, 40, 400);

            if (rnd.NextDouble() < 0.012)
                ms += 150 + rnd.Next(450);

            return (int)Math.Clamp(ms, 5, 1500);
        }

        private static double NextGauss(Random rnd)
        {
            double u1 = 1.0 - rnd.NextDouble();
            double u2 = 1.0 - rnd.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        private static HashSet<int> PlanMistakes(string text, int count, Random rnd)
        {
            var result = new HashSet<int>();
            if (count <= 0 || text.Length < 8) return result;

            var candidates = new List<int>();
            for (int i = 3; i < text.Length - 2; i++)
            {
                if (char.IsLetterOrDigit(text[i])) candidates.Add(i);
            }
            if (candidates.Count == 0) return result;

            count = Math.Min(count, Math.Max(1, text.Length / 12));
            int gap = Math.Max(4, text.Length / Math.Max(1, count * 2));

            for (int attempt = 0; attempt < 600 && result.Count < count; attempt++)
            {
                int position = candidates[rnd.Next(candidates.Count)];
                bool fits = true;
                foreach (int existing in result)
                {
                    if (Math.Abs(existing - position) < gap)
                    {
                        fits = false;
                        break;
                    }
                }
                if (fits) result.Add(position);
            }

            for (int attempt = 0; attempt < 300 && result.Count < count; attempt++)
            {
                result.Add(candidates[rnd.Next(candidates.Count)]);
            }
            return result;
        }

        private static char WrongChar(char correct, Random rnd)
        {
            char lower = char.ToLowerInvariant(correct);
            string neighbors = null;

            if (lower >= 'a' && lower <= 'z')
                LatinNeighbors.TryGetValue(lower, out neighbors);
            else if ((lower >= 'а' && lower <= 'я') || lower == 'ё')
                CyrillicNeighbors.TryGetValue(lower, out neighbors);

            if (neighbors != null && neighbors.Length > 0 && rnd.NextDouble() < 0.8)
            {
                char pick = neighbors[rnd.Next(neighbors.Length)];
                if (char.IsUpper(correct)) pick = char.ToUpperInvariant(pick);
                if (pick != correct) return pick;
            }

            if (char.IsDigit(correct))
            {
                char pick = (char)('0' + rnd.Next(10));
                return pick == correct ? (char)('0' + (correct - '0' + 1) % 10) : pick;
            }

            for (int attempt = 0; attempt < 40; attempt++)
            {
                char pick;
                if (lower >= 'a' && lower <= 'z')
                    pick = (char)('a' + rnd.Next(26));
                else if ((lower >= 'а' && lower <= 'я') || lower == 'ё')
                    pick = (char)('а' + rnd.Next(32));
                else
                    pick = (char)('a' + rnd.Next(26));

                if (char.IsUpper(correct)) pick = char.ToUpperInvariant(pick);
                if (pick != correct) return pick;
            }

            return correct == 'x' ? 'z' : 'x';
        }

        private static Dictionary<char, string> BuildLatinNeighbors()
        {
            return new Dictionary<char, string>
            {
                { 'q', "wa" }, { 'w', "qes" }, { 'e', "wrd" }, { 'r', "etf" }, { 't', "ryg" },
                { 'y', "tuh" }, { 'u', "yij" }, { 'i', "uok" }, { 'o', "ipl" }, { 'p', "ol" },
                { 'a', "qsz" }, { 's', "awed" }, { 'd', "sefr" }, { 'f', "drgt" }, { 'g', "fthy" },
                { 'h', "gyju" }, { 'j', "huki" }, { 'k', "jilo" }, { 'l', "kop" },
                { 'z', "asx" }, { 'x', "zsdc" }, { 'c', "xdfv" }, { 'v', "cfgb" }, { 'b', "vghn" },
                { 'n', "bhjm" }, { 'm', "njk" },
            };
        }

        private static Dictionary<char, string> BuildCyrillicNeighbors()
        {
            const string latin = "qwertyuiop[]asdfghjkl;'zxcvbnm,./";
            const string cyrillic = "йцукенгшщзхъфывапролджэячсмитьбю.";
            var map = new Dictionary<char, string>();

            for (int i = 0; i < latin.Length && i < cyrillic.Length; i++)
            {
                if (!char.IsLetter(cyrillic[i])) continue;
                if (!LatinNeighbors.TryGetValue(latin[i], out string neighbors)) continue;

                var sb = new StringBuilder();
                foreach (char n in neighbors)
                {
                    int index = latin.IndexOf(n);
                    if (index >= 0 && char.IsLetter(cyrillic[index])) sb.Append(cyrillic[index]);
                }
                if (sb.Length > 0) map[cyrillic[i]] = sb.ToString();
            }
            return map;
        }

        private static void SendUnicode(char c, bool up)
        {
            Send(new Native.INPUT
            {
                type = Native.INPUT_KEYBOARD,
                u = new Native.INPUTUNION
                {
                    ki = new Native.KEYBDINPUT
                    {
                        wScan = c,
                        dwFlags = Native.KEYEVENTF_UNICODE | (up ? Native.KEYEVENTF_KEYUP : 0),
                    },
                },
            });
        }

        private static void SendVk(ushort vk, ushort scan, bool up)
        {
            Send(new Native.INPUT
            {
                type = Native.INPUT_KEYBOARD,
                u = new Native.INPUTUNION
                {
                    ki = new Native.KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = scan,
                        dwFlags = up ? Native.KEYEVENTF_KEYUP : 0,
                    },
                },
            });
        }

        private static void Send(Native.INPUT input)
        {
            Native.INPUT[] items = { input };
            uint sent = Native.SendInput(1, items, Marshal.SizeOf<Native.INPUT>());
            if (sent != 1)
                throw new InvalidOperationException("Windows отклонила синтетический ввод (если браузер запущен от администратора, запусти typper тоже от администратора)");
        }
    }
}
