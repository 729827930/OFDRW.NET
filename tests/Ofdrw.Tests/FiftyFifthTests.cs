using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class FiftyFifthTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("embedded collection same path selects distinct exact faces and case aliases reuse immutable identity",Selection),
        ("collection ambiguous family duplicate name and unknown selectors never fall back",Ambiguity),
        ("reader scoped collection caches cannot leak same named physical paths across inputs",Scopes),
        ("embedded collection failure caching and aggregate source face bytes work budgets are bounded",Budgets),
        ("collection native PDF text edits annotation outlines and merge preserve selected faces",Workflow)
    ];
    internal static byte[] Collection(bool duplicate=false,int extraAdvance=0)
    {
        var fonts=new[]{SyntheticFont.Create(),SyntheticFont.Create()};
        for(var face=0;face<2;face++)
        {
            var f=fonts[face];var old=Encoding.BigEndianUnicode.GetBytes("OfdrwSynthetic-Regular");var at=f.AsSpan().IndexOf(old);if(at<0)throw new Exception("Synthetic name missing.");f[at+old.Length-1]=(byte)('0'+(duplicate?0:face));
            for(var g=0;g<5;g++)
            {
                var metrics=SyntheticFont.TableOffset(f,"hmtx")+g*4;SyntheticFont.Put16(f,metrics,U16(f,metrics)+extraAdvance+face*301);
                if(face==1){var glyph=SyntheticFont.TableOffset(f,"glyf")+g*36;SyntheticFont.Put16(f,glyph+6,800);SyntheticFont.Put16(f,glyph+20,800);SyntheticFont.Put16(f,glyph+24,-800);}
            }
            Fix(f);
        }
        var second=20+fonts[0].Length;var b=new byte[second+fonts[1].Length];"ttcf"u8.CopyTo(b);SyntheticFont.Put32(b,4,0x10000);SyntheticFont.Put32(b,8,2);SyntheticFont.Put32(b,12,20);SyntheticFont.Put32(b,16,(uint)second);
        foreach(var (f,offset) in new[]{(fonts[0],20),(fonts[1],second)}){f.CopyTo(b,offset);for(var i=0;i<U16(f,4);i++)SyntheticFont.Put32(b,offset+20+i*16,U32(f,20+i*16)+(uint)offset);}return b;
    }
    internal static OfdPackageBuilder Package(byte[]? data=null,string first="OfdrwSynthetic-Regula0",string second="OfdrwSynthetic-Regula1",string? family=null)
    {
        var d=new FixedDocumentBuilder(new("21ba6cdc581d4962b54ad284aeb016ba2",Title:"Owned embedded font selection"),new(0,0,100,80));
        var f0=d.AddEmbeddedFont(first,SyntheticFont.Create(),family);var f1=d.AddEmbeddedFont(second,SyntheticFont.Create(),family);var p=d.AddPage();p.AddText("A中",new(5,5,75,18),f0,10,x:1,y:10);p.AddText("A中",new(5,28,75,18),f1,10,x:1,y:10);d.AddPage().AddText("A中",new(5,5,75,18),f1,10,x:1,y:10);
        using var r=Open(d.BuildPackage());var b=new OfdPackageBuilder();
        foreach(var path in r.Parts)
        {
            if(path.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(path);foreach(var file in x.Descendants(OfdXml.Namespace+"FontFile"))file.Value="/shared-font.otf";b.AddXml(path,x);}
            else b.AddPart(path,r.ReadPart(path));
        }
        b.AddPart("shared-font.otf",data??Collection());return b;
    }
    internal static OfdReader Open(OfdPackageBuilder b,ResourceLimits? limits=null){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,resourceLimits:limits);}
    private static void Selection()
    {
        using var r=Open(Package());var c=r.GetResources();var a=c.ResolveEmbeddedFont(new(1));var b=c.ResolveEmbeddedFont(new(2));Eq(0,a.FaceIndex);Eq(1,b.FaceIndex);Eq(false,ReferenceEquals(a.Font,b.Font));Eq(600,(int)a.Font.GetGlyphMetrics(1).AdvanceWidth);Eq(901,(int)b.Font.GetGlyphMetrics(1).AdvanceWidth);Eq(1,r.EmbeddedFontUsage.Sources);Eq(2,r.EmbeddedFontUsage.Faces);
        using var alias=Open(Package(first:"ofdrwsynthetic-regula1"));Eq(1,alias.GetResources().ResolveEmbeddedFont(new(1)).FaceIndex);Eq(true,ReferenceEquals(alias.GetFontMetrics(new(1)),alias.GetFontMetrics(new(2))));var catalog=r.GetResources();r.Dispose();Throws<ObjectDisposedException>(()=>catalog.ResolveEmbeddedFont(new(1)));
    }
    private static void Ambiguity()
    {
        foreach(var p in new[]{Package(first:"OfdrwSynthetic",family:"OFDRW Synthetic"),Package(first:"unknown"),Package(Collection(true),first:"OfdrwSynthetic-Regula0"),Package(first:"OFDRW Synthetic")})
        {using var r=Open(p);for(var i=0;i<3;i++)Throws<NotSupportedException>(()=>r.GetFontMetrics(new(1)));Eq(1,r.EmbeddedFontUsage.Sources);}
        using var noFallback=Open(Package(first:"OfdrwSynthetic-Regula0",second:"unknown"));_=noFallback.GetFontMetrics(new(1));Throws<NotSupportedException>(()=>noFallback.GetFontMetrics(new(2)));
        using var standalone=Open(Package(SyntheticFont.Create(),first:"arbitrary-old-alias"));Eq(600,(int)standalone.GetFontMetrics(new(1)).GetGlyphMetrics(1).AdvanceWidth);
    }
    private static void Scopes()
    {
        using var a=Open(Package());using var b=Open(Package(Collection(extraAdvance:20)));Eq(600,(int)a.GetFontMetrics(new(1)).GetGlyphMetrics(1).AdvanceWidth);Eq(620,(int)b.GetFontMetrics(new(1)).GetGlyphMetrics(1).AdvanceWidth);Eq(false,ReferenceEquals(a.GetFontMetrics(new(1)),b.GetFontMetrics(new(1))));
        using var merged=Open(OfdMerger.Build([new(a),new(b)]));Eq(4,merged.GetPageCount());var one=merged.GetPage(1).TextObjects[0].Font;var other=merged.GetPage(3).TextObjects[0].Font;Eq(600,(int)merged.GetPageFontMetrics(1,one).GetGlyphMetrics(1).AdvanceWidth);Eq(620,(int)merged.GetPageFontMetrics(3,other).GetGlyphMetrics(1).AdvanceWidth);
    }
    private static void Budgets()
    {
        var bytes=Collection();var collection=SfntFontCollection.Load(bytes);var total=collection.GetFaceLength(0)+collection.GetFaceLength(1);
        using(var exact=Open(Package(bytes),new(){Fonts=new(MaxDecodedBytes:total)})){_=exact.GetFontMetrics(new(1));Eq((long)total,exact.EmbeddedFontUsage.DecodedBytes);}
        foreach(var limits in new[]{new EmbeddedFontLimits(MaxInputBytes:bytes.Length-1),new EmbeddedFontLimits(MaxDecodedBytes:total-1),new EmbeddedFontLimits(MaxFaces:1),new EmbeddedFontLimits(MaxWork:1)})
        {using var r=Open(Package(bytes),new(){Fonts=limits});for(var i=0;i<3;i++)Throws<InvalidDataException>(()=>r.GetFontMetrics(new(1)));Eq(true,r.EmbeddedFontUsage.DecodedBytes<=limits.MaxDecodedBytes);}
        var bad=(byte[])bytes.Clone();bad[^1]^=1;using var corrupt=Open(Package(bad));Throws<InvalidDataException>(()=>corrupt.GetFontMetrics(new(1)));var snapshot=corrupt.EmbeddedFontUsage;for(var i=0;i<4;i++)Throws<InvalidDataException>(()=>corrupt.GetFontMetrics(new(2)));Eq(snapshot.InputBytes,corrupt.EmbeddedFontUsage.InputBytes);Eq(1,corrupt.EmbeddedFontUsage.FailedSources);
        using var invalid=Open(Package(first:"invalid\tname"),new(){Fonts=new(MaxWork:150)});Throws<NotSupportedException>(()=>invalid.GetFontMetrics(new(1)));for(var i=0;i<10;i++){try{_=invalid.GetFontMetrics(new(1));}catch(Exception e)when(e is InvalidDataException or NotSupportedException){}}Eq(true,invalid.EmbeddedFontUsage.Work>0);Eq(0,invalid.EmbeddedFontUsage.Sources);
    }
    private static void Workflow()
    {
        using var r=Open(Package());var pixels=PageRasterizer.Render(r,1,400,320);Eq(true,pixels.Any(v=>v<100));var ids=r.GetPage(1).TextObjects.Select(t=>t.Id).ToArray();
        var e=new OfdEditor(r,modificationDate:new(2026,10,29));e.ReplaceText(1,ids[0],"A中A").ReplaceText(1,ids[1],"A中A");using var edited=Open(e.Build());Eq("6 10",edited.GetPage(1).TextObjects[0].Codes[0].DeltaX);Eq("9.01 13.01",edited.GetPage(1).TextObjects[1].Codes[0].DeltaX);
        var note=new OfdAnnotationEditor(edited,new(2026,10,29));note.AddText(1,new(new(5,52,80,20),new(1),"A中",8,1,10,new(0,0,0),"owned",new(2026,10,29),ReadOnly:false));note.AddText(1,new(new(5,52,80,20),new(2),"A中",8,1,10,new(0,0,0),"owned",new(2026,10,29),ReadOnly:false));using var annotated=Open(note.Build());var annotations=annotated.GetPageAnnotationAppearances(1).OfType<TextAnnotation>().ToArray();Eq(4.8,annotations[0].Advances[0]);Eq(7.208,annotations[1].Advances[0]);
        var path=ThirdTests.AssetDirectory;annotated.GetResources().ResolveEmbeddedFont(new(1));note.Build().Write(Path.Combine(path,"font-loader-source.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(path,"font-loader-source.pdf"),PdfExporter.Build(annotated,flattenAnnotations:true));File.WriteAllBytes(Path.Combine(path,"font-loader-source.png"),PngEncoder.EncodeRgb(400,320,PageRasterizer.Render(annotated,1,400,320)));using var rotated=Open(new OfdEditor(annotated,modificationDate:new(2026,10,29)).RotatePage(1,90).Build());Eq(true,PdfExporter.Build(rotated,flattenAnnotations:true).Length>1000);
    }
    private static ushort U16(byte[] b,int i)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i));
    private static uint U32(byte[] b,int i)=>BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(i));
    private static uint Sum(byte[] b){uint n=0;for(var i=0;i<b.Length;i+=4){uint w=0;for(var j=0;j<4;j++)w=(w<<8)|(i+j<b.Length?b[i+j]:0u);n=unchecked(n+w);}return n;}
    private static void Fix(byte[] f){SyntheticFont.Put32(f,SyntheticFont.TableOffset(f,"head")+8,0);for(var i=0;i<U16(f,4);i++){var a=12+i*16;SyntheticFont.Put32(f,a+4,Sum(f.AsSpan((int)U32(f,a+8),(int)U32(f,a+12)).ToArray()));}SyntheticFont.Put32(f,SyntheticFont.TableOffset(f,"head")+8,unchecked(0xb1b0afbau-Sum(f)));}
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
