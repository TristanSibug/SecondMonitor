using System;
using System.Runtime.InteropServices;

partial class TouchInjector
{
    // POINTER_TYPE_INFO contains a union sized for the larger touch structure.
    [StructLayout(LayoutKind.Sequential)]
    struct NativePen
    {
        public POINTER_INFO pointer;
        public uint flags, mask, pressure, rotation;
        public int tiltX, tiltY;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct PointerUnion
    {
        [FieldOffset(0)] public POINTER_TOUCH_INFO touch;
        [FieldOffset(0)] public NativePen pen;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PointerPacket
    {
        public uint type;
        public PointerUnion data;
    }

    [DllImport("user32.dll", SetLastError=true)]
    static extern IntPtr CreateSyntheticPointerDevice(uint type, uint count, uint feedback);
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool InjectSyntheticPointerInput(IntPtr device, ref PointerPacket packet, uint count);
    [DllImport("user32.dll")]
    static extern void DestroySyntheticPointerDevice(IntPtr device);

    internal sealed class Pen : IDisposable
    {
        const uint PT_PEN = 3, PEN_MASK_PRESSURE = 1, FIRST_BUTTON = 0x10;
        IntPtr device;
        bool unavailable, contact, hovering;
        int lastX, lastY;

        internal static int PacketSize => Marshal.SizeOf<PointerPacket>();

        public bool Send(char action, int x, int y, uint pressure)
        {
            if (unavailable || !OperatingSystem.IsWindowsVersionAtLeast(10,0,17763)) return false;
            if (action == 'E' && (!hovering || contact)) return true;
            if (action is 'M' or 'U' && !contact) return true;
            if (action == 'H' && contact) return true;
            if (device == IntPtr.Zero)
            {
                try { device = CreateSyntheticPointerDevice(PT_PEN,1,3); }
                catch (EntryPointNotFoundException) { unavailable = true; return false; }
            }
            bool down = action is 'D' or 'M';
            uint flags = action switch {
                'D' when !contact => POINTER_FLAG_DOWN,
                'U' => POINTER_FLAG_UP,
                _ => POINTER_FLAG_UPDATE
            };
            if (action != 'E') flags |= POINTER_FLAG_INRANGE;
            if (down) flags |= POINTER_FLAG_INCONTACT | FIRST_BUTTON;
            var packet = new PointerPacket { type = PT_PEN };
            ref NativePen pen = ref packet.data.pen;
            pen.pointer.pointerType = PT_PEN;
            pen.pointer.pointerId = 1;
            pen.pointer.pointerFlags = flags;
            pen.pointer.ptPixelLocation = new POINT { X=x, Y=y };
            pen.mask = PEN_MASK_PRESSURE;
            pen.pressure = down ? Math.Min(1024u,pressure) : 0;
            if (device == IntPtr.Zero || !InjectSyntheticPointerInput(device,ref packet,1))
            {
                unavailable = true;
                Destroy();
                return false;
            }
            lastX = x;
            lastY = y;
            contact = down;
            hovering = action != 'E';
            return true;
        }

        void Destroy()
        {
            if (device != IntPtr.Zero) DestroySyntheticPointerDevice(device);
            device = IntPtr.Zero;
            contact = hovering = false;
        }

        public void Dispose()
        {
            if (contact) Send('U',lastX,lastY,0);
            if (hovering) Send('E',lastX,lastY,0);
            Destroy();
        }
    }
}
