using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TypingSimulator
{
    public sealed class MainForm : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const int StartHotkeyF9Id = 0x5457;
        private const int StartHotkeyComboId = 0x5456;
        private const int StopHotkeyId = 0x5459;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;

        private static readonly Color Accent = Color.FromArgb(37, 99, 235);
        private static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
        private static readonly Color AccentDarker = Color.FromArgb(30, 64, 175);
        private static readonly Color PageColor = Color.FromArgb(246, 248, 252);
        private static readonly Color TextColor = Color.FromArgb(31, 41, 55);
        private static readonly Color SubtleColor = Color.FromArgb(100, 116, 139);
        private static readonly Color SuccessColor = Color.FromArgb(21, 128, 61);
        private static readonly Color WarningColor = Color.FromArgb(180, 83, 9);
        private static readonly Color ErrorColor = Color.FromArgb(185, 28, 28);
        private static readonly uint OwnProcessId = GetOwnProcessId();

        private TextBox _input;
        private NumericUpDown _delay;
        private NumericUpDown _countdown;
        private CheckBox _minimize;
        private CheckBox _enableStartHotkey;
        private Button _startButton;
        private Button _stopButton;
        private Button _clearButton;
        private Label _statusLabel;
        private Label _hintLabel;
        private Label _countLabel;
        private ToolTip _toolTip;

        private CancellationTokenSource _cts;
        private Thread _worker;
        private bool _busy;
        private bool _weMinimized;
        private bool _startHotkeyF9Registered;
        private bool _startHotkeyComboRegistered;
        private string _startHotkeyName;
        private bool _stopHotkeyRegistered;
        private string _stopHotkeyName;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        public MainForm()
        {
            Text = "模拟打字机";
            Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;
            AutoScaleDimensions = new SizeF(7F, 17F);
            BackColor = PageColor;
            ForeColor = TextColor;
            ClientSize = new Size(840, 620);
            MinimumSize = new Size(640, 500);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                // 使用系统默认图标即可。
            }

            BuildUi();

            KeyDown += MainFormKeyDown;
            Load += delegate { UpdateStartHotkeyRegistration(); };
            Shown += delegate { _input.Focus(); };
        }

        private static uint GetOwnProcessId()
        {
            using (Process process = Process.GetCurrentProcess())
            {
                return (uint)process.Id;
            }
        }

        private void BuildUi()
        {
            SuspendLayout();

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(24, 20, 24, 16);
            root.ColumnCount = 1;
            root.RowCount = 6;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 标题区
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.AutoSize = true;
            header.ColumnCount = 1;
            header.RowCount = 2;
            header.Margin = new Padding(0, 0, 0, 14);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label title = new Label();
            title.Text = "模拟打字机";
            title.AutoSize = true;
            title.Font = new Font(Font.FontFamily, 19F, FontStyle.Bold);
            title.ForeColor = TextColor;
            title.Margin = new Padding(0, 0, 0, 2);
            header.Controls.Add(title, 0, 0);

            Label subtitle = new Label();
            subtitle.Text = "逐字模拟键盘敲入当前窗口，全程不使用剪贴板。";
            subtitle.AutoSize = true;
            subtitle.ForeColor = SubtleColor;
            subtitle.Margin = new Padding(1, 0, 0, 0);
            header.Controls.Add(subtitle, 0, 1);

            // 文本框标题和字数统计
            TableLayoutPanel inputHeader = new TableLayoutPanel();
            inputHeader.Dock = DockStyle.Fill;
            inputHeader.AutoSize = true;
            inputHeader.ColumnCount = 2;
            inputHeader.RowCount = 1;
            inputHeader.Margin = new Padding(0, 0, 0, 6);
            inputHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            inputHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            inputHeader.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label inputTitle = new Label();
            inputTitle.Text = "要键入的文本";
            inputTitle.AutoSize = true;
            inputTitle.Font = new Font(Font.FontFamily, 10F, FontStyle.Bold);
            inputTitle.ForeColor = TextColor;
            inputTitle.Margin = new Padding(0, 0, 0, 0);
            inputHeader.Controls.Add(inputTitle, 0, 0);

            _countLabel = new Label();
            _countLabel.Text = "0 个字符";
            _countLabel.AutoSize = true;
            _countLabel.ForeColor = SubtleColor;
            _countLabel.Margin = new Padding(0, 1, 2, 0);
            inputHeader.Controls.Add(_countLabel, 1, 0);

            // 文本输入框
            _input = new TextBox();
            _input.Multiline = true;
            _input.AcceptsReturn = true;
            _input.AcceptsTab = false;
            _input.WordWrap = true;
            _input.ScrollBars = ScrollBars.Vertical;
            _input.Dock = DockStyle.Fill;
            _input.BorderStyle = BorderStyle.FixedSingle;
            _input.BackColor = Color.White;
            _input.ForeColor = TextColor;
            _input.Font = new Font(Font.FontFamily, 11.5F, FontStyle.Regular, GraphicsUnit.Point);
            _input.MaxLength = 200000;
            _input.Margin = new Padding(0, 0, 0, 14);
            _input.TextChanged += InputTextChanged;

            // 选项区
            FlowLayoutPanel options = new FlowLayoutPanel();
            options.FlowDirection = FlowDirection.LeftToRight;
            options.WrapContents = true;
            options.AutoSize = true;
            options.Dock = DockStyle.Fill;
            options.Margin = new Padding(0, 0, 0, 12);

            Label delayLabel = new Label();
            delayLabel.Text = "字符间隔（毫秒）";
            delayLabel.AutoSize = true;
            delayLabel.ForeColor = TextColor;
            delayLabel.Margin = new Padding(0, 6, 4, 0);
            options.Controls.Add(delayLabel);

            _delay = new NumericUpDown();
            _delay.Minimum = 0;
            _delay.Maximum = 1000;
            _delay.Increment = 5;
            _delay.Value = 30;
            _delay.Width = 66;
            _delay.TextAlign = HorizontalAlignment.Right;
            _delay.Margin = new Padding(0, 2, 20, 0);
            options.Controls.Add(_delay);

            Label countdownLabel = new Label();
            countdownLabel.Text = "按钮开始倒计时（秒）";
            countdownLabel.AutoSize = true;
            countdownLabel.ForeColor = TextColor;
            countdownLabel.Margin = new Padding(0, 6, 4, 0);
            options.Controls.Add(countdownLabel);

            _countdown = new NumericUpDown();
            _countdown.Minimum = 0;
            _countdown.Maximum = 10;
            _countdown.Value = 3;
            _countdown.Width = 56;
            _countdown.TextAlign = HorizontalAlignment.Right;
            _countdown.Margin = new Padding(0, 2, 20, 0);
            options.Controls.Add(_countdown);
            options.SetFlowBreak(_countdown, true);

            _minimize = new CheckBox();
            _minimize.Text = "打字时最小化本窗口";
            _minimize.AutoSize = true;
            _minimize.Checked = true;
            _minimize.ForeColor = TextColor;
            _minimize.Margin = new Padding(0, 8, 18, 0);
            options.Controls.Add(_minimize);

            _enableStartHotkey = new CheckBox();
            _enableStartHotkey.Text = "启用全局开始热键";
            _enableStartHotkey.AutoSize = true;
            _enableStartHotkey.Checked = true;
            _enableStartHotkey.ForeColor = TextColor;
            _enableStartHotkey.Margin = new Padding(0, 8, 0, 0);
            options.Controls.Add(_enableStartHotkey);
            _enableStartHotkey.CheckedChanged += delegate { UpdateStartHotkeyRegistration(); };

            // 操作按钮区
            TableLayoutPanel actionRow = new TableLayoutPanel();
            actionRow.Dock = DockStyle.Fill;
            actionRow.AutoSize = true;
            actionRow.ColumnCount = 2;
            actionRow.RowCount = 1;
            actionRow.Margin = new Padding(0, 0, 0, 10);
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actionRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.WrapContents = false;
            buttons.AutoSize = true;
            buttons.Margin = new Padding(0, 0, 0, 0);

            _startButton = CreateButton("开始打字", true, 124);
            _startButton.Click += delegate { BeginTyping(); };
            buttons.Controls.Add(_startButton);

            _stopButton = CreateButton("停止", false, 84);
            _stopButton.Enabled = false;
            _stopButton.Click += delegate { StopTyping(); };
            buttons.Controls.Add(_stopButton);

            _clearButton = CreateButton("清空", false, 76);
            _clearButton.Click += delegate { ClearInput(); };
            buttons.Controls.Add(_clearButton);

            actionRow.Controls.Add(buttons, 0, 0);

            _hintLabel = new Label();
            _hintLabel.Text = "Ctrl+Enter 开始 · F8 停止";
            _hintLabel.AutoSize = false;
            _hintLabel.Dock = DockStyle.Fill;
            _hintLabel.TextAlign = ContentAlignment.MiddleRight;
            _hintLabel.ForeColor = SubtleColor;
            _hintLabel.Margin = new Padding(8, 0, 0, 0);
            actionRow.Controls.Add(_hintLabel, 1, 0);

            // 状态栏
            _statusLabel = new Label();
            _statusLabel.Text = "就绪：输入文本后点击“开始打字”，并在倒计时内切换到目标输入框。";
            _statusLabel.AutoSize = true;
            _statusLabel.ForeColor = SubtleColor;
            _statusLabel.Margin = new Padding(0, 0, 0, 0);
            _statusLabel.MaximumSize = new Size(1200, 0);

            root.Controls.Add(header, 0, 0);
            root.Controls.Add(inputHeader, 0, 1);
            root.Controls.Add(_input, 0, 2);
            root.Controls.Add(options, 0, 3);
            root.Controls.Add(actionRow, 0, 4);
            root.Controls.Add(_statusLabel, 0, 5);
            Controls.Add(root);

            _toolTip = new ToolTip();
            _toolTip.AutoPopDelay = 12000;
            _toolTip.InitialDelay = 350;
            _toolTip.ReshowDelay = 100;
            _toolTip.ShowAlways = true;
            _toolTip.SetToolTip(_delay, "相邻两个字符之间的等待时间。数值越小，输入越快；设为 0 表示不等待。");
            _toolTip.SetToolTip(_countdown, "点击“开始打字”后留给您切换到目标输入框的时间。使用全局开始热键时输入会立即开始，不使用这里的倒计时。");
            _toolTip.SetToolTip(_minimize, "开始输入前自动最小化本窗口，让键盘焦点留在目标窗口。");
            _toolTip.SetToolTip(_enableStartHotkey, "勾选后，本程序留在后台时也能开始输入：先点中目标输入框，再按 Ctrl+Alt+S 或 F9。F9 在部分笔记本上需要配合 Fn 使用。");
            _toolTip.SetToolTip(_startButton, "开始模拟键盘输入（本程序在前台时可按 Ctrl+Enter）。也可以让本程序留在后台，点中目标输入框后按全局开始热键，立即开始输入。");
            _toolTip.SetToolTip(_stopButton, "立即停止输入。输入过程中也可以按 F8 停止（F8 被占用时会尝试 F10）。");
            _toolTip.SetToolTip(_statusLabel, "当前状态。");

            ResumeLayout(true);
        }

        private Button CreateButton(string text, bool primary, int width)
        {
            Button button = new Button();
            button.Text = text;
            button.Width = width;
            button.Height = 40;
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.Font = new Font(Font.FontFamily, 10F, primary ? FontStyle.Bold : FontStyle.Regular);
            button.Margin = new Padding(0, 0, 10, 0);

            if (primary)
            {
                button.BackColor = Accent;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = AccentDark;
                button.FlatAppearance.MouseDownBackColor = AccentDarker;
            }
            else
            {
                button.BackColor = Color.White;
                button.ForeColor = TextColor;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(239, 246, 255);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(219, 234, 254);
            }

            return button;
        }

        private void InputTextChanged(object sender, EventArgs e)
        {
            _countLabel.Text = _input.TextLength.ToString("N0") + " 个字符";
        }

        private void MainFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (!_busy)
                {
                    BeginTyping();
                }
            }
        }

        private void ClearInput()
        {
            if (_busy)
            {
                return;
            }

            _input.Clear();
            _input.Focus();
            SetStatus("文本已清空。", SubtleColor);
        }

        private void BeginTyping()
        {
            BeginTyping(false);
        }

        private void BeginTyping(bool startedByHotkey)
        {
            if (_busy)
            {
                return;
            }

            string text = _input.Text;
            if (text.Length == 0)
            {
                // 可能是通过全局热键在后台触发的：把窗口带回前台提示用户。
                if (WindowState == FormWindowState.Minimized)
                {
                    WindowState = FormWindowState.Normal;
                }

                Activate();
                SetStatus("请先在文本框中输入要键入的内容。", WarningColor);
                _input.Focus();
                return;
            }

            int delayMs = (int)_delay.Value;

            // 全局热键通常是在目标输入框已经获得焦点时按下的，不需要再等切换窗口；
            // 立即开始（只留出最小化和焦点稳定的短暂时间）。倒计时只用于按钮方式。
            int countdownSeconds = startedByHotkey ? 0 : (int)_countdown.Value;
            bool autoMinimize = _minimize.Checked;

            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;

            // 只在输入期间占用停止热键，平时不干扰其他程序。
            RegisterStopHotkey();
            ApplyBusy(true);

            _worker = new Thread(new ThreadStart(delegate
            {
                RunTyping(text, delayMs, countdownSeconds, autoMinimize, token);
            }));
            _worker.IsBackground = true;
            _worker.Name = "TypingWorker";
            _worker.Start();
        }

        private void StopTyping()
        {
            CancellationTokenSource cts = _cts;
            if (!_busy || cts == null)
            {
                return;
            }

            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 本次输入刚好已经结束，忽略即可。
            }
        }

        private void UpdateStartHotkeyRegistration()
        {
            if (_busy || _enableStartHotkey == null)
            {
                return;
            }

            UnregisterStartHotkey();

            if (_enableStartHotkey.Checked && IsHandleCreated)
            {
                bool f9 = TryRegisterGlobalHotkey(StartHotkeyF9Id, 0, 0x78);
                bool combo = TryRegisterGlobalHotkey(StartHotkeyComboId, MOD_CONTROL | MOD_ALT, 0x53);

                _startHotkeyF9Registered = f9;
                _startHotkeyComboRegistered = combo;

                if (f9 && combo)
                {
                    _startHotkeyName = "F9 / Ctrl+Alt+S";
                }
                else if (f9)
                {
                    _startHotkeyName = "F9";
                }
                else if (combo)
                {
                    _startHotkeyName = "Ctrl+Alt+S";
                }
            }

            RefreshHintText();
            SetIdleGuidanceStatus();
        }

        private void UnregisterStartHotkey()
        {
            if (_startHotkeyF9Registered)
            {
                if (IsHandleCreated)
                {
                    UnregisterHotKey(Handle, StartHotkeyF9Id);
                }

                _startHotkeyF9Registered = false;
            }

            if (_startHotkeyComboRegistered)
            {
                if (IsHandleCreated)
                {
                    UnregisterHotKey(Handle, StartHotkeyComboId);
                }

                _startHotkeyComboRegistered = false;
            }

            _startHotkeyName = null;
        }

        private void SetIdleGuidanceStatus()
        {
            if (_startHotkeyName != null)
            {
                SetStatus(
                    "就绪：先点中目标输入框，再按 " + _startHotkeyName + " 全局开始；也可点“开始打字”并切换窗口。",
                    SubtleColor);
            }
            else
            {
                SetStatus("就绪：输入文本后点击“开始打字”，并在倒计时内切换到目标输入框。", SubtleColor);
            }
        }

        private void RegisterStopHotkey()
        {
            UnregisterStopHotkey();

            int[] candidates = new int[] { 0x77, 0x79 }; // F8、F10
            string[] names = new string[] { "F8", "F10" };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (TryRegisterGlobalHotkey(StopHotkeyId, 0, (uint)candidates[i]))
                {
                    _stopHotkeyRegistered = true;
                    _stopHotkeyName = names[i];
                    return;
                }
            }

            // F8、F10 都被占用时仍可输入；点击任务栏恢复本窗口即可停止。
            _stopHotkeyName = null;
        }

        private bool TryRegisterGlobalHotkey(int id, uint modifiers, uint virtualKey)
        {
            if (!IsHandleCreated)
            {
                return false;
            }

            bool registered = RegisterHotKey(Handle, id, modifiers | MOD_NOREPEAT, virtualKey);
            if (!registered)
            {
                registered = RegisterHotKey(Handle, id, modifiers, virtualKey);
            }

            return registered;
        }

        private void UnregisterStopHotkey()
        {
            if (_stopHotkeyRegistered)
            {
                if (IsHandleCreated)
                {
                    UnregisterHotKey(Handle, StopHotkeyId);
                }

                _stopHotkeyRegistered = false;
            }

            _stopHotkeyName = null;
        }

        private void RefreshHintText()
        {
            if (_busy)
            {
                if (_stopHotkeyName != null)
                {
                    _hintLabel.Text = "输入中 · 按 " + _stopHotkeyName + " 停止";
                }
                else
                {
                    _hintLabel.Text = "输入中 · 点击任务栏图标恢复窗口可停止";
                }

                return;
            }

            if (_startHotkeyName != null)
            {
                _hintLabel.Text = _startHotkeyName + " 全局开始 · F8 停止";
            }
            else
            {
                _hintLabel.Text = "Ctrl+Enter 开始 · F8 停止";
            }
        }

        private void ApplyBusy(bool busy)
        {
            _busy = busy;
            _startButton.Enabled = !busy;
            _stopButton.Enabled = busy;
            _clearButton.Enabled = !busy;
            _input.ReadOnly = busy;
            _delay.Enabled = !busy;
            _countdown.Enabled = !busy;
            _minimize.Enabled = !busy;
            _enableStartHotkey.Enabled = !busy;
            RefreshHintText();
        }

        private void RunTyping(string text, int delayMs, int countdownSeconds, bool autoMinimize, CancellationToken token)
        {
            try
            {
                for (int remaining = countdownSeconds; remaining > 0; remaining--)
                {
                    if (token.IsCancellationRequested)
                    {
                        PostFinished(new TypeResult(TypeStopReason.Cancelled, 0, null));
                        return;
                    }

                    string message = "倒计时 " + remaining + " 秒，请确保光标在目标输入框内…";
                    PostStatus(message, Accent);

                    if (token.WaitHandle.WaitOne(1000))
                    {
                        PostFinished(new TypeResult(TypeStopReason.Cancelled, 0, null));
                        return;
                    }
                }

                if (token.IsCancellationRequested)
                {
                    PostFinished(new TypeResult(TypeStopReason.Cancelled, 0, null));
                    return;
                }

                if (autoMinimize)
                {
                    PostToUi(new Action(MinimizeForTyping));

                    // 给窗口最小化动画留出时间，让焦点稳定在目标窗口。
                    if (token.WaitHandle.WaitOne(450))
                    {
                        PostFinished(new TypeResult(TypeStopReason.Cancelled, 0, null));
                        return;
                    }
                }

                // 绝不把文字打进自己的窗口：如果焦点仍在本程序，直接停止。
                if (IsOwnProcessForeground())
                {
                    PostFinished(new TypeResult(TypeStopReason.Aborted, 0, null));
                    return;
                }

                string typingMessage = _stopHotkeyName != null
                    ? "正在输入…（按 " + _stopHotkeyName + " 可随时停止）"
                    : "正在输入…（点击任务栏图标恢复本窗口可停止）";
                PostStatus(typingMessage, Accent);

                TypeResult result = TypingEngine.TypeText(text, delayMs, token, IsOwnProcessForeground);
                PostFinished(result);
            }
            catch (Exception ex)
            {
                PostUnexpectedError(ex);
            }
        }

        private void MinimizeForTyping()
        {
            // 通过全局热键从后台开始时，窗口可能本来就已经最小化。
            // 统一标记为“由本次输入控制”，完成后恢复窗口并显示结果。
            _weMinimized = true;

            if (WindowState != FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Minimized;
            }
        }

        private void PostStatus(string text, Color color)
        {
            PostToUi(delegate { SetStatus(text, color); });
        }

        private void PostFinished(TypeResult result)
        {
            PostToUi(delegate { FinishOnUi(result); });
        }

        private void PostUnexpectedError(Exception ex)
        {
            PostToUi(delegate
            {
                FinishOnUi(new TypeResult(
                    TypeStopReason.SendInputFailed,
                    0,
                    "发生未预期的错误：" + ex.Message));
            });
        }

        private void PostToUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }

            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // 窗口正在关闭或已经关闭（ObjectDisposedException 也是它的子类）。
            }
        }

        private void FinishOnUi(TypeResult result)
        {
            if (!_busy)
            {
                return;
            }

            UnregisterStopHotkey();

            CancellationTokenSource cts = _cts;
            _cts = null;
            if (cts != null)
            {
                cts.Dispose();
            }

            if (_weMinimized)
            {
                _weMinimized = false;
                if (WindowState == FormWindowState.Minimized)
                {
                    WindowState = FormWindowState.Normal;
                }

                Activate();
            }

            ApplyBusy(false);

            string message;
            Color color;
            string typedText = result.TypedCharacters.ToString("N0");

            switch (result.Reason)
            {
                case TypeStopReason.Completed:
                    message = "输入完成：已键入 " + typedText + " 个字符。";
                    color = SuccessColor;
                    break;

                case TypeStopReason.Cancelled:
                    message = "已停止输入：已键入 " + typedText + " 个字符。";
                    color = WarningColor;
                    break;

                case TypeStopReason.Aborted:
                    if (result.TypedCharacters == 0)
                    {
                        message = "已自动停止：当前焦点仍在本程序窗口，请在倒计时内切换到目标输入框后重试。";
                    }
                    else
                    {
                        message = "已自动停止：焦点回到了本程序，已键入 " + typedText + " 个字符。";
                    }

                    color = WarningColor;
                    break;

                default:
                    message = result.ErrorMessage ?? "发送键盘事件失败。";
                    message = message + "（已键入 " + typedText + " 个字符）";
                    color = ErrorColor;
                    break;
            }

            SetStatus(message, color);
        }

        private void SetStatus(string text, Color color)
        {
            _statusLabel.Text = text;
            _statusLabel.ForeColor = color;
        }

        private static bool IsOwnProcessForeground()
        {
            IntPtr foregroundWindow = GetForegroundWindow();
            if (foregroundWindow == IntPtr.Zero)
            {
                return false;
            }

            uint processId;
            GetWindowThreadProcessId(foregroundWindow, out processId);
            return processId == OwnProcessId;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int hotkeyId = m.WParam.ToInt32();
                if (hotkeyId == StartHotkeyF9Id || hotkeyId == StartHotkeyComboId)
                {
                    if (!_busy)
                    {
                        BeginTyping(true);
                    }

                    return;
                }

                if (hotkeyId == StopHotkeyId)
                {
                    StopTyping();
                    return;
                }
            }

            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy)
            {
                StopTyping();
            }

            UnregisterStartHotkey();
            UnregisterStopHotkey();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnregisterStartHotkey();
                UnregisterStopHotkey();

                CancellationTokenSource cts = _cts;
                _cts = null;
                if (cts != null)
                {
                    try
                    {
                        cts.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }

                    cts.Dispose();
                }

                if (_toolTip != null)
                {
                    _toolTip.Dispose();
                    _toolTip = null;
                }
            }

            base.Dispose(disposing);
        }
    }
}
