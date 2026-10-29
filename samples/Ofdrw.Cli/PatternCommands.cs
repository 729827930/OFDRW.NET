using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
internal static class PatternCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("create-pattern-sample new.ofd [caller-licensed-font]");byte[]? data=null;
        if(args.Length==3){using var input=File.OpenRead(args[2]);data=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var f=Ofdrw.Font.SfntFont.Load(data);foreach(var rune in "中文测试".EnumerateRunes())if(f.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks Chinese sample glyphs.");}
        var package=Document(data).BuildPackage();using(var memory=new MemoryStream()){package.Write(memory);memory.Position=0;using var reader=OfdReader.Open(memory);reader.ValidateAllComposites();}package.Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    private static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    internal static FixedDocumentBuilder Document(byte[]? fontBytes)
    {
        var d=new FixedDocumentBuilder(new("4242c3398e7a4790a751654f71997142",Title:"Tiled vector patterns 中文",CreationDate:new(2026,10,29)),new(0,0,100,80));var cs=d.AddColorSpace(new());OfdId? font=fontBytes is{}bytes?d.AddEmbeddedFont("Caller licensed CJK",bytes):null;var image=d.AddRgbImage(2,1,[240,60,30,30,130,210]);
        var dots=OfdColor.FromPattern(new(new(1),2,2,Rect(1,1),new([20,160,80],colorSpace:cs),4,4));
        var hatch=OfdColor.FromPattern(new(new(1),4,4,PathData.Parse("M 0 0 L 1 0 L 4 3 L 4 4 L 3 4 L 0 1 C"),new([180,40,100],colorSpace:cs),6,6),200);
        var leaf=d.AddComposite(22,22,c=>c.AddPath(Rect(20,20),new(1,1,20,20),stroke:false,fill:true,style:new(FillColor:dots)));
        var parent=d.AddComposite(26,26,c=>c.AddBlock(b=>b.AddComposite(leaf,new(2,2,22,22),new(Transform:new(1,.2,.25,1,0,0)))));
        var template=d.AddTemplate("Tiling shared template",new(0,0,100,80));template.AddComposite(parent,new(70,45,28,30));var one=d.AddPage().UseTemplate(template.Id);
        one.AddPath(Rect(20,20),new(5,5,20,20),stroke:true,fill:true,style:new(LineWidth:.3,FillColor:dots,StrokeColor:new([40,50,80])));
        one.AddPath(Rect(20,20),new(30,5,20,20),stroke:false,fill:true,style:new(FillColor:dots,Transform:new(1,0,0,1,-1,-1)));
        one.AddPath(Rect(20,20),new(55,5,35,30),stroke:false,fill:true,style:new(FillColor:hatch,Alpha:128,Transform:new(1,.25,.5,1,0,0)));
        one.AddComposite(parent,new(5,40,28,30));if(font is{}f)one.AddText("中文测试",new(35,42,32,12),f,4,x:1,y:7);one.AddImage(image,new(36,62,16,8));
        var two=d.AddPage();two.SetArea(new(new(10,20,100,80)));two.AddPath(Rect(40,30),new(15,25,40,30),stroke:false,fill:true,fillColor:new(30,100,200));two.AddPath(Rect(40,30),new(15,25,40,30),stroke:false,fill:true,style:new(Alpha:128,FillColor:hatch,Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 40 0 L 40 30 L 0 30 C M 10 8 L 10 20 L 25 20 L 25 8 C"),transformWithObject:true)));
        two.AddPath(Rect(20,20),new(70,45,30,30),stroke:false,fill:true,style:new(FillColor:dots,Transform:new(-1,.25,.5,1,20,0)));return d;
    }
}
