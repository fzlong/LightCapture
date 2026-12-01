using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using LightCapture;

static class ScreenshotWindowTests
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);

    // Run real WinForms windows on a private desktop without switching the user's input desktop.
    internal static void Run(SavedScreenshot saved)
    {
        var desktop=CreateDesktop("LightCapture-test-"+Guid.NewGuid().ToString("N"),0,0,0,0x01ff,0);
        if(desktop==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        Exception? failure=null;
        var ui=new Thread(()=>
        {
            try
            {
                if(!SetThreadDesktop(desktop)) throw new Win32Exception(Marshal.GetLastWin32Error());
                using var dispatcher=new Control();
                _=dispatcher.Handle;
                dispatcher.BeginInvoke(async()=>
                {
                    try {await CheckWindows(saved);}
                    catch(Exception ex) {failure=ex;}
                    finally {Application.ExitThread();}
                });
                Application.Run();
            }
            catch(Exception ex) {failure=ex;}
        }) {IsBackground=true};
        ui.SetApartmentState(ApartmentState.STA);
        try
        {
            ui.Start();
            if(!ui.Join(TimeSpan.FromSeconds(20))) throw new TimeoutException("Private desktop UI test timed out.");
            if(failure!=null) throw new InvalidOperationException("Screenshot UI regression: "+failure.Message,failure);
        }
        finally {CloseDesktop(desktop);}
        Console.WriteLine("PASS: release-to-select, Esc before selection, Enter skip, two-second delay, in-flight cancellation and save failure.");
    }

    static async Task CheckWindows(SavedScreenshot saved)
    {
        using var frozen=new Bitmap(400,200);
        var desktop=new Rectangle(0,0,frozen.Width,frozen.Height);
        using(var picker=new RegionSelector(frozen,desktop))
        {
            var selected=picker.SelectAsync();
            Mouse(picker,"OnMouseDown",240,99);
            Mouse(picker,"OnMouseUp",20,19);
            Regression.Check(await selected==new Rectangle(20,19,221,81),"Mouse release did not commit the selected physical pixels.");
        }
        using(var picker=new RegionSelector(frozen,desktop))
        {
            var selected=picker.SelectAsync();
            Key(picker,Keys.Escape);
            Regression.Check(await selected==null,"Escape did not cancel the selection.");
        }

        var selection=new Rectangle(0,0,180,90);
        int sent=0,notifications=0;
        Label WatchNotice(ScreenshotResultWindow window,Action? onNotice=null)
        {
            var label=window.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<Label>().Single();
            label.TextChanged+=(_,_)=>
            {
                if(label.Text!="已触发 AI 识图") return;
                Regression.Check(label.Visible && label.BackColor==SystemColors.Highlight,"Start notice must be visible.");
                notifications++; onNotice?.Invoke();
            };
            return label;
        }
        Task<ScreenshotReading> Read(byte[] png,CancellationToken token,Action requestStarted)
        {
            Regression.Check(png.SequenceEqual(saved.Png) && !token.IsCancellationRequested,"Wrong screenshot or canceled recognition.");
            sent++;
            requestStarted();
            return Task.FromResult(new ScreenshotReading("出口","绿色标志"));
        }
        using(var skipped=new ScreenshotResultWindow(selection))
        {
            var saving=new TaskCompletionSource<SavedScreenshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            WatchNotice(skipped);
            var presentation=skipped.PresentAsync(saving.Task,Read);
            Key(skipped,Keys.Enter);
            using var image=new Bitmap(saved.Path);
            var afterSkip=DesktopScreenshot.Save(image,Path.GetDirectoryName(saved.Path)!,DateTime.Now);
            saving.SetResult(afterSkip);
            await presentation;
            Regression.Check(sent==0 && notifications==0 && File.Exists(afterSkip.Path),"Enter must allow saving to finish quietly.");
        }
        using(var shown=new ScreenshotResultWindow(selection))
        {
            var elapsed=Stopwatch.StartNew();
            TimeSpan? notifiedAt=null;
            var label=WatchNotice(shown,()=>
            {
                Regression.Check(sent==0,"Start notification came after recognition.");
                notifiedAt=elapsed.Elapsed;
            });
            var pending=new TaskCompletionSource<ScreenshotReading>(TaskCreationOptions.RunContinuationsAsynchronously);
            var dispatched=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            label.TextChanged+=(_,_)=>{if(label.Text=="AI 请求已发起 · 等待 Gemini 返回") dispatched.TrySetResult();};
            var presentation=shown.PresentAsync(Task.FromResult(saved),(png,token,requestStarted)=>
            {
                _=Read(png,token,requestStarted);
                return pending.Task;
            });
            await Task.Delay(100);
            Regression.Check(sent==0 && notifications==0,"Recognition or notification during the skip window.");
            await dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(1700);
            Regression.Check(label.Text=="AI 请求已发起 · 等待 Gemini 返回","Waiting indicator disappeared before a response.");
            pending.SetResult(new("出口","绿色标志"));
            await presentation;
            string text=shown.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<TextBox>().Single().Text;
            Regression.Check(sent==1 && notifications==1 && notifiedAt>=TimeSpan.FromMilliseconds(1950) &&
                text.Contains("出口") && text.Contains("绿色标志"),"Translation appeared too early or was incomplete.");
            Regression.Check(notifications==1 && label.Text=="AI 识图已完成 · "+Path.GetFileName(saved.Path) &&
                label.BackColor!=SystemColors.Highlight,"Start notice must clear and restore the saved filename.");
        }
        using(var closed=new ScreenshotResultWindow(selection))
        {
            var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool canceled=false;
            WatchNotice(closed);
            var presentation=closed.PresentAsync(Task.FromResult(saved),async(_,token,requestStarted)=>
            {
                requestStarted();
                started.SetResult();
                using var watch=token.Register(()=>canceled=true);
                await Task.Delay(Timeout.Infinite,token);
                throw new InvalidOperationException("Expected cancellation.");
            });
            await started.Task;
            Key(closed,Keys.Escape);
            await presentation;
            Regression.Check(canceled && notifications==2,"Closing must cancel without a second notification.");
        }
        using var failed=new ScreenshotResultWindow(selection);
        WatchNotice(failed);
        await failed.PresentAsync(Task.FromException<SavedScreenshot>(new IOException("write failed")),Read);
        Regression.Check(sent==1 && notifications==2 && File.Exists(saved.Path),"Save failure triggered recognition or its start notification.");
    }

    static void Mouse(RegionSelector picker,string method,int x,int y) =>
        typeof(RegionSelector).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic)!
            .Invoke(picker,[new MouseEventArgs(MouseButtons.Left,1,x,y,0)]);

    static void Key(Form form,Keys key) =>
        form.GetType().GetMethod("ProcessCmdKey",BindingFlags.Instance|BindingFlags.NonPublic)!
            .Invoke(form,[new Message(),key]);
}
