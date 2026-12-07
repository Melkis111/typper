using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Typper
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Native.SetProcessDPIAware();
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            try { Console.InputEncoding = Encoding.UTF8; } catch { }
            try { Console.Title = "typper"; } catch { }

            Ui.EnableAnsi();
            new App().Run(args);
        }
    }

    internal sealed class App
    {
        private readonly string _configPath = Path.Combine(AppContext.BaseDirectory, "typper.cfg");
        private readonly ManualResetEvent _abort = new ManualResetEvent(false);
        private readonly object _gate = new object();
        private readonly IntPtr _console = Native.GetConsoleWindow();

        private Config _cfg;
        private HotkeyHost _hotkeys;
        private volatile bool _typing;
        private volatile bool _showOnStop;

        private string _typeTestText;
        private double _typeTestDelay = 3.0;
        private bool _arm;
        private bool _ocrTest;
        private string _ocrFile;
        private bool _help;
        private bool _listLanguages;

        public void Run(string[] args)
        {
            _cfg = Config.Load(_configPath);
            if (!ParseArgs(args)) return;

            if (_help) { PrintHelp(); return; }
            if (_listLanguages) { PrintLanguages(); return; }
            if (_ocrFile != null) { RunOcrFile(); return; }
            if (_ocrTest) { RunOcrTest(); return; }
            if (_typeTestText != null) { RunTypeTest(); return; }
            if (_arm) { Arm(); return; }

            Menu();
        }

        private void Menu()
        {
            while (true)
            {
                Ui.Clear();
                Ui.Header(_cfg);
                Ui.Menu();
                Console.WriteLine();
                Console.Write("  выбор: ");

                string input = Console.ReadLine();
                if (input == null) return;

                switch (input.Trim().ToLowerInvariant())
                {
                    case "1": ChangeSpeed(); break;
                    case "2": ChangeErrors(); break;
                    case "3": ChangeLanguage(); break;
                    case "4": CaptureRegion(); break;
                    case "5": RunOcrTest(); break;
                    case "6": ChangeHotkey(); break;
                    case "7": ChangeSource(); break;
                    case "8": ChangeMode(); break;
                    case "": Arm(); break;
                    case "q":
                    case "й": return;
                }
            }
        }

        private void ChangeSpeed()
        {
            Ui.Clear();
            Console.WriteLine();
            Console.WriteLine("  скорость печати, WPM");
            Console.WriteLine("  обычные значения: 40  60  80  100  120  140  160  200");
            Console.WriteLine();
            Console.Write(string.Format("  сейчас {0:0} — новое значение (20–300): ", _cfg.Wpm));

            string input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input)) return;

            if (double.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                value >= 20 && value <= 300)
            {
                _cfg.Wpm = value;
                _cfg.Save(_configPath);
            }
            else
            {
                Ui.Pause("  нужно число от 20 до 300");
            }
        }

        private void ChangeErrors()
        {
            Ui.Clear();
            Console.WriteLine();
            Console.WriteLine("  сколько опечаток допускать за тест");
            Console.WriteLine("  опечатка печатается неверной клавишей, затем стирается Backspace и исправляется");
            Console.WriteLine();
            Console.Write(string.Format("  сейчас {0} — новое значение (0–10, 0 = без опечаток): ", _cfg.Errors));

            string input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input)) return;

            if (int.TryParse(input.Trim(), out int value) && value >= 0 && value <= 10)
            {
                _cfg.Errors = value;
                _cfg.Save(_configPath);
            }
            else
            {
                Ui.Pause("  нужно целое число от 0 до 10");
            }
        }

        private void ChangeLanguage()
        {
            string[] languages = SafeLanguages();
            Ui.Clear();
            Console.WriteLine();
            Console.WriteLine("  язык текста (влияет на OCR)");
            Console.WriteLine();
            Console.WriteLine("  1  English  " + Ui.Dim(TagFor(languages, "en") ?? "OCR-пакет не найден"));
            Console.WriteLine("  2  Русский  " + Ui.Dim(TagFor(languages, "ru") ?? "OCR-пакет не найден"));
            Console.WriteLine();
            Console.Write("  выбор (1/2): ");

            string input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input)) return;

            string lang = input.Trim() == "2" ? "ru" : input.Trim() == "1" ? "en" : null;
            if (lang == null) return;

            if (TagFor(languages, lang) == null)
            {
                Ui.Pause("  для этого языка не установлен пакет распознавания Windows");
                return;
            }

            _cfg.Lang = lang;
            _cfg.Save(_configPath);
        }

        private void ChangeSource()
        {
            Ui.Clear();
            Console.WriteLine();
            Console.WriteLine("  источник текста");
            Console.WriteLine();
            Console.WriteLine("  1  OCR области экрана — распознаёт текст с сайта");
            Console.WriteLine("  2  буфер обмена       — вставляет заранее скопированный текст");
            Console.WriteLine();
            Console.Write("  выбор (1/2): ");

            string input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input)) return;

            if (input.Trim() == "1") _cfg.Source = "ocr";
            else if (input.Trim() == "2") _cfg.Source = "clipboard";
            else return;

            _cfg.Save(_configPath);
        }

        private void ChangeMode()
        {
            Ui.Clear();
            Console.WriteLine();
            Console.WriteLine("  режим ввода");
            Console.WriteLine();
            Console.WriteLine("  1  непрерывный — перечитывает область и печатает новые слова,");
            Console.WriteLine("     пока не нажмёшь бинд ещё раз (для тестов «на время»)");
            Console.WriteLine("  2  один проход — распознал один раз, напечатал, остановился");
            Console.WriteLine();
            Console.Write(string.Format("  сейчас {0} — выбор (1/2): ", _cfg.Continuous ? "непрерывный" : "один проход"));

            string input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input)) return;

            if (input.Trim() == "1") _cfg.Continuous = true;
            else if (input.Trim() == "2") _cfg.Continuous = false;
            else return;

            _cfg.Save(_configPath);
        }

        private void ChangeHotkey()
        {
            Ui.Clear();
            Console.WriteLine();
            Console.WriteLine("  бинд запуска (глобальная горячая клавиша)");
            Console.WriteLine("  примеры: F8 · Ctrl+Alt+T · Ctrl+Shift+F9");
            Console.WriteLine();
            Console.WriteLine("  нажми сочетание" + Ui.Dim("   Esc — оставить текущее"));
            Console.WriteLine();

            ConsoleKeyInfo key;
            try
            {
                key = Console.ReadKey(true);
            }
            catch
            {
                return;
            }

            if (key.Key == ConsoleKey.Escape) return;

            uint vk = (uint)key.Key;
            uint mods = 0;
            if ((key.Modifiers & ConsoleModifiers.Control) != 0) mods |= Native.MOD_CONTROL;
            if ((key.Modifiers & ConsoleModifiers.Alt) != 0) mods |= Native.MOD_ALT;
            if ((key.Modifiers & ConsoleModifiers.Shift) != 0) mods |= Native.MOD_SHIFT;

            if (vk < 8 || vk > 254)
            {
                Ui.Pause("  эта клавиша не подходит");
                return;
            }
            if (mods == 0 && vk == HotkeyHost.ShowVk)
            {
                Ui.Pause("  F9 занята — она показывает консоль после остановки, выбери другое сочетание");
                return;
            }
            if (!HotkeyUtil.IsSafe(mods, vk))
            {
                Ui.Pause("  одиночная клавиша перехватит её во всех программах — добавь Ctrl/Alt/Shift или выбери F-клавишу");
                return;
            }
            if (!TestRegister(mods, vk))
            {
                Ui.Pause("  это сочетание уже занято другим приложением");
                return;
            }

            _cfg.HotkeyMods = mods;
            _cfg.HotkeyVk = vk;
            _cfg.Save(_configPath);

            Console.WriteLine();
            Console.WriteLine("  бинд: " + Ui.Cyan(HotkeyUtil.Format(mods, vk)));
            Thread.Sleep(700);
        }

        private bool CaptureRegion()
        {
            Rectangle? picked = null;
            string error = null;

            try
            {
                Native.ShowWindow(_console, Native.SW_HIDE);
                Thread.Sleep(250);

                using var picker = new RegionPicker();
                if (picker.ShowDialog() == DialogResult.OK)
                    picked = picker.SelectedRegion;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            finally
            {
                ShowConsole();
            }

            if (error != null)
            {
                Ui.Error("не удалось выделить область: " + error);
                Ui.Pause();
                return false;
            }

            if (!picked.HasValue || picked.Value.Width < 12)
                return false;

            _cfg.Region = picked.Value;
            _cfg.Save(_configPath);

            Ui.Clear();
            Ui.Header(_cfg);
            Console.WriteLine("  " + Ui.Green("область сохранена") + " — проверь распознавание пунктом 5");
            Ui.Pause();
            return true;
        }

        private void RunOcrTest()
        {
            if (_cfg.Source == "clipboard")
            {
                Ui.Pause("  источник текста — буфер обмена, OCR не используется");
                return;
            }
            if (_cfg.Region.Width < 12)
            {
                Ui.Pause("  сначала выдели область с текстом (пункт 4)");
                return;
            }

            OcrOutcome outcome = null;
            string error = null;

            try
            {
                Native.ShowWindow(_console, Native.SW_HIDE);
                Thread.Sleep(300);
                outcome = CaptureOnce();
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            finally
            {
                ShowConsole();
            }

            Ui.Clear();
            Ui.Header(_cfg);

            if (error != null)
            {
                Ui.Error("OCR: " + error);
                Ui.Pause();
                return;
            }

            if (string.IsNullOrWhiteSpace(outcome.Clean))
            {
                Ui.Error("текст не распознан");
                if (!string.IsNullOrWhiteSpace(outcome.Raw))
                {
                    Console.WriteLine();
                    Ui.Wrapped(outcome.Raw, 2, Ui.BodyWidth());
                }
                Ui.Pause("  проверь область и контраст текста");
                return;
            }

            Console.WriteLine("  " + Ui.Green("распознано") +
                              string.Format("   {0} строк · {1} символов", outcome.Lines, outcome.Clean.Length));
            Console.WriteLine();
            string preview = outcome.Clean.Length > 700 ? outcome.Clean.Substring(0, 700) + " …" : outcome.Clean;
            Ui.Wrapped(preview, 2, Ui.BodyWidth());
            Ui.Pause();
        }

        private void Arm()
        {
            if (_cfg.Source == "ocr" && _cfg.Region.Width < 12)
            {
                if (!CaptureRegion()) return;
            }

            _hotkeys = new HotkeyHost(OnHotkey, OnShowHotkey);
            if (!_hotkeys.Start(_cfg.HotkeyMods, _cfg.HotkeyVk, out string error))
            {
                _hotkeys = null;
                Diag.Log("arm: бинд не назначен — " + error);
                Ui.Pause("  не удалось назначить бинд: " + error + " — выбери другое сочетание (пункт 6)");
                return;
            }

            Ui.Clear();
            Ui.Header(_cfg);

            string bind = HotkeyUtil.Format(_cfg.HotkeyMods, _cfg.HotkeyVk);
            Diag.Log("arm: жду " + bind + ", источник " + _cfg.Source + ", область " + _cfg.Region);
            Console.WriteLine("  " + Ui.Green("готов") + "   открой тест, поставь курсор в поле ввода и нажми " + Ui.Cyan(bind));
            if (_cfg.Source == "ocr" && _cfg.Continuous)
                Console.WriteLine("  " + Ui.Dim("режим: сам дописывает новые слова, пока не нажмёшь " + bind + " ещё раз"));
            Console.WriteLine("  " + Ui.Dim(bind + " во время ввода — стоп, консоль остаётся скрытой") +
                              "      " + Ui.Dim("F9 — показать консоль") + "      " + Ui.Dim("q — выход"));
            Console.WriteLine();

            try
            {
                while (true)
                {
                    string line = Console.ReadLine();
                    if (line == null)
                    {
                        Thread.Sleep(250);
                        continue;
                    }

                    string cmd = line.Trim().ToLowerInvariant();
                    if (cmd == "q" || cmd == "й") break;
                }
            }
            finally
            {
                _hotkeys?.Stop();
                _hotkeys = null;
            }
        }

        private void OnHotkey()
        {
            lock (_gate)
            {
                if (_typing)
                {
                    Diag.Log("hotkey: стоп, консоль скрыта до F9");
                    _showOnStop = false;
                    _abort.Set();
                    return;
                }
                _typing = true;
                _showOnStop = false;
                _abort.Reset();
            }

            Diag.Log("hotkey: старт, окно " + Native.GetForegroundProcessName());

            Native.ShowWindow(_console, Native.SW_HIDE);
            Native.FlushConsoleInputBuffer(Native.GetStdHandle(Native.STD_INPUT_HANDLE));

            var worker = new Thread(TypingWorker) { IsBackground = true, Name = "typper-typing" };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private void OnShowHotkey()
        {
            bool typing;
            lock (_gate)
            {
                typing = _typing;
                if (typing)
                {
                    Diag.Log("f9: стоп и показать консоль");
                    _showOnStop = true;
                    _abort.Set();
                }
            }

            if (!typing)
            {
                Diag.Log("f9: показать консоль");
                ShowConsole();
            }
        }

        private void TypingWorker()
        {
            string error = null;
            TypingStats stats = null;

            try
            {
                Thread.Sleep(400);
                if (_abort.WaitOne(0)) return;

                if (_cfg.Source == "clipboard" || !_cfg.Continuous)
                    stats = RunSingleShot();
                else
                    stats = RunContinuous();
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Diag.Log("ошибка: " + error);
            }
            finally
            {
                bool show;
                lock (_gate)
                {
                    _typing = false;
                    show = _showOnStop;
                    _showOnStop = false;
                }

                if (show) ShowConsole();

                if (error != null)
                {
                    Console.WriteLine();
                    Ui.Error(error);
                }
                else if (stats != null)
                {
                    Diag.Log(string.Format("готово: {0} символов, {1} опечаток, {2:0} WPM за {3:0.0} с", stats.Chars, stats.Mistakes, stats.Wpm, stats.Seconds));
                    PrintStats(stats);
                }
            }
        }

        private TypingStats RunSingleShot()
        {
            string text;
            if (_cfg.Source == "clipboard")
            {
                text = ReadClipboard();
                Diag.Log("буфер обмена: " + text.Length + " символов");
            }
            else
            {
                OcrOutcome outcome = CaptureOnce();
                Diag.Log("ocr: " + outcome.Lines + " строк, " + outcome.Clean.Length + " символов, область " + _cfg.Region);
                text = outcome.Clean;
            }

            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidOperationException("текст на экране не распознан");
            if (text.Length < 2)
                throw new InvalidOperationException("слишком короткий текст");

            Thread.Sleep(250);
            return Typer.Run(text, _cfg.Wpm, _cfg.Errors, _abort);
        }

        private TypingStats RunContinuous()
        {
            var total = new TypingStats();
            var history = new List<string>();
            var window = new List<string>();

            string target = Native.GetForegroundProcessName();
            Diag.Log("режим: непрерывный, окно " + target);

            int chunks = 0;
            int changed = 0;
            int misses = 0;

            while (!_abort.WaitOne(0))
            {
                if (chunks > 0)
                {
                    string now = Native.GetForegroundProcessName();
                    if (target.Length > 0 && now.Length > 0 && !string.Equals(now, target, StringComparison.OrdinalIgnoreCase))
                    {
                        if (++misses >= 3)
                            throw new InvalidOperationException("активное окно сменилось на " + now + " — ввод остановлен");
                    }
                    else
                    {
                        misses = 0;
                    }
                }

                OcrOutcome outcome = CaptureOnce();
                List<string> words = Continuation.SplitWords(outcome.Clean);
                Diag.Log(string.Format("ocr: {0} строк, {1} символов, {2} слов", outcome.Lines, outcome.Clean.Length, words.Count));

                if (words.Count == 0)
                {
                    if (chunks == 0)
                        throw new InvalidOperationException("текст на экране не распознан");
                    if (_abort.WaitOne(700)) break;
                    continue;
                }

                if (chunks > 0 && window.Count >= 8 && Continuation.Overlap(window, words) == 0)
                {
                    if (++changed >= 2)
                    {
                        total.Note = "текст на экране сменился — похоже, тест закончился";
                        total.Aborted = true;
                        break;
                    }
                    if (_abort.WaitOne(500)) break;
                    continue;
                }
                changed = 0;

                int start = chunks == 0 ? 0 : Continuation.ResumeIndex(history, words);
                if (start >= words.Count)
                {
                    window = words;
                    if (_abort.WaitOne(400)) break;
                    continue;
                }

                int take = Math.Min(words.Count - start, ChunkSize(words.Count));
                string batch = Continuation.JoinBatch(words, start, take);

                TypingStats stats = Typer.Run(batch, _cfg.Wpm, chunks == 0 ? _cfg.Errors : 0, _abort);

                total.Chars += stats.Chars;
                total.Mistakes += stats.Mistakes;
                total.Seconds += stats.Seconds;
                for (int i = 0; i < take; i++) history.Add(words[start + i]);
                if (history.Count > 400) history.RemoveRange(0, history.Count - 400);
                chunks++;
                window = words;

                Diag.Log(string.Format("партия {0}: слов {1}, начало {2}, символов {3}", chunks, take, start, stats.Chars));

                if (stats.Aborted)
                {
                    total.Aborted = true;
                    break;
                }

                if (_abort.WaitOne(250)) break;
            }

            total.Wpm = total.Chars / 5.0 / (Math.Max(total.Seconds, 0.001) / 60.0);
            return total;
        }

        private int ChunkSize(int windowWords)
        {
            int words = (int)Math.Round(Math.Clamp(_cfg.Wpm, 20, 300) * 9.0 / 60.0);
            words = Math.Clamp(words, 4, 40);
            int cap = Math.Max(4, windowWords * 2 / 5);
            return Math.Min(words, cap);
        }

        private void RunTypeTest()
        {
            double delay = Math.Clamp(_typeTestDelay, 0.5, 60);
            Console.WriteLine();
            Console.WriteLine("  ввод начнётся через " + delay.ToString("0.#", CultureInfo.InvariantCulture) + " с — переключись в окно-приёмник");

            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < delay)
                Thread.Sleep(100);

            TypingStats stats = null;
            try
            {
                Native.ShowWindow(_console, Native.SW_HIDE);
                Thread.Sleep(150);
                stats = Typer.Run(_typeTestText, _cfg.Wpm, _cfg.Errors, new ManualResetEvent(false));
            }
            catch (Exception ex)
            {
                Ui.Error(ex.Message);
            }
            finally
            {
                ShowConsole();
            }

            if (stats != null) PrintStats(stats);
        }

        private void RunOcrFile()
        {
            if (!File.Exists(_ocrFile))
            {
                Ui.Error("файл не найден: " + _ocrFile);
                return;
            }

            try
            {
                OcrOutcome outcome = RunOnMta(() => ScreenOcr.FromFile(_ocrFile, _cfg.Lang));
                Console.WriteLine("  язык: " + _cfg.Lang);
                Console.WriteLine(string.Format("  строк: {0} · символов: {1}", outcome.Lines, outcome.Clean.Length));
                Console.WriteLine();
                Console.WriteLine(outcome.Clean);
            }
            catch (Exception ex)
            {
                Ui.Error(ex.Message);
            }
        }

        private OcrOutcome CaptureOnce()
        {
            return RunOnMta(() => ScreenOcr.Capture(_cfg.Region, _cfg.Lang));
        }

        private static T RunOnMta<T>(Func<T> action)
        {
            T result = default;
            Exception error = null;

            var thread = new Thread(() =>
            {
                try { result = action(); }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.MTA);
            thread.IsBackground = true;
            thread.Start();
            thread.Join();

            if (error != null)
                throw new InvalidOperationException(error.Message, error);
            return result;
        }

        private static string ReadClipboard()
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string text = Clipboard.GetText().Trim();
                        if (text.Length > 0) return text;
                    }
                    else if (attempt == 5)
                    {
                        throw new InvalidOperationException("в буфере обмена нет текста");
                    }
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    if (attempt == 5)
                        throw new InvalidOperationException("буфер обмена занят другим приложением");
                }
                Thread.Sleep(120);
            }
            throw new InvalidOperationException("в буфере обмена нет текста");
        }

        private static void PrintStats(TypingStats stats)
        {
            Console.WriteLine();
            if (!string.IsNullOrEmpty(stats.Note))
                Console.WriteLine("  " + Ui.Dim(stats.Note));
            if (stats.Aborted)
                Console.WriteLine("  " + Ui.Yellow("остановлено") +
                                  string.Format(" · {0} зн. за {1:0.0} с", stats.Chars, stats.Seconds));
            else
                Console.WriteLine("  " + Ui.Green("готово") +
                                  string.Format(" · {0} зн. за {1:0.0} с", stats.Chars, stats.Seconds));

            string mistakes = stats.Mistakes == 0 ? "" : " · опечаток " + stats.Mistakes;
            Console.WriteLine(string.Format("  {0:0} WPM{1}", stats.Wpm, mistakes));
        }

        private void ShowConsole()
        {
            Native.ShowWindow(_console, Native.SW_SHOW);
            Native.ShowWindow(_console, Native.SW_RESTORE);
            Native.FlushConsoleInputBuffer(Native.GetStdHandle(Native.STD_INPUT_HANDLE));
            Native.ForceForeground(_console);
        }

        private static bool TestRegister(uint mods, uint vk)
        {
            const int testId = 0x5A5A;
            bool ok = Native.RegisterHotKey(IntPtr.Zero, testId, mods | Native.MOD_NOREPEAT, vk);
            if (ok) Native.UnregisterHotKey(IntPtr.Zero, testId);
            return ok;
        }

        private static string[] SafeLanguages()
        {
            try
            {
                return ScreenOcr.Languages();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private static string TagFor(string[] languages, string prefix)
        {
            return languages.FirstOrDefault(l =>
                l.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase));
        }

        private bool ParseArgs(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].ToLowerInvariant();
                switch (arg)
                {
                    case "--wpm":
                        if (!TakeValue(args, ref i, out string wpmText) ||
                            !double.TryParse(wpmText.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double wpm) ||
                            wpm < 20 || wpm > 300)
                            return ArgError("--wpm требует число 20–300");
                        _cfg.Wpm = wpm;
                        break;

                    case "--errors":
                        if (!TakeValue(args, ref i, out string errorsText) ||
                            !int.TryParse(errorsText, out int errors) || errors < 0 || errors > 10)
                            return ArgError("--errors требует число 0–10");
                        _cfg.Errors = errors;
                        break;

                    case "--lang":
                        if (!TakeValue(args, ref i, out string lang)) return ArgError("--lang: en или ru");
                        lang = lang.ToLowerInvariant();
                        if (lang != "en" && lang != "ru") return ArgError("--lang: en или ru");
                        _cfg.Lang = lang;
                        break;

                    case "--source":
                        if (!TakeValue(args, ref i, out string source)) return ArgError("--source: ocr или clipboard");
                        source = source.ToLowerInvariant();
                        if (source != "ocr" && source != "clipboard") return ArgError("--source: ocr или clipboard");
                        _cfg.Source = source;
                        break;

                    case "--continuous":
                        if (!TakeValue(args, ref i, out string continuous)) return ArgError("--continuous: on или off");
                        continuous = continuous.ToLowerInvariant();
                        if (continuous == "on" || continuous == "1" || continuous == "true") _cfg.Continuous = true;
                        else if (continuous == "off" || continuous == "0" || continuous == "false") _cfg.Continuous = false;
                        else return ArgError("--continuous: on или off");
                        break;

                    case "--region":
                        if (!TakeValue(args, ref i, out string region) || !TryParseRegion(region, out Rectangle rect))
                            return ArgError("--region: x,y,w,h");
                        _cfg.Region = rect;
                        break;

                    case "--hotkey":
                        if (!TakeValue(args, ref i, out string hotkey) ||
                            !HotkeyUtil.TryParse(hotkey, out uint mods, out uint vk))
                            return ArgError("--hotkey: например F8 или Ctrl+Alt+T");
                        if (mods == 0 && vk == HotkeyHost.ShowVk)
                            return ArgError("--hotkey: F9 занята показом консоли");
                        _cfg.HotkeyMods = mods;
                        _cfg.HotkeyVk = vk;
                        break;

                    case "--arm":
                        _arm = true;
                        break;

                    case "--ocr-test":
                        _ocrTest = true;
                        break;

                    case "--ocr-file":
                        if (!TakeValue(args, ref i, out string file)) return ArgError("--ocr-file требует путь к картинке");
                        _ocrFile = file;
                        break;

                    case "--type-test":
                        if (!TakeValue(args, ref i, out string text)) return ArgError("--type-test требует текст");
                        _typeTestText = text;
                        break;

                    case "--delay":
                        if (!TakeValue(args, ref i, out string delayText) ||
                            !double.TryParse(delayText.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _typeTestDelay))
                            return ArgError("--delay требует число секунд");
                        break;

                    case "--list-langs":
                        _listLanguages = true;
                        break;

                    case "--help":
                    case "-h":
                    case "/?":
                        _help = true;
                        break;

                    default:
                        return ArgError("неизвестный аргумент: " + args[i]);
                }
            }
            return true;
        }

        private static bool TakeValue(string[] args, ref int index, out string value)
        {
            if (index + 1 >= args.Length)
            {
                value = null;
                return false;
            }
            value = args[++index];
            return true;
        }

        private bool ArgError(string message)
        {
            Ui.Error(message);
            Console.WriteLine();
            PrintHelp();
            return false;
        }

        private static bool TryParseRegion(string text, out Rectangle region)
        {
            region = Rectangle.Empty;
            string[] parts = text.Split(',');
            if (parts.Length != 4) return false;
            if (!int.TryParse(parts[0], out int x) ||
                !int.TryParse(parts[1], out int y) ||
                !int.TryParse(parts[2], out int width) ||
                !int.TryParse(parts[3], out int height))
                return false;
            if (width < 4 || height < 4) return false;
            region = new Rectangle(x, y, width, height);
            return true;
        }

        private void PrintLanguages()
        {
            try
            {
                foreach (string tag in ScreenOcr.Languages())
                    Console.WriteLine(tag);
            }
            catch (Exception ex)
            {
                Ui.Error(ex.Message);
            }
        }

        private static void PrintHelp()
        {
            Console.WriteLine();
            Console.WriteLine("  typper — автоматический ввод для сайтов проверки скорости печати");
            Console.WriteLine();
            Console.WriteLine("  без аргументов открывается меню: скорость, опечатки, язык, область, бинд");
            Console.WriteLine();
            Console.WriteLine("  аргументы:");
            Console.WriteLine("    --wpm <20-300>        скорость ввода");
            Console.WriteLine("    --errors <0-10>       опечаток за тест");
            Console.WriteLine("    --lang <en|ru>        язык распознавания");
            Console.WriteLine("    --source <ocr|clipboard>");
            Console.WriteLine("    --continuous <on|off>  непрерывно, до повторного бинда (по умолчанию on)");
            Console.WriteLine("    --region x,y,w,h      область OCR");
            Console.WriteLine("    --hotkey <сочетание>  например F8 или Ctrl+Alt+T");
            Console.WriteLine("    --arm                 сразу ждать бинд");
            Console.WriteLine("    --ocr-test            распознать текущую область и выйти");
            Console.WriteLine("    --ocr-file <png>      распознать картинку");
            Console.WriteLine("    --type-test \"текст\"   напечатать в активное окно (проверка)");
            Console.WriteLine("    --delay <сек>         задержка перед --type-test");
            Console.WriteLine("    --list-langs          показать языки OCR");
            Console.WriteLine("    --help                эта справка");
        }
    }
}
