using System;
using System.Drawing;
using System.Runtime.InteropServices;

// ddagrab's output_idx is local to the default DXGI adapter. Never guess by
// resolution. Two identical monitors may belong to entirely different GPUs.
static class GpuOutput
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Description
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public int Left, Top, Right, Bottom, Attached, Rotation;
        public IntPtr Monitor;
    }

    [DllImport("dxgi.dll")]
    static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Enumerate(IntPtr self, uint index, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetDesc(IntPtr self, out Description description);

    // IDXGIFactory::EnumAdapters, IDXGIAdapter::EnumOutputs and
    // IDXGIOutput::GetDesc each follow the seven IDXGIObject methods.
    static T Method<T>(IntPtr obj) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), 7 * IntPtr.Size));

    public static int Find(string device, Rectangle bounds)
    {
        Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        if (CreateDXGIFactory1(ref iid, out IntPtr factory) < 0) return -1;
        try
        {
            if (Method<Enumerate>(factory)(factory, 0, out IntPtr adapter) < 0) return -1;
            try
            {
                Enumerate outputs = Method<Enumerate>(adapter);
                for (uint i = 0; outputs(adapter, i, out IntPtr output) >= 0; i++)
                {
                    try
                    {
                        if (Method<GetDesc>(output)(output, out Description d) >= 0 && d.Attached != 0 &&
                            string.Equals(d.Name, device, StringComparison.OrdinalIgnoreCase) &&
                            Rectangle.FromLTRB(d.Left,d.Top,d.Right,d.Bottom) == bounds) return (int)i;
                    }
                    finally { Marshal.Release(output); }
                }
            }
            finally { Marshal.Release(adapter); }
        }
        finally { Marshal.Release(factory); }
        return -1;
    }
}
