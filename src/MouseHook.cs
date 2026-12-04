using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PokerStreamSlots;

/// <summary>
/// Глобален low-level mouse hook. Callback-ът се вика на UI нишката (тази, която е инсталирала hook-а),
/// затова handler-ите трябва да са бързи — тежката работа се пуска с BeginInvoke.
/// </summary>
internal sealed class MouseHook : IDisposable
{
    private readonly Native.LowLevelMouseProc _proc; // държим референция, иначе GC го събира
    private IntPtr _hook;
    private bool _swallowNextMiddleUp;

    /// <summary>Среден бутон надолу. Върни true, за да „погълнеш“ клика (клиентът няма да го види).</summary>
    public Func<Native.POINT, bool>? MiddleDown;

    /// <summary>Ляв или десен бутон надолу (за затваряне на модалчето при клик извън него).</summary>
    public Action<Native.POINT>? OtherButtonDown;

    public MouseHook()
    {
        _proc = Callback;
        _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = (int)wParam;
            switch (msg)
            {
                case Native.WM_MBUTTONDOWN:
                {
                    var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                    if (MiddleDown?.Invoke(data.pt) == true)
                    {
                        _swallowNextMiddleUp = true;
                        return 1;
                    }
                    break;
                }
                case Native.WM_MBUTTONUP when _swallowNextMiddleUp:
                    _swallowNextMiddleUp = false;
                    return 1;
                case Native.WM_LBUTTONDOWN:
                case Native.WM_RBUTTONDOWN:
                {
                    var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                    OtherButtonDown?.Invoke(data.pt);
                    break;
                }
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
