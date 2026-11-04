using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class GlyphBatchTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Glyph transform models snapshot and serialize bounded explicit integer arrays",Models),
        ("Batch glyph maps preserve global UTF16 positions and expand BMP one-to-one declarations",Mapping),
        ("Batch glyph maps reject ambiguous counts deltas code boundaries surrogate and newline inputs",Refusals),
        ("Legacy single glyph clusters plus integer lexical forms and1025 declarations remain accepted",Legacy),
        ("Glyph map admission bounds declaration token source and expanded counts before rendering",Budgets),
        ("Glyph setter commits only valid replacement snapshots and clear preserves text coordinates IDs",Setter),
        ("Batch glyph native output equals independent nominal glyph control while Unicode stays original",Native),
        ("Batch glyph declarations survive template composite block PDF page editing and merge",Scopes)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or InvalidOperationException or FormatException){return;}throw new Exception("Expected explicit glyph-map refusal");}
    static XElement Owner(string text="ABCD",IEnumerable<OfdGlyphTransform>? maps=null,bool dx=true)=>OfdXml.Element("TextObject",(maps??[new(0,new ushort[]{1,2,3,1},4)]).Select(t=>t.ToXml()),Code(text,dx));
    static XElement Code(string text,bool dx=true)=>OfdXml.Element("TextCode",new XAttribute("X",0),new XAttribute("Y",10),dx?new XAttribute("DeltaX","10 20 30"):null,text);
    static void Models()
    {
        ushort[] ids=[1,2];var t=new OfdGlyphTransform(2,ids,2);ids[0]=9;Eq((ushort)1,t.Glyphs[0]);Eq(2,t.GlyphCount);var xml=t.ToXml();var copy=OfdGlyphTransform.Parse(xml);xml.Element(OfdXml.Namespace+"Glyphs")!.Value="3 4";Eq((ushort)1,copy.Glyphs[0]);Refuse(()=>((IList<ushort>)t.Glyphs)[0]=9);
        Refuse(()=>new OfdGlyphTransform(-1,[1]));Refuse(()=>new OfdGlyphTransform(0,Enumerable.Repeat((ushort)1,257),257));Refuse(()=>new OfdGlyphTransform(32768,[1]));
    }
    static void Mapping()
    {
        var owner=Owner();var map=TextGlyphMappings.Read(owner,8);Eq(4,map.Count);Eq(new GlyphSubstitution(1,3),map[2]);Refuse(()=>((IDictionary<int,GlyphSubstitution>)map)[0]=new(1,7));
        owner=OfdXml.Element("TextObject",new OfdGlyphTransform(2,[2,3],2).ToXml(),Code("AB"),Code("CD"));map=TextGlyphMappings.Read(owner,8);Eq(2,map.Count);Eq((ushort)2,map[2].Glyph);Eq((ushort)3,map[3].Glyph);
    }
    static void Refusals()
    {
        Refuse(()=>TextGlyphMappings.Read(Owner(maps:[new(0,[1,2],1)]),8));Refuse(()=>TextGlyphMappings.Read(Owner(maps:[new(0,[1],2),new(2,[2,3],2)]),8));
        Refuse(()=>TextGlyphMappings.Read(Owner(dx:false),8));Refuse(()=>TextGlyphMappings.Read(Owner("\U0001f600AB",[new(2,[1,2],2)]),8));Refuse(()=>TextGlyphMappings.Read(Owner("A\nBC",[new(2,[1,2],2)]),8));
        Refuse(()=>TextGlyphMappings.Read(OfdXml.Element("TextObject",new OfdGlyphTransform(1,[1,2],2).ToXml(),Code("AB"),Code("CD")),8));
        Refuse(()=>TextGlyphMappings.Read(Owner(maps:[new(0,[1,2],2),new(1,[2])]),8));Refuse(()=>TextGlyphMappings.Read(Owner(maps:[new(0,[8])]),8));
        var bad=Owner();bad.Element(OfdXml.Namespace+"CGTransform")!.Element(OfdXml.Namespace+"Glyphs")!.Value="1 2";Refuse(()=>TextGlyphMappings.Read(bad,8));bad=Owner();bad.Element(OfdXml.Namespace+"CGTransform")!.SetAttributeValue("Unknown",1);Refuse(()=>TextGlyphMappings.Read(bad,8));
    }
    static void Legacy()
    {
        var m=TextGlyphMappings.Read(Owner("AB",[new(0,[1],2)],false),8);Eq(new GlyphSubstitution(2,1),m[0]);m=TextGlyphMappings.Read(Owner("\U0001f600",[new(0,[1],2)],false),8);Eq(2,m[0].Length);
        var owner=OfdXml.Element("TextObject",Enumerable.Range(0,1025).Select(i=>new OfdGlyphTransform(i,[1]).ToXml()),Enumerable.Range(0,1025).Select(_=>Code("A",false)));Eq(1025,TextGlyphMappings.Read(owner,8).Count);
        var single=new OfdGlyphTransform(0,[1]).ToXml();single.Element(OfdXml.Namespace+"Glyphs")!.Value=" +1 ";Eq((ushort)1,OfdGlyphTransform.Parse(single).Glyphs.Single());
        single.SetAttributeValue("CodePosition",new string('0',17));single.Element(OfdXml.Namespace+"Glyphs")!.Value="\u00a01\u00a0";Eq(0,OfdGlyphTransform.Parse(single).CodePosition);Eq((ushort)1,OfdGlyphTransform.Parse(single).Glyphs.Single());
    }
    static void Budgets()
    {
        var owner=Owner();long work=0;_=TextGlyphMappings.Read(owner,8,n=>work+=n);
        void Read(long limit){long used=0;_=TextGlyphMappings.Read(owner,8,n=>{if(n>limit-used)throw new InvalidDataException("work");used+=n;});}
        Read(work);Refuse(()=>Read(work-1));
        var raw=new OfdGlyphTransform(0,[1]).ToXml();raw.Element(OfdXml.Namespace+"Glyphs")!.Value=new string(' ',4096)+"1";Refuse(()=>OfdGlyphTransform.Parse(raw));
        var tooMany=OfdXml.Element("TextObject",Enumerable.Range(0,65).Select(i=>new OfdGlyphTransform(i*256,Enumerable.Repeat((ushort)1,256),256).ToXml()),Code(new string('A',65*256)));Refuse(()=>TextGlyphMappings.Read(tooMany,8));
        var declarations=OfdXml.Element("TextObject",new OfdGlyphTransform(0,[1,2],2).ToXml(),Enumerable.Range(2,1024).Select(i=>new OfdGlyphTransform(i,[1]).ToXml()),Code(new string('A',1026)));Refuse(()=>TextGlyphMappings.Read(declarations,8));
        Refuse(()=>TextGlyphMappings.Read(Owner(new string('A',32769),[new(0,[1])]),8));
        var chunks=OfdXml.Element("TextObject",new OfdGlyphTransform(0,[1]).ToXml(),OfdXml.Element("TextCode",new XText(new string('A',20000)),new XCData(new string('B',20000))));Refuse(()=>TextGlyphMappings.Read(chunks,8));
        var nodes=Owner();var declaration=nodes.Element(OfdXml.Namespace+"CGTransform")!;for(var i=0;i<1000;i++)declaration.AddFirst(new XComment("ignored"));long charged=0;Refuse(()=>TextGlyphMappings.Read(nodes,8,n=>{charged+=n;if(charged>100)throw new InvalidDataException("bounded before full traversal");}));Eq(true,charged<=116);
    }
    static FixedDocumentBuilder New(){var d=new FixedDocumentBuilder(new("owned-glyph-batch158"),new(0,0,80,60));d.AddEmbeddedFont("Owned synthetic",SyntheticFont.Create());return d;}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static void Setter()
    {
        var d=New();var p=d.AddPage();p.AddText("AB",new(10,10,50,25),new(1),10,y:15,advances:[12]);var original=Bytes(d.BuildPackage());p.SetLastTextGlyphTransforms([new(0,[2,1],2)]);var mapped=Bytes(d.BuildPackage());
        Refuse(()=>p.SetLastTextGlyphTransforms([new(0,[ushort.MaxValue]) ]));Eq(true,mapped.SequenceEqual(Bytes(d.BuildPackage())));p.SetLastTextGlyphTransforms([]);Eq(true,original.SequenceEqual(Bytes(d.BuildPackage())));
        p.AddPath(PathData.Parse("S 0 0 L 1 1"),new(0,0,2,2));Refuse(()=>p.SetLastTextGlyphTransforms([]));
        var external=new FixedDocumentBuilder();var f=external.AddFont("No implicit lookup");var page=external.AddPage().AddText("AB",new(0,0,40,20),f,4,advances:[5]);Refuse(()=>page.SetLastTextGlyphTransforms([new(0,[1,2],2)]));page.SetLastTextGlyphTransforms([]);
    }
    static void Native()
    {
        var d=New();d.AddPage().AddText("AB",new(10,10,50,25),new(1),10,y:15,advances:[12]).SetLastTextGlyphTransforms([new(0,[2,1],2)]);var control=New();control.AddPage().AddText("BA",new(10,10,50,25),new(1),10,y:15,advances:[12]);using var r=Open(d.BuildPackage());using var c=Open(control.BuildPackage());Eq("AB",string.Concat(r.GetPageText(1)));Eq(true,PageRasterizer.Render(r,1,320,240).SequenceEqual(PageRasterizer.Render(c,1,320,240)));Eq(true,PdfExporter.Build(r).Length>500);
    }
    static void Scopes()
    {
        var d=New();var t=d.AddTemplate();t.AddText("AB",new(0,0,40,20),new(1),5,y:10,advances:[6]).SetLastTextGlyphTransforms([new(0,[2,1],2)]);
        var u=d.AddComposite(40,20,b=>b.AddText("AB",new(0,0,40,20),new(1),5,y:10,advances:[6]).SetLastTextGlyphTransforms([new(0,[2,1],2)]));d.AddPage().UseTemplate(t.Id).AddBlock(b=>b.AddText("AB",new(20,20,40,20),new(1),5,y:10,advances:[6]).SetLastTextGlyphTransforms([new(0,[2,1],2)])).AddComposite(u,new(20,40,40,20));
        using var r=Open(d.BuildPackage());_=PageRasterizer.Render(r,1,160,120);_=PdfExporter.Build(r);using var edit=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(2,edit.GetPageCount());_=PageRasterizer.Render(edit,2,120,160);_=PdfExporter.Build(edit);using var merged=Open(OfdMerger.Build([new(r),new(edit)]));Eq(3,merged.GetPageCount());_=PdfExporter.Build(merged);
    }
}
