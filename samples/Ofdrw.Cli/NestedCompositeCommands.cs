using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class NestedCompositeCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("create-nested-composite new.ofd [caller-licensed-font]");byte[]? data=null;
        if(args.Length==3)
        {
            using var input=File.OpenRead(args[2]);data=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var font=Ofdrw.Font.SfntFont.Load(data);
            foreach(var rune in "中文测试".EnumerateRunes())if(font.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks sample Chinese glyphs.");
        }
        var p=Document(data).BuildPackage();using(var bytes=new MemoryStream()){p.Write(bytes);bytes.Position=0;using var reader=OfdReader.Open(bytes);reader.ValidateAllComposites();}p.Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    internal static FixedDocumentBuilder Document(byte[]? fontBytes)
    {
        var d=new FixedDocumentBuilder(new("b07731db85b44c0184242e016d3eae38",Title:"Nested vectors 中文",CreationDate:new(2026,10,29)),new(0,0,120,100));
        OfdId? font=fontBytes is{}bytes?d.AddEmbeddedFont("Caller licensed CJK",bytes):null;
        var image=d.AddRgbImage(2,1,[240,60,30,30,130,210]);
        var outer=d.AddDrawingParameter(new(LineWidth:.8,FillColor:new([20,160,80],alpha:200),StrokeColor:new([40,50,80]),DashPattern:[2,1],Cap:"Round"));
        var inner=d.AddDrawingParameter(new(FillColor:new([180,40,100],alpha:200),DashPattern:[]));
        var leaf=d.AddComposite(20,18,c=>
        {
            c.AddPath(Rect(24,20),new(-1,-1,24,20),stroke:false,fill:true,style:new(Alpha:128));
            c.AddImage(image,new(2,10,8,4));if(font is{}f)c.AddText("中文测试",new(1,1,18,8),f,3,x:1,y:5,style:new(FillColor:new([0,0,0])));
        });
        var branch=d.AddComposite(50,40,c=>
        {
            c.AddPath(Rect(2,2),new(0,0,2,2),stroke:false,fill:true,fillColor:new(20,40,180));
            c.AddComposite(leaf,new(4,3,20,18));
            c.AddBlock(b=>b.AddBlock(n=>n.AddComposite(leaf,new(28,8,20,18),new(DrawParameter:inner,Transform:new(0,1,-1,0,18,0),LineWidth:.4,Clips:ClipSet.Polygon(Rect(18,16),transformWithObject:true)))));
            c.AddPath(Rect(2,2),new(0,0,2,2),stroke:false,fill:true,fillColor:new(20,40,180));
        });
        var root=d.AddComposite(70,55,c=>c.AddComposite(branch,new(3,4,50,40)));
        var template=d.AddTemplate("Nested shared template",new(0,0,120,100));template.AddComposite(root,new(5,5,70,55),new(DrawParameter:outer));
        d.AddPage().UseTemplate(template.Id).AddComposite(leaf,new(88,8,20,18),new(DrawParameter:inner));
        d.AddPage().AddComposite(root,new(10,8,85,80),new(DrawParameter:outer,Transform:new(0,1,-1,0,70,0),Clips:ClipSet.Polygon(Rect(65,50),transformWithObject:true)));
        return d;
    }
    private static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
}
