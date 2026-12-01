namespace LightCapture;

sealed class RegionSelector : Form
{
    Point? anchor;
    Point pointer;
    Rectangle selection;
    readonly Bitmap? frozen;
    readonly Rectangle desktop;
    const double HoldSeconds=1.5;
    static readonly string HoldHint=FormattableString.Invariant($"停稳 {HoldSeconds} 秒可识图");
    readonly System.Windows.Forms.Timer holdTimer=new() {Interval=(int)(HoldSeconds*1000)};
    bool ready,skipRecognition;
    public bool RecognizeOnRelease {get;private set;}
    public bool ForScreenshot=>frozen!=null;
    readonly TaskCompletionSource<Rectangle?> completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public RegionSelector(Bitmap? frozen=null,Rectangle? desktop=null)
    {
        this.frozen=frozen;
        this.desktop=desktop??SystemInformation.VirtualScreen;
        AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false; TopMost=true; StartPosition=FormStartPosition.Manual;
        Bounds=this.desktop; BackColor=Color.Black; Opacity=ForScreenshot?1:.38;
        Cursor=Cursors.Cross; DoubleBuffered=true; KeyPreview=true;
        holdTimer.Tick+=(_,_)=>{holdTimer.Stop();ready=true;Refresh();};
    }
    public Task<Rectangle?> SelectAsync()
    {
        pointer=Control.MousePosition; Show(); Bounds=desktop; Activate(); Focus(); return completion.Task;
    }
    public void Cancel() { anchor=null;holdTimer.Stop();completion.TrySetResult(null);Close(); }
    internal static Rectangle Between(Point a,Point b,Rectangle bounds,bool includeEndPixel=false)
    {
        // The cursor cannot move beyond the last pixel of a monitor to finish a full-screen screenshot.
        int end=includeEndPixel && a!=b ? 1 : 0;
        var r=Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X)+end,Math.Max(a.Y,b.Y)+end);
        return Rectangle.Intersect(r,bounds);
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.SetWindowDisplayAffinity(Handle,0x11); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if(ForScreenshot && anchor!=null && !Capture) Cancel();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button==MouseButtons.Right) { Cancel(); return; }
        if(e.Button==MouseButtons.Left) { anchor=pointer=PointToScreen(e.Location); Capture=true; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); pointer=PointToScreen(e.Location);
        if(anchor is {} start) UpdateSelection(start,pointer);
        Invalidate();
    }
    void UpdateSelection(Point start,Point end)
    {
        var next=Between(start,end,desktop,ForScreenshot);
        if(next==selection) return;
        selection=next; ready=false;
        holdTimer.Stop();
        if(ForScreenshot && !skipRecognition && next.Width>0 && next.Height>0) holdTimer.Start();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left || anchor==null) return;
        UpdateSelection(anchor.Value,PointToScreen(e.Location));
        anchor=null; holdTimer.Stop(); Capture=false;
        int minimum=ForScreenshot?1:16;
        if(selection.Width<minimum || selection.Height<minimum) { skipRecognition=false;ready=false;selection=Rectangle.Empty;Invalidate();return; }
        RecognizeOnRelease=ready;
        completion.TrySetResult(selection); Close();
    }
    protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg,Keys keyData)
    {
        if(keyData==Keys.Escape) { Cancel(); return true; }
        if(keyData==Keys.Enter && ForScreenshot && anchor!=null)
        {skipRecognition=true;ready=false;holdTimer.Stop();Invalidate();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { completion.TrySetResult(null); base.OnFormClosed(e); }
    protected override void Dispose(bool disposing) {if(disposing) holdTimer.Dispose();base.Dispose(disposing);}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var r=selection;
        r.Offset(-Left,-Top);
        if(frozen!=null)
        {
            e.Graphics.DrawImageUnscaled(frozen,0,0);
            using var outside=new Region(ClientRectangle);
            outside.Exclude(r);
            using var shade=new SolidBrush(Color.FromArgb(90,Color.Black));
            e.Graphics.FillRegion(shade,outside);
        }
        if(!selection.IsEmpty)
        {
            using var fill=new SolidBrush(Color.White); using var pen=new Pen(Color.Cyan,3);
            if(!ForScreenshot) e.Graphics.FillRectangle(fill,r);
            e.Graphics.DrawRectangle(pen,r);
            string action="松开开始录制";
            Point hint=new(r.Left,Math.Max(4,r.Top-38));
            if(ForScreenshot)
            {
                action=ready?"松手将识图 · Enter 仅保存":skipRecognition?"松手仅保存":"松手仅保存 · "+HoldHint;
                hint=PointToClient(pointer); hint.Offset(12,24);
            }
            DrawHint(e.Graphics,$"{r.Width} × {r.Height}  ·  {action}",hint);
        }
        else
        {
            var p=PointToClient(pointer); p.Y+=24;
            DrawHint(e.Graphics,ForScreenshot?"拖动框选 · 松手保存 · 按住"+HoldHint:"拖动框选 GIF 区域  ·  Esc / 右键取消",p);
        }
    }
    void DrawHint(Graphics g,string text,Point point)
    {
        using var font=new Font("Microsoft YaHei UI",11,FontStyle.Bold);
        var size=TextRenderer.MeasureText(text,font);
        var bounds=ForScreenshot?Rectangle.Intersect(ClientRectangle,RectangleToClient(Screen.FromPoint(pointer).Bounds)):ClientRectangle;
        if(bounds.IsEmpty) bounds=ClientRectangle;
        point.X=Math.Clamp(point.X,bounds.Left+4,Math.Max(bounds.Left+4,bounds.Right-size.Width-20));
        point.Y=Math.Clamp(point.Y,bounds.Top+4,Math.Max(bounds.Top+4,bounds.Bottom-size.Height-16));
        var box=new Rectangle(point,new Size(size.Width+16,size.Height+12));
        g.FillRectangle(ready?SystemBrushes.Highlight:Brushes.Black,box);
        TextRenderer.DrawText(g,text,font,new Point(point.X+8,point.Y+6),ready?SystemColors.HighlightText:Color.White);
    }
}
