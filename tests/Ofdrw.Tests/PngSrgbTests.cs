using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Png=Ofdrw.Imaging.PngImage;

internal static class PngSrgbTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PNG declared sRGB canonical companions preserve all supported samples and chunk permutations",Pixels),
        ("PNG sRGB malformed duplicate late or invalid-intent declarations are rejected",MalformedSrgb),
        ("PNG gamma chromaticity without sRGB and noncanonical or conflicting profiles still refuse",Unsupported),
        ("PNG sRGB import preserves encoded bytes and normalization retains exact sample values",Import),
        ("PNG sRGB shared decoder feeds Canvas flow annotations native PDF and SVG",Consumers),
        ("Chinese sRGB PNG form and metadata-free control survive all edited and merged pages",Fixture)
    ];
    static void Same(byte[] a,byte[] b){if(!a.AsSpan().SequenceEqual(b))throw new Exception("Expected exact PNG sRGB bytes");}
    static void Yes(bool ok){if(!ok)throw new Exception("PNG sRGB assertion failed");}
    static void Reject(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or IOException){return;}throw new Exception("Expected PNG sRGB refusal");}
    static byte[] U(params uint[] values)=>values.SelectMany(v=>new[]{(byte)(v>>24),(byte)(v>>16),(byte)(v>>8),(byte)v}).ToArray();
    static readonly uint[] Chroma=[31270,32900,64000,33000,30000,60000,15000,6000];
    static List<(string Name,byte[] Data)> Chunks(byte[] png)
    {var r=new List<(string,byte[])>();for(var at=8;at<png.Length;){var n=(int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));r.Add((Encoding.ASCII.GetString(png,at+4,4),png.AsSpan(at+8,n).ToArray()));at+=n+12;}return r;}
    static byte[] Pack(IEnumerable<(string Name,byte[] Data)> chunks)=>new byte[]{137,80,78,71,13,10,26,10}.Concat(chunks.SelectMany(c=>PngWideTests.Chunk(c.Name,c.Data))).ToArray();
    internal static byte[] Tagged(byte[] png,int intent=0,int order=0,bool gamma=true,bool chroma=true)
    {var meta=new List<(string,byte[])>{("sRGB",[(byte)intent])};if(gamma)meta.Add(("gAMA",U(45455)));if(chroma)meta.Add(("cHRM",U(Chroma)));if(order==1)meta.Reverse();if(order==2)meta=meta.Skip(1).Concat(meta.Take(1)).ToList();var chunks=Chunks(png);chunks.InsertRange(1,meta);return Pack(chunks);}
    static byte[] Plain()=>PngEncoder.EncodeRgba(3,2,[10,20,30,0,40,50,60,128,70,80,90,255,90,80,70,255,60,50,40,128,30,20,10,0]);
    static IEnumerable<(string Name,byte[] Bytes)> Inputs()
    {
        var dir=Path.Combine(AppContext.BaseDirectory,"Fixtures/PngAdam7");using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,"manifest.json")));
        foreach(var row in manifest.RootElement.GetProperty("cases").EnumerateArray().Where(x=>x.TryGetProperty("plainSHA256",out _)))
        {var name=row.GetProperty("name").GetString()!;yield return(name,File.ReadAllBytes(Path.Combine(dir,name+".png")));}
        foreach(var type in new[]{0,2})foreach(var adam in new[]{false,true})yield return($"wide-{type}-{adam}",PngWideTests.Create(type,adam:adam,key:true).Bytes);
        foreach(var type in new[]{4,6})foreach(var adam in new[]{false,true})yield return($"alpha-{type}-{adam}",PngAlpha16Tests.Create(type,adam:adam).Png);
        yield return("rgba8",Plain());
    }
    static void Pixels()
    {foreach(var(_,png)in Inputs()){var expected=Png.Decode(png).Rgba;foreach(var intent in new[]{0,1,2,3})foreach(var order in new[]{0,1,2})Same(expected,Png.Decode(Tagged(png,intent,order)).Rgba);foreach(var gamma in new[]{false,true})foreach(var chroma in new[]{false,true})Same(expected,Png.Decode(Tagged(png,gamma:gamma,chroma:chroma)).Rgba);}}
    static void MalformedSrgb()
    {
        foreach(var data in new byte[][]{[],[4],[255],[0,1]}){var c=Chunks(Plain());c.Insert(1,("sRGB",data));Reject(()=>Png.Decode(Pack(c)));}
        var duplicate=Chunks(Tagged(Plain(),gamma:false,chroma:false));duplicate.Insert(1,("sRGB",[1]));Reject(()=>Png.Decode(Pack(duplicate)));
        var late=Chunks(Plain());late.Insert(late.Count-1,("sRGB",[0]));Reject(()=>Png.Decode(Pack(late)));
        var palette=Chunks(Plain());palette.InsertRange(1,[("PLTE",new byte[]{0,0,0}),("sRGB",new byte[]{0})]);Reject(()=>Png.Decode(Pack(palette)));
    }
    static void Unsupported()
    {
        foreach(var pair in new[]{("gAMA",U(45455)),("cHRM",U(Chroma))}){var c=Chunks(Plain());c.Insert(1,pair);Reject(()=>Png.Decode(Pack(c)));}
        foreach(var pair in new[]{("gAMA",new byte[8]),("gAMA",U(0)),("gAMA",U(100000)),("cHRM",new byte[31]),("cHRM",new byte[32]),("iCCP",new byte[4]),("cICP",new byte[]{1,13,0,1})})
        {var c=Chunks(Tagged(Plain(),gamma:false,chroma:false));c.Insert(1,pair);Reject(()=>Png.Decode(Pack(c)));}
        foreach(var tag in new[]{"gAMA","cHRM"}){var c=Chunks(Tagged(Plain()));var found=c.Single(x=>x.Name==tag);c.Insert(1,found);Reject(()=>Png.Decode(Pack(c)));c=Chunks(Tagged(Plain()));c.RemoveAll(x=>x.Name==tag);c.Insert(c.Count-1,found);Reject(()=>Png.Decode(Pack(c)));}
        var early=Chunks(Plain());early.Insert(1,("gAMA",U(45455)));early[early.FindIndex(c=>c.Name=="IDAT")]=("IDAT",[1,2,3]);
        try{_=Png.Decode(Pack(early));throw new Exception("Expected preinflate refusal");}catch(NotSupportedException e)when(e.Message.Contains("sRGB",StringComparison.Ordinal)){}
    }
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static byte[] Stored(ImageConversionResult result){using var r=Open(result.Package);return r.GetPageResources(1).ReadImageData(result.Pages[0].ResourceId);}
    static void Import()
    {
        var input=Tagged(Plain());var raw=ImageConverter.Build([new(input)]);Same(input,Stored(raw));Yes(raw.TranscodedBytes==0);
        var norm=ImageConverter.Build([new(input)],new(){NormalizePng=true});Same(Png.Decode(Plain()).Rgba,Png.Decode(Stored(norm)).Rgba);Yes(!Chunks(Stored(norm)).Any(c=>c.Name is "sRGB"or"gAMA"or"cHRM"));
        var twice=ImageConverter.Build([new(input),new(input)],new(){NormalizePng=true});Yes(twice.DecodeWork==norm.DecodeWork&&twice.TranscodedBytes==norm.TranscodedBytes);
        Reject(()=>ImageConverter.Build([new(input)],new(Limits:new(MaxDecodeWork:norm.DecodeWork-1)){NormalizePng=true}));Reject(()=>Png.Decode(input,5));
    }
    static void Consumers()
    {
        var canvas=new VectorCanvas(new(0,0,30,30));canvas.DrawImage(new FlowImageAsset(Tagged(Plain())),new(1,0,2,2),new(0,0,20,20));var crop=canvas.BuildDrawing().Single().Image!;var actual=Png.Decode(crop.GetPngBytes()).Rgba;var plain=Png.Decode(Plain()).Rgba;Same(plain[4..12].Concat(plain[16..24]).ToArray(),actual);
        var flow=new FlowDocument();flow.AddImage(Tagged(Plain()),width:30);using var r=Open(flow.Build().Package);_=PdfExporter.Build(r);_=SvgPageExporter.Build(r,1);_=PageRasterizer.Render(r,1,210,297);
    }
    static OfdPackageBuilder Document(bool tagged)
    {
        var image=tagged?Tagged(Plain(),intent:1,order:1):Plain();var d=new FixedDocumentBuilder(new("png-srgb210",Title:"中文标准色彩表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var id=d.AddEncodedImage(image,"PNG");var template=d.AddTemplate();template.AddText("中文表单",new(5,5,65,10),font,5,y:7);for(var i=0;i<2;i++)d.AddPage().UseTemplate(template.Id).AddImage(id,new(10,20,40,25),new(Alpha:179,Transform:new(.9,.1,-.1,.9,2,0),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 35 0 L 35 20 L 0 20 C"))));using var r=Open(d.BuildPackage());var editor=new OfdAnnotationEditor(r,new(2026,11,5));editor.AddImage(1,new(new(55,20,18,18),203,"owned",new(2026,11,5)),image);return editor.Build();
    }
    static void Fixture()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"png-srgb");Directory.CreateDirectory(dir);var cases=new List<object>();foreach(var(name,png)in Inputs()){File.WriteAllBytes(Path.Combine(dir,name+".png"),Tagged(png,order:1));File.WriteAllBytes(Path.Combine(dir,name+"-bare.png"),png);File.WriteAllBytes(Path.Combine(dir,name+"-expected.png"),PngEncoder.EncodeRgba(Png.Decode(png).Width,Png.Decode(png).Height,Png.Decode(png).Rgba));cases.Add(new{name});}File.WriteAllText(Path.Combine(dir,"cases.json"),JsonSerializer.Serialize(cases));
        foreach(var control in new[]{false,true})
        {var label=control?"control":"source";var p=Document(!control);p.Write(Path.Combine(dir,label+".ofd"),overwrite:true);using var r=Open(p);var edited=new OfdEditor(r,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();edited.Write(Path.Combine(dir,label+"-edited.ofd"),overwrite:true);using var er=Open(edited);var merged=OfdMerger.Build([new(r),new(er)]);merged.Write(Path.Combine(dir,label+"-merged.ofd"),overwrite:true);}
        foreach(var suffix in new[]{"","-edited","-merged"}){using var a=OfdReader.Open(Path.Combine(dir,"source"+suffix+".ofd"));using var c=OfdReader.Open(Path.Combine(dir,"control"+suffix+".ofd"));Yes(a.GetPageCount()==c.GetPageCount());for(var i=1;i<=a.GetPageCount();i++)Same(PageRasterizer.Render(a,i,160,120),PageRasterizer.Render(c,i,160,120));_=PdfExporter.Build(a,flattenAnnotations:true);_=SvgPageExporter.Build(a,1,new(FlattenAnnotations:true));}
    }
}
