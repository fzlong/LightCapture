using System.Drawing.Imaging;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LightCapture;

static class Regression
{
    internal static void Check(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException(message);
    }

    [STAThread]
    static int Main(string[] args)
    {
        using var sign=MakeSelectedSign();
        var folder=Directory.CreateTempSubdirectory("LightCapture-screenshot-");
        try
        {
            var timestamp=new DateTime(2026,1,2,3,4,5,6);
            var saved=DesktopScreenshot.Save(sign,folder.FullName,timestamp);
            var second=DesktopScreenshot.Save(sign,folder.FullName,timestamp);
            Check(saved.Path!=second.Path && folder.GetFiles().Length==2,"Two captures in the same millisecond must both survive.");
            Check(File.ReadAllBytes(saved.Path).SequenceEqual(saved.Png),"Upload bytes must match the lossless crop on disk.");
            using(var png=new Bitmap(saved.Path))
                Check(png.RawFormat.Guid==ImageFormat.Png.Guid && png.Size==sign.Size &&
                    png.GetPixel(0,0).ToArgb()==Color.ForestGreen.ToArgb(),"Saved PNG dimensions or pixels changed.");
            Check(DesktopScreenshot.DesktopFolder==Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Wrong Windows desktop folder.");
            Console.WriteLine("PASS: negative desktop coordinates, reverse drag, lossless PNG and simultaneous filenames.");

            VerifyRequest(saved).GetAwaiter().GetResult();
            if(args.Contains("--ui")) ScreenshotWindowTests.Run(saved);
            if(args.Contains("--capture"))
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                var desktop=SystemInformation.VirtualScreen;
                using var snapshot=DesktopScreenshot.FreezeAsync(desktop,Screen.AllScreens.Select(s=>s.Bounds).ToArray(),CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(12)).GetAwaiter().GetResult();
                Check(snapshot.Size==desktop.Size,"Virtual desktop dimensions differ from the frozen frame.");
                Console.WriteLine($"PASS: native capture {snapshot.Width} x {snapshot.Height} in memory.");
            }
            if(args.Contains("--live"))
            {
                // Only the generated EXIT sign is ever passed to the external service.
                var reading=GeminiVision.AnalyzeAsync(saved.Png,CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine($"Real Hydrogen translation: {reading.Translation}\nReal Hydrogen description: {reading.Description}");
            }
            return 0;
        }
        catch(Exception ex) {Console.Error.WriteLine(ex.Message);return 1;}
        finally
        {
            foreach(var file in folder.GetFiles()) file.Delete();
            folder.Delete();
        }
    }

    static Bitmap MakeSelectedSign()
    {
        var bounds=new Rectangle(-270,-100,520,240);
        var sign=new Rectangle(110,44,310,144);
        using var full=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format24bppRgb);
        using(var drawing=Graphics.FromImage(full))
        {
            drawing.Clear(Color.OrangeRed);
            using var green=new SolidBrush(Color.ForestGreen);
            using var font=new Font("Arial",62,FontStyle.Bold,GraphicsUnit.Pixel);
            using var center=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
            drawing.FillRectangle(green,sign);
            drawing.DrawString("EXIT",font,Brushes.White,sign,center);
        }
        var absolute=sign;
        absolute.Offset(bounds.Location);
        var selected=RegionSelector.Between(new Point(absolute.Right-1,absolute.Bottom-1),absolute.Location,bounds,true);
        Check(selected==absolute,"Reverse drag has incorrect bounds.");
        Check(RegionSelector.Between(bounds.Location,new Point(bounds.Right-1,bounds.Bottom-1),bounds,true)==bounds,"Screen-edge pixels were lost.");
        var crop=DesktopScreenshot.Crop(full,bounds,selected);
        Check(crop.Size==sign.Size && crop.GetPixel(crop.Width-1,crop.Height-1).ToArgb()==Color.ForestGreen.ToArgb(),"Pixels outside the sign entered the selection.");
        return crop;
    }

    static async Task VerifyRequest(SavedScreenshot saved)
    {
        var answer=JsonSerializer.Serialize(new {translation="出口",description="绿色标志上写着白色的 EXIT。"});
        using var client=new HttpClient(new Handler(async(request,token)=>
        {
            Check(request.Method==HttpMethod.Post && request.RequestUri?.AbsoluteUri==
                "https://generativelanguage.googleapis.com/v1beta/models/gemini-4-hydrogen:generateContent","Unexpected model or endpoint.");
            Check(request.Headers.GetValues("x-goog-api-key").Single()=="test-only","Missing API key header.");
            using var doc=JsonDocument.Parse(await request.Content!.ReadAsStreamAsync(token));
            var root=doc.RootElement;
            var parts=root.GetProperty("contents")[0].GetProperty("parts");
            var image=parts[0].GetProperty("inlineData");
            Check(parts.GetArrayLength()==2 && image.GetProperty("mimeType").GetString()=="image/png"
                && image.GetProperty("data").GetBytesFromBase64().SequenceEqual(saved.Png),"Unexpected image or extra content in the request.");
            var config=root.GetProperty("generationConfig").GetProperty("thinkingConfig");
            Check(config.GetProperty("thinkingLevel").GetString()=="LOW" && !config.GetProperty("includeThoughts").GetBoolean(),"Wrong thinking mode.");
            return new HttpResponseMessage(HttpStatusCode.OK) {Content=JsonContent.Create(new {candidates=new[]{
                new {content=new {parts=new object[]{new {thought=true,text="ignored"},new {text=answer}}}}
            }})};
        }));
        int dispatched=0;
        var reading=await GeminiVision.AnalyzeAsync(client,"test-only",saved.Png,CancellationToken.None,()=>dispatched++);
        Check(dispatched==1,"A request submitted to the HTTP client must report its start once.");
        try
        {
            await GeminiVision.AnalyzeAsync(client,"bad\r\nkey",saved.Png,CancellationToken.None,()=>dispatched++);
            throw new Exception("Invalid credentials should fail before dispatch.");
        }
        catch(InvalidOperationException) {Check(dispatched==1,"Local preparation failures must not report a dispatched request.");}
        Check(reading.Translation=="出口" && reading.Description.Contains("绿色"),"Could not read the Chinese translation and description.");
        using var limited=new HttpClient(new Handler((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests))));
        try
        {
            await GeminiVision.AnalyzeAsync(limited,"test-only",saved.Png,CancellationToken.None);
            throw new InvalidOperationException("Expected a quota error.");
        }
        catch(IOException ex) when(ex.Message.Contains("额度")) { }
        var large=(byte[])saved.Png.Clone();
        Array.Resize(ref large,14_100_000);
        var attachment=GeminiVision.PrepareImage(large);
        using var compressed=new MemoryStream(attachment.Bytes);
        using var image=new Bitmap(compressed);
        Check(attachment.Mime=="image/jpeg" && image.Size==new Size(310,144) && attachment.Bytes.Length<14_000_000,"Oversized inline image was not bounded.");
        Console.WriteLine("PASS: cropped payload, Hydrogen LOW, structured translation, quota error and large image handling.");
    }

    sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>send(request,token);
    }
}
