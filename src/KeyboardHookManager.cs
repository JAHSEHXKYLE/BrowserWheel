using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BrowserWheel
{
    public sealed class KeyboardHookManager : IDisposable
    {
        private readonly ISynchronizeInvoke _syncTarget;
        private readonly NativeMethods.LowLevelKeyboardProc _hookCallback;
        private IntPtr _hookHandle;
        private bool _disposed;

        // Lightweight volatile state touched inside WH_KEYBOARD_LL (must stay ultra-fast)
        private volatile bool _altDown;
        private volatile bool _wheelActive;
        private volatile bool _swallowNextBacktickUp;
        private volatile bool _isHoveringSelection;

        public event EventHandler HotkeyPressed;
        public event EventHandler HotkeyReleasedConfirm;
        public event EventHandler HotkeyCancelled;

        public bool IsWheelActive
        {
            get { return _wheelActive; }
        }

        public bool IsHoveringSelection
        {
            get { return _isHoveringSelection; }
            set { _isHoveringSelection = value; }
        }

        public KeyboardHookManager(ISynchronizeInvoke syncTarget)
        {
            _syncTarget = syncTarget;
            _hookCallback = new NativeMethods.LowLevelKeyboardProc(HookProc);
            _hookHandle = IntPtr.Zero;
        }

        public bool Install()
        {
            if (_hookHandle != IntPtr.Zero)
            {
                return true;
            }

            IntPtr moduleHandle = IntPtr.Zero;
            try
            {
                using (Process curProc = Process.GetCurrentProcess())
                using (ProcessModule curMod = curProc.MainModule)
                {
                    if (curMod != null)
                    {
                        moduleHandle = NativeMethods.GetModuleHandle(curMod.ModuleName);
                    }
                }
            }
            catch
            {
            }

            _hookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _hookCallback, moduleHandle, 0);
            if (_hookHandle == IntPtr.Zero)
            {
                // Retry with IntPtr.Zero module handle (supported on Windows Vista+)
                _hookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _hookCallback, IntPtr.Zero, 0);
            }
            return _hookHandle != IntPtr.Zero;
        }

        public void ForceResetState()
        {
            _wheelActive = false;
            _isHoveringSelection = false;
            _altDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_MENU);
        }

        public static bool IsBacktickPhysicalKey(uint vkCode, uint scanCode, uint flags)
        {
            bool isExtended = (flags & NativeMethods.LLKHF_EXTENDED) != 0;
            // Hardware scan code 0x29 is ALWAYS the physical ` ~ · key below Esc,
            // completely independent of Chinese/English IME (even if vkCode is VK_PROCESSKEY 0xE5).
            if (scanCode == NativeMethods.SCAN_BACKTICK && !isExtended)
            {
                return true;
            }
            return vkCode == NativeMethods.VK_OEM_3;
        }

        public static bool IsAltVirtualKey(uint vkCode)
        {
            return vkCode == NativeMethods.VK_LMENU ||
                   vkCode == NativeMethods.VK_RMENU ||
                   vkCode == NativeMethods.VK_MENU;
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && lParam != IntPtr.Zero)
            {
                NativeMethods.KBDLLHOOKSTRUCT kb = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));

                // Ignore our own injected Alt mask key events
                if ((kb.flags & NativeMethods.LLKHF_INJECTED) != 0)
                {
                    return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }

                int msg = wParam.ToInt32();
                bool isKeyDown = (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN);
                bool isKeyUp = (msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP);
                bool isAlt = IsAltVirtualKey(kb.vkCode);
                bool isBacktick = IsBacktickPhysicalKey(kb.vkCode, kb.scanCode, kb.flags);
                bool isEsc = (kb.vkCode == NativeMethods.VK_ESCAPE);

                if (isAlt)
                {
                    if (isKeyDown)
                    {
                        _altDown = true;
                    }
                    else if (isKeyUp)
                    {
                        _altDown = false;
                        if (_wheelActive)
                        {
                            _wheelActive = false;
                            DispatchEvent(HotkeyReleasedConfirm);
                        }
                    }
                }
                else if (isBacktick)
                {
                    if (isKeyDown)
                    {
                        if (_wheelActive)
                        {
                            // Swallow auto-repeat while holding Alt + `
                            return (IntPtr)1;
                        }

                        bool altCurrentlyHeld = _altDown || ((kb.flags & NativeMethods.LLKHF_ALTDOWN) != 0);
                        bool ctrlHeld = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_CONTROL);
                        bool winHeld = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_LWIN) ||
                                       NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RWIN);

                        if (altCurrentlyHeld && !ctrlHeld && !winHeld)
                        {
                            _altDown = true;
                            _wheelActive = true;
                            _swallowNextBacktickUp = true;
                            DispatchEvent(HotkeyPressed);
                            return (IntPtr)1;
                        }
                    }
                    else if (isKeyUp)
                    {
                        if (_wheelActive)
                        {
                            _swallowNextBacktickUp = false;
                            // If user already moved mouse into a browser sector, releasing ` confirms immediately!
                            // If cursor is still in center deadzone and Alt is still held, keep menu open until Alt release.
                            if (_isHoveringSelection || !_altDown)
                            {
                                _wheelActive = false;
                                DispatchEvent(HotkeyReleasedConfirm);
                            }
                            return (IntPtr)1;
                        }
                        if (_swallowNextBacktickUp)
                        {
                            _swallowNextBacktickUp = false;
                            return (IntPtr)1;
                        }
                    }
                }
                else if (isEsc && isKeyDown && _wheelActive)
                {
                    _wheelActive = false;
                    DispatchEvent(HotkeyCancelled);
                    return (IntPtr)1;
                }
            }

            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        private void DispatchEvent(EventHandler handler)
        {
            if (handler == null)
            {
                return;
            }
            try
            {
                if (_syncTarget != null && _syncTarget.InvokeRequired)
                {
                    _syncTarget.BeginInvoke(new Action(delegate
                    {
                        try { handler(this, EventArgs.Empty); } catch { }
                    }), null);
                }
                else
                {
                    handler(this, EventArgs.Empty);
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            if (_hookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
        }
    }
}
