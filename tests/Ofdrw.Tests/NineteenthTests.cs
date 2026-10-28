using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class NineteenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("resource scopes share identical ordered paths and stable immutable effective snapshots",Sharing),
        ("resource traversal parse path catalog and effective limits apply across scopes",ResourceBudgets),
        ("basic resource snapshots retain opaque extension IDs while strict definition queries reject",Opaque),
        ("annotation aliases include shadowed raw binary descriptors without all page catalogs",RawAliases),
        ("merge separately rebinds annotation page and graphic IDs using document colors",Merge),
        ("annotated basic page selection duplication insertion metadata and crop preserve remarks and bounds",Edit),
        ("annotated multi document selection remains scoped with repeated pages and shared binaries",MultiDocument),
        ("annotated composition unknown unselected page signatures and empty pointers fail atomically",Unsupported),
        ("annotation copy instance metadata XML and output budgets protect streams and targets",Limits),
        ("owned real CJK annotated merge and edited cropped multi source fixtures are written",Fixture)
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    private static OfdReader Open(OfdPackageBuilder b,ResourceLimits? limits=null){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,resourceLimits:limits);}
    private static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    private static OfdReader Source(string marker,bool hidden=false)
    {
        using var source=OfdReader.Open(Path.Combine(ThirdTests.AssetDirectory,"annotation-edited.ofd"));var b=new OfdPackageBuilder();var xml=source.GetDefinitionParts().Concat(source.GetAnnotations().Select(p=>p.PartPath)).Append("OFD.xml").Append(PackagePath.Resolve(PackagePath.Directory(source.GetDocumentPath()),source.GetDocument().Annotations!)).ToHashSet();
        var cs=source.GetAnnotations()[0].Annotations[0].ToXml().Descendants(OfdXml.Namespace+"FillColor").Single().RequireAttribute("ColorSpace");var res=source.GetResourcePaths()[0];var image=source.GetResources().Resources.Single(r=>r.Descriptor.Kind==ResourceKind.MultiMedia).DataPath;
        foreach(var path in source.Parts)
        {
            if(xml.Contains(path))
            {
                var x=source.ReadXmlPart(path);var root=x.Root!;
                if(path=="OFD.xml"){var info=root.RequireElement("DocBody").RequireElement("DocInfo");info.RequireElement("Title").Value="OFDRW.NET annotated source "+marker;info.RequireElement("DocID").Value=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(marker)).AsSpan(0,16)).ToLowerInvariant();}
                if(path==source.GetDocumentPath())root.RequireElement("CommonData").Add(OfdXml.Element("DefaultCS",cs));
                if(path==res)root.Add(OfdXml.Element("ColorSpaces",new ColorSpaceDefinition().ToXml(new(7000))));
                if(root.Name==OfdXml.Namespace+"Page")
                {root.AddFirst(OfdXml.Element("PageRes","/Doc_0/SharedShadow.xml"));foreach(var fill in root.Descendants(OfdXml.Namespace+"FillColor"))fill.SetAttributeValue("ColorSpace",7000);}
                if(root.Name==OfdXml.Namespace+"PageAnnot")
                {
                    foreach(var a in root.Elements()){a.RequireElement("Remark").Value=marker+"-"+a.RequireElement("Remark").Value;a.SetAttributeValue("LastModDate","2020-02-03");foreach(var f in a.Descendants(OfdXml.Namespace+"FillColor"))f.Attribute("ColorSpace")!.Remove();}
                    if(path==source.GetAnnotations()[0].PartPath){root.Elements().First().SetAttributeValue("ReadOnly",true);if(hidden)root.Elements().Last().SetAttributeValue("Visible",false);}
                }
                b.AddXml(path,x);
            }
            else if(marker=="B"&&path==image)b.AddPart(path,PngEncoder.EncodeRgb(2,1,[0,0,255,220,30,40]));else b.AddPart(path,source.ReadPart(path));
        }
        b.AddXml("Doc_0/SharedShadow.xml",OfdXml.Document(OfdXml.Element("Res",new XAttribute("BaseLoc","."),OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY,16).ToXml(OfdId.Parse(cs))))));return Open(b);
    }
    private static OfdReader Shared(int pages=48,int definitions=32,ResourceLimits? limits=null,int repeated=0)
    {
        var d=new FixedDocumentBuilder();for(var i=0;i<pages;i++)d.AddPage();using var input=Open(d.BuildPackage());var b=new OfdPackageBuilder();foreach(var path in input.Parts)
        {
            var x=input.ReadXmlPart(path);if(path==input.GetDocumentPath()){x.Root!.Add(OfdXml.Element("Annotations","/empty-annots.xml"));for(var i=0;i<repeated;i++)x.Root.RequireElement("CommonData").Add(OfdXml.Element("PublicRes","/shared.xml"));}else if(x.Root!.Name==OfdXml.Namespace+"Page")x.Root.AddFirst(OfdXml.Element("PageRes","/shared.xml"));b.AddXml(path,x);
        }
        b.AddXml("shared.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",Enumerable.Range(0,definitions).Select(i=>new ColorSpaceDefinition().ToXml(new((uint)(10000+i))))))));b.AddXml("empty-annots.xml",OfdXml.Document(OfdXml.Element("Annotations")));return Open(b,limits);
    }
    private static void Sharing()
    {
        using var r=Shared();Equal(0,r.GetAnnotations().Count);Equal(1,r.ResourceUsage.Catalogs);var catalog=r.GetPageResources(1);for(var i=2;i<=48;i++)Equal(true,ReferenceEquals(catalog,r.GetPageResources(i)));Equal(2,r.ResourceUsage.Catalogs);var entries=catalog.Resources;Equal(32,entries.Count);Equal(true,ReferenceEquals(entries,catalog.Resources));var usage=r.ResourceUsage;_=r.GetResources();_=r.GetPageResources(1);_=catalog.Resources;Equal(usage,r.ResourceUsage);Equal(1,r.ResourceUsage.Documents);Equal(32,r.ResourceUsage.ParsedDefinitions);
    }
    private static void ResourceBudgets()
    {
        using var visits=Shared(pages:1,definitions:5,limits:new(MaxDefinitionVisits:1));Throws<InvalidDataException>(()=>visits.GetAnnotations());
        using var paths=Shared(pages:3,limits:new(MaxPathVisits:2));Throws<InvalidDataException>(()=>paths.GetAnnotations());
        using var parsed=Shared(pages:1,limits:new(MaxParsedDefinitions:31));Throws<InvalidDataException>(()=>parsed.GetPageResources(1));
        using var effective=Shared(pages:1,limits:new(MaxEffectiveEntries:31));var c=effective.GetPageResources(1);Throws<InvalidDataException>(()=>_ = c.Resources);
        using var catalogs=Shared(pages:1,limits:new(MaxCatalogs:1));Throws<InvalidDataException>(()=>catalogs.GetPageResources(1));
        using var repeated=Shared(pages:1,definitions:32,limits:new(MaxDefinitionVisits:100),repeated:100);Throws<InvalidDataException>(()=>repeated.GetResources());Equal(1,repeated.ResourceUsage.Documents);
        using var xml=Shared(pages:1,limits:new(MaxXmlNodes:5));Throws<InvalidDataException>(()=>xml.GetAnnotations());Throws<ArgumentOutOfRangeException>(()=>Shared(limits:new(MaxCatalogs:0)));
    }
    private static void RawAliases()
    {
        using var r=Shared(pages:1,definitions:1);var b=new OfdPackageBuilder();foreach(var path in r.Parts){if(path==r.GetDocumentPath()){var x=r.ReadXmlPart(path);x.Root!.RequireElement("CommonData").Add(OfdXml.Element("PublicRes","/old.xml"),OfdXml.Element("PublicRes","/new.xml"));b.AddXml(path,x);}else b.AddPart(path,r.ReadPart(path));}
        XDocument Font(string file)=>OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("Fonts",OfdXml.Element("Font",new XAttribute("ID",50000),new XAttribute("FontName","owned alias sentinel"),OfdXml.Element("FontFile",file)))));
        b.AddXml("old.xml",Font("/empty-annots.xml"));b.AddXml("new.xml",Font("/unused.bin"));b.AddPart("unused.bin",[0]);using var alias=Open(b);Equal("unused.bin",alias.GetResources().Get(new(50000)).DataPath!);Throws<InvalidDataException>(()=>alias.GetAnnotations());
    }
    private static void Opaque()
    {
        using var source=Shared(pages:1,definitions:1);using var r=Mutation(source,"shared.xml",root=>root.Add(new XElement(XNamespace.Get("urn:owned:extension")+"Thing",new XAttribute("ID","opaque"))));
        Equal(1,r.GetPageResources(1).Resources.Count);Equal("opaque",r.ReadXmlPart("shared.xml").Root!.Element(XNamespace.Get("urn:owned:extension")+"Thing")!.RequireAttribute("ID"));Throws<FormatException>(()=>r.GetDefinitionIds());
    }
    private static void Merge()
    {
        using var a=Source("A",true);using var b=Source("B",true);using var output=Open(OfdMerger.Build([new(a,Pages:[2,1,1]),new(b,Pages:[1,2]),new(a,Pages:[2])]));Equal(6,output.GetPageCount());Check(output,[(a,2),(a,1),(a,1),(b,1),(b,2),(a,2)]);var binary=Binary(a).Concat(Binary(b)).ToHashSet();Equal(true,binary.SetEquals(Binary(output)));Equal(true,output.GetDocument().DefaultColorSpace==null);
    }
    private static IEnumerable<string> Binary(OfdReader r)=>r.GetResources().Resources.Where(p=>p.DataPath!=null).Select(p=>Convert.ToHexString(SHA256.HashData(r.ReadPart(p.DataPath!))));
    private static void Check(OfdReader output,IReadOnlyList<(OfdReader Reader,int Page)> expected)
    {
        var ids=output.GetDefinitionIds();foreach(var page in output.GetAnnotations())foreach(var a in page.Annotations){Equal(true,ids.Add(a.Id));Equal(true,ids.Add(a.GraphicId));}Equal(ids.Max(i=>i.Value),output.GetDocument().MaxUnitId);
        for(var i=0;i<expected.Count;i++)
        {
            var item=expected[i];var sourceId=item.Reader.GetDocument().Pages[item.Page-1].Id;var source=item.Reader.GetAnnotations().Single(p=>p.PageId==sourceId).Annotations;var target=output.GetAnnotations().Single(p=>p.PageId==output.GetDocument().Pages[i].Id).Annotations;Equal(source.Count,target.Count);for(var j=0;j<source.Count;j++)Equal(source[j].Rectangle,target[j].Rectangle);
            Equal(string.Join('|',item.Reader.GetPageTextWithTemplates(item.Page)),string.Join('|',output.GetPageTextWithTemplates(i+1)));var scene=output.GetDrawingSequence(i+1);var first=scene.ToList().FindIndex(s=>s.IsAnnotation);Equal(true,first>=0);Equal(true,scene.Skip(first).All(s=>s.IsAnnotation));foreach(var s in scene.Where(s=>s.IsAnnotation)){var a=target.Single(a=>a.Id==s.Layer.Id);Equal(a.Rectangle.Color,s.ResolveStyle(s.Layer.Objects[0]).Fill with{Alpha=(byte)((s.ResolveStyle(s.Layer.Objects[0]).Fill.Alpha*s.ResolveStyle(s.Layer.Objects[0]).Alpha+127)/255)});}
        }
    }
    private static OfdEditor Edited(OfdReader a,OfdReader b)=>new OfdEditor(a,modificationDate:Date).DuplicatePage(1,3).InsertPages(2,b,numbers:[2,1]).MovePage(5,1).RemovePages([2]).Reorder([3,1,4,2]).CropPage(1,new(25,38,60,30));
    private static void Edit()
    {using var a=Source("A");using var b=Source("B");var editor=Edited(a,b);using var output=Open(editor.Build());Equal(4,output.GetPageCount());Check(output,[(b,1),(a,1),(a,2),(b,2)]);Equal(new Box(25,38,60,30),output.GetPageBox(1));Equal(Date,output.Root.Documents[0].Info.ModificationDate!.Value);Equal(true,Bytes(editor.Build()).SequenceEqual(Bytes(editor.Build())));}
    private static OfdPackageBuilder Combine(OfdReader a,OfdReader b)
    {
        var output=new OfdPackageBuilder();foreach(var p in a.Parts.Where(p=>p!="OFD.xml"))output.AddPart(p,a.ReadPart(p));var xml=b.GetDefinitionParts().Concat(b.GetAnnotations().Select(p=>p.PartPath)).Append(PackagePath.Resolve(PackagePath.Directory(b.GetDocumentPath()),b.GetDocument().Annotations!)).ToHashSet();
        foreach(var p in b.Parts.Where(p=>p!="OFD.xml"))
        {if(xml.Contains(p)){var x=b.ReadXmlPart(p);foreach(var e in x.Root!.DescendantsAndSelf()){foreach(var attr in e.Attributes().Where(a=>!a.IsNamespaceDeclaration&&a.Value.StartsWith("/Doc_0/",StringComparison.Ordinal)))attr.Value="/Other"+attr.Value;if(!e.HasElements&&e.Value.StartsWith("/Doc_0/",StringComparison.Ordinal))e.Value="/Other"+e.Value;}output.AddXml("Other/"+p,x);}else output.AddPart("Other/"+p,b.ReadPart(p));}
        output.AddXml("OFD.xml",new OfdRoot([a.Root.Documents[0],b.Root.Documents[0]with{DocumentRoot="Other/"+b.Root.Documents[0].DocumentRoot}]).ToXml());return output;
    }
    private static void MultiDocument()
    {using var a=Source("A");using var b=Source("B");using var both=Open(Combine(a,b));using var output=Open(OfdMerger.Build([new(both,1,[2,1]),new(both,0,[1,2,1])]));Equal(5,output.GetPageCount());Check(output,[(b,2),(b,1),(a,1),(a,2),(a,1)]);}
    private static OfdReader Mutation(OfdReader r,string part,Action<XElement> action)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p==part){var x=r.ReadXmlPart(p);action(x.Root!);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    private static void Unsupported()
    {
        using var a=Source("A");var e=new OfdEditor(a,modificationDate:Date);var before=Bytes(e.Build());Throws<NotSupportedException>(()=>e.RotatePage(1,90));Throws<NotSupportedException>(()=>e.OverlayPage(1,a,2));Throws<NotSupportedException>(()=>e.TransformObject(1,a.GetPage(1).Objects.First().Id!.Value,AffineMatrix.Identity));Equal(true,before.SequenceEqual(Bytes(e.Build())));
        using var bad=Mutation(a,a.GetAnnotations()[0].PartPath,root=>root.Elements().First().SetAttributeValue("Type","Link"));Throws<NotSupportedException>(()=>OfdMerger.Build([new(bad,Pages:[2])]));Throws<NotSupportedException>(()=>new OfdEditor(bad).RemovePages([1]).Build());
        using var signed=Mutation(a,"OFD.xml",root=>root.RequireElement("DocBody").Add(OfdXml.Element("Signatures","missing.xml")));Throws<NotSupportedException>(()=>OfdMerger.Build([new(signed)]));
        using var empty=Mutation(a,a.GetDocumentPath(),root=>root.RequireElement("Annotations").Value="");using var stream=new MemoryStream();stream.WriteByte(7);Throws<ArgumentException>(()=>OfdMerger.Write([new(empty)],stream));Equal(1L,stream.Length);
    }
    private static void Limits()
    {
        using var a=Source("A");foreach(var limit in new[]{new MergeLimits(MaxAnnotations:1),new MergeLimits(MaxAnnotationsPerPage:1),new MergeLimits(MaxAnnotationCharacters:1),new MergeLimits(MaxTotalBytes:10)}){using var output=new MemoryStream();output.WriteByte(7);Throws<InvalidDataException>(()=>OfdMerger.Write([new(a)],output,limits:limit));Equal(1L,output.Length);}
        Throws<ArgumentOutOfRangeException>(()=>OfdMerger.Build([new(a)],limits:new(MaxAnnotations:0)));var path=Path.Combine(ThirdTests.AssetDirectory,"annotation-merge-protected.ofd");File.WriteAllText(path,"protected");Throws<IOException>(()=>new OfdEditor(a).Write(path));Equal("protected",File.ReadAllText(path));
        Throws<InvalidDataException>(()=>OfdMerger.Build([new(a,Pages:Enumerable.Repeat(1,1001).ToArray())],limits:new(MaxPages:1001)));
    }
    private static void Fixture()
    {
        using var a=Source("A");using var b=Source("B");void Save(OfdReader r,string name){var p=new OfdPackageBuilder();foreach(var n in r.Parts)p.AddPart(n,r.ReadPart(n));p.Write(Path.Combine(ThirdTests.AssetDirectory,name),overwrite:true);}Save(a,"annotation-merge-a.ofd");Save(b,"annotation-merge-b.ofd");Combine(a,b).Write(Path.Combine(ThirdTests.AssetDirectory,"annotation-multidoc.ofd"),overwrite:true);OfdMerger.Build([new(a),new(b)]).Write(Path.Combine(ThirdTests.AssetDirectory,"annotation-merged.ofd"),overwrite:true);Edited(a,b).Build().Write(Path.Combine(ThirdTests.AssetDirectory,"annotation-page-edited.ofd"),overwrite:true);
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
