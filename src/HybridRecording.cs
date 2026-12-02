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
        bool media=false,index=false;
        while(input.Position<input.Length)
        {
            if(!Mp4Box.TryRead(input,input.Length,out var box) || box.Type==Mp4Box.Moof) return false;
            if(box.End>input.Position)
            {
                if(box.Type==Mp4Box.Mdat) media=true;
                if(box.Type==Mp4Box.Moov && media) index=true;
            }
            input.Position=box.End;
        }
        return media && index;
    }
}
