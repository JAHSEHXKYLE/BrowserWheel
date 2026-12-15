using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BrowserWheel
{
    public sealed class HotkeyTriggeredEventArgs : EventArgs
    {
        public HotkeyBinding Binding { get; private set; }
        public bool TriggeredByFallback { get; private set; }

        public HotkeyTriggeredEventArgs(HotkeyBinding binding, bool triggeredByFallback)
        {
            Binding = binding;
            TriggeredByFallback = triggeredByFallback;
        }
    }

    public sealed class RawKeyEventArgs : EventArgs
    {
        public uint VirtualKey { get; private set; }
        public uint ScanCode { get; private set; }
        public uint Flags { get; private set; }
        public bool Alt { get; private set; }
        public bool Ctrl { get; private set; }
        public bool Shift { get; private set; }
        public bool Win { get; private set; }
        public bool IsKeyDown { get; private set; }
        public bool IsInjected { get; private set; }

        public RawKeyEventArgs(
            uint vk,
            uint scan,
            uint flags,
            bool alt,
            bool ctrl,
            bool shift,
            bool win,
            bool isKeyDown,
            bool isInjected)
        {
            VirtualKey = vk;
            ScanCode = scan;
            Flags = flags;
            Alt = alt;
            Ctrl = ctrl;
            Shift = shift;
            Win = win;
            IsKeyDown = isKeyDown;
            IsInjected = isInjected;
        }
    }

    public sealed class KeyboardHookManager : IDisposable
    {
        public const string IpcWindowTitle = "BrowserWheel_IPC_Window_v1";
        public const string ShowMenuMessageName = "BrowserWheel_ShowMenu_v1";
        public const string ShowSettingsMessageName = "BrowserWheel_ShowSettings_v1";

        private const int HotkeyIdPrimary = 0x4201;
        private const int HotkeyIdSecondary = 0x4202;

        private readonly ISynchronizeInvoke _syncTarget;
        private readonly NativeMethods.LowLevelKeyboardProc _hookCallback;
        private readonly HotkeyIpcWindow _ipcWindow;
        private readonly uint _wmShowMenu;
        private readonly uint _wmShowSettings;

        private IntPtr _hookHandle;
        private bool _disposed;

        private HotkeyBinding _primaryBinding;
        private HotkeyBinding _secondaryBinding;
        private HotkeyBinding _activeBinding;

        // Lightweight volatile state touched inside WH_KEYBOARD_LL (must stay ultra-fast)
        private volatile bool _altDown;
        private volatile bool _ctrlDown;
        private volatile bool _shiftDown;
        private volatile bool _winDown;
        private volatile bool _wheelActive;
        private volatile bool _menuOpenSynced;
        private volatile bool _stickyModeSynced;
        private volatile bool _isHoveringSelection;
        private volatile bool _recordingSuspended;
        private volatile bool _observeRawKeys;
        private volatile uint _swallowNextKeyUpVk;
        private volatile uint _swallowNextKeyUpScan;
        private volatile int _lastHookEventTick;
        private volatile int _lastHookTriggerTick;
        private volatile int _hookEventCount;

        private bool _primaryFallbackRegistered;
        private int _primaryFallbackError;
        private bool _secondaryFallbackRegistered;
        private int _secondaryFallbackError;

        public event EventHandler<HotkeyTriggeredEventArgs> HotkeyPressed;
        public event EventHandler HotkeyReleasedConfirm;
        public event EventHandler HotkeyCancelled;
        public event EventHandler ExternalShowMenuRequested;
        public event EventHandler ExternalShowSettingsRequested;
        public event EventHandler<RawKeyEventArgs> RawKeyObserved;

        public bool IsHookInstalled
        {
            get { return _hookHandle != IntPtr.Zero; }
        }

        public bool IsWheelActive
        {
            get { return _wheelActive; }
        }

        public int HookEventCount
        {
            get { return _hookEventCount; }
        }

        public int LastHookEventTick
        {
            get { return _lastHookEventTick; }
        }

        public bool PrimaryFallbackRegistered
        {
            get { return _primaryFallbackRegistered; }
        }

        public int PrimaryFallbackError
        {
            get { return _primaryFallbackError; }
        }

        public bool SecondaryFallbackRegistered
        {
            get { return _secondaryFallbackRegistered; }
        }

        public int SecondaryFallbackError
        {
            get { return _secondaryFallbackError; }
        }

        public bool IsHoveringSelection
        {
            get { return _isHoveringSelection; }
            set { _isHoveringSelection = value; }
        }

        public bool IsMenuOpenSynced
        {
            get { return _menuOpenSynced; }
            set { _menuOpenSynced = value; }
        }

        public bool IsStickyModeSynced
        {
            get { return _stickyModeSynced; }
            set { _stickyModeSynced = value; }
        }

        public bool ObserveRawKeys
        {
            get { return _observeRawKeys; }
            set { _observeRawKeys = value; }
        }

        public KeyboardHookManager(ISynchronizeInvoke syncTarget)
        {
            _syncTarget = syncTarget;
            _hookCallback = new NativeMethods.LowLevelKeyboardProc(HookProc);
            _hookHandle = IntPtr.Zero;
            _primaryBinding = HotkeyBinding.CreateDefaultPrimary();
            _secondaryBinding = HotkeyBinding.CreateDefaultSecondary();
            _wmShowMenu = NativeMethods.RegisterWindowMessage(ShowMenuMessageName);
            _wmShowSettings = NativeMethods.RegisterWindowMessage(ShowSettingsMessageName);
            _ipcWindow = new HotkeyIpcWindow(this, _wmShowMenu, _wmShowSettings);
        }

        public void UpdateBindings(HotkeyBinding primary, HotkeyBinding secondary)
        {
            _primaryBinding = (primary != null && primary.IsValid) ? primary.Clone() : HotkeyBinding.CreateDefaultPrimary();
            _secondaryBinding = (secondary != null) ? secondary.Clone() : HotkeyBinding.CreateDefaultSecondary();

            if (!_recordingSuspended)
            {
                RegisterFallbackHotkeys();
            }
        }

        public void SetRecordingMode(bool recording)
        {
            _recordingSuspended = recording;
            if (recording)
            {
                UnregisterFallbackHotkeys();
                ForceResetState();
            }
            else
            {
                RegisterFallbackHotkeys();
            }
        }

        public bool Install()
        {
            bool hookOk = InstallHookOnly();
            RegisterFallbackHotkeys();
            return hookOk || _primaryFallbackRegistered || _secondaryFallbackRegistered;
        }

        public bool Reinstall()
        {
            UninstallHookOnly();
            ForceResetState();
            bool hookOk = InstallHookOnly();
            if (!_recordingSuspended)
            {
                RegisterFallbackHotkeys();
            }
            return hookOk;
        }

        private bool InstallHookOnly()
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

        private void UninstallHookOnly()
        {
            if (_hookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
        }

        public void RegisterFallbackHotkeys()
        {
            UnregisterFallbackHotkeys();
            if (_ipcWindow == null || _ipcWindow.Handle == IntPtr.Zero)
            {
                return;
            }

            if (_primaryBinding != null && _primaryBinding.Enabled && _primaryBinding.IsValid)
            {
                uint mods = _primaryBinding.ToWin32Modifiers() | NativeMethods.MOD_NOREPEAT;
                _primaryFallbackRegistered = NativeMethods.RegisterHotKey(
                    _ipcWindow.Handle,
                    HotkeyIdPrimary,
                    mods,
                    _primaryBinding.VirtualKey);
                _primaryFallbackError = _primaryFallbackRegistered ? 0 : Marshal.GetLastWin32Error();
            }

            if (_secondaryBinding != null && _secondaryBinding.Enabled && _secondaryBinding.IsValid)
            {
                bool sameAsPrimary = _primaryBinding != null &&
                                     _primaryBinding.Enabled &&
                                     _primaryBinding.EqualsKeyCombo(_secondaryBinding);
                if (!sameAsPrimary)
                {
                    uint mods = _secondaryBinding.ToWin32Modifiers() | NativeMethods.MOD_NOREPEAT;
                    _secondaryFallbackRegistered = NativeMethods.RegisterHotKey(
                        _ipcWindow.Handle,
                        HotkeyIdSecondary,
                        mods,
                        _secondaryBinding.VirtualKey);
                    _secondaryFallbackError = _secondaryFallbackRegistered ? 0 : Marshal.GetLastWin32Error();
                }
            }
        }

        private void UnregisterFallbackHotkeys()
        {
            _primaryFallbackRegistered = false;
            _primaryFallbackError = 0;
            _secondaryFallbackRegistered = false;
            _secondaryFallbackError = 0;

            if (_ipcWindow != null && _ipcWindow.Handle != IntPtr.Zero)
            {
                try { NativeMethods.UnregisterHotKey(_ipcWindow.Handle, HotkeyIdPrimary); } catch { }
                try { NativeMethods.UnregisterHotKey(_ipcWindow.Handle, HotkeyIdSecondary); } catch { }
            }
        }

        public void ForceResetState()
        {
            _wheelActive = false;
            _menuOpenSynced = false;
            _stickyModeSynced = false;
            _isHoveringSelection = false;
            _activeBinding = null;
            _swallowNextKeyUpVk = 0;
            _swallowNextKeyUpScan = 0;
            _altDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_MENU);
            _ctrlDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_CONTROL);
            _shiftDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_SHIFT);
            _winDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_LWIN) ||
                       NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RWIN);
        }

        public static bool SendSignalToRunningInstance(bool openSettings)
        {
            try
            {
                IntPtr hwnd = NativeMethods.FindWindow(null, IpcWindowTitle);
                if (hwnd == IntPtr.Zero)
                {
                    return false;
                }
                uint msg = NativeMethods.RegisterWindowMessage(
                    openSettings ? ShowSettingsMessageName : ShowMenuMessageName);
                if (msg == 0)
                {
                    return false;
                }
                return NativeMethods.PostMessage(hwnd, msg, IntPtr.Zero, IntPtr.Zero);
            }
            catch
            {
                return false;
            }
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

        public static bool IsCtrlVirtualKey(uint vkCode)
        {
            return vkCode == NativeMethods.VK_LCONTROL ||
                   vkCode == NativeMethods.VK_RCONTROL ||
                   vkCode == NativeMethods.VK_CONTROL;
        }

        public static bool IsShiftVirtualKey(uint vkCode)
        {
            return vkCode == NativeMethods.VK_LSHIFT ||
                   vkCode == NativeMethods.VK_RSHIFT ||
                   vkCode == NativeMethods.VK_SHIFT;
        }

        public static bool IsWinVirtualKey(uint vkCode)
        {
            return vkCode == NativeMethods.VK_LWIN ||
                   vkCode == NativeMethods.VK_RWIN;
        }

        public static bool IsModifierVirtualKey(uint vkCode)
        {
            return IsAltVirtualKey(vkCode) ||
                   IsCtrlVirtualKey(vkCode) ||
                   IsShiftVirtualKey(vkCode) ||
                   IsWinVirtualKey(vkCode);
        }

        public static bool MatchesBindingKey(HotkeyBinding binding, uint vkCode, uint scanCode, uint flags)
        {
            if (binding == null || !binding.Enabled || binding.VirtualKey == 0)
            {
                return false;
            }

            bool isExtended = (flags & NativeMethods.LLKHF_EXTENDED) != 0;
            if (binding.MatchScanCode && binding.ScanCode != 0 && binding.ScanCode == scanCode && !isExtended)
            {
                return true;
            }
            return vkCode == binding.VirtualKey;
        }

        public static bool MatchesBindingModifiers(
            HotkeyBinding binding,
            bool altHeld,
            bool ctrlHeld,
            bool shiftHeld,
            bool winHeld)
        {
            if (binding == null || !binding.Enabled)
            {
                return false;
            }
            return binding.Alt == altHeld &&
                   binding.Ctrl == ctrlHeld &&
                   binding.Shift == shiftHeld &&
                   binding.Win == winHeld;
        }

        private HotkeyBinding FindMatchingBinding(
            uint vkCode,
            uint scanCode,
            uint flags,
            bool altHeld,
            bool ctrlHeld,
            bool shiftHeld,
            bool winHeld)
        {
            if (MatchesBindingKey(_primaryBinding, vkCode, scanCode, flags) &&
                MatchesBindingModifiers(_primaryBinding, altHeld, ctrlHeld, shiftHeld, winHeld))
            {
                return _primaryBinding;
            }
            if (MatchesBindingKey(_secondaryBinding, vkCode, scanCode, flags) &&
                MatchesBindingModifiers(_secondaryBinding, altHeld, ctrlHeld, shiftHeld, winHeld))
            {
                return _secondaryBinding;
            }
            return null;
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && lParam != IntPtr.Zero)
            {
                NativeMethods.KBDLLHOOKSTRUCT kb = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));

                // Ignore ONLY our own synthetic Alt-mask dummy key events (do not drop all LLKHF_INJECTED
                // so remote desktops, keyboard remappers, and companion keyboard software still work).
                if (kb.vkCode == NativeMethods.VK_MASK_DUMMY ||
                    kb.dwExtraInfo == NativeMethods.SELF_INJECTED_EXTRA_INFO)
                {
                    return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }

                _lastHookEventTick = Environment.TickCount;
                _hookEventCount++;

                int msg = wParam.ToInt32();
                bool isKeyDown = (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN);
                bool isKeyUp = (msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP);
                bool isAlt = IsAltVirtualKey(kb.vkCode);
                bool isCtrl = IsCtrlVirtualKey(kb.vkCode);
                bool isShift = IsShiftVirtualKey(kb.vkCode);
                bool isWin = IsWinVirtualKey(kb.vkCode);
                bool isEsc = (kb.vkCode == NativeMethods.VK_ESCAPE);

                if (isAlt)
                {
                    if (isKeyDown) _altDown = true;
                    else if (isKeyUp) _altDown = false;
                }
                else if (isCtrl)
                {
                    if (isKeyDown) _ctrlDown = true;
                    else if (isKeyUp) _ctrlDown = false;
                }
                else if (isShift)
                {
                    if (isKeyDown) _shiftDown = true;
                    else if (isKeyUp) _shiftDown = false;
                }
                else if (isWin)
                {
                    if (isKeyDown) _winDown = true;
                    else if (isKeyUp) _winDown = false;
                }

                bool altHeld = _altDown || ((kb.flags & NativeMethods.LLKHF_ALTDOWN) != 0) || NativeMethods.IsKeyPressedAsync(NativeMethods.VK_MENU);
                bool rAltHeld = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RMENU);
                bool lCtrlHeld = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_LCONTROL);
                bool rCtrlHeld = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RCONTROL);
                // On international layouts AltGr injects LCtrl+RAlt; treat pure AltGr as Alt unless RCtrl is also pressed
                bool ctrlHeld = rCtrlHeld || ((_ctrlDown || lCtrlHeld) && !rAltHeld);
                bool shiftHeld = _shiftDown || NativeMethods.IsKeyPressedAsync(NativeMethods.VK_SHIFT);
                bool winHeld = _winDown || NativeMethods.IsKeyPressedAsync(NativeMethods.VK_LWIN) || NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RWIN);

                if (_observeRawKeys && (isKeyDown || isKeyUp))
                {
                    bool injected = (kb.flags & NativeMethods.LLKHF_INJECTED) != 0;
                    RawKeyEventArgs rawArgs = new RawKeyEventArgs(
                        kb.vkCode, kb.scanCode, kb.flags,
                        altHeld, ctrlHeld, shiftHeld, winHeld,
                        isKeyDown, injected);
                    DispatchRawKeyAsync(rawArgs);
                }

                if (_recordingSuspended)
                {
                    if (!IsModifierVirtualKey(kb.vkCode) && isKeyDown)
                    {
                        _swallowNextKeyUpVk = kb.vkCode;
                        _swallowNextKeyUpScan = kb.scanCode;
                        return (IntPtr)1;
                    }
                    if (isKeyUp &&
                        ((_swallowNextKeyUpVk != 0 && kb.vkCode == _swallowNextKeyUpVk) ||
                         (_swallowNextKeyUpScan != 0 && kb.scanCode == _swallowNextKeyUpScan &&
                          (kb.flags & NativeMethods.LLKHF_EXTENDED) == 0)))
                    {
                        _swallowNextKeyUpVk = 0;
                        _swallowNextKeyUpScan = 0;
                        return (IntPtr)1;
                    }
                    return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }

                // Auto-clear stale _wheelActive if UI menu already closed without hook seeing release
                if (_wheelActive && !_menuOpenSynced && !_stickyModeSynced &&
                    unchecked(Environment.TickCount - _lastHookTriggerTick) > 300)
                {
                    _wheelActive = false;
                    _activeBinding = null;
                }

                // 1. Esc cancels any active or sticky menu
                if (isEsc && isKeyDown && (_wheelActive || _menuOpenSynced))
                {
                    _wheelActive = false;
                    _activeBinding = null;
                    DispatchAsync(HotkeyCancelled);
                    return (IntPtr)1;
                }

                // 2. Modifier release while wheel is active in hold mode
                if (isKeyUp && _wheelActive && !_stickyModeSynced && _activeBinding != null)
                {
                    bool releasedActiveModifier =
                        (isAlt && _activeBinding.Alt) ||
                        (isCtrl && _activeBinding.Ctrl) ||
                        (isShift && _activeBinding.Shift) ||
                        (isWin && _activeBinding.Win);

                    if (releasedActiveModifier)
                    {
                        _wheelActive = false;
                        DispatchAsync(HotkeyReleasedConfirm);
                        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                    }
                }

                // 3. Non-modifier key handling
                if (!IsModifierVirtualKey(kb.vkCode))
                {
                    if (isKeyDown)
                    {
                        HotkeyBinding matched = FindMatchingBinding(
                            kb.vkCode, kb.scanCode, kb.flags,
                            altHeld, ctrlHeld, shiftHeld, winHeld);

                        if (matched != null)
                        {
                            // Toggle off if already open in sticky mode
                            if (_stickyModeSynced && _menuOpenSynced)
                            {
                                _wheelActive = false;
                                _activeBinding = null;
                                _swallowNextKeyUpVk = kb.vkCode;
                                _swallowNextKeyUpScan = kb.scanCode;
                                DispatchAsync(HotkeyCancelled);
                                return (IntPtr)1;
                            }

                            if (_wheelActive)
                            {
                                // Swallow auto-repeat while holding hotkey
                                return (IntPtr)1;
                            }

                            _activeBinding = matched;
                            _wheelActive = true;
                            _swallowNextKeyUpVk = kb.vkCode;
                            _swallowNextKeyUpScan = kb.scanCode;
                            _lastHookTriggerTick = Environment.TickCount;
                            DispatchTriggeredAsync(new HotkeyTriggeredEventArgs(matched.Clone(), false));
                            return (IntPtr)1;
                        }
                    }
                    else if (isKeyUp)
                    {
                        bool isSwallowedKey =
                            (_swallowNextKeyUpVk != 0 && kb.vkCode == _swallowNextKeyUpVk) ||
                            (_swallowNextKeyUpScan != 0 && kb.scanCode == _swallowNextKeyUpScan &&
                             (kb.flags & NativeMethods.LLKHF_EXTENDED) == 0);

                        if (_wheelActive && _activeBinding != null &&
                            MatchesBindingKey(_activeBinding, kb.vkCode, kb.scanCode, kb.flags))
                        {
                            _swallowNextKeyUpVk = 0;
                            _swallowNextKeyUpScan = 0;

                            bool modifiersStillHeld =
                                (!_activeBinding.Alt || altHeld) &&
                                (!_activeBinding.Ctrl || ctrlHeld) &&
                                (!_activeBinding.Shift || shiftHeld) &&
                                (!_activeBinding.Win || winHeld);

                            if (_isHoveringSelection || !_activeBinding.HasAnyModifier || !modifiersStillHeld)
                            {
                                _wheelActive = false;
                                DispatchAsync(HotkeyReleasedConfirm);
                            }
                            return (IntPtr)1;
                        }

                        if (isSwallowedKey)
                        {
                            _swallowNextKeyUpVk = 0;
                            _swallowNextKeyUpScan = 0;
                            return (IntPtr)1;
                        }
                    }
                }
            }

            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        private void OnFallbackHotKeyMessage(int hotkeyId)
        {
            if (_disposed || _recordingSuspended)
            {
                return;
            }

            // If WH_KEYBOARD_LL just triggered within the last 180ms, ignore duplicate WM_HOTKEY
            if (unchecked(Environment.TickCount - _lastHookTriggerTick) < 180)
            {
                return;
            }

            HotkeyBinding binding = (hotkeyId == HotkeyIdSecondary) ? _secondaryBinding : _primaryBinding;
            if (binding == null || !binding.Enabled || !binding.IsValid)
            {
                return;
            }

            // Self-heal WH_KEYBOARD_LL if Windows had silently dropped it
            if (_hookHandle == IntPtr.Zero || unchecked(Environment.TickCount - _lastHookEventTick) > 2000)
            {
                UninstallHookOnly();
                InstallHookOnly();
            }

            if (_stickyModeSynced && _menuOpenSynced)
            {
                _wheelActive = false;
                _activeBinding = null;
                EventHandler cancel = HotkeyCancelled;
                if (cancel != null)
                {
                    cancel(this, EventArgs.Empty);
                }
                return;
            }

            _activeBinding = binding;
            _wheelActive = true;
            EventHandler<HotkeyTriggeredEventArgs> handler = HotkeyPressed;
            if (handler != null)
            {
                handler(this, new HotkeyTriggeredEventArgs(binding.Clone(), true));
            }
        }

        private void OnExternalIpcMessage(bool openSettings)
        {
            if (_disposed)
            {
                return;
            }
            EventHandler handler = openSettings ? ExternalShowSettingsRequested : ExternalShowMenuRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void DispatchAsync(EventHandler handler)
        {
            if (handler == null || _disposed)
            {
                return;
            }
            try
            {
                if (_syncTarget != null)
                {
                    // ALWAYS use BeginInvoke (PostMessage) so HookProc returns in <0.1ms and never triggers
                    // Windows LowLevelHooksTimeout even though WH_KEYBOARD_LL runs on the UI thread.
                    _syncTarget.BeginInvoke(new Action(delegate
                    {
                        if (_disposed) return;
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

        private void DispatchTriggeredAsync(HotkeyTriggeredEventArgs args)
        {
            EventHandler<HotkeyTriggeredEventArgs> handler = HotkeyPressed;
            if (handler == null || _disposed)
            {
                return;
            }
            try
            {
                if (_syncTarget != null)
                {
                    _syncTarget.BeginInvoke(new Action(delegate
                    {
                        if (_disposed) return;
                        try { handler(this, args); } catch { }
                    }), null);
                }
                else
                {
                    handler(this, args);
                }
            }
            catch
            {
            }
        }

        private void DispatchRawKeyAsync(RawKeyEventArgs args)
        {
            EventHandler<RawKeyEventArgs> handler = RawKeyObserved;
            if (handler == null || _disposed)
            {
                return;
            }
            try
            {
                if (_syncTarget != null)
                {
                    _syncTarget.BeginInvoke(new Action(delegate
                    {
                        if (_disposed) return;
                        try { handler(this, args); } catch { }
                    }), null);
                }
                else
                {
                    handler(this, args);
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
            UnregisterFallbackHotkeys();
            UninstallHookOnly();
            if (_ipcWindow != null)
            {
                _ipcWindow.Dispose();
            }
        }

        private sealed class HotkeyIpcWindow : NativeWindow, IDisposable
        {
            private readonly KeyboardHookManager _owner;
            private readonly uint _wmShowMenu;
            private readonly uint _wmShowSettings;
            private bool _disposed;

            public HotkeyIpcWindow(KeyboardHookManager owner, uint wmShowMenu, uint wmShowSettings)
            {
                _owner = owner;
                _wmShowMenu = wmShowMenu;
                _wmShowSettings = wmShowSettings;

                CreateParams cp = new CreateParams();
                cp.Caption = IpcWindowTitle;
                cp.ExStyle = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                cp.X = 0;
                cp.Y = 0;
                cp.Width = 0;
                cp.Height = 0;
                CreateHandle(cp);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == NativeMethods.WM_HOTKEY)
                {
                    int id = m.WParam.ToInt32();
                    _owner.OnFallbackHotKeyMessage(id);
                    return;
                }
                if (_wmShowMenu != 0 && (uint)m.Msg == _wmShowMenu)
                {
                    _owner.OnExternalIpcMessage(false);
                    return;
                }
                if (_wmShowSettings != 0 && (uint)m.Msg == _wmShowSettings)
                {
                    _owner.OnExternalIpcMessage(true);
                    return;
                }
                base.WndProc(ref m);
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                if (Handle != IntPtr.Zero)
                {
                    DestroyHandle();
                }
            }
        }
    }
}
