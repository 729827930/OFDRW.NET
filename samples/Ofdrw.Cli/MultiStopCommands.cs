using System.Text;
using Ofdrw.Core;
using Ofdrw.Writer;

internal static class MultiStopCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("create-multistop-sample new.ofd [caller-licensed-font]");byte[]? bytes=null;
        if(args.Length==3)
        {
            using var input=File.OpenRead(args[2]);bytes=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var font=Ofdrw.Font.SfntFont.Load(bytes);
            foreach(var rune in "中文测试".EnumerateRunes())if(font.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks sample Chinese glyphs.");
        }
        Document(bytes).Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    internal static GradientStop[] Stops(OfdId? space=null,bool alternate=false)=>[
        new(0,new([20,160,80],colorSpace:space)),new(.25,new(alternate?[200,30,210]:[240,190,30],colorSpace:space)),
        new(.7,new([40,70,230],colorSpace:space)),new(1,new([220,40,200],colorSpace:space))];
    internal static FixedDocumentBuilder Document(byte[]? fontBytes)
    {
        var d=new FixedDocumentBuilder(new("4a40d3398e7a4790a751654f71997140",Title:"Piecewise gradients 中文",CreationDate:new(2026,10,29)),new(0,0,100,80));
        var cs=d.AddColorSpace(new());OfdId? font=fontBytes is{}bytes?d.AddEmbeddedFont("Caller licensed CJK",bytes):null;
        OfdColor Axial(int mode=3,byte alpha=255,bool alternate=false)=>OfdColor.FromAxial(AxialShading.CreateWithStops(new(4,10),new(16,10),Stops(cs,alternate),mode),alpha);
        OfdColor Radial(int mode=3,byte alpha=255)=>OfdColor.FromRadial(RadialShading.CreateWithStops(new(10,10),4,8,Stops(cs),mode),alpha);
        var leaf=d.AddComposite(22,22,c=>c.AddPath(Rect,new(1,1,20,20),stroke:false,fill:true,style:new(FillColor:Axial(alpha:200),Alpha:128)));
        var parent=d.AddComposite(25,25,c=>c.AddBlock(b=>b.AddComposite(leaf,new(1,1,22,22))));
        var template=d.AddTemplate("Multistop shared template",new(0,0,100,80));template.AddComposite(parent,new(72,45,25,25));
        var first=d.AddPage().UseTemplate(template.Id);
        for(var mode=0;mode<4;mode++)first.AddPath(Rect,new(5+mode*23,5,20,20),stroke:false,fill:true,style:new(FillColor:Axial(mode)));
        first.AddComposite(parent,new(5,40,25,25));if(font is{}f)first.AddText("中文测试",new(35,43,36,12),f,4,x:1,y:7);
        var second=d.AddPage();for(var mode=0;mode<4;mode++)second.AddPath(Rect,new(5+mode*23,5,20,20),stroke:false,fill:true,style:new(FillColor:Radial(mode)));
        second.AddPath(Rect,new(8,42,20,20),stroke:false,fill:true,style:new(FillColor:Axial(alternate:true)));
        second.AddPath(Rect,new(35,40,35,32),stroke:true,fill:true,style:new(Transform:new(1,.5,.5,1,0,0),LineWidth:.4,FillColor:Radial(alpha:127),Alpha:187,
            Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C M 6 6 L 6 14 L 14 14 L 14 6 C"),transformWithObject:true)));
        return d;
    }
}
