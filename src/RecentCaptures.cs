using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LightCapture;

sealed class RecentCaptures : TableLayoutPanel
{
    static readonly Regex videoName=new(@"^(?:(?:Replay|Recording)_[0-9]{8}_[0-9]{6}(?:_[0-9]{3})?(?: \([0-9]+\))?\.mp4|GIF_[0-9]{8}_[0-9]{6}_[0-9]{3}\.gif)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex screenshotName=new(@"^轻录截图_[0-9]{8}_[0-9]{6}_[0-9]{3}(?: \([0-9]+\))?\.png$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    readonly Func<string> videoFolder;
    readonly string desktop;
    readonly Label title=new() {Text="最近保存",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
    readonly ToolTip tips=new();
    readonly (Button Open,Button Locate,Button Copy)[] rows=new (Button,Button,Button)[3];
    int generation;

    public RecentCaptures(Func<string> videoFolder,string desktop)
    {
        this.videoFolder=videoFolder;this.desktop=desktop;Dock=DockStyle.Fill;Margin=Padding.Empty;
        ColumnCount=3;RowCount=4;
        ColumnStyles.Add(new(SizeType.Percent,100));ColumnStyles.Add(new(SizeType.Absolute,62));ColumnStyles.Add(new(SizeType.Absolute,82));
        RowStyles.Add(new(SizeType.Absolute,24));Controls.Add(title,0,0);SetColumnSpan(title,3);
        for(int i=0;i<rows.Length;i++)
        {
            RowStyles.Add(new(SizeType.Percent,100f/3));
            var open=MakeButton("",Open);open.TextAlign=ContentAlignment.MiddleLeft;open.AutoEllipsis=true;
            var locate=MakeButton("定位",Locate);
            var copy=MakeButton("复制图片",CopyImage);
            rows[i]=(open,locate,copy);
            Controls.Add(open,0,i+1);Controls.Add(locate,1,i+1);Controls.Add(copy,2,i+1);
        }
    }
    Button MakeButton(string text,Action<string> action)
    {
        var button=new Button {Text=text,Dock=DockStyle.Fill,Visible=false,Margin=new Padding(0,1,3,1),UseMnemonic=false};
        button.Click+=(_,_)=> {
            if(button.Tag is not string file) return;
            try
            {
                if(!File.Exists(file)) throw new FileNotFoundException("文件已移动或删除。");
                action(file);
                if(action==CopyImage) button.Text="已复制";
            }
            catch(Exception ex) {MessageBox.Show(FindForm(),ex.Message,"最近保存");_=ReloadAsync();}
        };
        return button;
    }
    static void Open(string file)=>Process.Start(new ProcessStartInfo(file) {UseShellExecute=true});
    static void Locate(string file)=>Process.Start(new ProcessStartInfo("explorer.exe",$"/select,\"{file}\"") {UseShellExecute=false});
    static void CopyImage(string file)
    {
        using var image=new Bitmap(file);
        Clipboard.SetImage(image);
    }
    public async Task ReloadAsync()
    {
        int request=++generation;
        string folder=videoFolder();
        var files=await Task.Run(()=>FindFiles(folder,desktop));
        if(request!=generation || IsDisposed || Disposing) return;
        title.Text=files.Length==0?"最近保存 · 暂无记录":"最近保存";
        for(int i=0;i<rows.Length;i++)
        {
            string? path=files.ElementAtOrDefault(i);
            var (open,locate,copy)=rows[i];
            open.Tag=locate.Tag=copy.Tag=path;
            open.Visible=locate.Visible=path!=null;
            copy.Visible=path!=null && Path.GetExtension(path).Equals(".png",StringComparison.OrdinalIgnoreCase);
            copy.Text="复制图片";
            open.Text=Path.GetFileName(path);tips.SetToolTip(open,path);
        }
    }
    internal static string[] FindFiles(string videoFolder,string desktop)
    {
        var files=new List<FileInfo>();
        void Collect(string folder,Regex name)
        {
            try
            {
                foreach(var file in new DirectoryInfo(folder).EnumerateFiles())
                    if(name.IsMatch(file.Name) && file.Length>0) files.Add(file);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        Collect(videoFolder,videoName);Collect(desktop,screenshotName);
        return files.OrderByDescending(f=>f.LastWriteTimeUtc).ThenByDescending(f=>f.Name,StringComparer.OrdinalIgnoreCase)
            .Take(3).Select(f=>f.FullName).ToArray();
    }
    protected override void Dispose(bool disposing) {if(disposing) tips.Dispose();base.Dispose(disposing);}
}
