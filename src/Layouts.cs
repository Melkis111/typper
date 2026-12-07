using System;
using System.Threading;

namespace Typper
{
    internal sealed class LayoutSession : IDisposable
    {
        private const int VkCapital = 0x14;
        private const ushort LangEnUs = 0x0409;
        private const ushort LangRuRu = 0x0419;

        private readonly IntPtr _window;
        private readonly IntPtr _previous;
        private readonly bool _switched;

        public IntPtr Hkl { get; }
        public bool CapsOn { get; }

        private LayoutSession(IntPtr window, IntPtr previous, IntPtr hkl, bool switched, bool capsOn)
        {
            _window = window;
            _previous = previous;
            Hkl = hkl;
            _switched = switched;
            CapsOn = capsOn;
        }

        public static LayoutSession Acquire(string text)
        {
            bool caps = (Native.GetKeyState(VkCapital) & 1) != 0;
            IntPtr window = Native.GetForegroundWindow();
            uint threadId = 0;
            IntPtr current = IntPtr.Zero;
            if (window != IntPtr.Zero)
            {
                threadId = Native.GetWindowThreadProcessId(window, out _);
                current = Native.GetKeyboardLayout(threadId);
            }
            if (current == IntPtr.Zero) current = Native.GetKeyboardLayout(0);
            if (current == IntPtr.Zero || window == IntPtr.Zero)
                return new LayoutSession(IntPtr.Zero, IntPtr.Zero, current, false, caps);

            int missing = MissingCount(text, current);
            if (missing == 0)
            {
                Diag.Log("раскладка " + Hex(current) + " покрывает весь текст");
                return new LayoutSession(IntPtr.Zero, IntPtr.Zero, current, false, caps);
            }

            IntPtr target = FindLayout(DetectLanguage(text));
            if (target == IntPtr.Zero || target == current)
            {
                Diag.Log("раскладка " + Hex(current) + " не покрывает " + missing + " символов, альтернатива не найдена");
                return new LayoutSession(IntPtr.Zero, IntPtr.Zero, current, false, caps);
            }
            if (MissingCount(text, target) >= missing)
            {
                Diag.Log("раскладка " + Hex(current) + " не покрывает " + missing + " символов, " + Hex(target) + " не лучше");
                return new LayoutSession(IntPtr.Zero, IntPtr.Zero, current, false, caps);
            }

            Native.PostMessage(window, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, target);
            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(50);
                IntPtr active = Native.GetKeyboardLayout(threadId);
                if (active == target || (active.ToInt64() & 0xFFFF) == (target.ToInt64() & 0xFFFF))
                {
                    Diag.Log("раскладка " + Hex(current) + " -> " + Hex(target) + " за " + ((i + 1) * 50) + " мс");
                    return new LayoutSession(window, current, target, true, caps);
                }
            }

            Diag.Log("раскладка: переключение " + Hex(current) + " -> " + Hex(target) + " не применилось, часть символов уйдёт юникодом");
            return new LayoutSession(IntPtr.Zero, IntPtr.Zero, current, false, caps);
        }

        public void Dispose()
        {
            if (_switched && _window != IntPtr.Zero && Native.IsWindow(_window))
                Native.PostMessage(_window, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, _previous);
        }

        private static int MissingCount(string text, IntPtr hkl)
        {
            int missing = 0;
            foreach (char c in text)
            {
                if (c <= ' ') continue;
                if (Native.VkKeyScanEx(c, hkl) == -1) missing++;
            }
            return missing;
        }

        private static ushort DetectLanguage(string text)
        {
            int cyrillic = 0;
            int latin = 0;
            foreach (char c in text)
            {
                char lower = char.ToLowerInvariant(c);
                if (lower >= 'а' && lower <= 'я' || lower == 'ё') cyrillic++;
                else if (lower >= 'a' && lower <= 'z') latin++;
            }
            return cyrillic > latin ? LangRuRu : LangEnUs;
        }

        private static string Hex(IntPtr hkl)
        {
            return "0x" + (hkl.ToInt64() & 0xFFFF).ToString("X4");
        }

        private static IntPtr FindLayout(ushort langId)
        {
            int count = Native.GetKeyboardLayoutList(0, null);
            if (count > 0)
            {
                var list = new IntPtr[count];
                int read = Native.GetKeyboardLayoutList(count, list);
                for (int i = 0; i < read && i < list.Length; i++)
                {
                    if ((list[i].ToInt64() & 0xFFFF) == langId) return list[i];
                }
            }

            return Native.LoadKeyboardLayout(langId == LangRuRu ? "00000419" : "00000409", 0);
        }
    }
}
