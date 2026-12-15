using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace BrowserWheel
{
    internal static class SelfTestRunner
    {
        private static int _passed = 0;
        private static int _failed = 0;

        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine("=== BrowserWheel Automated Verification ===");

            TestDefaultConfigAndPersistence();
            TestImeIndependentKeyMatching();
            TestHotkeyBindingAndDesktopShortcut();
            TestRadialGeometry();
            TestRoundedSectorPaths();
            TestDoubleClickSectorAndLogo();
            TestCommandForwardingAndCliParsing();
            List<BrowserInfo> detected = TestBrowserDetectionAndIcons();
            TestIconScalingZeroWobble(detected);
            TestRadialMenuRenderSnapshot(detected, args.Length > 0 ? args[0] : string.Empty, args.Length > 1 ? args[1] : string.Empty);

            for (int i = 0; i < detected.Count; i++)
            {
                detected[i].Dispose();
            }

            Console.WriteLine("-------------------------------------------");
            Console.WriteLine(string.Format("Total Passed: {0}, Failed: {1}", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Assert(bool condition, string name, string detail)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " :: " + detail);
            }
        }

        private static void TestDefaultConfigAndPersistence()
        {
            AppConfig cfg = new AppConfig();
            Assert(cfg.AutoStart == true, "Config.DefaultAutoStartIsTrue", "AutoStart should default to true");
            Assert(cfg.HideInternetExplorer == true, "Config.DefaultHideIeIsTrue", "HideIE should default to true");
            Assert(cfg.ShowSwitchToast == true, "Config.DefaultShowToastIsTrue", "ShowSwitchToast should default to true");

            string tempPath = Path.Combine(Path.GetTempPath(), "bw_test_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                cfg.ActiveBrowserId = @"c:\browsers\chrome.exe";
                cfg.ActiveBrowserName = "Google Chrome 浏览器";
                cfg.ActiveBrowserExePath = @"C:\Browsers\chrome.exe";
                cfg.ActiveBrowserCommandTemplate = "\"C:\\Browsers\\chrome.exe\" --single-argument %1";
                CustomBrowserEntry custom = new CustomBrowserEntry();
                custom.Name = "便携版 Firefox";
                custom.ExecutablePath = @"D:\Tools\Firefox\firefox.exe";
                cfg.CustomBrowsers.Add(custom);
                cfg.Save(tempPath);

                AppConfig loaded = AppConfig.Load(tempPath);
                Assert(loaded.ActiveBrowserName == "Google Chrome 浏览器", "Config.Utf8ChineseRoundTrip", loaded.ActiveBrowserName);
                Assert(loaded.CustomBrowsers.Count == 1 && loaded.CustomBrowsers[0].Name == "便携版 Firefox", "Config.CustomBrowsersRoundTrip", "Custom browser lost");
                Assert(loaded.AutoStart == true, "Config.AutoStartPersisted", "AutoStart mismatch");
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        private static void TestImeIndependentKeyMatching()
        {
            // English layout: VK_OEM_3 + scan 0x29
            Assert(KeyboardHookManager.IsBacktickPhysicalKey(NativeMethods.VK_OEM_3, 0x29, 0), "Key.EnglishBacktick", "Expected true");
            // Chinese IME active (VK_PROCESSKEY = 0xE5) + scan 0x29
            Assert(KeyboardHookManager.IsBacktickPhysicalKey(0xE5, 0x29, 0), "Key.ChineseImeProcessKeyBacktick", "Expected true");
            // Unknown VK with physical scan 0x29
            Assert(KeyboardHookManager.IsBacktickPhysicalKey(0xFF, 0x29, 0), "Key.LayoutIndependentScanCode", "Expected true");
            // Extended flag set on scan 0x29 -> should NOT match
            Assert(!KeyboardHookManager.IsBacktickPhysicalKey(0x00, 0x29, NativeMethods.LLKHF_EXTENDED), "Key.ExtendedScanRejected", "Expected false");
            // Normal letter 'A' -> should NOT match
            Assert(!KeyboardHookManager.IsBacktickPhysicalKey(0x41, 0x1E, 0), "Key.NormalKeyRejected", "Expected false");
            // Alt keys
            Assert(KeyboardHookManager.IsAltVirtualKey(NativeMethods.VK_LMENU) && KeyboardHookManager.IsAltVirtualKey(NativeMethods.VK_RMENU), "Key.LeftRightAlt", "Expected true");
        }

        private static void TestHotkeyBindingAndDesktopShortcut()
        {
            HotkeyBinding primary = HotkeyBinding.CreateDefaultPrimary();
            Assert(primary.ToDisplayString() == "Alt + `", "Hotkey.DefaultPrimaryDisplay", primary.ToDisplayString());
            Assert(KeyboardHookManager.MatchesBindingKey(primary, 0xE5, 0x29, 0), "Hotkey.PrimaryChineseImeScanMatch", "Expected true");
            Assert(KeyboardHookManager.MatchesBindingModifiers(primary, true, false, false, false), "Hotkey.PrimaryAltModifierMatch", "Expected true");
            Assert(!KeyboardHookManager.MatchesBindingModifiers(primary, true, true, false, false), "Hotkey.PrimaryRejectsExtraCtrl", "Expected false");

            HotkeyBinding custom = HotkeyBinding.CreatePreset(true, true, true, false, false, 0x57, 0x11, true);
            Assert(custom.ToDisplayString() == "Ctrl + Alt + W", "Hotkey.CustomDisplay", custom.ToDisplayString());
            Assert(KeyboardHookManager.MatchesBindingKey(custom, 0xE5, 0x11, 0), "Hotkey.CustomChineseImeScanMatch", "Expected true");
            Assert(KeyboardHookManager.MatchesBindingModifiers(custom, true, true, false, false), "Hotkey.CustomModifiersMatch", "Expected true");

            // Legacy JSON config without hotkey fields must load cleanly with defaults
            string legacyPath = Path.Combine(Path.GetTempPath(), "bw_legacy_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(legacyPath, "{\"ActiveBrowserName\":\"Edge\",\"AutoStart\":true}", System.Text.Encoding.UTF8);
                AppConfig legacy = AppConfig.Load(legacyPath);
                Assert(legacy.PrimaryHotkey != null && legacy.PrimaryHotkey.ToDisplayString() == "Alt + `", "Hotkey.LegacyConfigDefaultPrimary", "Expected Alt + `");
                Assert(legacy.SecondaryHotkey != null && !legacy.SecondaryHotkey.Enabled, "Hotkey.LegacyConfigDefaultSecondaryDisabled", "Expected disabled secondary");
            }
            finally
            {
                if (File.Exists(legacyPath)) File.Delete(legacyPath);
            }

            // Verify custom primary + secondary round-trip persistence
            string cfgPath = Path.Combine(Path.GetTempPath(), "bw_hk_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                AppConfig cfg = new AppConfig();
                cfg.SecondaryHotkey = custom;
                cfg.Save(cfgPath);
                AppConfig loaded = AppConfig.Load(cfgPath);
                Assert(loaded.SecondaryHotkey != null && loaded.SecondaryHotkey.Enabled && loaded.SecondaryHotkey.ToDisplayString() == "Ctrl + Alt + W",
                    "Hotkey.SecondaryRoundTrip", loaded.SecondaryHotkey != null ? loaded.SecondaryHotkey.ToDisplayString() : "null");
                Assert(loaded.GetActiveHotkeysSummary() == "Alt + ` / Ctrl + Alt + W",
                    "Hotkey.ActiveSummaryBoth", loaded.GetActiveHotkeysSummary());
            }
            finally
            {
                if (File.Exists(cfgPath)) File.Delete(cfgPath);
            }

            // Verify async dispatch never runs synchronously on UI thread (prevents WH_KEYBOARD_LL timeout)
            using (System.Windows.Forms.Form dummy = new System.Windows.Forms.Form())
            {
                IntPtr h = dummy.Handle;
                if (h == IntPtr.Zero) throw new InvalidOperationException("dummy handle failed");
                using (KeyboardHookManager mgr = new KeyboardHookManager(dummy))
                {
                    bool ranSynchronously = false;
                    bool ranAfterPump = false;
                    mgr.HotkeyCancelled += delegate { ranSynchronously = true; ranAfterPump = true; };

                    MethodInfo dispatchMethod = typeof(KeyboardHookManager).GetMethod(
                        "DispatchAsync", BindingFlags.Instance | BindingFlags.NonPublic);
                    FieldInfo evtField = typeof(KeyboardHookManager).GetField(
                        "HotkeyCancelled", BindingFlags.Instance | BindingFlags.NonPublic);
                    EventHandler handler = (EventHandler)evtField.GetValue(mgr);

                    dispatchMethod.Invoke(mgr, new object[] { handler });
                    Assert(!ranSynchronously, "Hook.DispatchIsStrictlyAsyncOnUiThread", "Handler ran synchronously inside HookProc!");
                    System.Windows.Forms.Application.DoEvents();
                    Assert(ranAfterPump, "Hook.AsyncDispatchExecutesOnMessagePump", "Handler did not execute on message loop");
                }
            }

            // Verify Windows Desktop .lnk shortcut creation, target readback & cleanup
            string tempLnk = Path.Combine(Path.GetTempPath(), "bw_shortcut_" + Guid.NewGuid().ToString("N") + ".lnk");
            string selfExe = Assembly.GetExecutingAssembly().Location;
            try
            {
                bool created = DesktopShortcutManager.CreateOrUpdateAt(tempLnk, selfExe, "", "BrowserWheel Test");
                string target = DesktopShortcutManager.ReadTargetPath(tempLnk);
                Assert(created && DesktopShortcutManager.ExistsAt(tempLnk), "Shortcut.CreateDesktopLnk", tempLnk);
                Assert(string.Equals(BrowserDetector.NormalizePath(target), BrowserDetector.NormalizePath(selfExe), StringComparison.OrdinalIgnoreCase),
                    "Shortcut.TargetPathRoundTrip", target);
                bool removed = DesktopShortcutManager.RemoveAt(tempLnk);
                Assert(removed && !DesktopShortcutManager.ExistsAt(tempLnk), "Shortcut.RemoveDesktopLnk", "File still exists");
            }
            finally
            {
                DesktopShortcutManager.RemoveAt(tempLnk);
            }
        }

        private static void TestRadialGeometry()
        {
            // Center deadzone
            Assert(RadialGeometry.HitTestSector(0, 0, 45, 4) == -1, "Radial.CenterDeadzoneOrigin", "Expected -1");
            Assert(RadialGeometry.HitTestSector(20, -20, 45, 4) == -1, "Radial.CenterDeadzoneInside", "Expected -1");

            // N = 2 (Left = 0, Right = 1)
            Assert(RadialGeometry.HitTestSector(-100, 0, 45, 2) == 0, "Radial.N2.Left", "Expected 0");
            Assert(RadialGeometry.HitTestSector(100, 0, 45, 2) == 1, "Radial.N2.Right", "Expected 1");
            Assert(RadialGeometry.HitTestSector(-450, 15, 45, 2) == 0, "Radial.N2.FarFlickLeft", "Expected 0");

            // N = 3 (Top = 0, Bottom-Right = 1, Bottom-Left = 2)
            Assert(RadialGeometry.HitTestSector(0, -100, 45, 3) == 0, "Radial.N3.Top", "Expected 0");
            Assert(RadialGeometry.HitTestSector(90, 50, 45, 3) == 1, "Radial.N3.BottomRight", "Expected 1");
            Assert(RadialGeometry.HitTestSector(-90, 50, 45, 3) == 2, "Radial.N3.BottomLeft", "Expected 2");

            // N = 4 (Top=0, Right=1, Bottom=2, Left=3)
            Assert(RadialGeometry.HitTestSector(0, -100, 45, 4) == 0, "Radial.N4.Top", "Expected 0");
            Assert(RadialGeometry.HitTestSector(100, 0, 45, 4) == 1, "Radial.N4.Right", "Expected 1");
            Assert(RadialGeometry.HitTestSector(0, 100, 45, 4) == 2, "Radial.N4.Bottom", "Expected 2");
            Assert(RadialGeometry.HitTestSector(-100, 0, 45, 4) == 3, "Radial.N4.Left", "Expected 3");

            // N = 6 round-trip: every sector's own center angle must hit-test back to itself
            bool allSixOk = true;
            for (int i = 0; i < 6; i++)
            {
                double deg = RadialGeometry.GetSectorCenterDegrees(i, 6);
                double rad = deg * Math.PI / 180.0;
                int hit = RadialGeometry.HitTestSector(Math.Cos(rad) * 120.0, Math.Sin(rad) * 120.0, 45.0, 6);
                if (hit != i)
                {
                    allSixOk = false;
                }
            }
            Assert(allSixOk, "Radial.N6.CenterAnglesRoundTrip", "One or more N=6 sector centers failed");
        }

        private static void TestRoundedSectorPaths()
        {
            int[] counts = new int[] { 1, 2, 3, 4, 6, 10 };
            bool allValid = true;
            for (int c = 0; c < counts.Length; c++)
            {
                int n = counts[c];
                double sweep = RadialGeometry.GetSweepDegrees(n);
                for (int i = 0; i < n; i++)
                {
                    double start = RadialGeometry.GetSectorStartDegrees(i, n);
                    using (System.Drawing.Drawing2D.GraphicsPath path = RadialGeometry.CreateRoundedSectorPath(
                        200.0f, 200.0f, 52.0f, 140.0f, (float)start, (float)sweep, 8.5f, 15.0f))
                    {
                        RectangleF bounds = path.GetBounds();
                        if (path.PointCount < 4 || bounds.Width < 10.0f || bounds.Height < 10.0f ||
                            float.IsNaN(bounds.X) || float.IsNaN(bounds.Y))
                        {
                            allValid = false;
                        }
                    }
                }
            }
            Assert(allValid, "Radial.RoundedSectorPathsValidAllCounts", "Invalid rounded path geometry");
        }

        private static void TestDoubleClickSectorAndLogo()
        {
            // 1. Verify rapid double-click on same sector triggers BrowserDoubleClicked (not single-click)
            BrowserInfo b0 = new BrowserInfo();
            b0.Id = "mock-chrome";
            b0.Name = "Google Chrome";
            b0.ShortName = "Chrome";
            b0.IconBitmap = AppIconFactory.CreateFallbackBrowserBitmap("Chrome", 128);

            BrowserInfo b1 = new BrowserInfo();
            b1.Id = "mock-edge";
            b1.Name = "Microsoft Edge";
            b1.ShortName = "Edge";
            b1.IconBitmap = AppIconFactory.CreateFallbackBrowserBitmap("Edge", 128);

            try
            {
                List<BrowserInfo> list = new List<BrowserInfo>();
                list.Add(b0);
                list.Add(b1);

                using (RadialMenuForm form = new RadialMenuForm())
                {
                    BrowserInfo singleChosen = null;
                    BrowserInfo doubleChosen = null;
                    form.BrowserSelectedByClick += delegate(object s, BrowserInfo b) { singleChosen = b; };
                    form.BrowserDoubleClicked += delegate(object s, BrowserInfo b) { doubleChosen = b; };

                    form.ShowAtCursor(list, b1.Id, null, true);
                    form.HandleSectorLeftClick(0, b0, false);
                    Assert(doubleChosen == null && singleChosen == null, "Click.FirstClickDefersForDoubleClick", "Should defer briefly");

                    // Second click on same sector within double-click window launches browser
                    form.HandleSectorLeftClick(0, b0, false);
                    Assert(doubleChosen == b0 && singleChosen == null, "Click.SecondClickSameSectorTriggersDoubleClick", "Expected double-click on b0");

                    // Clicking sector 0 then quickly sector 1 must NOT falsely trigger double-click on sector 1
                    doubleChosen = null;
                    form.HandleSectorLeftClick(0, b0, false);
                    form.HandleSectorLeftClick(1, b1, false);
                    Assert(doubleChosen == null, "Click.DifferentSectorDoesNotFalseDoubleClick", "Unexpected double-click across sectors");

                    // System-reported WM_LBUTTONDBLCLK (e.Clicks == 2) triggers double-click immediately
                    form.HandleSectorLeftClick(1, b1, true);
                    Assert(doubleChosen == b1, "Click.SystemDoubleClickEventTriggersLaunch", "Expected double-click on b1");

                    form.HideMenu();
                }
            }
            finally
            {
                b0.Dispose();
                b1.Dispose();
            }

            // 2. Verify LaunchBrowser safely guards invalid / self targets & strips Opera "--" placeholder
            string launchExe;
            string launchArgs;
            BrowserSwitcher.BuildLaunchCommand(
                "\"C:\\Tools\\Opera\\opera.exe\" -- \"%1\"",
                @"C:\Tools\Opera\opera.exe",
                "",
                out launchExe,
                out launchArgs);
            Assert(launchArgs == "", "Cmd.OperaStripDoubleDashPlaceholder", launchArgs);
            Assert(!BrowserSwitcher.LaunchBrowser(null), "Launch.NullBrowserReturnsFalse", "Expected false");
            BrowserInfo missing = new BrowserInfo();
            missing.ExecutablePath = @"C:\NonExistent\FakeBrowser12345.exe";
            Assert(!BrowserSwitcher.LaunchBrowser(missing), "Launch.MissingExeReturnsFalse", "Expected false");

            // 3. Verify redesigned vector logo across all icon sizes (16..256) and ICO generation
            int[] iconSizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
            bool allLogoSizesValid = true;
            for (int i = 0; i < iconSizes.Length; i++)
            {
                using (Bitmap logo = AppIconFactory.RenderAppLogoBitmap(iconSizes[i]))
                {
                    if (logo == null || logo.Width != iconSizes[i] || logo.Height != iconSizes[i] || !HasNonTransparentPixels(logo))
                    {
                        allLogoSizesValid = false;
                    }
                }
            }
            Assert(allLogoSizesValid, "Logo.AllMultiResSizesValid", "One or more logo sizes invalid");

            string tempIco = Path.Combine(Path.GetTempPath(), "bw_logo_" + Guid.NewGuid().ToString("N") + ".ico");
            try
            {
                AppIconFactory.SaveMultiSizeIco(tempIco);
                FileInfo fi = new FileInfo(tempIco);
                Assert(fi.Exists && fi.Length > 4096, "Logo.SaveMultiSizeIcoValid", fi.Exists ? fi.Length.ToString() : "missing");
            }
            finally
            {
                if (File.Exists(tempIco)) File.Delete(tempIco);
            }
        }

        private static void TestIconScalingZeroWobble(List<BrowserInfo> detected)
        {
            Bitmap srcIcon = (detected.Count > 0 && detected[0].IconBitmap != null)
                ? detected[0].IconBitmap
                : AppIconFactory.CreateFallbackBrowserBitmap("Chrome", 128);

            SubpixelIconSprite sprite = new SubpixelIconSprite(srcIcon, 12);
            double baseMeanX = 0.0;
            double baseMeanY = 0.0;
            double maxDriftX = 0.0;
            double maxDriftY = 0.0;

            for (int step = 0; step <= 20; step++)
            {
                double anim = step / 20.0;
                double size = 44.0 * (1.0 + 0.48 * anim);
                using (Bitmap frame = new Bitmap(160, 160, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics fg = Graphics.FromImage(frame))
                    {
                        fg.Clear(Color.Transparent);
                    }
                    sprite.BlitCentered(frame, 80.35, 80.65, size);

                    double sumW = 0.0;
                    double sumX = 0.0;
                    double sumY = 0.0;
                    for (int y = 0; y < frame.Height; y++)
                    {
                        for (int x = 0; x < frame.Width; x++)
                        {
                            byte a = frame.GetPixel(x, y).A;
                            if (a > 0)
                            {
                                sumW += a;
                                sumX += (x + 0.5) * a;
                                sumY += (y + 0.5) * a;
                            }
                        }
                    }

                    double mx = sumX / sumW;
                    double my = sumY / sumW;
                    if (step == 0)
                    {
                        baseMeanX = mx;
                        baseMeanY = my;
                    }
                    else
                    {
                        double dx = Math.Abs(mx - baseMeanX);
                        double dy = Math.Abs(my - baseMeanY);
                        if (dx > maxDriftX) maxDriftX = dx;
                        if (dy > maxDriftY) maxDriftY = dy;
                    }
                }
            }

            Console.WriteLine(string.Format("Subpixel icon scale centroid drift across 21 frames: maxDriftX={0:F4}px, maxDriftY={1:F4}px", maxDriftX, maxDriftY));
            Assert(maxDriftX < 0.05 && maxDriftY < 0.05, "Anim.IconEnlargeZeroWobble",
                string.Format("Drift too high: dx={0:F4}, dy={1:F4}", maxDriftX, maxDriftY));
        }

        private static void TestCommandForwardingAndCliParsing()
        {
            string exe;
            string args;
            BrowserSwitcher.BuildLaunchCommand(
                "\"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe\" --single-argument %1",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                "https://example.com/path?a=1&b=2",
                out exe,
                out args);
            Assert(args == "--single-argument https://example.com/path?a=1&b=2", "Cmd.ChromeSingleArgWithUrl", args);

            BrowserSwitcher.BuildLaunchCommand(
                "\"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe\" --single-argument %1",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                "http://localhost:8080/api?k=1",
                out exe,
                out args);
            Assert(args == "--single-argument http://localhost:8080/api?k=1", "Cmd.ChromeSingleArgWithHttpUrl", args);

            BrowserSwitcher.BuildLaunchCommand(
                "\"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe\" --single-argument %1",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                "",
                out exe,
                out args);
            Assert(args == "", "Cmd.ChromeSingleArgEmptyUrl", args);

            BrowserSwitcher.BuildLaunchCommand(
                "\"C:\\Program Files\\Mozilla Firefox\\firefox.exe\" -osint -url \"%1\"",
                @"C:\Program Files\Mozilla Firefox\firefox.exe",
                "http://example.com/test",
                out exe,
                out args);
            Assert(args == "-osint -url \"http://example.com/test\"", "Cmd.FirefoxQuotedHttpTemplate", args);

            string target;
            Assert(Program.TryExtractOpenTarget(new string[] { "--open", "https://google.com" }, out target) && target == "https://google.com", "Cli.OpenFlagWithHttpsUrl", target);
            Assert(Program.TryExtractOpenTarget(new string[] { "--open", "http://example.com" }, out target) && target == "http://example.com", "Cli.OpenFlagWithHttpUrl", target);
            Assert(Program.TryExtractOpenTarget(new string[] { "--open" }, out target) && target == "", "Cli.OpenFlagBlank", target);
            Assert(Program.TryExtractOpenTarget(new string[] { "https://github.com" }, out target) && target == "https://github.com", "Cli.DirectHttpsUrl", target);
            Assert(Program.TryExtractOpenTarget(new string[] { "http://127.0.0.1:3000/" }, out target) && target == "http://127.0.0.1:3000/", "Cli.DirectHttpUrl", target);
            Assert(Program.TryExtractOpenTarget(new string[] { "HTTP://LOCALHOST/INDEX" }, out target) && target == "HTTP://LOCALHOST/INDEX", "Cli.DirectUppercaseHttpUrl", target);
            Assert(Program.TryExtractOpenTarget(new string[] { @"C:\docs\index.html" }, out target) && target == @"C:\docs\index.html", "Cli.DirectHtmlFile", target);
            Assert(!Program.TryExtractOpenTarget(new string[] { "--minimized" }, out target), "Cli.MinimizedNotOpen", target);

            // Verify TakeoverStatus strictly requires BOTH http and https
            TakeoverStatus onlyHttps = new TakeoverStatus();
            onlyHttps.HttpTakenOver = false;
            onlyHttps.HttpsTakenOver = true;
            Assert(!onlyHttps.IsFullyTakenOver && onlyHttps.IsPartiallyTakenOver, "Takeover.OnlyHttpsIsPartialNotFull", "Expected partial");

            TakeoverStatus bothProtocols = new TakeoverStatus();
            bothProtocols.HttpTakenOver = true;
            bothProtocols.HttpsTakenOver = true;
            Assert(bothProtocols.IsFullyTakenOver && !bothProtocols.IsPartiallyTakenOver, "Takeover.BothHttpAndHttpsIsFull", "Expected full");

            Assert(BrowserSwitcher.IsBrowserWheelProgId(BrowserSwitcher.HtmlProgId) && BrowserSwitcher.IsBrowserWheelProgId(BrowserSwitcher.UrlProgId), "Takeover.RecognizesBothProgIds", "Expected true");
        }

        private static List<BrowserInfo> TestBrowserDetectionAndIcons()
        {
            AppConfig cfgHideIe = new AppConfig();
            cfgHideIe.HideInternetExplorer = true;
            List<BrowserInfo> list = BrowserDetector.DetectInstalledBrowsers(cfgHideIe);

            Console.WriteLine("Detected browsers (HideIE=true): " + list.Count);
            bool allIconsValid = list.Count > 0;
            for (int i = 0; i < list.Count; i++)
            {
                BrowserInfo b = list[i];
                bool hasVisiblePixel = HasNonTransparentPixels(b.IconBitmap);
                Console.WriteLine(string.Format("  - {0} | Exe={1} | ProgId={2} | Icon={3}x{4} (opaque={5})",
                    b.Name,
                    b.ExecutablePath,
                    b.ProgId,
                    b.IconBitmap != null ? b.IconBitmap.Width : 0,
                    b.IconBitmap != null ? b.IconBitmap.Height : 0,
                    hasVisiblePixel));
                if (!File.Exists(b.ExecutablePath) || b.IconBitmap == null || !hasVisiblePixel || b.TrayIcon == null)
                {
                    allIconsValid = false;
                }
            }

            Assert(list.Count >= 2, "Detect.FoundInstalledBrowsers", "Expected >= 2 browsers (Chrome & Edge)");
            Assert(allIconsValid, "Detect.ValidExesAndHighResIcons", "Missing exe or transparent icon bitmap");

            bool containsIe = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IsInternetExplorer) containsIe = true;
            }
            Assert(!containsIe, "Detect.InternetExplorerHiddenByDefault", "IE should be hidden by default");

            return list;
        }

        private static void TestRadialMenuRenderSnapshot(List<BrowserInfo> detected, string snapshotPath, string snapshotTwoPath)
        {
            if (string.IsNullOrEmpty(snapshotPath))
            {
                return;
            }

            // Build a 4-browser preview list (real Chrome & Edge + 2 clean sample browsers)
            List<BrowserInfo> preview = new List<BrowserInfo>();
            for (int i = 0; i < detected.Count; i++)
            {
                preview.Add(detected[i]);
            }

            List<BrowserInfo> synthetic = new List<BrowserInfo>();
            if (preview.Count < 4)
            {
                string[] extraNames = new string[] { "Mozilla Firefox", "Brave" };
                for (int i = 0; i < extraNames.Length && preview.Count < 4; i++)
                {
                    BrowserInfo mock = new BrowserInfo();
                    mock.Id = "mock-" + i;
                    mock.Name = extraNames[i];
                    mock.ShortName = BrowserDetector.MakeShortName(extraNames[i]);
                    mock.IconBitmap = AppIconFactory.CreateFallbackBrowserBitmap(mock.ShortName, 128);
                    synthetic.Add(mock);
                    preview.Add(mock);
                }
            }

            try
            {
                RenderSnapshotForList(preview, snapshotPath, 0, preview.Count > 1 ? preview[1].Id : string.Empty);
                Assert(File.Exists(snapshotPath), "Render.RadialWheelPreviewSaved", snapshotPath);

                if (!string.IsNullOrEmpty(snapshotTwoPath) && detected.Count >= 2)
                {
                    List<BrowserInfo> twoList = new List<BrowserInfo>();
                    twoList.Add(detected[0]);
                    twoList.Add(detected[1]);
                    RenderSnapshotForList(twoList, snapshotTwoPath, 0, twoList[1].Id);
                    Assert(File.Exists(snapshotTwoPath), "Render.TwoBrowserPreviewSaved", snapshotTwoPath);
                }
            }
            finally
            {
                for (int i = 0; i < synthetic.Count; i++)
                {
                    synthetic[i].Dispose();
                }
            }
        }

        private static void RenderSnapshotForList(List<BrowserInfo> list, string outputPath, int hoverIdx, string activeId)
        {
            using (RadialMenuForm form = new RadialMenuForm())
            {
                Type t = typeof(RadialMenuForm);
                BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic;

                t.GetField("_browsers", bf).SetValue(form, list);
                t.GetMethod("RebuildPaddedIconCache", bf).Invoke(form, null);
                t.GetField("_activeBrowserId", bf).SetValue(form, activeId);
                t.GetField("_dpiScale", bf).SetValue(form, 1.25f);
                t.GetMethod("ComputeGeometry", bf).Invoke(form, new object[] { list.Count, 1.25f });

                int canvasSize = (int)t.GetField("_canvasSize", bf).GetValue(form);
                t.GetMethod("EnsureBackBuffer", bf).Invoke(form, new object[] { canvasSize });

                // Build a realistic modern desktop wallpaper backdrop to demonstrate true frosted glass blur
                int padBg = 36;
                using (Bitmap desktop = new Bitmap(canvasSize + padBg * 2, canvasSize + padBg * 2, PixelFormat.Format32bppArgb))
                {
                    using (Graphics dg = Graphics.FromImage(desktop))
                    {
                        dg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        using (System.Drawing.Drawing2D.LinearGradientBrush bg = new System.Drawing.Drawing2D.LinearGradientBrush(
                            new Point(0, 0),
                            new Point(desktop.Width, desktop.Height),
                            Color.FromArgb(255, 206, 224, 246),
                            Color.FromArgb(255, 232, 214, 240)))
                        {
                            dg.FillRectangle(bg, 0, 0, desktop.Width, desktop.Height);
                        }
                        // Colorful translucent geometric blobs + crisp grid so blur vs clear gaps show clearly
                        using (SolidBrush blob1 = new SolidBrush(Color.FromArgb(145, 96, 165, 250)))
                        using (SolidBrush blob2 = new SolidBrush(Color.FromArgb(130, 167, 139, 250)))
                        using (SolidBrush blob3 = new SolidBrush(Color.FromArgb(125, 52, 211, 153)))
                        {
                            dg.FillEllipse(blob1, -30, -20, 260, 260);
                            dg.FillEllipse(blob2, desktop.Width - 240, 40, 260, 260);
                            dg.FillEllipse(blob3, 80, desktop.Height - 210, 250, 220);
                        }
                        using (Pen gridPen = new Pen(Color.FromArgb(48, 255, 255, 255), 1))
                        {
                            for (int x = 0; x < desktop.Width; x += 28) dg.DrawLine(gridPen, x, 0, x, desktop.Height);
                            for (int y = 0; y < desktop.Height; y += 28) dg.DrawLine(gridPen, 0, y, desktop.Width, y);
                        }
                    }

                    // Crop exact underlying desktop slice and feed into FrostedGlassBackdrop
                    using (Bitmap rawSlice = desktop.Clone(new Rectangle(padBg, padBg, canvasSize, canvasSize), PixelFormat.Format32bppArgb))
                    using (Bitmap blurred = FrostedGlassBackdrop.CreateBlurredCopy(rawSlice, 1.25f))
                    {
                        t.GetField("_blurredBackdrop", bf).SetValue(form, blurred);

                        float[] anims = new float[list.Count];
                        anims[hoverIdx] = 1.0f;
                        t.GetField("_hoverAnim", bf).SetValue(form, anims);
                        t.GetField("_hoveredIndex", bf).SetValue(form, hoverIdx);
                        t.GetField("_openProgress", bf).SetValue(form, 1.0f);
                        t.GetField("_hasPointerDirection", bf).SetValue(form, true);
                        t.GetField("_pointerAngleDeg", bf).SetValue(form, RadialGeometry.GetSectorCenterDegrees(hoverIdx, list.Count));

                        t.GetMethod("RenderAndPresent", bf).Invoke(form, null);
                        Bitmap buf = (Bitmap)t.GetField("_backBuffer", bf).GetValue(form);

                        using (Graphics cg = Graphics.FromImage(desktop))
                        {
                            cg.DrawImage(buf, padBg, padBg);
                        }

                        string dir = Path.GetDirectoryName(outputPath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        desktop.Save(outputPath, ImageFormat.Png);

                        t.GetField("_blurredBackdrop", bf).SetValue(form, null);
                    }
                }
            }
        }

        private static bool HasNonTransparentPixels(Bitmap bmp)
        {
            if (bmp == null) return false;
            int stepX = Math.Max(1, bmp.Width / 16);
            int stepY = Math.Max(1, bmp.Height / 16);
            for (int y = 0; y < bmp.Height; y += stepY)
            {
                for (int x = 0; x < bmp.Width; x += stepX)
                {
                    if (bmp.GetPixel(x, y).A > 20)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
