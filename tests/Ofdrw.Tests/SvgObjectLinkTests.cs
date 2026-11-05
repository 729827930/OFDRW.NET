using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Imaging;
internal static class SvgObjectLinkTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Static SVG object link omission needs independent consent and keeps old option compatibility",Consent),
        ("Static SVG validated host template and explicit Region links preserve exact paint and source bytes",Appearance),
        ("Static SVG omitted link metadata counts template instances without active destinations",Metadata),
        ("Static SVG link omission validates unknown malformed hidden and missing target actions",Refusals),
        ("Static SVG link output and work failures preserve caller stream and existing target",Atomic),
        ("Static SVG link scopes survive multi-document selection fit rotation merge and reopen",Scopes),
        ("Chinese linked SVG form and passive body control fixtures are emitted",Fixtures)];
    static readonly DateOnly Date=new(2026,11,5);static readonly XNamespace S="http://www.w3.org/2000/svg";
    static SvgPageOptions Options()=>new(PixelsPerMillimeter:2){OmitNavigation=true,OmitObjectLinks=true};
    static void Yes(bool b){if(!b)throw new Exception("SVG link assertion failed");}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is IOException or InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected static SVG link refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static OfdPackageBuilder Copy(OfdReader r){var p=new OfdPackageBuilder();foreach(var n in r.Parts)p.AddPart(n,r.ReadPart(n));return p;}
    static OfdReader Mutate(OfdReader r,Action<string,XDocument> change)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);change(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    static OfdReader Strip(OfdReader r)=>Mutate(r,(_,x)=>x.Descendants(OfdXml.Namespace+"Actions").Remove());
    static OfdReader Source(bool navigation=true)
    {
        var d=new FixedDocumentBuilder(new("svg-links227",Title:"中文表单",CreationDate:Date),new(10,20,100,80));var f=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var image=d.AddEncodedImage(PngEncoder.EncodeRgb(2,2,[255,0,0,0,180,0,0,0,255,200,180,0]),"PNG");
        var p=d.AddPage();var second=d.AddPage();var t=d.AddTemplate();t.AddText("中文表单",new(20,25,65,10),f,4,y:6);p.UseTemplate(t.Id).UseTemplate(t.Id,LayerType.Foreground);second.UseTemplate(t.Id);
        var target=new NavigationTarget(new(second.Id,DestinationKind.XYZ,30,45));
        p.AddBlock(b=>b.AddText("中文测试",new(20,40,65,12),f,4,y:6).SetLastObjectLink(target));p.AddPath(PathData.Parse("M 0 0 L 20 0 L 20 15 L 0 15 C"),new(20,60,20,15),false,true,fillColor:new(50,120,180));p.AddImage(image,new(50,60,20,20));second.AddText("中文测试",new(20,40,65,12),f,4,y:6);
        if(navigation)d.Navigation=new([new("private-bookmark227",new(second.Id,DestinationKind.XYZ,30,45))],[new("private-outline227",new(Bookmark:"private-bookmark227"))]);
        using var raw=Open(d.BuildPackage());var edit=new OfdLinkEditor(raw);edit.SetTemplate(t.Id,raw.GetTemplate(t.Id).Objects.Single().Id!.Value,target);edit.SetRegion(1,raw.GetPage(1).Objects.Single(x=>x.Kind=="PathObject").Id!.Value,target,new(new(2,3,10,8)));edit.Set(1,raw.GetPage(1).Objects.Single(x=>x.Kind=="ImageObject").Id!.Value,navigation?new(Bookmark:"private-bookmark227"):target);return Open(edit.Build());
    }
    static void PaintEqual(byte[] a,byte[] b)
    {
        var x=XElement.Parse(Encoding.UTF8.GetString(a));var y=XElement.Parse(Encoding.UTF8.GetString(b));var am=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(x.Element(S+"metadata")!.Value)!;var bm=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(y.Element(S+"metadata")!.Value)!;am.Remove("OmittedObjectLinks");Eq(JsonSerializer.Serialize(am),JsonSerializer.Serialize(bm));x.Element(S+"metadata")!.Remove();y.Element(S+"metadata")!.Remove();Yes(XNode.DeepEquals(x,y));
    }
    static void Consent()
    {
        using var r=Source();Refuse(()=>SvgPageExporter.Build(r,1));Refuse(()=>SvgPageExporter.Build(r,1,new(){OmitNavigation=true}));Refuse(()=>SvgPageExporter.Build(r,1,new(){OmitObjectLinks=true}));_=SvgPageExporter.Build(r,1,Options());
        using var bare=Source(false);Refuse(()=>SvgPageExporter.Build(bare,1,new(){OmitNavigation=true}));_=SvgPageExporter.Build(bare,1,new(){OmitObjectLinks=true});using var plain=Strip(bare);var old=new SvgPageOptions(0,2,false,16*1024*1024);var(d,ppm,flatten,max)=old;Eq(0,d);Eq(2d,ppm);Eq(false,flatten);Eq(16*1024*1024,max);Yes(!JsonSerializer.Serialize(old).Contains("OmitObjectLinks"));Yes(SvgPageExporter.Build(plain,1,old).SequenceEqual(SvgPageExporter.Build(plain,1,old with{OmitObjectLinks=true})));
    }
    static void Appearance()
    {
        using var source=Source();var original=source.Parts.ToDictionary(n=>n,n=>source.ReadPart(n));using var control=Strip(source);for(var page=1;page<=2;page++){var result=SvgPageExporter.Build(source,page,Options());PaintEqual(result,SvgPageExporter.Build(control,page,Options()with{OmitObjectLinks=false}));Yes(result.SequenceEqual(SvgPageExporter.Build(source,page,Options())));}foreach(var p in original)Yes(source.ReadPart(p.Key).SequenceEqual(p.Value));Eq(5,source.GetPageLinks(1).Count);Eq(1,source.GetPageLinks(2).Count);
    }
    static void Metadata()
    {
        using var r=Source();var output=Encoding.UTF8.GetString(SvgPageExporter.Build(r,1,Options()));var root=XElement.Parse(output);var m=JsonDocument.Parse(root.Element(S+"metadata")!.Value).RootElement.GetProperty("OmittedObjectLinks");Eq(5,m.GetProperty("Count").GetInt32());Eq(3,m.GetProperty("HostCount").GetInt32());Eq(2,m.GetProperty("TemplateInstanceCount").GetInt32());Eq(1,m.GetProperty("ExplicitRegionCount").GetInt32());Yes(!output.Contains("private-bookmark227")&&!output.Contains("private-outline227"));Yes(!root.Descendants(S+"a").Any()&&!root.Descendants(S+"script").Any());Yes(!root.Descendants().Attributes().Any(a=>a.Name.LocalName=="href"&&!a.Value.StartsWith('#')&&!a.Value.StartsWith("data:image/png;base64,")));
    }
    static void Refusals()
    {
        using var r=Source();var page=r.GetPagePath(1);Action<XElement>[] bad=[x=>x.SetAttributeValue("Event","PO"),x=>x.Add(OfdXml.Element("URI","https://invalid.example/never-accessed")),x=>x.RequireElement("Goto").RequireElement("Dest").SetAttributeValue("PageID",999999),x=>x.Add(new XElement(x.RequireElement("Goto"))),x=>x.Name=XName.Get("Action","urn:foreign")];
        foreach(var mutate in bad){using var broken=Mutate(r,(p,x)=>{if(p==page)mutate(x.Descendants(OfdXml.Namespace+"Action").First());});Refuse(()=>SvgPageExporter.Build(broken,1,Options()));}
        using var hidden=Mutate(r,(p,x)=>{if(p==page)x.Descendants(OfdXml.Namespace+"Actions").First().Parent!.SetAttributeValue("Visible","false");});Refuse(()=>SvgPageExporter.Build(hidden,1,Options()));
        using var duplicate=Mutate(r,(p,x)=>{if(p==page){var a=x.Descendants(OfdXml.Namespace+"Actions").First();a.Parent!.Add(new XElement(a));}});Refuse(()=>SvgPageExporter.Build(duplicate,1,Options()));
        using var budget=Mutate(r,(p,x)=>{if(p==page){var layer=x.Descendants(OfdXml.Namespace+"Layer").Single();var path=layer.Elements(OfdXml.Namespace+"PathObject").Single();for(var i=0;i<256;i++){var copy=new XElement(path);copy.SetAttributeValue("ID",10000+i);layer.Add(copy);}}});Refuse(()=>SvgPageExporter.Build(budget,1,Options()));
    }
    static void Atomic()
    {
        using var r=Source();foreach(var o in new[]{Options()with{MaxOutputBytes=1},Options()with{MaxWork=1}}){using var output=new MemoryStream();output.Write([7,8,9]);output.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,output,o));Eq(1L,output.Position);Yes(output.ToArray().SequenceEqual(new byte[]{7,8,9}));}
        var dir=Path.Combine(ThirdTests.AssetDirectory,"svg-object-links");Directory.CreateDirectory(dir);var name=Path.Combine(dir,"existing.svg");File.WriteAllText(name,"sentinel");Refuse(()=>SvgPageExporter.Write(r,1,name,Options()));Eq("sentinel",File.ReadAllText(name));
    }
    static void Scopes()
    {
        using var r=Source();using var alias=Mutate(r,(p,x)=>{if(p=="OFD.xml"){var b=new XElement(x.Root!.RequireElement("DocBody"));b.RequireElement("DocInfo").RequireElement("DocID").Value="second227";x.Root!.Add(b);}});using var plain=Strip(alias);PaintEqual(SvgPageExporter.Build(alias,1,Options()with{DocumentIndex=1}),SvgPageExporter.Build(plain,1,Options()with{DocumentIndex=1,OmitObjectLinks=false}));
        using var defaultRegion=Open(new OfdLinkEditor(r).SetDefaultBoundary(1,r.GetPage(1).Objects.Single(x=>x.Kind=="PathObject").Id!.Value,new(new(r.GetDocument().Pages[1].Id,DestinationKind.XYZ,30,45))).Build());using var edited=Open(new OfdEditor(defaultRegion,modificationDate:Date).FitPage(1,new(0,0,200,200)).RotatePage(1,90).DuplicatePage(1,3).Build());using var stripped=Strip(edited);for(var p=1;p<=3;p++)PaintEqual(SvgPageExporter.Build(edited,p,Options()),SvgPageExporter.Build(stripped,p,Options()with{OmitObjectLinks=false}));_=PdfExporter.Build(edited);
        using var donor=Source(false);using var merged=Open(OfdMerger.Build([new(edited),new(donor)]));_=SvgPageExporter.Build(merged,4,Options());
    }
    static void Fixtures()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"svg-object-links");Directory.CreateDirectory(dir);using var r=Source();using var plain=Strip(r);Copy(r).Write(Path.Combine(dir,"source.ofd"),overwrite:true);Copy(plain).Write(Path.Combine(dir,"control.ofd"),overwrite:true);using var bare=Source(false);Copy(bare).Write(Path.Combine(dir,"links-only.ofd"),overwrite:true);using var bareControl=Strip(bare);Copy(bareControl).Write(Path.Combine(dir,"links-only-control.ofd"),overwrite:true);for(var p=1;p<=2;p++)File.WriteAllBytes(Path.Combine(dir,$"page-{p}.svg"),SvgPageExporter.Build(r,p,Options()));
    }
}
