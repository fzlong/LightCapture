using System.Buffers.Binary;

namespace LightCapture;

sealed record HybridRecording(string FinalPath,string PartialPath)
{
    internal static HybridRecording Reserve(string folder)
    {
        string stem=Path.Combine(folder,$"Recording_{DateTime.Now:yyyyMMdd_HHmmss_fff}");
        for(int n=1;;n++)
        {
            string name=n==1 ? stem : $"{stem} ({n})";
            var file=new HybridRecording(name+".mp4",name+".partial.mp4");
            if(File.Exists(file.FinalPath)) continue;
            try {using var reservation=File.Open(file.PartialPath,FileMode.CreateNew);return file;}
            catch(IOException) when(File.Exists(file.PartialPath)) { }
        }
    }

    internal void DiscardIfEmpty()
    {
        try {if(File.Exists(PartialPath) && new FileInfo(PartialPath).Length==0) File.Delete(PartialPath);}
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
    }

    internal void Publish()
    {
        // The OBS stop signal can precede the buffered writer closing its file.
        // Deny write sharing while checking the final index; skip the media payload by seeking.
        var deadline=System.Diagnostics.Stopwatch.StartNew();
        try
        {
            while(true)
            {
                try
                {
                    using var input=File.Open(PartialPath,FileMode.Open,FileAccess.Read,FileShare.Read);
                    if(!HasFinalIndex(input)) throw new InvalidDataException("MP4 索引尚未完整写入。");
                    break;
                }
                catch(IOException ex) when((ex.HResult & 0xffff) is 32 or 33 && deadline.Elapsed.TotalSeconds<10)
                {Thread.Sleep(50);}
            }
            File.Move(PartialPath,FinalPath,false);
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {throw new IOException("录像未能完成保存，原始 MP4 保留在 "+PartialPath,ex);}
    }

    internal static bool HasFinalIndex(Stream input)
    {
        Span<byte> header=stackalloc byte[8];
        bool media=false,index=false;
        while(input.Position<input.Length)
        {
            long start=input.Position;
            if(input.Length-start<8) return false;
            input.ReadExactly(header);
            ulong size=BinaryPrimitives.ReadUInt32BigEndian(header);
            bool mdat=header[4..].SequenceEqual("mdat"u8),moov=header[4..].SequenceEqual("moov"u8);
            if(header[4..].SequenceEqual("moof"u8)) return false;
            if(size==1)
            {
                if(input.Length-input.Position<8) return false;
                input.ReadExactly(header); size=BinaryPrimitives.ReadUInt64BigEndian(header);
            }
            else if(size==0) size=(ulong)(input.Length-start);
            if(size<(ulong)(input.Position-start) || size>(ulong)(input.Length-start)) return false;
            long next=start+(long)size;
            if(next>input.Position) {if(mdat) media=true; if(moov && media) index=true;}
            input.Position=next;
        }
        return media && index;
    }
}
