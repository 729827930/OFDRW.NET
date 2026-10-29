using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;

internal static class CompositeCommands
{
    internal static int Run(string[] args)
    {
        if(args[0]=="inspect-composites")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-composites input.ofd [zero-based-document]");using var r=OfdReader.Open(args[1]);var doc=args.Length==3?int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0;var pageCount=r.GetPageCount(doc);if(pageCount>1000)throw new InvalidDataException("Composite inspection exceeds1000pages.");r.ValidateAllComposites(doc);long reserve=1024+256L*pageCount;
            var definitions=r.GetResources(doc).Resources.Where(v=>v.Descriptor.Kind==ResourceKind.CompositeGraphicUnit).Select(v=>{if(v.DescriptorPath.Length>4096)throw new InvalidDataException("Composite descriptor path inspection exceeds4096characters.");reserve+=512+6L*v.DescriptorPath.Length;if(reserve>2*1024*1024)throw new InvalidDataException("Composite inspection output reservation exceeds2MiB.");var unit=r.GetComposite(v.Descriptor.Id,doc);return new{Id=unit.Id.Value,unit.Width,unit.Height,Children=unit.Objects.Count,DescriptorPath=v.DescriptorPath};}).ToArray();
            var pages=Enumerable.Range(1,r.GetPageCount(doc)).Select(p=>new{Page=p,RawObjects=r.GetDrawingSequence(p,doc).Sum(s=>s.Layer.Objects.Count),RenderableObjects=r.GetRenderableSequence(p,doc).Sum(s=>s.Layer.Objects.Count)}).ToArray();
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new{Definitions=definitions,Pages=pages,Usage=r.CompositeUsage},new JsonSerializerOptions{WriteIndented=true});if(bytes.Length>2*1024*1024)throw new InvalidDataException("Composite inspection exceeds2MiB.");Console.WriteLine(System.Text.Encoding.UTF8.GetString(bytes));return 0;
        }
        if(args.Length is not(2 or 3))throw new ArgumentException("create-composite|create-grouped-sample output.ofd [caller-licensed-font]");
        var grouped=args[0]=="create-grouped-sample";
        var d=new FixedDocumentBuilder(new("1b4a6e7e0fcb4d81a4305e5ec0311041",Title:"Reusable vector 中文",CreationDate:new(2026,10,29)),new(0,0,120,100));OfdId? font=null;
        if(args.Length==3){using var input=File.OpenRead(args[2]);var data=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var metrics=Ofdrw.Font.SfntFont.Load(data);foreach(var rune in "中文测试".EnumerateRunes())if(metrics.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks the requested Chinese sample glyphs.");font=d.AddEmbeddedFont("Caller licensed CJK",data);}
        var image=d.AddRgbImage(2,1,[240,60,30,30,130,210]);var unit=d.AddComposite(40,30,c=>
        {
            if(grouped)
            {
                c.AddBlock(b=>{b.AddPath(PathData.Parse("M 0 0 L 32 0 L 32 14 L 0 14 C"),new(2,3,40,20),stroke:false,fill:true,fillColor:new(220,40,20),style:new(Alpha:160));
                    b.AddBlock(n=>{n.AddImage(image,new(5,18,20,8));if(font is{}f)n.AddText("中文测试",new(1,1,38,15),f,5,x:1,y:10);});b.AddBlock(_=>{});});return;
            }
            c.AddPath(PathData.Parse("M 0 0 L 32 0 L 32 14 L 0 14 C"),new(2,3,40,20),stroke:false,fill:true,fillColor:new(220,40,20),style:new(Alpha:160));
            c.AddImage(image,new(5,18,20,8));if(font is{}f)c.AddText("中文测试",new(1,1,38,15),f,5,x:1,y:10);
        });
        var t=d.AddTemplate("Vector reuse",new(0,0,120,100));t.AddComposite(unit,new(15,15,40,30));
        d.AddPage(new(0,0,120,100)).UseTemplate(t.Id).AddComposite(unit,new(65,25,40,30));
        d.AddPage(new(0,0,120,100)).AddComposite(unit,new(20,15,60,70),new(Transform:new(0,1.5,-1.5,0,45,0)));
        var package=d.BuildPackage();using(var buffer=new MemoryStream())
        {
            package.Write(buffer);buffer.Position=0;using var r=OfdReader.Open(buffer);r.ValidateAllComposites();
            if(grouped)
            {
                var editor=new OfdAnnotationEditor(r,new(2026,10,29));var note=editor.AddRectangle(1,new(new(10,75,20,10),new(30,150,90),"OFDRW.NET",new(2026,10,29),ReadOnly:false));editor.WrapInPageBlocks(1,note,3);
                if(font is{}f){var text=editor.AddText(2,new(new(10,75,40,15),f,"中文测试",4,1,9,new(30,50,90),"OFDRW.NET",new(2026,10,29),ReadOnly:false));editor.WrapInPageBlocks(2,text,2);}package=editor.Build();
            }
        }
        package.Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
}
