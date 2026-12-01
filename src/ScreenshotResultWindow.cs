namespace LightCapture;

sealed class ScreenshotResultWindow : Form
{
    readonly Label status=new() {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,Text="正在保存截图到桌面…"};
    readonly TextBox result=new() {Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Text="2 秒后通过 Google 翻译并识图。按 Enter 可跳过。"};
    readonly Button dismiss=new() {Text="跳过识图 (Enter)",AutoSize=true,Anchor=AnchorStyles.Right};
    readonly System.Windows.Forms.Timer noticeTimer=new() {Interval=1500};
    string savedStatus="";
    CancellationTokenSource? active;
    bool waiting=true;

    public ScreenshotResultWindow(Rectangle selection)
    {
        Text="轻录 · 截图翻译"; ShowInTaskbar=false; TopMost=true; KeyPreview=true;
        Font=new Font("Microsoft YaHei UI",10); FormBorderStyle=FormBorderStyle.SizableToolWindow;
        StartPosition=FormStartPosition.Manual; ClientSize=new Size(425,220); MinimumSize=new Size(315,175);
        var screen=Screen.FromRectangle(selection).WorkingArea;
        Location=new Point(Math.Clamp(selection.Left,screen.Left,Math.Max(screen.Left,screen.Right-Width)),
            Math.Clamp(selection.Bottom+8,screen.Top,Math.Max(screen.Top,screen.Bottom-Height)));
        var layout=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(10),ColumnCount=1,RowCount=3};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,34)); layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
        layout.Controls.Add(status,0,0); layout.Controls.Add(result,0,1); layout.Controls.Add(dismiss,0,2); Controls.Add(layout);
        dismiss.Click+=(_,_)=>Close();
        noticeTimer.Tick+=(_,_)=>
        {
            noticeTimer.Stop();
            status.ResetBackColor(); status.ResetForeColor();
            status.Text=savedStatus;
        };
    }

    public async Task PresentAsync(Task<SavedScreenshot> saving,Func<byte[],CancellationToken,Task<ScreenshotReading>> analyze)
    {
        using var lifetime=new CancellationTokenSource();
        active=lifetime;
        try
        {
            Show(); Activate(); dismiss.Focus();
            var delay=Task.Delay(TimeSpan.FromSeconds(2),lifetime.Token);
            var saved=await saving;
            lifetime.Token.ThrowIfCancellationRequested();
            savedStatus="已保存到桌面 · "+Path.GetFileName(saved.Path);
            status.Text=savedStatus;
            await delay;
            lifetime.Token.ThrowIfCancellationRequested();
            waiting=false; dismiss.Text="关闭 (Esc)";
            status.BackColor=SystemColors.Highlight; status.ForeColor=SystemColors.HighlightText;
            status.Text="已开始识图";
            noticeTimer.Start();
            result.Text="正在翻译选区…";
            var reading=await analyze(saved.Png,lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            result.Text=$"中文译文\r\n{reading.Translation}\r\n\r\n画面说明\r\n{reading.Description}";
            result.SelectionStart=0; result.SelectionLength=0;
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested) { }
        catch(Exception ex)
        {
            if(!IsDisposed)
            {
                waiting=false; dismiss.Text="关闭 (Esc)";
                if(!saving.IsCompletedSuccessfully) status.Text="截图保存失败";
                result.Text=ex.Message;
            }
        }
        finally {active=null;}
    }

    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(keyData==Keys.Escape || (waiting && keyData==Keys.Enter)) {Close();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {active?.Cancel();base.OnFormClosing(e);}
    protected override void Dispose(bool disposing) {if(disposing) noticeTimer.Dispose();base.Dispose(disposing);}
    protected override void OnHandleCreated(EventArgs e) {base.OnHandleCreated(e); Native.SetWindowDisplayAffinity(Handle,0x11);}
}
