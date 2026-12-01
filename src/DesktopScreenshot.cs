using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LightCapture;

sealed record SavedScreenshot(string Path, byte[] Png);

static class DesktopScreenshot
{
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromPoint(Point point, uint flags);

    internal static async Task<Bitmap> FreezeAsync(Rectangle desktop, Rectangle[] monitors, CancellationToken token)
    {
        string? ffmpeg;
        try { ffmpeg=Tools.Find("ffmpeg.exe"); }
        catch(FileNotFoundException) { ffmpeg=null; }

        // Capture before the selection window can take focus from a fullscreen game.
        var frames=await Task.WhenAll(monitors.Select(bounds=>ReadMonitorAsync(ffmpeg,bounds,token))).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var snapshot=new Bitmap(desktop.Width,desktop.Height,PixelFormat.Format24bppRgb);
        try
        {
            using var graphics=Graphics.FromImage(snapshot);
            for(int i=0;i<monitors.Length;i++)
            {
                var bounds=monitors[i];
                var target=new Point(bounds.Left-desktop.Left,bounds.Top-desktop.Top);
                if(frames[i] is {Length:>0} frame)
                {
                    try
                    {
                        using var stream=new MemoryStream(frame,false);
                        using var image=new Bitmap(stream);
                        if(image.Size==bounds.Size)
                        {
                            graphics.DrawImageUnscaled(image,target);
                            continue;
                        }
                    }
                    catch(ArgumentException) { } // Incomplete frame, use the desktop copy below.
                }
                graphics.CopyFromScreen(bounds.Location,target,bounds.Size,CopyPixelOperation.SourceCopy);
            }
            return snapshot;
        }
        catch {snapshot.Dispose();throw;}
    }

    static async Task<byte[]?> ReadMonitorAsync(string? ffmpeg, Rectangle bounds, CancellationToken token)
    {
        if(ffmpeg==null) return null;
        var monitor=MonitorFromPoint(new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2),0);
        if(monitor==IntPtr.Zero) return null;
        string filter=$"gfxcapture=hmonitor={(nuint)monitor}:capture_cursor=0:display_border=0,hwdownload,format=bgra";
        var start=Tools.Info(ffmpeg,"-nostdin","-hide_banner","-loglevel","error","-filter_complex",filter,
            "-frames:v","1","-threads:v","1","-c:v","bmp","-pix_fmt","bgr24","-f","image2pipe","pipe:1");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        Process? process=null;
        try
        {
            process=Process.Start(start);
            if(process==null) return null;
            using var stop=timeout.Token.Register(()=>StopReader(process));
            using var output=new MemoryStream();
            await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(output,timeout.Token),
                process.StandardError.ReadToEndAsync(timeout.Token),process.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
            return process.ExitCode==0 && output.Length>0 ? output.ToArray() : null;
        }
        catch(OperationCanceledException) when(!token.IsCancellationRequested) {return null;}
        catch(Win32Exception) {return null;}
        catch(IOException) {return null;}
        finally
        {
            if(process!=null)
            {
                StopReader(process);
                process.Dispose();
            }
        }
    }

    static void StopReader(Process process)
    {
        try {if(!process.HasExited) process.Kill();}
        catch(InvalidOperationException) { }
        catch(Win32Exception) { }
    }

    internal static Bitmap Crop(Bitmap snapshot, Rectangle desktop, Rectangle selection)
    {
        if(selection.IsEmpty || selection.Width<=0 || selection.Height<=0 || !desktop.Contains(selection) || snapshot.Size!=desktop.Size)
            throw new ArgumentException("截图选区超出屏幕范围，请重新框选。");
        selection.Offset(-desktop.Left,-desktop.Top);
        return snapshot.Clone(selection,PixelFormat.Format24bppRgb);
    }

    internal static string DesktopFolder=>Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolderOption.Create);

    internal static SavedScreenshot Save(Bitmap crop, string folder, DateTime takenAt)
    {
        if(string.IsNullOrWhiteSpace(folder)) throw new IOException("Windows 桌面目录不可用。");
        Directory.CreateDirectory(folder);
        using var encoded=new MemoryStream();
        crop.Save(encoded,ImageFormat.Png);
        var png=encoded.ToArray();
        string stem=$"轻录截图_{takenAt:yyyyMMdd_HHmmss_fff}";
        string temp=Path.Combine(folder,".LightCapture-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.WriteAllBytes(temp,png);
            for(int count=1;;count++)
            {
                string name=count==1 ? stem+".png" : $"{stem} ({count}).png";
                string path=Path.Combine(folder,name);
                try {File.Move(temp,path,false);return new(path,png);}
                catch(IOException) when(File.Exists(path)) { }
            }
        }
        finally {if(File.Exists(temp)) File.Delete(temp);}
    }
}
