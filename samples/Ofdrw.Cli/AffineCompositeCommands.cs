using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class AffineCompositeCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("create-affine-composite new.ofd [caller-licensed-font]");byte[]? data=null;
        if(args.Length==3)
        {
            using var input=File.OpenRead(args[2]);data=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var font=Ofdrw.Font.SfntFont.Load(data);
            foreach(var rune in "中文测试".EnumerateRunes())if(font.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks sample Chinese glyphs.");
        }
        var package=Document(data).BuildPackage();using(var memory=new MemoryStream()){package.Write(memory);memory.Position=0;using var reader=OfdReader.Open(memory);reader.ValidateAllComposites();}package.Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    private static PathData Rect(double width,double height)=>PathData.Parse($"M 0 0 L {OfdXml.Number(width)} 0 L {OfdXml.Number(width)} {OfdXml.Number(height)} L 0 {OfdXml.Number(height)} C");
    internal static FixedDocumentBuilder Document(byte[]? fontBytes)
    {
        var d=new FixedDocumentBuilder(new("4141c3398e7a4790a751654f71997141",Title:"Affine reusable vectors 中文",CreationDate:new(2026,10,29)),new(0,0,120,100));
        OfdId? font=fontBytes is{}bytes?d.AddEmbeddedFont("Caller licensed CJK",bytes):null;var image=d.AddRgbImage(2,1,[240,60,30,30,130,210]);
        var outer=d.AddDrawingParameter(new(LineWidth:.6,FillColor:new([20,160,80],alpha:200),StrokeColor:new([40,50,80]),Cap:"Round",DashPattern:[2,1]));
        var inner=d.AddDrawingParameter(new(FillColor:new([180,40,100],alpha:200),DashPattern:[]));
        var leaf=d.AddComposite(20,18,c=>
        {
            c.AddPath(Rect(24,20),new(-1,-1,24,20),stroke:false,fill:true,style:new(Alpha:128));
            c.AddImage(image,new(2,10,8,4));if(font is{}f)c.AddText("中文测试",new(1,1,18,8),f,3,x:1,y:5,style:new(FillColor:new([0,0,0])));
        });
        var branch=d.AddComposite(60,50,c=>
        {
            c.AddComposite(leaf,new(5,4,24,24),new(Transform:new(1,.25,.5,1,0,0)));
            c.AddBlock(b=>b.AddComposite(leaf,new(32,10,24,24),new(DrawParameter:inner,Transform:new(-.8,.6,.6,.8,15,0),Clips:ClipSet.Polygon(Rect(18,16),transformWithObject:true))));
        });
        var root=d.AddComposite(70,60,c=>c.AddComposite(branch,new(3,4,64,54),new(Transform:new(1,.2,-.15,1,5,0))));
        var template=d.AddTemplate("Affine shared template",new(0,0,120,100));template.AddComposite(root,new(5,5,100,80),new(DrawParameter:outer,Transform:new(.9,-.2,.3,1,2,15)));
        d.AddPage().UseTemplate(template.Id).AddComposite(leaf,new(92,5,24,24),new(DrawParameter:inner,Transform:new(1,.1,0,1,0,0)));
        d.AddPage().AddComposite(root,new(10,8,100,85),new(DrawParameter:outer,Transform:new(-.9,.2,.3,1,68,0),Clips:ClipSet.Polygon(Rect(82,75),transformWithObject:false)));
        return d;
    }
}
