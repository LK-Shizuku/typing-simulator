using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace TypingSimulator
{
    public enum TypeStopReason
    {
        Completed,
        Cancelled,
        Aborted,
        SendInputFailed
    }

    public sealed class TypeResult
    {
        public TypeStopReason Reason { get; private set; }
        public int TypedCharacters { get; private set; }
        public string ErrorMessage { get; private set; }

        public TypeResult(TypeStopReason reason, int typedCharacters, string errorMessage)
        {
            Reason = reason;
            TypedCharacters = typedCharacters;
            ErrorMessage = errorMessage;
        }
    }

    /// <summary>
    /// 使用 Win32 SendInput 逐字符模拟键盘输入。
    /// 普通字符走 KEYEVENTF_UNICODE 键盘事件，不使用剪贴板，也不使用 SendKeys。
    /// </summary>
    public static class TypingEngine
    {
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const ushort VK_RETURN = 0x0D;

        private static readonly int InputSize = Marshal.SizeOf(typeof(INPUT));

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        // 显式布局保证 INPUT 在 32/64 位系统上与 Win32 的定义大小一致。
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
            [FieldOffset(0)]
            public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        /// <summary>
        /// 逐字符发送键盘事件。
        /// </summary>
        /// <param name="text">要键入的文本；CRLF、CR 会被规范化为一次回车。</param>
        /// <param name="delayMs">相邻字符之间的等待毫秒数，可以为 0。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <param name="abortCheck">每个字符前调用；返回 true 时立即中止。可为 null。</param>
        public static TypeResult TypeText(string text, int delayMs, CancellationToken cancellationToken, Func<bool> abortCheck)
        {
            if (text == null)
            {
                throw new ArgumentNullException("text");
            }

            if (delayMs < 0)
            {
                delayMs = 0;
            }

            // 目标程序通常把 CRLF 当作一次换行，这里统一成 '\n' 后发送一次回车。
            string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            WaitHandle waitHandle = cancellationToken.WaitHandle;
            int typed = 0;

            for (int i = 0; i < normalized.Length; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return new TypeResult(TypeStopReason.Cancelled, typed, null);
                }

                if (abortCheck != null && abortCheck())
                {
                    return new TypeResult(TypeStopReason.Aborted, typed, null);
                }

                char ch = normalized[i];
                bool sent;

                if (ch == '\n')
                {
                    // 换行用真正的回车键事件，兼容性比发送 Unicode 换行符好。
                    sent = SendVirtualKey(VK_RETURN);
                }
                else
                {
                    // 其他字符（包括中文、全角标点、Emoji 的 UTF-16 代理项、Tab）
                    // 都作为 Unicode 键盘字符事件发送，不受当前键盘布局或输入法影响。
                    sent = SendUnicodeCharacter(ch);
                }

                if (!sent)
                {
                    int errorCode = Marshal.GetLastWin32Error();
                    string detail = errorCode == 0
                        ? "系统没有返回错误码，通常是被更高权限的窗口拦截。"
                        : "Win32 错误码：" + errorCode + "。";
                    string message = "发送键盘事件失败。若目标窗口以管理员身份运行，请右键本程序并选择“以管理员身份运行”。" + detail;
                    return new TypeResult(TypeStopReason.SendInputFailed, typed, message);
                }

                typed++;

                if (delayMs > 0 && i < normalized.Length - 1)
                {
                    if (waitHandle.WaitOne(delayMs))
                    {
                        return new TypeResult(TypeStopReason.Cancelled, typed, null);
                    }
                }
            }

            return new TypeResult(TypeStopReason.Completed, typed, null);
        }

        private static bool SendUnicodeCharacter(char ch)
        {
            INPUT[] inputs = new INPUT[2];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = 0;
            inputs[0].U.ki.wScan = (ushort)ch;
            inputs[0].U.ki.dwFlags = KEYEVENTF_UNICODE;
            inputs[0].U.ki.time = 0;
            inputs[0].U.ki.dwExtraInfo = IntPtr.Zero;

            inputs[1] = inputs[0];
            inputs[1].U.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;

            return SendInput((uint)inputs.Length, inputs, InputSize) == inputs.Length;
        }

        private static bool SendVirtualKey(ushort virtualKey)
        {
            ushort scanCode = (ushort)MapVirtualKey(virtualKey, 0);
            INPUT[] inputs = new INPUT[2];

            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = virtualKey;
            inputs[0].U.ki.wScan = scanCode;
            inputs[0].U.ki.dwFlags = 0;
            inputs[0].U.ki.time = 0;
            inputs[0].U.ki.dwExtraInfo = IntPtr.Zero;

            inputs[1] = inputs[0];
            inputs[1].U.ki.dwFlags = KEYEVENTF_KEYUP;

            return SendInput((uint)inputs.Length, inputs, InputSize) == inputs.Length;
        }
    }
}
