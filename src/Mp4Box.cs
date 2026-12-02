using System.Buffers.Binary;

namespace LightCapture;

readonly record struct Mp4Box(uint Type,long End)
{
    // The stream is left at the beginning of the payload. A box may never cross its parent.
    public static bool TryRead(Stream input,long limit,out Mp4Box box)
    {
        box=default;
        long start=input.Position;
        Span<byte> header=stackalloc byte[8];
        if(limit-start<8) return false;
        input.ReadExactly(header);
        ulong size=BinaryPrimitives.ReadUInt32BigEndian(header);
        uint type=BinaryPrimitives.ReadUInt32BigEndian(header[4..]);
        if(size==1)
        {
            if(limit-input.Position<8) return false;
            input.ReadExactly(header); size=BinaryPrimitives.ReadUInt64BigEndian(header);
        }
        else if(size==0) size=(ulong)(limit-start);
        if(size<(ulong)(input.Position-start) || size>(ulong)(limit-start)) return false;
        box=new(type,start+(long)size);
        return true;
    }

    internal const uint Moov=0x6d6f6f76, Mdat=0x6d646174, Moof=0x6d6f6f66, Mvhd=0x6d766864;

    public static double? MovieSeconds(string file)
    {
        using var input=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        while(TryRead(input,input.Length,out var top))
        {
            if(top.Type==Moov)
            {
                while(TryRead(input,top.End,out var child))
                {
                    if(child.Type==Mvhd) return ReadDuration(input,child.End);
                    input.Position=child.End;
                }
            }
            input.Position=top.End;
        }
        return null;
    }

    static double? ReadDuration(Stream input,long end)
    {
        long start=input.Position;
        if(start>=end) return null;
        int version=input.ReadByte();
        int length=version switch {0=>20,1=>32,_=>0};
        if(length==0 || end-start<length) return null;
        input.Position=start+(version==1?20:12);
        Span<byte> values=stackalloc byte[12];
        input.ReadExactly(values[..(version==1?12:8)]);
        uint scale=BinaryPrimitives.ReadUInt32BigEndian(values);
        ulong duration=version==1?BinaryPrimitives.ReadUInt64BigEndian(values[4..]):BinaryPrimitives.ReadUInt32BigEndian(values[4..]);
        return scale==0 || duration==0 || duration==(version==1?ulong.MaxValue:uint.MaxValue)?null:(double)duration/scale;
    }
}
