namespace LightCapture;

sealed class RegionSelector : Form
{
    Point? anchor;
    Point pointer;
    Rectangle selection;
    readonly Bitmap? frozen;
    readonly Rectangle desktop;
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
    }
    public Task<Rectangle?> SelectAsync()
    {
        pointer=Control.MousePosition; Show(); Bounds=desktop; Activate(); Focus(); return completion.Task;
    }
    public void Cancel() { completion.TrySetResult(null); Close(); }
    internal static Rectangle Between(Point a,Point b,Rectangle bounds,bool includeEndPixel=false)
    {
        // The cursor cannot move beyond the last pixel of a monitor to finish a full-screen screenshot.
        int end=includeEndPixel && a!=b ? 1 : 0;
        var r=Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X)+end,Math.Max(a.Y,b.Y)+end);
        return Rectangle.Intersect(r,bounds);
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.SetWindowDisplayAffinity(Handle,0x11); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button==MouseButtons.Right) { Cancel(); return; }
        if(e.Button==MouseButtons.Left) { anchor=PointToScreen(e.Location); Capture=true; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); pointer=PointToScreen(e.Location);
        if(anchor is {} start) selection=Between(start,pointer,desktop,ForScreenshot);
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left || anchor==null) return;
        selection=Between(anchor.Value,PointToScreen(e.Location),desktop,ForScreenshot); Capture=false;
        int minimum=ForScreenshot?1:16;
        if(selection.Width<minimum || selection.Height<minimum) { anchor=null; selection=Rectangle.Empty; Invalidate(); return; }
        completion.TrySetResult(selection); Close();
    }
    protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg,Keys keyData)
    { if(keyData==Keys.Escape) { Cancel(); return true; } return base.ProcessCmdKey(ref msg,keyData); }
    protected override void OnFormClosed(FormClosedEventArgs e) { completion.TrySetResult(null); base.OnFormClosed(e); }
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
            string action=ForScreenshot?"松开保存到桌面":"松开开始录制";
            DrawHint(e.Graphics,$"{r.Width} × {r.Height}  ·  {action}",new Point(r.Left,Math.Max(4,r.Top-38)));
        }
        else
        {
            var p=PointToClient(pointer); p.Y+=24;
            DrawHint(e.Graphics,ForScreenshot?"框选截图 · 松手保存，2 秒后 Google 识图 · Enter 跳过识图":"拖动框选 GIF 区域  ·  Esc / 右键取消",p);
        }
    }
    void DrawHint(Graphics g,string text,Point point)
    {
        using var font=new Font("Microsoft YaHei UI",11,FontStyle.Bold);
        var size=TextRenderer.MeasureText(text,font);
        point.X=Math.Clamp(point.X,4,Math.Max(4,Width-size.Width-20)); point.Y=Math.Clamp(point.Y,4,Math.Max(4,Height-size.Height-16));
        var box=new Rectangle(point,new Size(size.Width+16,size.Height+12));
        g.FillRectangle(Brushes.Black,box); TextRenderer.DrawText(g,text,font,new Point(point.X+8,point.Y+6),Color.White);
    }
}
