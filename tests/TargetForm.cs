using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

/// <summary>
/// A separate process used as the keyboard input target for the integration test.
/// It mirrors its TextBox contents to the file given as the first argument.
/// </summary>
internal static class TargetForm
{
    private static TextBox s_box;
    private static string s_resultPath;
    private static string s_lastText;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            return 2;
        }

        s_resultPath = args[0];

        Form form = new Form();
        form.Text = "模拟打字机 — 输入目标（测试窗口）";
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(30, 30);
        form.ClientSize = new Size(560, 430);
        form.BackColor = Color.White;

        s_box = new TextBox();
        s_box.Multiline = true;
        s_box.Dock = DockStyle.Fill;
        s_box.AcceptsReturn = true;
        s_box.AcceptsTab = true;
        s_box.WordWrap = true;
        s_box.ScrollBars = ScrollBars.Vertical;
        s_box.Font = new Font("Microsoft YaHei UI", 12F);
        form.Controls.Add(s_box);

        Timer timer = new Timer();
        timer.Interval = 80;
        timer.Tick += delegate { Flush(); };
        timer.Start();

        form.Activated += delegate { s_box.Focus(); };
        form.Shown += delegate
        {
            form.Activate();
            s_box.Focus();
            Flush();
        };
        form.FormClosed += delegate { Flush(); };

        Application.Run(form);
        return 0;
    }

    private static void Flush()
    {
        try
        {
            string text = s_box.Text;
            if (text == s_lastText)
            {
                return;
            }

            File.WriteAllText(s_resultPath, text, new UTF8Encoding(false));
            s_lastText = text;
        }
        catch (IOException)
        {
            // 文件正被测试程序读取，下一次计时器触发时会再写。
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
