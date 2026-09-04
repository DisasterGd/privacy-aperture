using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal enum WakeInputKind
    {
        Keyboard = 1,
        MouseButton = 2
    }

    internal sealed class WakeInputEventArgs : EventArgs
    {
        public WakeInputEventArgs(WakeInputKind kind)
        {
            Kind = kind;
        }

        public WakeInputKind Kind { get; private set; }
    }

    internal sealed class InputWakeMonitor : NativeWindow, IDisposable
    {
        private const int WakeMessage = 0x8001;
        private const int StopMouseHookMessage = 0x8002;
        private const int StopKeyboardHookMessage = 0x8003;
        private const int KeyboardHookId = 13;
        private const int MouseHookId = 14;
        private const int KeyDownMessage = 0x0100;
        private const int KeyUpMessage = 0x0101;
        private const int SystemKeyDownMessage = 0x0104;
        private const int SystemKeyUpMessage = 0x0105;
        private const int LeftButtonDownMessage = 0x0201;
        private const int LeftButtonUpMessage = 0x0202;
        private const int RightButtonDownMessage = 0x0204;
        private const int RightButtonUpMessage = 0x0205;
        private const int MiddleButtonDownMessage = 0x0207;
        private const int MiddleButtonUpMessage = 0x0208;
        private const int ExtraButtonDownMessage = 0x020B;
        private const int ExtraButtonUpMessage = 0x020C;

        private readonly HookProcedure keyboardProcedure;
        private readonly HookProcedure mouseProcedure;
        private IntPtr keyboardHook;
        private IntPtr mouseHook;
        private int wakePosted;
        private int pendingMouseUpMessage;
        private int stopMouseHookWhenReleased;
        private readonly bool[] suppressedKeys = new bool[256];
        private int suppressedKeyCount;
        private int suppressKeyboardInput;
        private int stopKeyboardHookWhenReleased;

        public InputWakeMonitor()
        {
            CreateParams parameters = new CreateParams();
            parameters.Caption = "PrivacyApertureWakeInput";
            parameters.Parent = NativeMethods.HWND_MESSAGE;
            CreateHandle(parameters);
            keyboardProcedure = KeyboardHook;
            mouseProcedure = MouseHook;
        }

        public event EventHandler<WakeInputEventArgs> WakeRequested;

        public bool Active { get; private set; }

        public bool Start()
        {
            if (Active)
            {
                return true;
            }

            if (keyboardHook != IntPtr.Zero || mouseHook != IntPtr.Zero)
            {
                Stop();
            }

            Interlocked.Exchange(ref wakePosted, 0);
            Interlocked.Exchange(ref pendingMouseUpMessage, 0);
            Interlocked.Exchange(ref stopMouseHookWhenReleased, 0);
            ClearKeyboardSuppression();

            IntPtr module = GetModuleHandle(null);
            keyboardHook = SetWindowsHookEx(KeyboardHookId, keyboardProcedure, module, 0);
            mouseHook = SetWindowsHookEx(MouseHookId, mouseProcedure, module, 0);
            if (keyboardHook == IntPtr.Zero || mouseHook == IntPtr.Zero)
            {
                Stop();
                return false;
            }

            Active = true;
            return true;
        }

        public void Stop()
        {
            Active = false;
            Interlocked.Exchange(ref wakePosted, 0);
            Interlocked.Exchange(ref pendingMouseUpMessage, 0);
            Interlocked.Exchange(ref stopMouseHookWhenReleased, 0);
            StopKeyboardHook();
            StopMouseHook();
            ClearKeyboardSuppression();
        }

        public void StopAfterWake()
        {
            Active = false;
            Interlocked.Exchange(ref wakePosted, 0);
            if (Volatile.Read(ref suppressedKeyCount) == 0)
            {
                StopKeyboardHook();
            }
            else
            {
                Interlocked.Exchange(ref stopKeyboardHookWhenReleased, 1);
                if (Volatile.Read(ref suppressedKeyCount) == 0)
                {
                    StopKeyboardHook();
                }
            }
            if (mouseHook == IntPtr.Zero)
            {
                return;
            }

            if (Volatile.Read(ref pendingMouseUpMessage) == 0)
            {
                StopMouseHook();
                return;
            }

            Interlocked.Exchange(ref stopMouseHookWhenReleased, 1);
            if (Volatile.Read(ref pendingMouseUpMessage) == 0)
            {
                StopMouseHook();
            }
        }

        private void StopKeyboardHook()
        {
            Interlocked.Exchange(ref stopKeyboardHookWhenReleased, 0);
            if (keyboardHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(keyboardHook);
                keyboardHook = IntPtr.Zero;
            }
        }

        private void StopMouseHook()
        {
            Interlocked.Exchange(ref stopMouseHookWhenReleased, 0);
            if (mouseHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(mouseHook);
                mouseHook = IntPtr.Zero;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WakeMessage)
            {
                Interlocked.Exchange(ref wakePosted, 0);
                EventHandler<WakeInputEventArgs> handler = WakeRequested;
                if (Active && handler != null)
                {
                    handler(this, new WakeInputEventArgs((WakeInputKind)message.WParam.ToInt32()));
                }
            }
            else if (message.Msg == StopMouseHookMessage &&
                     Volatile.Read(ref pendingMouseUpMessage) == 0)
            {
                StopMouseHook();
            }
            else if (message.Msg == StopKeyboardHookMessage &&
                     Volatile.Read(ref suppressedKeyCount) == 0)
            {
                StopKeyboardHook();
            }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            Stop();
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }

        private IntPtr KeyboardHook(int code, IntPtr message, IntPtr data)
        {
            int messageId = message.ToInt32();
            if (code >= 0 && IsKeyboardMessage(messageId))
            {
                if (Active && IsKeyDownMessage(messageId))
                {
                    if (Interlocked.CompareExchange(ref suppressKeyboardInput, 1, 0) == 0)
                    {
                        QueueWake(WakeInputKind.Keyboard);
                    }
                    MarkKeyDown(GetVirtualKey(data));
                    return new IntPtr(1);
                }

                if (Volatile.Read(ref suppressKeyboardInput) != 0)
                {
                    if (IsKeyDownMessage(messageId))
                    {
                        // Keep swallowing keys pressed while the wake message is
                        // being dispatched as well. This matters for fast
                        // modifier combinations (for example Ctrl+Alt+F):
                        // every swallowed key must remain tracked until its own
                        // key-up arrives, otherwise the hook could be removed
                        // while a later key-up is still in flight.
                        MarkKeyDown(GetVirtualKey(data));
                    }
                    else if (IsKeyUpMessage(messageId))
                    {
                        MarkKeyUp(GetVirtualKey(data));
                    }
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(keyboardHook, code, message, data);
        }

        private static bool IsKeyboardMessage(int message)
        {
            return message == KeyDownMessage ||
                   message == KeyUpMessage ||
                   message == SystemKeyDownMessage ||
                   message == SystemKeyUpMessage;
        }

        private static bool IsKeyDownMessage(int message)
        {
            return message == KeyDownMessage || message == SystemKeyDownMessage;
        }

        private static bool IsKeyUpMessage(int message)
        {
            return message == KeyUpMessage || message == SystemKeyUpMessage;
        }

        private static int GetVirtualKey(IntPtr data)
        {
            return data == IntPtr.Zero ? -1 : Marshal.ReadInt32(data);
        }

        private void MarkKeyDown(int virtualKey)
        {
            if (virtualKey < 0 || virtualKey >= suppressedKeys.Length || suppressedKeys[virtualKey])
            {
                return;
            }
            suppressedKeys[virtualKey] = true;
            Interlocked.Increment(ref suppressedKeyCount);
        }

        private void MarkKeyUp(int virtualKey)
        {
            if (virtualKey >= 0 && virtualKey < suppressedKeys.Length && suppressedKeys[virtualKey])
            {
                suppressedKeys[virtualKey] = false;
                if (Interlocked.Decrement(ref suppressedKeyCount) == 0 &&
                    Volatile.Read(ref stopKeyboardHookWhenReleased) != 0)
                {
                    PostMessage(Handle, StopKeyboardHookMessage, IntPtr.Zero, IntPtr.Zero);
                }
            }
        }

        private void ClearKeyboardSuppression()
        {
            Array.Clear(suppressedKeys, 0, suppressedKeys.Length);
            Interlocked.Exchange(ref suppressedKeyCount, 0);
            Interlocked.Exchange(ref suppressKeyboardInput, 0);
            Interlocked.Exchange(ref stopKeyboardHookWhenReleased, 0);
        }

        private IntPtr MouseHook(int code, IntPtr message, IntPtr data)
        {
            int messageId = message.ToInt32();
            if (code >= 0)
            {
                int matchingUpMessage = GetMatchingButtonUpMessage(messageId);
                if (Active && matchingUpMessage != 0)
                {
                    if (Interlocked.CompareExchange(
                            ref pendingMouseUpMessage,
                            matchingUpMessage,
                            0) == 0)
                    {
                        QueueWake(WakeInputKind.MouseButton);
                    }
                    return new IntPtr(1);
                }

                int pendingUp = Volatile.Read(ref pendingMouseUpMessage);
                if (pendingUp != 0 && IsButtonUpMessage(messageId))
                {
                    if (messageId == pendingUp)
                    {
                        Interlocked.CompareExchange(ref pendingMouseUpMessage, 0, pendingUp);
                        if (Volatile.Read(ref stopMouseHookWhenReleased) != 0)
                        {
                            PostMessage(Handle, StopMouseHookMessage, IntPtr.Zero, IntPtr.Zero);
                        }
                    }
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(mouseHook, code, message, data);
        }

        private static int GetMatchingButtonUpMessage(int downMessage)
        {
            switch (downMessage)
            {
                case LeftButtonDownMessage: return LeftButtonUpMessage;
                case RightButtonDownMessage: return RightButtonUpMessage;
                case MiddleButtonDownMessage: return MiddleButtonUpMessage;
                case ExtraButtonDownMessage: return ExtraButtonUpMessage;
                default: return 0;
            }
        }

        private static bool IsButtonUpMessage(int message)
        {
            return message == LeftButtonUpMessage ||
                   message == RightButtonUpMessage ||
                   message == MiddleButtonUpMessage ||
                   message == ExtraButtonUpMessage;
        }

        private void QueueWake(WakeInputKind kind)
        {
            if (Interlocked.Exchange(ref wakePosted, 1) == 0)
            {
                if (!PostMessage(Handle, WakeMessage, new IntPtr((int)kind), IntPtr.Zero))
                {
                    Interlocked.Exchange(ref wakePosted, 0);
                }
            }
        }

        private delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int hookId, HookProcedure procedure, IntPtr module, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string moduleName);
    }
}
