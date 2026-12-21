namespace TeamBar.InputVirtualization;

internal readonly record struct RawMouse(int X,int Y,ushort Flags,bool Absolute)
{
    internal static bool TryRead(ReadOnlySpan<byte> bytes,out RawMouse result)
    {
        result=default;
        if(bytes.Length<48 || BitConverter.ToInt32(bytes)!=0 || BitConverter.ToInt32(bytes[4..])!=bytes.Length) return false;
        // x64 RAWINPUTHEADER=24, RAWMOUSE=24. Relative deltas are signed device units.
        result=new(BitConverter.ToInt32(bytes[36..]),BitConverter.ToInt32(bytes[40..]),
            BitConverter.ToUInt16(bytes[28..]),(BitConverter.ToUInt16(bytes[24..])&1)!=0);
        return true;
    }
}

