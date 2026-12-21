using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TeamBar.InputVirtualization;

// Acquire the raw mouse observer before attaching to clients. Toggle shortcuts
// belong to the application's configured keyboard shortcut service.
internal sealed class InputRegistration : IDisposable
{
    private readonly nint window;
    private bool raw;
    private InputRegistration(nint window)=>this.window=window;
    internal static InputRegistration Start(nint window)
    {
        var registration=new InputRegistration(window);
        try
        {
            registration.raw=MouseInputNative.RegisterRawInputDevices([new MouseInputNative.RawDevice {UsagePage=1,Usage=2,Flags=0x100,Target=window}],1,(uint)Marshal.SizeOf<MouseInputNative.RawDevice>());
            if(!registration.raw) throw Failure("Cannot register the mouse observer",Marshal.GetLastPInvokeError());
            return registration;
        }
        catch {registration.Dispose();throw;}
    }
    private static Exception Failure(string operation,int error)=>new Win32Exception(error,$"{operation}. Windows error {error}: {new Win32Exception(error).Message}");
    public void Dispose()
    {
        if(raw) MouseInputNative.RegisterRawInputDevices([new MouseInputNative.RawDevice {UsagePage=1,Usage=2,Flags=1}],1,(uint)Marshal.SizeOf<MouseInputNative.RawDevice>());
        raw=false;
    }
    internal static object Test()
    {
        using var first=new Form();using var conflict=new Form();
        // Creating handles does not show/activate either window or open a game.
        var firstHandle=first.Handle;var conflictHandle=conflict.Handle;
        // Occupy the former fixed shortcut, if another app has not already done
        // so. Mouse registration must succeed regardless of that key's owner.
        bool occupied=MouseInputNative.RegisterHotKey(conflictHandle,41,0x4003,0x7A);
        try
        {
            using(var registration=Start(firstHandle)) { }
            using(var again=Start(firstHandle)) { }
            return new {passed=true,fixedShortcutRegisteredByFixture=occupied,
                rawMouseRegistration=true,noFixedShortcutRequired=true,reconnectAfterCleanup=true,noEqOpened=true};
        }
        finally {if(occupied)MouseInputNative.UnregisterHotKey(conflictHandle,41);}
    }
}
