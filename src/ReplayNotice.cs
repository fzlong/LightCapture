using System.Runtime.InteropServices;

namespace LightCapture;

// This is a passive top-level window. It never activates a WinForms control or takes keyboard focus.
sealed class ReplayNotice : NativeWindow,IDisposable
{
    const int WsPopup=unchecked((int)0x80000000);
    const int NoActivate=0x08000000,Transparent=0x20,ToolWindow=0x80,Layered=0x80000;
    const uint SwpNoActivate=0x0010,SwpShow=0x0040;
    const TextFormatFlags TextFlags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
    [StructLayout(LayoutKind.Sequential)]
    struct PaintData {public IntPtr Dc;public int Erase;public Rectangle Edges;public int Restore,Update;[MarshalAs(UnmanagedType.ByValArray,SizeConst=32)] public byte[] Reserved;}
    [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr hwnd,out PaintData data);
    [DllImport("user32.dll")] static extern bool EndPaint(IntPtr hwnd,ref PaintData data);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint key,byte alpha,uint flags);
    [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr hwnd,IntPtr rect,bool erase);
    [DllImport("user32.dll")] static extern bool UpdateWindow(IntPtr hwnd);
    readonly Font font=new("Microsoft YaHei UI",11,FontStyle.Bold);
    readonly System.Windows.Forms.Timer hideTimer=new();
    Size size;
    public string Message {get;private set;}="";
    public bool Visible=>Handle!=IntPtr.Zero && IsWindowVisible(Handle);
    public ReplayNotice()=>hideTimer.Tick+=(_,_)=>{hideTimer.Stop();ShowWindow(Handle,0);};
    public void Display(string text,Rectangle area,int milliseconds=0)
    {
        hideTimer.Stop();Message=text;
        if(Handle==IntPtr.Zero)
        {
            CreateHandle(new CreateParams {Caption="轻录回放提示",Style=WsPopup,ExStyle=NoActivate|Transparent|ToolWindow|Layered});
            Native.SetWindowDisplayAffinity(Handle,0x11);
            SetLayeredWindowAttributes(Handle,0,242,2);
        }
        int width=Math.Min(400,Math.Max(180,area.Width-32));
        int height=Math.Clamp(TextRenderer.MeasureText(text,font,new Size(width-24,0),TextFlags).Height+18,44,120);
        size=new(width,height);
        SetWindowPos(Handle,new IntPtr(-1),area.Right-width-16,area.Top+16,width,height,SwpNoActivate|SwpShow);
        InvalidateRect(Handle,IntPtr.Zero,false);UpdateWindow(Handle);
        if(milliseconds>0) {hideTimer.Interval=milliseconds;hideTimer.Start();}
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x84) {m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
        if(m.Msg!=0x0f) {base.WndProc(ref m);return;}
        var dc=BeginPaint(Handle,out var paint);
        try
        {
            if(dc!=IntPtr.Zero)
            {
                using var g=Graphics.FromHdc(dc);
                g.Clear(Color.FromArgb(32,36,40));
                TextRenderer.DrawText(g,Message,font,new Rectangle(12,5,size.Width-24,size.Height-10),Color.White,TextFlags);
            }
        }
        finally {EndPaint(Handle,ref paint);}
    }
    public void Dispose() {hideTimer.Dispose();if(Handle!=IntPtr.Zero) DestroyHandle();font.Dispose();}
}
