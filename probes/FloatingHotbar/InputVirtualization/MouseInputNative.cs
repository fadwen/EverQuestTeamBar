using System.Runtime.InteropServices;
namespace TeamBar.InputVirtualization;

internal static class MouseInputNative
{
    [StructLayout(LayoutKind.Sequential)] internal struct RawDevice { internal ushort UsagePage, Usage; internal uint Flags; internal nint Target; }
    [DllImport("user32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool RegisterRawInputDevices(RawDevice[] devices,uint count,uint size);
    [DllImport("user32.dll")] internal static extern uint GetRawInputData(nint raw,uint command,[Out] byte[] bytes,ref uint size,uint header);
    [DllImport("user32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool RegisterHotKey(nint window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool UnregisterHotKey(nint window,int id);
}
