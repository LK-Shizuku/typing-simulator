using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using TypingSimulator;

internal static class SendInputTest
{
    private const string InputText =
        "Hello, 世界！123\r\n" +
        "第二行：中文、English mixed text.\n" +
        "特殊符号：@#$%^&*()_+-=[]{}|;':\",./<>?\r" +
        "全角标点：，。！？；：“”‘’（）【】《》\n" +
        "Emoji：😀🚀 𠮷\n" +
        "Tab:\tX\n" +
        "前后空格：[  中间  ]\r\n" +
        "最后一行。";

    private static readonly uint OwnPid = GetOwnPid();
    private static string s_actual;
    private static TypeResult s_result;
    private static string s_setupError;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.WriteLine("TypingEngine real SendInput test");
        Console.WriteLine("Target process must be foreground before any key is sent.");

        Form form = new Form();
        form.Text = "模拟打字机 — 输入测试（自动关闭）";
        form.StartPosition = FormStartPosition.CenterScreen;
        form.ClientSize = new Size(520, 210);
        form.TopMost = true;
        form.ShowInTaskbar = true;

        TextBox box = new TextBox();
        box.Multiline = true;
        box.Dock = DockStyle.Fill;
        box.AcceptsReturn = true;
        box.AcceptsTab = true;
        box.ScrollBars = ScrollBars.Vertical;
        box.Font = new Font("Microsoft YaHei UI", 11F);
        form.Controls.Add(box);

        form.Shown += delegate
        {
            form.Activate();
            box.Focus();
            Thread worker = new Thread(new ThreadStart(delegate { RunWorker(form, box); }));
            worker.IsBackground = true;
            worker.Start();
        };

        Application.Run(form);

        if (s_setupError != null)
        {
            Console.WriteLine("FAIL: " + s_setupError);
            return 2;
        }

        if (s_result == null)
        {
            Console.WriteLine("FAIL: no typing result was produced.");
            return 3;
        }

        string expected = Normalize(InputText);
        string actual = Normalize(s_actual ?? string.Empty);
        bool pass = s_result.Reason == TypeStopReason.Completed && expected == actual;

        Console.WriteLine("Engine reason: " + s_result.Reason);
        Console.WriteLine("Typed characters: " + s_result.TypedCharacters + " / " + Normalize(InputText).Length);
        if (s_result.ErrorMessage != null)
        {
            Console.WriteLine("Error: " + s_result.ErrorMessage);
        }

        Console.WriteLine("Expected escaped: " + Escape(expected));
        Console.WriteLine("Actual   escaped: " + Escape(actual));

        if (!pass)
        {
            int limit = Math.Min(expected.Length, actual.Length);
            int diff = -1;
            for (int i = 0; i < limit; i++)
            {
                if (expected[i] != actual[i])
                {
                    diff = i;
                    break;
                }
            }

            if (diff < 0 && expected.Length != actual.Length)
            {
                diff = limit;
            }

            if (diff >= 0)
            {
                Console.WriteLine("First difference at index " + diff);
                if (diff < expected.Length)
                {
                    Console.WriteLine("  expected U+" + ((int)expected[diff]).ToString("X4") + " (" + ShowChar(expected[diff]) + ")");
                }
                else
                {
                    Console.WriteLine("  expected ended");
                }

                if (diff < actual.Length)
                {
                    Console.WriteLine("  actual   U+" + ((int)actual[diff]).ToString("X4") + " (" + ShowChar(actual[diff]) + ")");
                }
                else
                {
                    Console.WriteLine("  actual ended");
                }
            }

            Console.WriteLine("FAIL: text typed through SendInput does not match input.");
            return 1;
        }

        Console.WriteLine("PASS: every character was delivered to the focused TextBox by simulated keyboard input.");
        return 0;
    }

    private static void RunWorker(Form form, TextBox box)
    {
        try
        {
            // Focus must be verified on the UI thread before injecting a single key.
            bool ready = false;
            for (int i = 0; i < 30 && !ready; i++)
            {
                Thread.Sleep(100);
                try
                {
                    ready = (bool)form.Invoke(new Func<bool>(delegate
                    {
                        form.Activate();
                        box.Focus();
                        return box.Focused && GetForegroundWindow() == form.Handle;
                    }));
                }
                catch (Exception)
                {
                    ready = false;
                }
            }

            if (!ready)
            {
                s_setupError = "could not make the test window foreground/focused; no keys were sent.";
                form.BeginInvoke(new Action(delegate { form.Close(); }));
                return;
            }

            Thread.Sleep(200);

            TypeResult result = TypingEngine.TypeText(
                InputText,
                2,
                CancellationToken.None,
                delegate { return !IsOwnProcessForeground(); });

            // SendInput queues messages asynchronously; let the UI thread finish
            // processing the last key before reading TextBox.Text.
            Thread.Sleep(250);

            form.BeginInvoke(new Action(delegate
            {
                s_result = result;
                s_actual = box.Text;
                form.Close();
            }));
        }
        catch (Exception ex)
        {
            s_setupError = ex.GetType().Name + ": " + ex.Message;
            try
            {
                form.BeginInvoke(new Action(delegate { form.Close(); }));
            }
            catch (Exception)
            {
            }
        }
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private static string Escape(string text)
    {
        return text.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
    }

    private static string ShowChar(char ch)
    {
        if (char.IsControl(ch))
        {
            return "control";
        }

        return ch.ToString();
    }

    private static uint GetOwnPid()
    {
        using (Process process = Process.GetCurrentProcess())
        {
            return (uint)process.Id;
        }
    }

    private static bool IsOwnProcessForeground()
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        uint pid;
        GetWindowThreadProcessId(foreground, out pid);
        return pid == OwnPid;
    }
}
