using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class StyleCommands
{
    internal static int Run(string[] args)
    {
        if(args[0]=="inspect-styles")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-styles input.ofd [zero-based-document]");using var reader=OfdReader.Open(args[1]);var document=args.Length==3?int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0;
            var pages=reader.GetPageCount(document);if(pages>1000)throw new InvalidDataException("Style inspection exceeds1000pages.");var output=new List<object>();long reserve=1024;var count=0;
            for(var page=1;page<=pages;page++)foreach(var source in reader.GetRenderableSequence(page,document))foreach(var graphic in source.Layer.Objects)
            {
                if(++count>4096||source.PagePath.Length>4096)throw new InvalidDataException("Style inspection object/path limit exceeded.");
                var style=source.ResolveStyle(graphic);reserve+=1536+6L*source.PagePath.Length+40L*style.DashPattern.Count;if(reserve>2*1024*1024)throw new InvalidDataException("Style inspection output reservation exceeds2MiB.");
                output.Add(new{Page=page,source.PagePath,source.IsTemplate,source.IsAnnotation,Layer=source.Layer.Id.Value,LayerDrawParam=source.Layer.DrawParameter?.Value,Id=graphic.Id?.Value,CompositeOwner=source.CompositeOwnerId?.Value,CompositeResource=source.CompositeResourceId?.Value,graphic.Kind,style});
            }
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new{Objects=output,Usage=reader.StyleUsage},new JsonSerializerOptions{WriteIndented=true});if(bytes.Length>2*1024*1024)throw new InvalidDataException("Style inspection output exceeds2MiB.");Console.WriteLine(Encoding.UTF8.GetString(bytes));return 0;
        }
        if(args.Length is not(2 or 3))throw new ArgumentException("create-style-sample new.ofd [caller-licensed-font]");
        var d=new FixedDocumentBuilder(new("9f7c78a13b2d4661a67431ec21849f35",Title:"Inherited styles 中文",CreationDate:new(2026,10,29)),new(0,0,140,130));OfdId? font=null;
        if(args.Length==3)
        {
            using var stream=File.OpenRead(args[2]);var bytes=Ofdrw.Font.SfntFont.ReadBoundedBytes(stream);var metrics=Ofdrw.Font.SfntFont.Load(bytes);foreach(var rune in "中文测试".EnumerateRunes())if(metrics.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks sample Chinese glyphs.");font=d.AddEmbeddedFont("Caller licensed CJK",bytes);
        }
        var gray=d.AddColorSpace(new(DeviceColorSpace.GRAY,4));var palette=d.AddColorSpace(new(DeviceColorSpace.RGB,16,[[65535,0,0],[0,0,65535]]));
        var root=d.AddDrawingParameter(new(LineWidth:1,FillColor:new([5],colorSpace:gray),StrokeColor:new(index:0,colorSpace:palette),Cap:"Round",DashPattern:[2,1]));
        var layer=d.AddDrawingParameter(new(Relative:root,Join:"Bevel"));var leaf=d.AddDrawingParameter(new(FillColor:new(index:1,colorSpace:palette,alpha:128)));var other=d.AddDrawingParameters(lineWidth:.6,fillColor:new(200,90,30),strokeColor:new(30,40,50));
        var rect=PathData.Parse("M 0 0 L 20 0 L 20 10 L 0 10 C");var image=d.AddRgbImage(2,1,[230,30,40,30,100,220]);
        var vector=d.AddComposite(90,30,b=>b.AddBlock(g=>
        {
            g.AddPath(rect,new(0,0,20,10),stroke:true,fill:true);g.AddPath(rect,new(30,0,20,10),stroke:true,fill:true,style:new(DrawParameter:leaf));g.AddBlock(n=>n.AddPath(rect,new(60,0,20,10),stroke:true,fill:true,style:new(LineWidth:.3,FillColor:new([20,160,80]),Alpha:128)));
            g.AddImage(image,new(0,18,20,8));if(font is{}f)g.AddText("中文测试",new(30,15,40,12),f,4,x:1,y:8);
        }));
        var template=d.AddTemplate("Independent orange layer",new(0,0,140,130));template.SetDrawingParameters(other).AddComposite(vector,new(10,55,100,40));
        d.AddPage().SetDrawingParameters(layer).UseTemplate(template.Id).AddComposite(vector,new(10,10,100,40));d.AddPage().SetDrawingParameters(other).AddComposite(vector,new(25,10,40,100),new(Transform:new(0,1,-1,0,30,0)));
        var package=d.BuildPackage();using var buffer=new MemoryStream();package.Write(buffer);buffer.Position=0;using var read=OfdReader.Open(buffer);read.ValidateAllComposites();for(var i=1;i<=read.GetPageCount();i++)foreach(var source in read.GetRenderableSequence(i))foreach(var graphic in source.Layer.Objects)_=source.ResolveStyle(graphic);
        package.Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
}
