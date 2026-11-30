using System;
using System.Runtime.InteropServices;

static class DisplayPowerNotifications
{
    const int WM_POWERBROADCAST = 0x0218;
    const int PBT_POWERSETTINGCHANGE = 0x8013;
    const int DEVICE_NOTIFY_WINDOW_HANDLE = 0;
    const int SettingGuidSize = 16;
    static readonly Guid SessionDisplayStatus = new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, in Guid setting, int flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern bool UnregisterPowerSettingNotification(IntPtr registration);

    public static IntPtr Register(IntPtr window) =>
        RegisterPowerSettingNotification(window, in SessionDisplayStatus, DEVICE_NOTIFY_WINDOW_HANDLE);

    public static void Unregister(IntPtr registration)
    {
        if (registration != IntPtr.Zero) UnregisterPowerSettingNotification(registration);
    }

    public static bool TryGetDisplayOff(int message, IntPtr kind, IntPtr payload, out bool displayOff)
    {
        displayOff = false;
        if (message != WM_POWERBROADCAST || kind != (IntPtr)PBT_POWERSETTINGCHANGE || payload == IntPtr.Zero)
            return false;
        if (Marshal.PtrToStructure<Guid>(payload) != SessionDisplayStatus ||
            Marshal.ReadInt32(payload, SettingGuidSize) != sizeof(int))
            return false;

        // POWERBROADCAST_SETTING contains the GUID, the data length, then a DWORD.
        int state = Marshal.ReadInt32(payload, SettingGuidSize + sizeof(int));
        displayOff = state == 0;
        return state == 0 || state == 1; // Dimmed (2) is not a power transition.
    }
}
