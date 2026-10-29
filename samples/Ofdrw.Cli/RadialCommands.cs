using System.Text;
using Ofdrw.Core;
using Ofdrw.Writer;

internal static class RadialCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("create-radial-sample new.ofd [caller-licensed-font]");byte[]? data=null;
        if(args.Length==3)
        {
            using var input=File.OpenRead(args[2]);data=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var font=Ofdrw.Font.SfntFont.Load(data);
            foreach(var rune in "中文测试".EnumerateRunes())if(font.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks sample Chinese glyphs.");
        }
        Document(data).Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    private static PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    private static OfdColor Paint(int extend=0,byte alpha=255,double start=4)=>OfdColor.FromRadial(new(new(10,10),start,8,new([20,160,80]),new([220,40,200]),extend),alpha);
    internal static FixedDocumentBuilder Document(byte[]? fontBytes)
    {
        var d=new FixedDocumentBuilder(new("2a11c3398e7a4790a751654f71997139",Title:"Radial paint 中文",CreationDate:new(2026,10,29)),new(0,0,100,80));OfdId? font=fontBytes is{}bytes?d.AddEmbeddedFont("Caller licensed CJK",bytes):null;
        var leaf=d.AddComposite(22,22,c=>c.AddPath(Rect,new(1,1,20,20),stroke:false,fill:true,style:new(FillColor:Paint(3,200),Alpha:128)));
        var parent=d.AddComposite(25,25,c=>c.AddBlock(b=>b.AddComposite(leaf,new(1,1,22,22))));var template=d.AddTemplate("Radial shared template",new(0,0,100,80));template.AddComposite(parent,new(72,45,25,25));
        var first=d.AddPage().UseTemplate(template.Id);
        for(var mode=0;mode<4;mode++)first.AddPath(Rect,new(5+mode*23,5,20,20),stroke:false,fill:true,style:new(FillColor:Paint(mode)));
        first.AddComposite(parent,new(5,40,25,25));if(font is{}f)first.AddText("中文测试",new(35,43,36,12),f,4,x:1,y:7);
        var second=d.AddPage();second.AddPath(Rect,new(10,10,45,40),stroke:true,fill:true,style:new(Transform:new(1,.5,.5,1,0,0),LineWidth:.4,FillColor:Paint(3,start:0)));
        second.AddPath(Rect,new(65,45,20,20),stroke:false,fill:true,style:new(Alpha:187,FillColor:Paint(3,127),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C M 5 5 L 5 15 L 15 15 L 15 5 C"),transformWithObject:true)));
        return d;
    }
}
