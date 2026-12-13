using System;
using System.Globalization;
using System.Runtime.InteropServices;

static class TabletKeyboard
{
    // Only printable Unicode from a physical keyboard. No shortcuts, control
    // characters or raw virtual keys. Both endpoints require explicit opt-in.
    public static bool TryCharacter(string line, out char value)
    {
        value = default;
        if (!line.StartsWith("K ",StringComparison.Ordinal) ||
            !ushort.TryParse(line.AsSpan(2),NumberStyles.None,CultureInfo.InvariantCulture,out ushort code) ||
            char.IsControl((char)code) || char.IsSurrogate((char)code)) return false;
        value = (char)code;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Key
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public IntPtr Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Mouse
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public IntPtr Extra;
    }
    [StructLayout(LayoutKind.Explicit)]
    struct Payload
    {
        [FieldOffset(0)] public Key Key;
        [FieldOffset(0)] public Mouse Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Kind; public Payload Data; }
    [DllImport("user32.dll")]
    static extern uint SendInput(uint count, Input[] events, int size);
    public static void Type(char value)
    {
        Input key = new Input { Kind = 1 };
        key.Data.Key.Scan = value;
        key.Data.Key.Flags = 4; // KEYEVENTF_UNICODE
        Input up = key;
        up.Data.Key.Flags |= 2;
        SendInput(2,new[]{key,up},Marshal.SizeOf<Input>());
    }
}
