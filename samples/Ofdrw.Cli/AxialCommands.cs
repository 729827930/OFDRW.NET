using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class AxialCommands
{
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    private static AxialShading Axis(int extend=0)=>new(new(5,0),new(15,0),new([20,160,80]),new([220,40,200]),extend);
    internal static int Run(string[] args)
    {
        if(args[0]=="inspect-paints")
        {
            if(args.Length!=2)throw new ArgumentException("inspect-paints input.ofd");using var reader=OfdReader.Open(args[1]);var pages=reader.GetPageCount();if(pages>1000)throw new InvalidDataException("Paint inspection exceeds1000pages.");var output=new List<object>();long reservation=1024;
            for(var page=1;page<=pages;page++)foreach(var scene in reader.GetRenderableSequence(page))foreach(var graphic in scene.Layer.Objects)
            {
                if(output.Count==4096||scene.PagePath.Length>4096)throw new InvalidDataException("Paint inspection object/path limit exceeded.");
                var paint=scene.ResolvePaintStyle(graphic);var style=paint.Style;reservation+=1536+6L*scene.PagePath.Length+40L*style.DashPattern.Count+320L*(paint.AxialFill?.Ramp?.Stops.Count??paint.RadialFill?.Ramp?.Stops.Count??0);if(reservation>2*1024*1024)throw new InvalidDataException("Paint inspection exceeds2MiB reservation.");
                object fill;
                if(paint.PatternFill is{}pattern)fill=new{Kind="Pattern",pattern.Definition.CellId,pattern.Definition.Width,pattern.Definition.Height,pattern.Definition.XStep,pattern.Definition.YStep,pattern.Ink,Vertices=pattern.Definition.Edges,ColorAlpha=style.Fill.Alpha};
                else if(paint.AxialFill is{}axis)fill=new{Kind="Axial",axis.Start,axis.End,axis.First,axis.Last,axis.Extend,Stops=axis.Ramp?.Stops,ColorAlpha=style.Fill.Alpha};
                else if(paint.RadialFill is{}radial)fill=new{Kind="Radial",radial.Center,radial.StartRadius,radial.EndRadius,radial.First,radial.Last,radial.Extend,Stops=radial.Ramp?.Stops,ColorAlpha=style.Fill.Alpha};
                else fill=new{Kind="Solid",Value=style.Fill};
                output.Add(new{Page=page,scene.PagePath,scene.IsTemplate,scene.IsAnnotation,Id=graphic.Id?.Value,graphic.Kind,Fill=fill,style.Stroke,style.Alpha,style.LineWidth,style.Visible});
            }
            var bytes=JsonSerializer.SerializeToUtf8Bytes(output,new JsonSerializerOptions{WriteIndented=true});if(bytes.Length>2*1024*1024)throw new InvalidDataException("Paint inspection output exceeds2MiB.");Console.WriteLine(Encoding.UTF8.GetString(bytes));return 0;
        }
        if(args.Length is not(2 or 3))throw new ArgumentException("create-axial-sample new.ofd [caller-licensed-font]");byte[]? data=null;
        if(args.Length==3)
        {
            using var input=File.OpenRead(args[2]);data=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var font=Ofdrw.Font.SfntFont.Load(data);foreach(var rune in "中文测试".EnumerateRunes())if(font.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks sample Chinese glyphs.");
        }
        Document(data).Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    private static FixedDocumentBuilder Document(byte[]? fontBytes)
    {
        var d=new FixedDocumentBuilder(new("815b37ab7a0541a4ac6138aa1d451e79",Title:"Axial paint 中文",CreationDate:new(2026,10,29)),new(0,0,100,80));OfdId? font=fontBytes is{}bytes?d.AddEmbeddedFont("Caller licensed CJK",bytes):null;
        var vector=d.AddComposite(25,25,b=>b.AddBlock(g=>g.AddPath(Rect,new(0,0,20,20),stroke:true,fill:true,style:new(LineWidth:.5,FillColor:OfdColor.FromAxial(Axis(3),200),Alpha:128))));
        var template=d.AddTemplate("Gradient template",new(0,0,100,80));template.AddComposite(vector,new(70,50,25,25));var first=d.AddPage().UseTemplate(template.Id);
        for(var extend=0;extend<=3;extend++)first.AddPath(Rect,new(5+extend*23,5,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis(extend))));
        first.AddComposite(vector,new(8,40,25,25));if(font is{}f)first.AddText("中文测试",new(40,38,40,15),f,4,x:1,y:8);
        d.AddPage().AddPath(Rect,new(10,10,55,55),stroke:true,fill:true,style:new(Transform:new(1,.5,.5,1,0,0),LineWidth:.4,FillColor:OfdColor.FromAxial(Axis(3))))
            .AddPath(Rect,new(60,45,20,20),stroke:false,fill:true,style:new(Alpha:187,FillColor:OfdColor.FromAxial(Axis(3),127),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C M 5 5 L 5 15 L 15 15 L 15 5 C"),transformWithObject:true)));return d;
    }
}
