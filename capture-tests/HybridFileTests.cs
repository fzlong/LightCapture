using System.Buffers.Binary;
using System.Text;
using LightCapture;

static class HybridFileTests
{
    static byte[] Box(string type,byte[] body,bool extended=false)
    {
        var data=new byte[(extended?16:8)+body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(data,extended?1u:(uint)data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(data,4);
        if(extended) BinaryPrimitives.WriteUInt64BigEndian(data.AsSpan(8),(ulong)data.Length);
        body.CopyTo(data,extended?16:8);
        return data;
    }

    public static void Run()
    {
        var dir=Directory.CreateTempSubdirectory("LightCapture-Hybrid-");
        try
        {
            var media=Box("mdat",[1,2],true);var index=Box("moov",[3]);
            byte[] finished=[..Box("ftyp",[0]),..media,..index];
            byte[] fragmented=[..index,..Box("moof",[1]),..media];
            foreach(byte[] invalid in new byte[][] {[],media,[..index,..media],fragmented,finished[..^1],[..media,..Box("moov",[])],[..finished,0], [0,0,0,1,109,100,97,116,255,255,255,255,255,255,255,255]})
                if(HybridRecording.HasFinalIndex(new MemoryStream(invalid))) throw new Exception("Accepted an incomplete recording");
            var file=HybridRecording.Reserve(dir.FullName);
            File.WriteAllBytes(file.PartialPath,fragmented);
            bool rejected=false;
            try {file.Publish();} catch(IOException) {rejected=true;}
            if(!rejected || File.Exists(file.FinalPath) || !File.ReadAllBytes(file.PartialPath).SequenceEqual(fragmented)) throw new Exception("Failed to preserve interrupted capture");
            File.WriteAllBytes(file.PartialPath,finished);
            file.Publish();
            if(File.Exists(file.PartialPath) || !File.ReadAllBytes(file.FinalPath).SequenceEqual(finished)) throw new Exception("Failed to publish finalized recording");
            File.WriteAllBytes(file.PartialPath,[..media,..index]);
            rejected=false;
            try {file.Publish();} catch(IOException) {rejected=true;}
            if(!rejected || !File.Exists(file.PartialPath) || !File.ReadAllBytes(file.FinalPath).SequenceEqual(finished)) throw new Exception("Overwrote another recording");
            Console.WriteLine("PASS: Hybrid MP4 finalization, truncated/fragmented files, and collision protection.");
        }
        finally {dir.Delete(true);}
    }
}
