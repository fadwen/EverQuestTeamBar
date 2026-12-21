using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Sequential)]
internal struct SharedMouseSnapshot
{
    internal ulong Window;
    internal long Epoch, Sequence;
    internal int X,Y,Left,Top,Width,Height,Active,Buttons,Reason;
    internal long Polls,Transitions;
}

internal sealed partial class Backend
{
    internal bool ConfigureMouse(bool enabled,int[] pids) { lock(lifecycle) return !disposed && nativeHost?.ConfigureMouse(enabled,pids)==true; }
    internal int TickMouse() {lock(lifecycle)return !disposed && nativeHost is {} host ? host.TickMouse() : -1;}
    internal bool RawMouse(int x,int y,ushort flags,bool absolute) {lock(lifecycle)return !disposed && nativeHost?.RawMouse(x,y,flags,absolute)==true;}
    internal bool ReadMouse(int pid,out SharedMouseSnapshot snapshot)
    {
        lock(lifecycle) {snapshot=default;return !disposed && nativeHost is {} host && host.ReadMouse(pid,out snapshot);}
    }
    private sealed partial class NativeHost
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int MouseConfigure(nint host,int enabled,[In] int[] pids,uint count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int MouseTick(nint host);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int MouseRaw(nint host,int x,int y,ushort flags,int absolute);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int MouseRead(nint host,uint pid,uint bytes,out SharedMouseSnapshot snapshot);
        private MouseConfigure? mouseConfigure;
        private MouseTick? mouseTick;
        private MouseRaw? mouseRaw;
        private MouseRead? mouseRead;
        private void LoadMouseExports()
        {
            if(!NativeLibrary.TryGetExport(module,"TeamControllerMouseConfigure",out var config))return;
            mouseConfigure=Marshal.GetDelegateForFunctionPointer<MouseConfigure>(config);
            mouseTick=Marshal.GetDelegateForFunctionPointer<MouseTick>(NativeLibrary.GetExport(module,"TeamControllerMouseTick"));
            mouseRaw=Marshal.GetDelegateForFunctionPointer<MouseRaw>(NativeLibrary.GetExport(module,"TeamControllerMouseRaw"));
            mouseRead=Marshal.GetDelegateForFunctionPointer<MouseRead>(NativeLibrary.GetExport(module,"TeamControllerMouseRead"));
        }
        internal bool ConfigureMouse(bool enabled,int[] pids) {lock(lifecycle)return !stopping && host!=0 && mouseConfigure?.Invoke(host,enabled?1:0,pids,(uint)pids.Length)==1;}
        internal int TickMouse() {lock(lifecycle)return !stopping && host!=0 ? mouseTick?.Invoke(host)??-1 : -1;}
        internal bool RawMouse(int x,int y,ushort flags,bool absolute) {lock(lifecycle)return !stopping && host!=0 && mouseRaw?.Invoke(host,x,y,flags,absolute?1:0)==1;}
        internal bool ReadMouse(int pid,out SharedMouseSnapshot snapshot)
        {
            lock(lifecycle) {snapshot=default;return !stopping && host!=0 && mouseRead is {} read && read(host,(uint)pid,(uint)Marshal.SizeOf<SharedMouseSnapshot>(),out snapshot)==1;}
        }
    }
}
