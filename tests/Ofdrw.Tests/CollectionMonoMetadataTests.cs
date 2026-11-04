using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class CollectionMonoMetadataTests
{
    internal static readonly(string,Action)[] Cases=[
        ("COLR collection extraction preserves all tables except head adjustment and ordinary outlines",Extraction),
        ("collection paired metadata invalid records and unsupported appearances refuse before output",Malformed),
        ("shared color tables validate separately for each face glyph count and failed extraction pays work",SharedAndBudget),
        ("embedded collection exact localized selectors retain face identities and never skip bad candidates",Selection),
        ("collection color base glyphs CGTransform and glyf components still refuse atomically",ColorRefusal),
        ("writer explicit collection faces preserve metadata and failed admission consumes no ID",Writer),
        ("ordinary collection fonts survive templates nested vectors annotations edits and colliding merge",Composition),
        ("Chinese collection metadata source standalone controls and color refusal fixtures generated",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static readonly DateOnly Date=new(2026,11,4);
    static string Folder=>Path.Combine(AppContext.BaseDirectory,"Fixtures/CollectionMonoMetadata");
    static byte[] Data()=>File.ReadAllBytes(Path.Combine(Folder,"OfdrwCollectionMono.otc"));
    static byte[] Control(int face)=>File.ReadAllBytes(Path.Combine(Folder,$"OfdrwCollectionMono{face}-Control.otf"));
    static string Name(int face)=>$"OfdrwCollectionMono{face}-Regular";
    static void Yes(bool b){if(!b)throw new Exception("Collection color metadata mismatch");}
    static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static Exception Refuse(Action a){try{a();}catch(Exception e)when(e is NotSupportedException or InvalidDataException or ArgumentException or KeyNotFoundException){return e;}throw new Exception("Expected collection metadata refusal");}
    static ushort U16(byte[] b,int n)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(n));
    static uint U32(byte[] b,int n)=>BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(n));
    static Dictionary<string,(int At,int Size,int Record)> Tables(byte[] b,int start=0)
    {var d=new Dictionary<string,(int,int,int)>(StringComparer.Ordinal);for(var i=0;i<U16(b,start+4);i++){var p=start+12+i*16;d.Add(Encoding.ASCII.GetString(b,p,4),((int)U32(b,p+8),(int)U32(b,p+12),p));}return d;}
    static uint Sum(ReadOnlySpan<byte> b){uint n=0;for(var i=0;i<b.Length;i+=4){uint v=0;for(var j=0;j<4;j++)v=(v<<8)|(i+j<b.Length?b[i+j]:0u);n=unchecked(n+v);}return n;}
    static byte[] Fix(byte[] b){var t=Tables(b);SyntheticFont.Put32(b,t["head"].At+8,0);foreach(var(_,v)in t)SyntheticFont.Put32(b,v.Record+4,Sum(b.AsSpan(v.At,v.Size)));SyntheticFont.Put32(b,t["head"].At+8,unchecked(0xb1b0afbau-Sum(b)));return b;}
    static byte[] Replace(byte[] b,string tag,Action<byte[]> change){var t=Tables(b)[tag];var bytes=b.AsSpan(t.At,t.Size).ToArray();change(bytes);return Fix(FourthTests.WithTable(b,tag,bytes));}
    static byte[] Rename(byte[] b,string from,string to){Encoding.ASCII.GetBytes(to).CopyTo(b,Tables(b)[from].Record);return Fix(b);}
    static byte[] Pack(bool shareColor,params byte[][] fonts)
    {
        var cursor=12+fonts.Length*4;var output=new byte[cursor+fonts.Sum(f=>f.Length)];"ttcf"u8.CopyTo(output);SyntheticFont.Put32(output,4,0x10000);SyntheticFont.Put32(output,8,(uint)fonts.Length);
        for(var face=0;face<fonts.Length;face++){var f=fonts[face];SyntheticFont.Put32(output,12+face*4,(uint)cursor);f.CopyTo(output,cursor);foreach(var(_,t)in Tables(f))SyntheticFont.Put32(output,cursor+t.Record+8,(uint)(cursor+t.At));cursor+=f.Length;}
        if(shareColor){var first=Tables(output,(int)U32(output,12));for(var i=1;i<fonts.Length;i++)foreach(var tag in new[]{"COLR","CPAL"}){var other=Tables(output,(int)U32(output,12+i*4))[tag];var src=first[tag];Yes(output.AsSpan(src.At,src.Size).SequenceEqual(output.AsSpan(other.At,other.Size)));SyntheticFont.Put32(output,other.Record+8,(uint)src.At);}}
        return output;
    }
    static bool Same(GlyphOutline a,GlyphOutline b)=>a.DecodingWork==b.DecodingWork&&a.Commands.Count==b.Commands.Count&&a.Commands.Zip(b.Commands).All(v=>v.First.Operator==v.Second.Operator&&v.First.Values.SequenceEqual(v.Second.Values));
    static void Extraction()
    {
        var bytes=Data();var c=SfntFontCollection.Load(bytes);Eq(2,c.Count);
        for(var i=0;i<2;i++){var face=c.ExtractFace(i);Eq(0xb1b0afbau,Sum(face));var original=Tables(bytes,(int)U32(bytes,12+i*4));var actual=Tables(face);Yes(original.Keys.Order().SequenceEqual(actual.Keys.Order()));foreach(var(tag,t)in original){var a=bytes.AsSpan(t.At,t.Size).ToArray();var b=face.AsSpan(actual[tag].At,t.Size).ToArray();if(tag=="head"){Array.Clear(a,8,4);Array.Clear(b,8,4);}Yes(a.SequenceEqual(b));}
            var f=c.GetFont(i);var ctrl=SfntFont.Load(Control(i));var color=f.GetGlyphId('中');for(ushort gid=0;gid<f.GlyphCount;gid++){Eq(f.GetGlyphMetrics(gid),ctrl.GetGlyphMetrics(gid));if(gid==color){Refuse(()=>f.GetOutline(gid));continue;}Yes(Same(f.GetOutline(gid),ctrl.GetOutline(gid)));}Yes(ReferenceEquals(f,c.GetFont(i)));}
        var dir=Path.Combine(ThirdTests.AssetDirectory,"collection-colour-independent");Directory.CreateDirectory(dir);File.WriteAllBytes(Path.Combine(dir,"source.otc"),bytes);for(var i=0;i<2;i++)File.WriteAllBytes(Path.Combine(dir,$"face-{i}.otf"),c.ExtractFace(i));
    }
    static void Malformed()
    {
        var good=SfntFontCollection.Load(Data()).ExtractFace(0);var bad=new[]{Rename((byte[])good.Clone(),"COLR","XOLR"),Rename((byte[])good.Clone(),"CPAL","XPAL"),Replace(good,"COLR",b=>SyntheticFont.Put16(b,0,1)),Replace(good,"CPAL",b=>SyntheticFont.Put16(b,0,1)),Replace(good,"COLR",b=>SyntheticFont.Put32(b,4,13)),Replace(good,"COLR",b=>SyntheticFont.Put16(b,14,65535)),Replace(good,"CPAL",b=>SyntheticFont.Put16(b,12,65535)),Fix(FourthTests.WithTable(good,"maxp",[0])),Replace(good,"maxp",b=>SyntheticFont.Put16(b,4,0)),Rename((byte[])good.Clone(),"maxp","Xaxp")};
        foreach(var font in bad){var c=SfntFontCollection.Load(Pack(false,font));Refuse(()=>c.ExtractFace(0));Refuse(()=>c.GetFont(0));}
        foreach(var tag in new[]{"fvar","CFF2","SVG ","CBDT","CBLC","sbix","EBDT","EBLC","EBSC","DSIG"})Refuse(()=>SfntFontCollection.Load(Pack(false,Fix(FourthTests.WithTable(good,tag,[0])))).ExtractFace(0));
        var plain=Rename(Control(0),"maxp","Xaxp");Yes(SfntFontCollection.Load(Pack(false,plain)).ExtractFace(0).Length>0); // Old no-color byte extraction still does not promise a valid full font.
    }
    static void SharedAndBudget()
    {
        var first=SfntFontCollection.Load(Data()).ExtractFace(0);var second=SfntFontCollection.Load(Data()).ExtractFace(1);var small=Replace(second,"maxp",b=>SyntheticFont.Put16(b,4,1));var mixed=Pack(true,first,small);var t0=Tables(mixed,(int)U32(mixed,12));var t1=Tables(mixed,(int)U32(mixed,16));Eq(t0["COLR"].At,t1["COLR"].At);Eq(t0["CPAL"].At,t1["CPAL"].At);long work=0;var c=SfntFontCollection.Load(mixed,null,n=>work+=n);_=c.ExtractFace(0);var before=work;for(var i=0;i<2;i++){var error=Refuse(()=>c.ExtractFace(1));Yes(error.Message.Contains("base/layer",StringComparison.Ordinal));Yes(work>before);before=work;}
        var broken=Replace(first,"COLR",b=>SyntheticFont.Put16(b,0,1));var plain=Control(1);var pair=Pack(false,broken,plain);var size=SfntFontCollection.Load(pair);var bound=size.GetFaceLength(0)+size.GetFaceLength(1);var limited=SfntFontCollection.Load(pair,new(MaxExpandedBytes:bound));Refuse(()=>limited.ExtractFace(0));_=limited.ExtractFace(1);_=limited.ExtractFace(1);Refuse(()=>limited.ExtractFace(1));
        long load=0;_=SfntFontCollection.Load(Data(),null,n=>load+=n);var tables=Tables(Data(),(int)U32(Data(),12)).Count;var low=SfntFontCollection.Load(Data(),new(MaxWork:load+tables+6+26+1));Refuse(()=>low.ExtractFace(0));Refuse(()=>low.ExtractFace(0));
    }
    static OfdReader Open(OfdPackageBuilder b,ResourceLimits? limits=null){using var m=new MemoryStream();b.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false),resourceLimits:limits);}
    static OfdPackageBuilder Document(bool control=false,bool color=false,byte[]? data=null)
    {
        var d=new FixedDocumentBuilder(new("cccf5bfdb22c4aeab62458b2f9af5af0",Title:"集合普通字形 Collection",CreationDate:Date),new(0,0,100,80));var f0=d.AddEmbeddedFont(Name(0),Control(0),"集合普通0");var f1=d.AddEmbeddedFont(Name(1),Control(1),"集合普通1");var t=d.AddTemplate("页眉",new(0,0,100,80));t.AddText("表单测试 Font",new(5,5,90,12),f0,4,x:1,y:7);var leaf=d.AddComposite(48,18,v=>v.AddText("文字 AB",new(0,0,48,18),f1,4,x:1,y:9));var outer=d.AddComposite(48,18,v=>v.AddComposite(leaf,new(0,0,48,18)));
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(t.Id);p.AddText(color?"中":"测试文字 Mono",new(5,24,90,15),f0,5,x:1,y:9,style:new(FillColor:new([30,110,180]),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 85 0 L 85 14 L 0 14 C"))));p.AddText("A文",new(70,43,24,20),f1,4,x:1,y:9,style:i==0?null:new(Transform:new(0,1,-1,0,12,0)));p.AddComposite(outer,new(5,46,48,18));}
        var original=d.BuildPackage();if(control)return original;using var r=Open(original);var b=new OfdPackageBuilder();var obsolete=r.GetResources().Resources.Where(x=>x.Descriptor.Font!=null).Select(x=>x.DataPath).Where(x=>x!=null).ToHashSet(StringComparer.Ordinal);foreach(var p in r.Parts){if(obsolete.Contains(p))continue;if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);foreach(var file in x.Descendants(O+"FontFile"))file.Value="/shared-mono.otc";b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}b.AddPart("shared-mono.otc",data??Data());return b;
    }
    static OfdPackageBuilder Selector(OfdReader r,string name,string family)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);foreach(var f in x.Descendants(O+"Font").Where(f=>(string?)f.Attribute("ID")=="1")){f.SetAttributeValue("FontName",name);f.SetAttributeValue("FamilyName",family);}b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return b;}
    static void Selection()
    {
        using var r=Open(Document());var a=r.GetResources().ResolveEmbeddedFont(new(1));var b=r.GetResources().ResolveEmbeddedFont(new(2));Eq(0,a.FaceIndex);Eq(1,b.FaceIndex);Yes(!ReferenceEquals(a.Font,b.Font));Eq(1,r.EmbeddedFontUsage.Sources);Eq(2,r.EmbeddedFontUsage.Faces);Eq(40,(int)b.Font.GetGlyphMetrics(b.Font.GetGlyphId('A')).AdvanceWidth-(int)a.Font.GetGlyphMetrics(a.Font.GetGlyphId('A')).AdvanceWidth);
        using(var localized=Open(Selector(r,"no-PS-match","集合普通1"))){var match=localized.GetResources().ResolveEmbeddedFont(new(1));Eq(1,match.FaceIndex);Yes(ReferenceEquals(match.Font,localized.GetFontMetrics(new(2))));}
        using(var caseAlias=Open(Selector(r,Name(1).ToUpperInvariant(),"unused")))Eq(1,caseAlias.GetResources().ResolveEmbeddedFont(new(1)).FaceIndex);
        using(var precedence=Open(Selector(r,Name(0),"集合普通1")))Eq(0,precedence.GetResources().ResolveEmbeddedFont(new(1)).FaceIndex);
        using(var unknown=Open(Selector(r,"unknown","unknown"))){Refuse(()=>unknown.GetFontMetrics(new(1)));_=unknown.GetFontMetrics(new(2));Eq(1,unknown.EmbeddedFontUsage.Sources);}
        var first=SfntFontCollection.Load(Data()).ExtractFace(0);var bad=Replace(first,"COLR",v=>SyntheticFont.Put16(v,0,1));using var broken=Open(Document(data:Pack(false,first,bad)));var e=Refuse(()=>broken.GetFontMetrics(new(1)));var snapshot=broken.EmbeddedFontUsage;Yes(ReferenceEquals(e,Refuse(()=>broken.GetFontMetrics(new(2)))));Eq(snapshot.InputBytes,broken.EmbeddedFontUsage.InputBytes);Eq(1,broken.EmbeddedFontUsage.FailedSources);
        using var duplicate=Open(Document(data:Pack(true,first,first)));Refuse(()=>duplicate.GetFontMetrics(new(1)));foreach(var limit in new[]{new EmbeddedFontLimits(MaxFaces:1),new EmbeddedFontLimits(MaxDecodedBytes:1),new EmbeddedFontLimits(MaxWork:1)}){using var constrained=Open(Document(),new(){Fonts=limit});Refuse(()=>constrained.GetFontMetrics(new(1)));Yes(constrained.EmbeddedFontUsage.DecodedBytes<=limit.MaxDecodedBytes);}
        var second=SfntFontCollection.Load(Data()).ExtractFace(1);var altered=Replace(first,"hmtx",v=>{var f=SfntFont.Load(first);var at=f.GetGlyphId('A')*4;SyntheticFont.Put16(v,at,U16(v,at)+20);});using var changed=Open(Document(data:Pack(false,altered,second)));Eq(20,(int)changed.GetFontMetrics(new(1)).GetGlyphMetrics(a.Font.GetGlyphId('A')).AdvanceWidth-(int)a.Font.GetGlyphMetrics(a.Font.GetGlyphId('A')).AdvanceWidth);
    }
    static void ColorRefusal()
    {
        // Ordinary glyf composites also retain the no-color-substitution gate
        // after collection extraction, not only CFF character lookup.
        var simple=SyntheticFont.Create();var colr=new byte[28];SyntheticFont.Put16(colr,2,1);SyntheticFont.Put32(colr,4,14);SyntheticFont.Put32(colr,8,20);SyntheticFont.Put16(colr,12,2);SyntheticFont.Put16(colr,14,3);SyntheticFont.Put16(colr,18,2);SyntheticFont.Put16(colr,20,1);SyntheticFont.Put16(colr,24,2);SyntheticFont.Put16(colr,26,1);
        var cpal=new byte[22];SyntheticFont.Put16(cpal,2,2);SyntheticFont.Put16(cpal,4,1);SyntheticFont.Put16(cpal,6,2);SyntheticFont.Put32(cpal,8,14);
        byte[] Pair(byte[] b)=>Fix(FourthTests.WithTable(FourthTests.WithTable(b,"COLR",colr),"CPAL",cpal));
        var glyf=SfntFontCollection.Load(Pack(false,Pair(simple))).GetFont(0);Yes(Same(glyf.GetOutline(1),SfntFont.Load(simple).GetOutline(1)));Refuse(()=>glyf.GetOutline(3));
        var component=SyntheticFont.Create();var at=SyntheticFont.TableOffset(component,"glyf")+36;Array.Clear(component,at,36);SyntheticFont.Put16(component,at,-1);SyntheticFont.Put16(component,at+6,500);SyntheticFont.Put16(component,at+8,700);SyntheticFont.Put16(component,at+10,3);SyntheticFont.Put16(component,at+12,3);var nested=SfntFontCollection.Load(Pack(false,Pair(component))).GetFont(0);Refuse(()=>nested.GetOutline(1));
        using var r=Open(Document(color:true));Refuse(()=>PageRasterizer.Render(r,1,200,160));foreach(var write in new Action<Stream>[] {s=>PdfExporter.Write(r,s),s=>SvgPageExporter.Write(r,1,s)}){using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>write(output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));}
        var f=SfntFontCollection.Load(Data()).GetFont(0);var color=f.GetGlyphId('中');using var ordinary=Open(Document());var mapped=new OfdPackageBuilder();foreach(var p in ordinary.Parts){if(p==ordinary.GetPagePath(1)){var x=ordinary.ReadXmlPart(p);x.Descendants(O+"TextObject").First().AddFirst(OfdXml.Element("CGTransform",new XAttribute("CodePosition",0),new XAttribute("CodeCount",1),new XAttribute("GlyphCount",1),OfdXml.Element("Glyphs",color)));mapped.AddXml(p,x);}else mapped.AddPart(p,ordinary.ReadPart(p));}using var m=Open(mapped);Refuse(()=>PdfExporter.Build(m));Refuse(()=>SvgPageExporter.Build(m,1));
    }
    static void Writer()
    {
        var d=new FixedDocumentBuilder(new("89a3732639a449ca90c174694c5c49d1"));var face=d.AddEmbeddedFontFace(Name(0),Data(),0);Eq(new OfdId(1),face);var source=SfntFontCollection.Load(Data()).ExtractFace(0);var bad=Pack(false,Replace(source,"COLR",v=>SyntheticFont.Put16(v,0,1)));Refuse(()=>d.AddEmbeddedFontFace("bad",bad,0));Eq(new OfdId(2),d.AddEmbeddedFontFace(Name(1),Data(),1));d.AddPage().AddText("文字 A",new(5,5,70,12),face,4,x:1,y:8);using var r=Open(d.BuildPackage());Yes(r.GetResources().ReadFontData(face).AsSpan().IndexOf("COLR"u8)>=0);_=PdfExporter.Build(r);
    }
    static void Composition()
    {
        using var r=Open(Document());using var c=Open(Document(true));for(var page=1;page<=2;page++){Yes(PageRasterizer.Render(r,page,200,160).SequenceEqual(PageRasterizer.Render(c,page,200,160)));Yes(SvgPageExporter.Build(r,page).SequenceEqual(SvgPageExporter.Build(c,page)));}Yes(PdfExporter.Build(r).SequenceEqual(PdfExporter.Build(c)));
        var edit=new OfdEditor(r,modificationDate:Date).DuplicatePage(1,3).RotatePage(3,90);using var edited=Open(edit.Build());using var merged=Open(OfdMerger.Build([new(r),new(edited)]));Eq(5,merged.GetPageCount());_=PdfExporter.Build(merged);_=SvgPageExporter.Build(merged,5);
        var annotation=new OfdAnnotationEditor(r,Date);annotation.AddText(1,new(new(5,64,80,14),new(2),"文字 A",4,1,8,new(0,0,0),"owned",Date,ReadOnly:false));using var annotated=Open(annotation.Build());_=PdfExporter.Build(annotated,flattenAnnotations:true);_=PageRasterizer.Render(annotated,1,200,160);_=SvgPageExporter.Build(annotated,1,new(FlattenAnnotations:true));
    }
    static void Fixture()
    {
        var w=ThirdTests.AssetDirectory;Directory.CreateDirectory(w);Document().Write(Path.Combine(w,"collection-colour.ofd"),overwrite:true);Document(true).Write(Path.Combine(w,"collection-colour-control.ofd"),overwrite:true);Document(color:true).Write(Path.Combine(w,"collection-colour-refused.ofd"),overwrite:true);using var r=Open(Document());File.WriteAllBytes(Path.Combine(w,"collection-colour.pdf"),PdfExporter.Build(r));for(var i=1;i<=2;i++){File.WriteAllBytes(Path.Combine(w,$"collection-colour-{i}.svg"),SvgPageExporter.Build(r,i,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(w,$"collection-colour-{i}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,i,200,160)));}
    }
}
