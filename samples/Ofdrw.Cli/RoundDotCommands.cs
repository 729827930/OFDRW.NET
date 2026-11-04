using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Writer;

internal static class RoundDotCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=3)throw new ArgumentException("create-round-dots <new.ofd> <caller-licensed-cjk.otf>");
        using var stream=File.OpenRead(args[2]);var bytes=SfntFont.ReadBoundedBytes(stream,new(MaxBytes:16*1024*1024));var metrics=SfntFont.Load(bytes);
        var d=new FixedDocumentBuilder(new("owned-round-dots161",Title:"中文点线表单"),new(0,0,100,80));var font=d.AddEmbeddedFont("Caller licensed CJK",bytes);
        GraphicStyle Pen(double phase=0,double gap=8,double width=2,byte alpha=255)=>new(LineWidth:width,Alpha:alpha){Cap="Round",Join="Miter",DashPattern=[0,gap],DashOffset=phase};
        void Title(FixedPageBuilder page,string value){var run=metrics.Measure(value,4);page.AddText(value,new(5,2,90,10),font,4,y:6,advances:run.Glyphs.Take(run.Glyphs.Count-1).Select(g=>g.Advance).ToArray());}
        var p=d.AddPage();Title(p,"中文表单");
        for(var i=0;i<3;i++)p.AddPath(PathData.Parse($"M 10 {20+i*15} L 90 {20+i*15}"),new(0,0,100,80),true,false,strokeColor:i==0?new(0,0,0):i==1?new(20,100,180):new(140,50,100),style:Pen(new[]{0d,2,-2}[i]));
        p.AddPath(PathData.Parse("M 10 65 L 90 65"),new(0,0,100,80),true,false,strokeColor:new(0,0,0),style:Pen(gap:3,width:4,alpha:128));
        var t=d.AddTemplate("Round dots",new(0,0,100,80));t.AddPath(PathData.Parse("M 10 12 L 88 12"),new(0,0,100,80),true,false,strokeColor:new(50,50,50),style:Pen(gap:6));
        var u=d.AddComposite(40,25,b=>b.AddPath(PathData.Parse("M 4 8 L 16 8 L 16 20"),new(0,0,40,25),true,false,strokeColor:new(20,130,70),style:Pen(gap:6)));
        var second=d.AddPage().UseTemplate(t.Id).AddComposite(u,new(10,25,60,37.5));Title(second,"中文测试");
        second.AddBlock(b=>b.AddPath(PathData.Parse("M 10 60 L 75 60"),new(0,0,100,80),true,false,strokeColor:new(30,70,180),style:Pen(gap:6)with{Transform=new(1,.2,.3,1,0,0),Clips=ClipSet.Polygon(PathData.Parse("M 0 0 L 70 0 L 70 80 L 0 80 C"))}));
        var glyphPen=d.AddDrawingParameters(lineWidth:.6,cap:"Round",dashPattern:[0,1]);second.AddPaintedText("A",new(75,18,20,20),font,10,true,false,x:2,y:12,style:new(DrawParameter:glyphPen));
        d.Write(args[1]);Console.WriteLine("Wrote bounded Round [0,gap] dots; other zero-entry modes remain unsupported in native preview.");return 0;
    }
}
