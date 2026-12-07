using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace Typper
{
    internal static class HotkeyUtil
    {
        public static string KeyName(uint vk)
        {
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();

            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2C: return "PrintScreen";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x14: return "CapsLock";
                case 0x90: return "NumLock";
                case 0x91: return "ScrollLock";
                case 0x0C: return "Numpad5";
            }
            return "VK" + vk.ToString("X2");
        }

        public static string Format(uint mods, uint vk)
        {
            var parts = new List<string>();
            if ((mods & Native.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((mods & Native.MOD_ALT) != 0) parts.Add("Alt");
            if ((mods & Native.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((mods & Native.MOD_WIN) != 0) parts.Add("Win");
            parts.Add(KeyName(vk));
            return string.Join("+", parts);
        }

        public static bool IsSafe(uint mods, uint vk)
        {
            bool fkey = vk >= 0x70 && vk <= 0x87;
            return mods != 0 || fkey;
        }

        public static bool TryParse(string text, out uint mods, out uint vk)
        {
            mods = 0;
            vk = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string[] tokens = text.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return false;

            for (int i = 0; i < tokens.Length - 1; i++)
            {
                switch (tokens[i].Trim().ToLowerInvariant())
                {
                    case "ctrl":
                    case "control": mods |= Native.MOD_CONTROL; break;
                    case "alt": mods |= Native.MOD_ALT; break;
                    case "shift": mods |= Native.MOD_SHIFT; break;
                    case "win": mods |= Native.MOD_WIN; break;
                    default: return false;
                }
            }

            uint parsed = KeyFromName(tokens[tokens.Length - 1]);
            if (parsed == 0) return false;
            vk = parsed;
            return true;
        }

        private static uint KeyFromName(string name)
        {
            name = name.Trim();
            if (name.Length == 1)
            {
                char c = char.ToUpperInvariant(name[0]);
                if (c >= 'A' && c <= 'Z') return c;
                if (c >= '0' && c <= '9') return c;
            }

            if (name.Length >= 2 && (name[0] == 'F' || name[0] == 'f') &&
                int.TryParse(name.Substring(1), out int n) && n >= 1 && n <= 24)
            {
                return (uint)(0x6F + n);
            }

            switch (name.ToLowerInvariant())
            {
                case "space": return 0x20;
                case "enter": return 0x0D;
                case "tab": return 0x09;
                case "esc":
                case "escape": return 0x1B;
                case "insert": return 0x2D;
                case "delete": return 0x2E;
                case "home": return 0x24;
                case "end": return 0x23;
                case "pageup":
                case "pgup": return 0x21;
                case "pagedown":
                case "pgdn": return 0x22;
                case "left": return 0x25;
                case "up": return 0x26;
                case "right": return 0x27;
                case "down": return 0x28;
                case "backspace": return 0x08;
                case "printscreen": return 0x2C;
                case "pause": return 0x13;
                case "num5": return 0x0C;
            }
            return 0;
        }
    }

    internal sealed class HotkeyHost
    {
        private const int Id = 0x7A11;
        private const int ShowId = 0x7A12;
        public const uint ShowVk = 0x78;

        private readonly Action _pressed;
        private readonly Action _show;
        private readonly ManualResetEventSlim _ready = new ManualResetEventSlim(false);
        private Thread _thread;
        private uint _mods;
        private uint _vk;
        private bool _ok;
        private string _error;
        private uint _threadId;

        public HotkeyHost(Action pressed, Action show)
        {
            _pressed = pressed;
            _show = show;
        }

        public bool Start(uint mods, uint vk, out string error)
        {
            _mods = mods;
            _vk = vk;
            _thread = new Thread(Loop) { IsBackground = true, Name = "typper-hotkey" };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
            _ready.Wait(3000);
            error = _error;
            return _ok;
        }

        public void Stop()
        {
            if (_threadId != 0)
                Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            if (_thread != null && _thread.IsAlive)
                _thread.Join(800);
        }

        private void Loop()
        {
            _threadId = Native.GetCurrentThreadId();
            _ok = Native.RegisterHotKey(IntPtr.Zero, Id, _mods | Native.MOD_NOREPEAT, _vk);
            if (!_ok)
            {
                int code = Marshal.GetLastWin32Error();
                _error = code != 0
                    ? new Win32Exception(code).Message
                    : "сочетание уже занято другим приложением";
                _ready.Set();
                return;
            }

            if (!Native.RegisterHotKey(IntPtr.Zero, ShowId, Native.MOD_NOREPEAT, ShowVk))
            {
                int code = Marshal.GetLastWin32Error();
                Native.UnregisterHotKey(IntPtr.Zero, Id);
                _ok = false;
                _error = (code != 0 ? new Win32Exception(code).Message : "клавиша занята") + " — F9 нужна для показа консоли";
                _ready.Set();
                return;
            }

            _ready.Set();

            while (Native.GetMessage(out Native.MSG msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message != Native.WM_HOTKEY) continue;

                long id = msg.wParam.ToInt64();
                if (id == Id) _pressed();
                else if (id == ShowId) _show();
            }

            Native.UnregisterHotKey(IntPtr.Zero, ShowId);
            Native.UnregisterHotKey(IntPtr.Zero, Id);
        }
    }
}
