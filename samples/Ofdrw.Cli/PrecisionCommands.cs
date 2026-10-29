using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;

internal static class PrecisionCommands
{
    private static readonly DateOnly Date=new(2026,10,29);
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 8 0 L 8 8 L 0 8 C");
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("create-precision-sample new.ofd [caller-licensed-font]");
        byte[]? bytes=null;
        if(args.Length==3)
        {
            using var input=File.OpenRead(args[2]);bytes=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var font=Ofdrw.Font.SfntFont.Load(bytes);
            foreach(var rune in "中文测试".EnumerateRunes())if(font.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks sample Chinese glyphs.");
        }
        var package=Document(bytes).BuildPackage();using var memory=new MemoryStream();package.Write(memory);memory.Position=0;using var reader=OfdReader.Open(memory);
        var editor=new OfdAnnotationEditor(reader,Date);var note=editor.AddRectangle(1,new(new(115,110,25,15),new(140,30,170,128),"OFDRW.NET",Date,ReadOnly:false));editor.WrapInPageBlocks(1,note,2);
        using var annMemory=new MemoryStream();editor.Build().Write(annMemory);annMemory.Position=0;using var annotated=OfdReader.Open(annMemory);
        using var attMemory=new MemoryStream();new OfdAttachmentEditor(annotated).Add(new("precision-data","中文.txt"),Encoding.UTF8.GetBytes("Precision owned payload")).Add(new("precision-empty","empty.bin"),[]).Build().Write(attMemory);attMemory.Position=0;using var attached=OfdReader.Open(attMemory);
        var result=new OfdNavigationEditor(attached).Set(new([new("Precision End",new(attached.GetDocument().Pages[3].Id))],[new("透明度目标",new(Bookmark:"Precision End"))])).Build();
        result.Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    private static FixedDocumentBuilder Document(byte[]? fontBytes)
    {
        var d=new FixedDocumentBuilder(new("dc601fcba38046b2b566730ba1b1d236",Title:"Precision and wrapper 中文",CreationDate:Date),new(0,0,160,150));
        OfdId? font=fontBytes is{}bytes?d.AddEmbeddedFont("Caller licensed CJK",bytes):null;
        var layer=d.AddDrawingParameter(new(LineWidth:3,FillColor:new([90,90,90]),StrokeColor:new([10,10,10]),Cap:"Butt"));
        var parent=d.AddDrawingParameter(new(LineWidth:2,FillColor:new([20,160,80],alpha:200),StrokeColor:new([200,20,30]),Cap:"Round",DashPattern:[3,1]));var wrapper=d.AddDrawingParameter(new(Relative:parent,Join:"Bevel"));
        var other=d.AddDrawingParameter(new(LineWidth:2.5,FillColor:new([80,40,200]),StrokeColor:new([30,100,200])));
        var own=d.AddDrawingParameter(new(FillColor:new([0,0,255],alpha:128)));var width=d.AddDrawingParameter(new(LineWidth:.7));
        var image=d.AddRgbaImage(2,1,[20,160,80,200,20,160,80,255]);var unit=d.AddComposite(60,25,b=>b.AddBlock(g=>
        {
            g.AddPath(Rect,new(0,0,8,8),stroke:true,fill:true,style:new(Alpha:128));g.AddPath(Rect,new(15,0,8,8),stroke:true,fill:true,style:new(DrawParameter:own));
            g.AddBlock(n=>{n.AddPath(Rect,new(30,0,8,8),stroke:true,fill:true,style:new(DrawParameter:width));n.AddPath(Rect,new(45,0,8,8),stroke:true,fill:true,style:new(DrawParameter:width,LineWidth:.3,FillColor:new([120,30,180],alpha:155),Alpha:181));});
            g.AddImage(image,new(0,15,20,8),new(Alpha:128));if(font is{}f)g.AddText("中文测试",new(28,12,30,12),f,3,x:1,y:8);
        }));
        var styled=new GraphicStyle(DrawParameter:wrapper,LineWidth:1.1){Cap="Square",DashPattern=[]};var template=d.AddTemplate("Wrapper template",new(0,0,160,150));template.SetDrawingParameters(layer).AddComposite(unit,new(10,100,65,30),styled);
        d.AddPage().SetDrawingParameters(layer).UseTemplate(template.Id).AddBlock(g=>{g.AddComposite(unit,new(10,10,65,30),styled);g.AddComposite(unit,new(80,55,65,30),new(DrawParameter:other,LineWidth:.9));});
        d.AddPage().SetDrawingParameters(layer).AddComposite(unit,new(30,10,30,65),styled with{Transform=new(0,1,-1,0,25,0)});
        var low=d.AddPage();for(var i=0;i<65;i++)low.AddPath(Rect,new(10,10,8,8),stroke:false,fill:true,fillColor:new(0,0,0),style:new(Alpha:1));
        var twice=d.AddPage();for(var i=0;i<2;i++)twice.AddPath(Rect,new(10,10,8,8),stroke:false,fill:true,fillColor:new(20,160,80),style:new(Alpha:128));return d;
    }
}
