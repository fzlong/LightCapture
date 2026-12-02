using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using LightCapture;

static class ScreenshotWindowTests
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern IntPtr GetFocus();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam);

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
            if(!ui.Join(TimeSpan.FromSeconds(35))) throw new TimeoutException("Private desktop UI test timed out.");
            if(failure!=null) throw new InvalidOperationException("Screenshot UI regression: "+failure.Message,failure);
        }
        finally {CloseDesktop(desktop);}
        Console.WriteLine("PASS: recent files, screenshot copy action, non-activating replay notice, hold progress, release and skip, translation copy action and cancellation.");
    }

    static async Task CheckWindows(SavedScreenshot saved)
    {
        string folder=Path.GetDirectoryName(saved.Path)!;
        string[] samples=["Replay_20260102_000001.mp4","GIF_20260102_000002_000.gif","Recording_20260102_000003_000.partial.mp4","unrelated.png"];
        for(int i=0;i<samples.Length;i++)
        {
            string file=Path.Combine(folder,samples[i]);
            File.WriteAllBytes(file,[1]);File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(i+1));
        }
        var recent=RecentCaptures.FindFiles(folder,folder);
        Regression.Check(recent.Length==3 && Path.GetFileName(recent[0])==samples[1] && Path.GetFileName(recent[1])==samples[0] && recent[2].EndsWith(".png"),"Recent captures must mix finished video, GIF and screenshot in save order.");
        File.Delete(recent[1]);
        Regression.Check(!RecentCaptures.FindFiles(folder,folder).Contains(recent[1]),"A removed file remained in recent captures.");
        using(var foreground=new Form())
        using(var notice=new ReplayNotice())
        {
            var panel=new RecentCaptures(()=>folder,folder);
            foreground.Controls.Add(panel);
            foreground.Show();foreground.Activate();
            await panel.ReloadAsync();
            var copyButtons=panel.Controls.OfType<Button>().Where(b=>b.Text=="复制图片" && b.Visible).ToArray();
            Regression.Check(copyButtons.Length>0 && copyButtons.All(b=>(b.Tag as string)?.EndsWith(".png")==true),"Copy image action was missing or offered on a video.");
            IntPtr prior=Native.GetForegroundWindow();
            IntPtr focus=GetFocus();
            notice.Display("正在保存回放…",new Rectangle(0,0,600,400));
            Regression.Check(notice.Visible && Native.GetForegroundWindow()==prior && GetFocus()==focus,
                "Replay notice was hidden or changed input focus.");
            notice.Display("回放已保存 · 4.2 秒",new Rectangle(0,0,600,400),120);
            Regression.Check(notice.Message.Contains("4.2"),"Replay completion did not replace pending feedback.");
            await Task.Delay(350);
            Regression.Check(!notice.Visible,"Completed replay notification did not dismiss.");
        }
        using var frozen=new Bitmap(400,200);
        var desktop=new Rectangle(0,0,frozen.Width,frozen.Height);
        using(var held=new RegionSelector(frozen,desktop))
        {
            var selected=held.SelectAsync();
            SendMessage(held.Handle,0x0201,1,20|(19<<16));  // WM_LBUTTONDOWN
            SendMessage(held.Handle,0x0200,1,240|(99<<16)); // WM_MOUSEMOVE
            using var before=Paint(held);
            await Task.Delay(1100);
            using var early=Paint(held);
            Regression.Check(CountColor(early,Color.Turquoise)>CountColor(before,Color.Turquoise)+100 &&
                CountColor(early,SystemColors.Highlight)<100,"The progress line did not grow before the release hint.");
            await Task.Delay(700);
            using var ready=Paint(held);
            Regression.Check(!selected.IsCompleted && CountColor(ready,SystemColors.Highlight)>100,"No visible hint appeared on the held selection after 1.5 seconds.");
            SendMessage(held.Handle,0x0202,0,240|(99<<16)); // WM_LBUTTONUP
            Regression.Check(await selected.WaitAsync(TimeSpan.FromSeconds(1))!=null && held.RecognizeOnRelease,"Releasing the highlighted selection did not request recognition.");
        }
        using(var moved=new RegionSelector(frozen,desktop))
        {
            var selected=moved.SelectAsync();
            Mouse(moved,"OnMouseDown",20,19);
            Mouse(moved,"OnMouseMove",200,90);
            await Task.Delay(1000);
            using var beforeMove=Paint(moved);
            Mouse(moved,"OnMouseMove",210,92);
            using var afterMove=Paint(moved);
            await Task.Delay(800);
            using var stillWaiting=Paint(moved);
            Regression.Check(CountColor(afterMove,Color.Turquoise)<CountColor(beforeMove,Color.Turquoise)/2 &&
                CountColor(stillWaiting,SystemColors.Highlight)<100,"Continued dragging did not reset the progress line and timer.");
            await Task.Delay(1000);
            using var armed=Paint(moved);
            Regression.Check(CountColor(armed,SystemColors.Highlight)>100,"The new selection never became ready.");
            Mouse(moved,"OnMouseUp",235,98);
            Regression.Check(await selected!=null && !moved.RecognizeOnRelease,"Released different pixels than the highlighted selection.");
        }
        using(var skip=new RegionSelector(frozen,desktop))
        {
            var selected=skip.SelectAsync();
            Mouse(skip,"OnMouseDown",20,19); Mouse(skip,"OnMouseMove",240,99);
            await Task.Delay(1800);
            Key(skip,Keys.Enter);
            Mouse(skip,"OnMouseUp",240,99);
            Regression.Check(await selected!=null && !skip.RecognizeOnRelease,"Enter did not suppress recognition for the saved area.");
        }
        using(var picker=new RegionSelector(frozen,desktop))
        {
            var selected=picker.SelectAsync();
            Mouse(picker,"OnMouseDown",240,99);
            Mouse(picker,"OnMouseUp",20,19);
            Regression.Check(await selected==new Rectangle(20,19,221,81) && !picker.RecognizeOnRelease,"Quick release did not commit a save-only selection.");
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
        using(var shown=new ScreenshotResultWindow(selection))
        {
            var label=WatchNotice(shown,()=>
            {
                Regression.Check(sent==0,"Start notification came after recognition.");
            });
            var pending=new TaskCompletionSource<ScreenshotReading>(TaskCreationOptions.RunContinuationsAsynchronously);
            var dispatched=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            label.TextChanged+=(_,_)=>{if(label.Text=="AI 请求已发起 · 等待 Gemini 返回") dispatched.TrySetResult();};
            var saving=new TaskCompletionSource<SavedScreenshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            var presentation=shown.PresentAsync(saving.Task,(png,token,requestStarted)=>
            {
                _=Read(png,token,requestStarted);
                return pending.Task;
            });
            Regression.Check(sent==0 && notifications==0,"Recognition started before the PNG was saved.");
            saving.SetResult(saved);
            await dispatched.Task.WaitAsync(TimeSpan.FromSeconds(1.5));
            await Task.Delay(1700);
            Regression.Check(label.Text=="AI 请求已发起 · 等待 Gemini 返回","Waiting indicator disappeared before a response.");
            pending.SetResult(new("出口","绿色标志"));
            await presentation;
            var actions=shown.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<FlowLayoutPanel>().Single();
            var copy=actions.Controls.OfType<Button>().Single(b=>b.Text=="复制译文");
            Regression.Check(copy.Enabled && Equals(copy.Tag,"出口"),"Copy translation contains extra scene text or is disabled.");
            string text=shown.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<TextBox>().Single().Text;
            Regression.Check(sent==1 && notifications==1 &&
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

    static Bitmap Paint(Form form)
    {
        var image=new Bitmap(form.Width,form.Height);
        form.DrawToBitmap(image,form.ClientRectangle);
        return image;
    }

    static int CountColor(Bitmap image,Color color)
    {
        int count=0,argb=color.ToArgb();
        for(int y=0;y<image.Height;y++)
            for(int x=0;x<image.Width;x++)
                if(image.GetPixel(x,y).ToArgb()==argb) count++;
        return count;
    }

    static void Key(Form form,Keys key) =>
        form.GetType().GetMethod("ProcessCmdKey",BindingFlags.Instance|BindingFlags.NonPublic)!
            .Invoke(form,[new Message(),key]);
}
