using System.Runtime.InteropServices;

namespace WebUntill;

/// <summary>
/// Types a shortcut such as Ctrl+C as if it came from the keyboard. The Edit menu uses it:
/// a web page only copies, pastes or undoes for real key presses.
/// </summary>
public static class KeyInput
{
    public const ushort Control = 0x11;

    private const uint KeyboardInput = 1;
    private const uint KeyUp = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseData
    {
        public int Dx, Dy;
        public uint Data, Flags, Time;
        public IntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyData
    {
        public ushort Key, Scan;
        public uint Flags, Time;
        public IntPtr Extra;
    }

    // The native union is as large as its largest member, which is the mouse one.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseData Mouse;
        [FieldOffset(0)] public KeyData Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    /// <summary>Presses <paramref name="modifier"/>, taps <paramref name="key"/>, lets go of both.</summary>
    public static void Chord(ushort modifier, ushort key)
    {
        var inputs = new[] { Press(modifier, false), Press(key, false), Press(key, true), Press(modifier, true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private static Input Press(ushort key, bool release) => new()
    {
        Type = KeyboardInput,
        Union = new InputUnion { Keyboard = new KeyData { Key = key, Flags = release ? KeyUp : 0 } },
    };
}
