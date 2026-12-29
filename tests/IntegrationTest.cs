using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

/// <summary>
/// End-to-end test of the real executable:
///   1. app window (foreground) -> click Start -> switch to a separate target window
///      -> countdown ends, app auto-minimizes -> SendInput types into target
///      -> app restores and reports completion.
///   2. keep focus in the target window -> press the global start hotkey
///      (Ctrl+Alt+S, or F9 when that is the registered one) -> typing starts
///      without switching away from the target (the workflow needed by web editors).
///   3. press F8 during typing to verify the global stop hotkey.
/// </summary>
internal static class IntegrationTest
{
    private const string CompletionText =
        "集成测试第一行：你好，世界！\r\n" +
        "第二行：Hello, keyboard input 123.";

    private const string HotkeyText = "全局热键测试：Hello 123，学习通式输入。";

    private const int WM_SETTEXT = 0x000C;
    private const int WM_GETTEXT = 0x000D;
    private const int WM_GETTEXTLENGTH = 0x000E;
    private const int BM_CLICK = 0x00F5;
    private const int GWL_STYLE = -16;
    private const int ES_MULTILINE = 0x0004;
    private const int SW_RESTORE = 9;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const byte VK_MENU = 0x12;
    private const byte VK_CONTROL = 0x11;
    private const byte VK_F8 = 0x77;
    private const byte VK_F9 = 0x78;
    private const byte VK_S = 0x53;
    private const uint PM_NOREMOVE = 0x0000;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint attachThread, uint attachToThread, bool attach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out MSG message, IntPtr hWnd, uint min, uint max, uint remove);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private static string s_root;
    private static string s_tests;

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);

        s_tests = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        s_root = Path.GetFullPath(Path.Combine(s_tests, ".."));
        string appExe = Path.Combine(s_root, "模拟打字机.exe");
        string targetExe = Path.Combine(s_tests, "TargetForm.exe");

        Console.WriteLine("Integration test");
        Console.WriteLine("  app:    " + appExe);
        Console.WriteLine("  target: " + targetExe);

        if (!File.Exists(appExe) || !File.Exists(targetExe))
        {
            Console.WriteLine("FAIL: required executable not found.");
            return 2;
        }

        if (!RunCompletionScenario(appExe, targetExe))
        {
            return 1;
        }

        if (!RunHotkeyStartScenario(appExe, targetExe))
        {
            return 1;
        }

        if (!RunStopScenario(appExe, targetExe))
        {
            return 1;
        }

        Console.WriteLine("PASS: all end-to-end integration checks succeeded.");
        return 0;
    }

    private static bool RunCompletionScenario(string appExe, string targetExe)
    {
        Console.WriteLine();
        Console.WriteLine("[Scenario 1] normal completion across window switch");
        string resultFile = Path.Combine(s_tests, "target-result-complete.txt");
        Process app;
        Process target;
        IntPtr appWindow;
        IntPtr targetWindow;
        LaunchBoth(appExe, targetExe, resultFile, out app, out target, out appWindow, out targetWindow);
        try
        {
            string input = CompletionText;

            if (!FocusWindow(targetWindow))
            {
                Console.WriteLine("FAIL: could not focus the target window before launching into the app.");
                return false;
            }

            if (!FocusWindow(appWindow))
            {
                Console.WriteLine("FAIL: could not focus the app window.");
                return false;
            }

            IntPtr inputBox = FindMultilineEdit(appWindow);
            if (inputBox == IntPtr.Zero || !SetText(inputBox, input))
            {
                Console.WriteLine("FAIL: could not find/populate the app's input TextBox.");
                return false;
            }

            IntPtr startButton = FindButton(appWindow, "开始打字");
            if (startButton == IntPtr.Zero)
            {
                Console.WriteLine("FAIL: could not find the Start button.");
                return false;
            }

            Console.WriteLine("  clicking Start with app foreground...");
            ClickButton(startButton);

            // The user would Alt+Tab to the target window during the countdown.
            Thread.Sleep(300);
            bool focusedTarget = FocusWindow(targetWindow);
            Console.WriteLine("  switched foreground to target: " + focusedTarget + " (" + ForegroundTitle() + ")");

            string status = WaitForFinishStatus(appWindow, 15000);
            Console.WriteLine("  app status: " + (status ?? "<none>"));
            Thread.Sleep(500);

            string expected = Normalize(input);
            string actual = Normalize(ReadAllTextRetry(resultFile) ?? string.Empty);
            Console.WriteLine("  expected length: " + expected.Length + ", target length: " + actual.Length);

            bool ok = true;
            if (status == null || !status.StartsWith("输入完成", StringComparison.Ordinal))
            {
                Console.WriteLine("FAIL: app did not report completion.");
                ok = false;
            }

            if (actual != expected)
            {
                Console.WriteLine("FAIL: target window contents do not match input.");
                Console.WriteLine("  expected escaped: " + Escape(expected));
                Console.WriteLine("  actual   escaped: " + Escape(actual));
                ok = false;
            }

            if (IsIconic(appWindow))
            {
                Console.WriteLine("FAIL: app window was not restored after typing.");
                ok = false;
            }

            if (ok)
            {
                Console.WriteLine("PASS: app, countdown, focus switch, typing and restore all worked.");
            }

            return ok;
        }
        finally
        {
            Cleanup(app, target);
        }
    }

    private static bool RunHotkeyStartScenario(string appExe, string targetExe)
    {
        Console.WriteLine();
        Console.WriteLine("[Scenario 2] global start hotkey while the target keeps focus");
        string resultFile = Path.Combine(s_tests, "target-result-hotkey.txt");
        Process app;
        Process target;
        IntPtr appWindow;
        IntPtr targetWindow;
        LaunchBoth(appExe, targetExe, resultFile, out app, out target, out appWindow, out targetWindow);
        try
        {
            if (!FocusWindow(targetWindow))
            {
                Console.WriteLine("FAIL: could not focus the target window.");
                return false;
            }

            string hint = WaitForStartHint(appWindow, 3000);
            if (hint == null)
            {
                Console.WriteLine("FAIL: no global start hotkey was registered. App labels: " +
                                  string.Join(" | ", ChildTexts(appWindow).ToArray()));
                return false;
            }

            Console.WriteLine("  idle start hint: " + hint);

            IntPtr inputBox = FindMultilineEdit(appWindow);
            if (inputBox == IntPtr.Zero || !SetText(inputBox, HotkeyText))
            {
                Console.WriteLine("FAIL: could not find/populate the app's input TextBox.");
                return false;
            }

            Thread.Sleep(250);
            if (!FocusWindow(targetWindow))
            {
                Console.WriteLine("FAIL: could not keep the target window focused before the hotkey.");
                return false;
            }

            Console.WriteLine("  foreground before hotkey: " + ForegroundTitle());

            if (hint.IndexOf("Ctrl+Alt+S", StringComparison.Ordinal) >= 0)
            {
                Console.WriteLine("  pressing Ctrl+Alt+S (F9 fallback)...");
                SendKeyCombo(VK_CONTROL, VK_MENU, VK_S);
            }
            else
            {
                Console.WriteLine("  pressing F9...");
                SendKeyTap(VK_F9);
            }

            string status = WaitForFinishStatus(appWindow, 15000);
            Console.WriteLine("  app status: " + (status ?? "<none>"));
            Thread.Sleep(500);

            string expected = Normalize(HotkeyText);
            string actual = Normalize(ReadAllTextRetry(resultFile) ?? string.Empty);
            Console.WriteLine("  expected length: " + expected.Length + ", target length: " + actual.Length);

            bool ok = true;
            if (status == null || !status.StartsWith("输入完成", StringComparison.Ordinal))
            {
                Console.WriteLine("FAIL: hotkey-started typing did not report completion.");
                ok = false;
            }

            if (actual != expected)
            {
                Console.WriteLine("FAIL: target contents do not match the hotkey-started input.");
                Console.WriteLine("  expected escaped: " + Escape(expected));
                Console.WriteLine("  actual   escaped: " + Escape(actual));
                ok = false;
            }

            if (IsIconic(appWindow))
            {
                Console.WriteLine("FAIL: app window was not restored after hotkey-started typing.");
                ok = false;
            }

            if (ok)
            {
                Console.WriteLine("PASS: typing started from a global hotkey without moving focus off the target.");
            }

            return ok;
        }
        finally
        {
            Cleanup(app, target);
        }
    }

    private static bool RunStopScenario(string appExe, string targetExe)
    {
        Console.WriteLine();
        Console.WriteLine("[Scenario 3] F8 stops typing mid-way");
        string resultFile = Path.Combine(s_tests, "target-result-stop.txt");

        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < 30; i++)
        {
            builder.Append("停止测试中，请稍候。");
        }

        string input = builder.ToString();
        Process app;
        Process target;
        IntPtr appWindow;
        IntPtr targetWindow;
        LaunchBoth(appExe, targetExe, resultFile, out app, out target, out appWindow, out targetWindow);
        try
        {
            if (!FocusWindow(targetWindow) || !FocusWindow(appWindow))
            {
                Console.WriteLine("FAIL: could not focus the test windows.");
                return false;
            }

            IntPtr inputBox = FindMultilineEdit(appWindow);
            if (inputBox == IntPtr.Zero || !SetText(inputBox, input))
            {
                Console.WriteLine("FAIL: could not find/populate the app's input TextBox.");
                return false;
            }

            IntPtr startButton = FindButton(appWindow, "开始打字");
            if (startButton == IntPtr.Zero)
            {
                Console.WriteLine("FAIL: could not find the Start button.");
                return false;
            }

            Console.WriteLine("  clicking Start and switching to target...");
            ClickButton(startButton);
            Thread.Sleep(300);
            FocusWindow(targetWindow);

            // Wait until the app has actually sent some characters to the target.
            int partialLength = 0;
            bool timedOut = false;
            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                string partial = ReadAllTextRetry(resultFile);
                if (partial != null)
                {
                    partialLength = Normalize(partial).Length;
                    if (partialLength > 20)
                    {
                        break;
                    }
                }

                Thread.Sleep(60);
            }

            if (partialLength <= 20)
            {
                timedOut = true;
            }

            if (timedOut)
            {
                string earlyStatus = WaitForFinishStatus(appWindow, 500);
                Console.WriteLine("  app status: " + (earlyStatus ?? "<none>"));
                Console.WriteLine("FAIL: typing did not start in the target window, cannot test F8.");
                return false;
            }

            Console.WriteLine("  target already has " + partialLength + " chars; sending F8...");
            SendKeyTap(VK_F8);

            string status = WaitForFinishStatus(appWindow, 8000);
            Console.WriteLine("  app status: " + (status ?? "<none>"));
            Thread.Sleep(500);

            string expected = Normalize(input);
            string actual = Normalize(ReadAllTextRetry(resultFile) ?? string.Empty);
            Console.WriteLine("  expected length: " + expected.Length + ", target length after stop: " + actual.Length);

            bool ok = true;
            if (status == null || !status.StartsWith("已停止输入", StringComparison.Ordinal))
            {
                Console.WriteLine("FAIL: app did not report a user stop.");
                ok = false;
            }

            if (actual.Length >= expected.Length || !expected.StartsWith(actual, StringComparison.Ordinal))
            {
                Console.WriteLine("FAIL: target is not a partial prefix of the input after F8.");
                ok = false;
            }

            if (IsIconic(appWindow))
            {
                Console.WriteLine("FAIL: app window was not restored after stopping.");
                ok = false;
            }

            if (ok)
            {
                Console.WriteLine("PASS: F8 stopped typing and the app restored normally.");
            }

            return ok;
        }
        finally
        {
            Cleanup(app, target);
        }
    }

    private static void LaunchBoth(
        string appExe,
        string targetExe,
        string resultFile,
        out Process app,
        out Process target,
        out IntPtr appWindow,
        out IntPtr targetWindow)
    {
        if (File.Exists(resultFile))
        {
            File.Delete(resultFile);
        }

        target = Launch(targetExe, "\"" + resultFile + "\"");
        targetWindow = WaitForWindow(target, "target", 8000);
        if (targetWindow == IntPtr.Zero)
        {
            throw new InvalidOperationException("target window did not appear");
        }

        Thread.Sleep(400);
        FocusWindow(targetWindow);

        app = Launch(appExe, string.Empty);
        appWindow = WaitForWindow(app, "app", 8000);
        if (appWindow == IntPtr.Zero)
        {
            throw new InvalidOperationException("app window did not appear");
        }

        Thread.Sleep(600);
        Console.WriteLine("  window handles: app=0x" + appWindow.ToInt64().ToString("X") + ", target=0x" + targetWindow.ToInt64().ToString("X"));
        Console.WriteLine("  foreground after launch: " + ForegroundTitle());
    }

    private static Process Launch(string exe, string arguments)
    {
        ProcessStartInfo info = new ProcessStartInfo();
        info.FileName = exe;
        info.Arguments = arguments;
        info.WorkingDirectory = Path.GetDirectoryName(exe);
        info.UseShellExecute = false;
        return Process.Start(info);
    }

    private static IntPtr WaitForWindow(Process process, string name, int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (process.HasExited)
            {
                Console.WriteLine("FAIL: " + name + " process exited early with code " + process.ExitCode + ".");
                return IntPtr.Zero;
            }

            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero)
            {
                return process.MainWindowHandle;
            }

            Thread.Sleep(100);
        }

        return IntPtr.Zero;
    }

    private static void Cleanup(Process app, Process target)
    {
        CloseProcess(target);
        CloseProcess(app);
    }

    private static void CloseProcess(Process process)
    {
        if (process == null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(1500))
                {
                    process.Kill();
                    process.WaitForExit(2000);
                }
            }
        }
        catch (Exception)
        {
        }

        process.Dispose();
    }

    private static IntPtr FindMultilineEdit(IntPtr parent)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, delegate(IntPtr child, IntPtr lParam)
        {
            if (ClassContains(child, "EDIT"))
            {
                long style = GetWindowLongPtr(child, GWL_STYLE).ToInt64();
                if ((style & ES_MULTILINE) != 0)
                {
                    found = child;
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static IntPtr FindButton(IntPtr parent, string text)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, delegate(IntPtr child, IntPtr lParam)
        {
            if (ClassContains(child, "BUTTON") && ControlText(child) == text)
            {
                found = child;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool SetText(IntPtr control, string text)
    {
        SendMessage(control, WM_SETTEXT, IntPtr.Zero, text);
        string readBack = ControlText(control);
        Console.WriteLine("  input set length: " + Normalize(readBack).Length + " (expected " + Normalize(text).Length + ")");
        return Normalize(readBack) == Normalize(text);
    }

    private static string ControlText(IntPtr control)
    {
        int length = (int)SendMessage(control, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
        if (length <= 0)
        {
            return string.Empty;
        }

        StringBuilder builder = new StringBuilder(length + 2);
        SendMessage(control, WM_GETTEXT, new IntPtr(length + 1), builder);
        return builder.ToString();
    }

    private static void ClickButton(IntPtr button)
    {
        SendMessage(button, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
    }

    private static string WaitForFinishStatus(IntPtr appWindow, int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            foreach (string text in ChildTexts(appWindow))
            {
                if (text.StartsWith("输入完成", StringComparison.Ordinal) ||
                    text.StartsWith("已停止输入", StringComparison.Ordinal) ||
                    text.StartsWith("已自动停止", StringComparison.Ordinal) ||
                    text.StartsWith("发送键盘事件失败", StringComparison.Ordinal) ||
                    text.StartsWith("发生未预期", StringComparison.Ordinal))
                {
                    return text;
                }
            }

            Thread.Sleep(80);
        }

        return null;
    }

    private static string WaitForStartHint(IntPtr appWindow, int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            foreach (string text in ChildTexts(appWindow))
            {
                if (text.IndexOf("全局开始", StringComparison.Ordinal) >= 0 &&
                    text.IndexOf("停止", StringComparison.Ordinal) >= 0)
                {
                    return text;
                }
            }

            Thread.Sleep(80);
        }

        return null;
    }

    private static List<string> ChildTexts(IntPtr parent)
    {
        List<string> texts = new List<string>();
        EnumChildWindows(parent, delegate(IntPtr child, IntPtr lParam)
        {
            string text = ControlText(child);
            if (text.Length > 0)
            {
                texts.Add(text);
            }

            return true;
        }, IntPtr.Zero);
        return texts;
    }

    private static string WindowText(IntPtr hWnd)
    {
        StringBuilder builder = new StringBuilder(2048);
        GetWindowText(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }

    private static bool ClassContains(IntPtr hWnd, string part)
    {
        StringBuilder builder = new StringBuilder(256);
        GetClassName(hWnd, builder, builder.Capacity);
        return builder.ToString().IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool FocusWindow(IntPtr hWnd)
    {
        ShowWindow(hWnd, SW_RESTORE);
        SetForegroundWindow(hWnd);
        Thread.Sleep(250);
        if (GetForegroundWindow() == hWnd)
        {
            return true;
        }

        // Make this process eligible to set the foreground window: send an Alt tap.
        SendKeyTap(VK_MENU);
        Thread.Sleep(80);
        SetForegroundWindow(hWnd);
        Thread.Sleep(250);
        if (GetForegroundWindow() == hWnd)
        {
            return true;
        }

        // Last resort: attach the input queues of the foreground and target threads.
        uint currentThread = GetCurrentThreadId();
        uint unused;
        MSG msg;
        PeekMessage(out msg, IntPtr.Zero, 0, 0, PM_NOREMOVE);

        uint foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out unused);
        uint targetThread = GetWindowThreadProcessId(hWnd, out unused);
        AttachThreadInput(currentThread, foregroundThread, true);
        AttachThreadInput(currentThread, targetThread, true);
        SetForegroundWindow(hWnd);
        Thread.Sleep(250);
        AttachThreadInput(currentThread, targetThread, false);
        AttachThreadInput(currentThread, foregroundThread, false);

        return GetForegroundWindow() == hWnd;
    }

    private static string ForegroundTitle()
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return "<none>";
        }

        return "0x" + foreground.ToInt64().ToString("X") + " \"" + WindowText(foreground) + "\"";
    }

    private static void SendKeyTap(byte virtualKey)
    {
        byte scanCode = (byte)MapVirtualKey(virtualKey, 0);
        keybd_event(virtualKey, scanCode, 0, UIntPtr.Zero);
        Thread.Sleep(30);
        keybd_event(virtualKey, scanCode, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static void SendKeyCombo(params byte[] virtualKeys)
    {
        for (int i = 0; i < virtualKeys.Length; i++)
        {
            byte virtualKey = virtualKeys[i];
            byte scanCode = (byte)MapVirtualKey(virtualKey, 0);
            keybd_event(virtualKey, scanCode, 0, UIntPtr.Zero);
            Thread.Sleep(30);
        }

        for (int i = virtualKeys.Length - 1; i >= 0; i--)
        {
            byte virtualKey = virtualKeys[i];
            byte scanCode = (byte)MapVirtualKey(virtualKey, 0);
            keybd_event(virtualKey, scanCode, KEYEVENTF_KEYUP, UIntPtr.Zero);
            Thread.Sleep(30);
        }
    }

    private static string ReadAllTextRetry(string path)
    {
        for (int i = 0; i < 8; i++)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (IOException)
            {
                Thread.Sleep(60);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(60);
            }
        }

        return null;
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private static string Escape(string text)
    {
        return text.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
    }
}
