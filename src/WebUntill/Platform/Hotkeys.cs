using System.Runtime.InteropServices;

namespace WebUntill;

/// <summary>
/// Shortcuts that work while a web page has keyboard focus. They are registered only while
/// our window is the active one, so other programs keep their keys.
/// </summary>
public sealed class Hotkeys : IDisposable
{
    public const uint CtrlAlt = 0x0001 | 0x0002;
    private const uint NoRepeat = 0x4000;
    private const uint WmActivate = 0x0006;
    private const uint WmHotkey = 0x0312;

    public sealed record Key(uint Modifiers, uint VirtualKey, Action Run);

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private readonly IntPtr _hwnd;
    private readonly Key[] _keys;
    private readonly SubclassProc _proc; // kept alive: native code holds the pointer
    private bool _registered;

    public Hotkeys(IntPtr hwnd, params Key[] keys)
    {
        _hwnd = hwnd;
        _keys = keys;
        _proc = WndProc;
        SetWindowSubclass(hwnd, _proc, 1, 0);
        if (GetForegroundWindow() == hwnd) Register(true);
    }

    private void Register(bool on)
    {
        if (on == _registered) return;
        _registered = on;
        for (var i = 0; i < _keys.Length; i++)
        {
            if (!on) UnregisterHotKey(_hwnd, i);
            else if (!RegisterHotKey(_hwnd, i, _keys[i].Modifiers | NoRepeat, _keys[i].VirtualKey))
                Log.Write($"hotkey {_keys[i].VirtualKey:X} is taken by another program");
        }
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        try
        {
            if (msg == WmActivate) Register((wParam.ToInt64() & 0xFFFF) != 0);
            else if (msg == WmHotkey && wParam.ToInt64() is var i && i >= 0 && i < _keys.Length) _keys[i].Run();
        }
        catch (Exception ex)
        {
            Log.Error("hotkey", ex); // an exception must not cross into native code
        }
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        Register(false);
        RemoveWindowSubclass(_hwnd, _proc, 1);
    }
}
