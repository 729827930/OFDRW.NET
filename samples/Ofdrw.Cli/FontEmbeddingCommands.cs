using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class FontEmbeddingCommands
{
    private sealed record Binding(string ResourcePart,uint Font,string ExpectedFontName,string File);
    private sealed record Plan(Binding[] Bindings,int MaxInputBytes=32*1024*1024);
    internal static int Run(string[] args)
    {
        if(args[0]=="create-unembedded-sample")return Sample(args);
        if(args[0]=="inspect-font-bindings")
        {
            if(args.Length!=2)throw new ArgumentException("inspect-font-bindings input.ofd");
            using var r=OfdReader.Open(args[1]);var fonts=new OfdFontEmbeddingEditor(r).GetDeclarations();
            long reserved=1024;
            foreach(var f in fonts)
            {
                reserved+=512+12L*(f.ResourcePart.Length+f.FontName.Length+(f.FamilyName?.Length??0)+(f.DataPath?.Length??0));
                if(reserved>2*1024*1024)throw new InvalidDataException("Font binding inspection exceeds2MiB output reservation.");
            }
            var data=JsonSerializer.SerializeToUtf8Bytes(new{Fonts=fonts.Select(f=>new{f.ResourcePart,Font=f.Id.Value,f.FontName,f.FamilyName,f.DataPath}),Scope="Raw declared font identities, including shadowed declarations; no system discovery or original-face verification"},new JsonSerializerOptions{WriteIndented=true});
            if(data.Length>2*1024*1024)throw new InvalidDataException("Font binding inspection exceeds2MiB.");Console.WriteLine(Encoding.UTF8.GetString(data));return 0;
        }
        if(args.Length!=4)throw new ArgumentException("embed-fonts plan.json new.ofd input.ofd");
        var destination=Path.GetFullPath(args[2]);if(System.IO.File.Exists(destination)||Directory.Exists(destination))throw new IOException("Font embedding destination already exists.");
        var planPath=Path.GetFullPath(args[1]);using var file=System.IO.File.OpenRead(planPath);
        if(file.Length>512*1024)throw new InvalidDataException("Font binding plan exceeds512KiB.");var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);if(file.ReadByte()!=-1)throw new InvalidDataException("Font plan grew during read.");
        var plan=JsonSerializer.Deserialize<Plan>(bytes,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=16})??throw new JsonException("Missing font binding plan.");
        if(plan.Bindings==null||plan.Bindings.Length is<1 or>OfdFontEmbeddingEditor.MaxBindings)throw new InvalidDataException("Font binding plan requires1..32 declarations.");
        if(plan.MaxInputBytes is<1 or>32*1024*1024)throw new ArgumentException("Font plan maxInputBytes must be1..32MiB.");
        using var reader=OfdReader.Open(args[3]);var editor=new OfdFontEmbeddingEditor(reader);long total=0;
        foreach(var b in plan.Bindings)
        {
            if(b==null||b.ResourcePart==null||b.ExpectedFontName==null||b.File==null)throw new JsonException("Null font binding field.");
            var remaining=(long)plan.MaxInputBytes-total;if(remaining<=0)throw new InvalidDataException("Font plan aggregate file-input budget exhausted.");
            var sourcePath=Path.GetFullPath(b.File,Path.GetDirectoryName(planPath)!);using var source=System.IO.File.OpenRead(sourcePath);
            if(source.Length>remaining||source.Length>OfdFontEmbeddingEditor.MaxFontBytes)throw new InvalidDataException("Font file exceeds remaining aggregate or per-file byte bound.");
            var data=SfntFont.ReadBoundedBytes(source,new(MaxBytes:(int)Math.Min(OfdFontEmbeddingEditor.MaxFontBytes,remaining)));
            total+=data.LongLength;if(total>plan.MaxInputBytes)throw new InvalidDataException("Font plan aggregate file-input budget exceeded.");
            editor.Embed(b.ResourcePart,new(b.Font),b.ExpectedFontName,data);
        }
        long reservation=1024+12L*destination.Length;
        foreach(var c in editor.Changes)
        {reservation+=512+12L*(c.ResourcePart.Length+c.FontName.Length+c.DataPath.Length);if(reservation>2*1024*1024)throw new InvalidDataException("Font embedding report exceeds2MiB output reservation.");}
        var report=JsonSerializer.SerializeToUtf8Bytes(new{Path=destination,InputBytes=total,Changes=editor.Changes.Select(c=>new{c.ResourcePart,Font=c.Id.Value,c.FontName,c.DataPath,c.Bytes,c.SHA256,c.OutlineKind}),Scope="Explicit caller binding, no original-face/layout/whole-glyph/signature validation"},new JsonSerializerOptions{WriteIndented=true});
        if(report.Length>2*1024*1024)throw new InvalidDataException("Font embedding report exceeds2MiB.");
        editor.Build().Write(destination);Console.WriteLine(Encoding.UTF8.GetString(report));return 0;
    }
    private static int Sample(string[] args)
    {
        if(args.Length!=2)throw new ArgumentException("create-unembedded-sample new.ofd");
        var d=new FixedDocumentBuilder(new("font-binding-sample",Title:"补入内嵌字体",CreationDate:new(2026,11,3)),new(0,0,120,90));
        var a=d.AddFont("Ofdrw Test CJK");var b=d.AddFont("Ofdrw second CJK");var image=d.AddRgbImage(2,1,[20,150,90,240,170,30]);
        var t=d.AddTemplate();t.AddText("中文",new(10,5,35,10),a,3,y:5);
        var first=d.AddPage().UseTemplate(t.Id);var last=d.AddPage().AddText("中文",new(10,15,35,10),b,4,y:6);
        first.AddBlock(block=>{block.AddText("中文测试",new(10,20,60,10),a,4,y:6);block.AddText("OFD",new(10,38,35,10),b,4,y:6);block.AddImage(image,new(75,20,24,12));});
        using var plainBytes=new MemoryStream();d.BuildPackage().Write(plainBytes);plainBytes.Position=0;using var plain=OfdReader.Open(plainBytes);
        var annotations=new OfdAnnotationEditor(plain,new(2026,11,3));annotations.AddRectangle(1,new(new(90,60,15,10),new(100,70,30),"owned",new(2026,11,3)));
        using var annotatedBytes=new MemoryStream();annotations.Build().Write(annotatedBytes);annotatedBytes.Position=0;using var annotated=OfdReader.Open(annotatedBytes);
        using var navBytes=new MemoryStream();new OfdNavigationEditor(annotated).Set(new([new("末页",new(last.Id))],[new("字体样例",new(Bookmark:"末页"))])).Build().Write(navBytes);navBytes.Position=0;using var navigated=OfdReader.Open(navBytes);
        using var linkedBytes=new MemoryStream();new OfdLinkEditor(navigated).Set(1,navigated.GetPage(1).TextObjects.First().Id,new(Bookmark:"末页")).Build().Write(linkedBytes);linkedBytes.Position=0;using var linked=OfdReader.Open(linkedBytes);
        using var tagBytes=new MemoryStream();new OfdCustomTagsEditor(linked).Build([new CustomTagContent("urn:font-binding",Encoding.UTF8.GetBytes("<data>中文原始数据</data>"))]).Write(tagBytes);tagBytes.Position=0;using var tagged=OfdReader.Open(tagBytes);
        new OfdAttachmentEditor(tagged).Add(new("font-proof","保留.txt"),Encoding.UTF8.GetBytes("原始载荷\n")).Build().Write(args[1]);
        Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
}
