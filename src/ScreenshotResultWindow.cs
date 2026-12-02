namespace LightCapture;

sealed class ScreenshotResultWindow : Form
{
    readonly Label status=new() {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,Text="正在保存截图到桌面…"};
    readonly TextBox result=new() {Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Text="截图保存后开始识图。"};
    readonly Button dismiss=new() {Text="关闭 (Esc)",AutoSize=true,Anchor=AnchorStyles.Right};
    readonly Button copyTranslation=new() {Text="复制译文",AutoSize=true,Enabled=false};
    CancellationTokenSource? active;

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
        var actions=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Margin=Padding.Empty};
        actions.Controls.Add(dismiss);actions.Controls.Add(copyTranslation);
        layout.Controls.Add(status,0,0); layout.Controls.Add(result,0,1); layout.Controls.Add(actions,0,2); Controls.Add(layout);
        copyTranslation.Click+=(_,_)=>{
            if(copyTranslation.Tag is not string translation) return;
            try {Clipboard.SetText(translation);copyTranslation.Text="已复制";}
            catch(System.Runtime.InteropServices.ExternalException) {status.Text="剪贴板正忙，请再试一次。";}
        };
        dismiss.Click+=(_,_)=>Close();
    }

    public async Task PresentAsync(Task<SavedScreenshot> saving,Func<byte[],CancellationToken,Action,Task<ScreenshotReading>> analyze)
    {
        using var lifetime=new CancellationTokenSource();
        active=lifetime;
        try
        {
            Show(); Activate(); dismiss.Focus();
            var saved=await saving;
            lifetime.Token.ThrowIfCancellationRequested();
            var filename=Path.GetFileName(saved.Path);
            status.BackColor=SystemColors.Highlight; status.ForeColor=SystemColors.HighlightText;
            status.Text="已触发 AI 识图";
            result.Text="正在准备选区图像…";
            var ui=SynchronizationContext.Current!;
            void RequestStarted()=>ui.Post(_=>
            {
                if(active!=lifetime || IsDisposed || lifetime.IsCancellationRequested) return;
                status.Text="AI 请求已发起 · 等待 Gemini 返回";
                result.Text="正在识别并翻译选区…";
            },null);
            var reading=await analyze(saved.Png,lifetime.Token,RequestStarted);
            lifetime.Token.ThrowIfCancellationRequested();
            status.ResetBackColor(); status.ResetForeColor();
            status.Text="AI 识图已完成 · "+filename;
            result.Text=$"中文译文\r\n{reading.Translation}\r\n\r\n画面说明\r\n{reading.Description}";
            copyTranslation.Tag=reading.Translation;copyTranslation.Enabled=true;
            result.SelectionStart=0; result.SelectionLength=0;
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested) { }
        catch(Exception ex)
        {
            if(!IsDisposed)
            {
                status.ResetBackColor(); status.ResetForeColor();
                status.Text=saving.IsCompletedSuccessfully?"AI 识图失败 · 截图已保存":"截图保存失败";
                result.Text=ex.Message;
            }
        }
        finally {active=null;}
    }

    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(keyData==Keys.Escape) {Close();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {active?.Cancel();base.OnFormClosing(e);}
    protected override void OnHandleCreated(EventArgs e) {base.OnHandleCreated(e); Native.SetWindowDisplayAffinity(Handle,0x11);}
}
