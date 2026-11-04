using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class PageCompositeScopeTests
{
    internal static readonly(string,Action)[] Cases=[
        ("page and template vector resources resolve scoped text image and nested dependencies",Scopes),
        ("vector declaration visibility has no cross-page or instance-only fallback",Visibility),
        ("scoped vector APIs reject foreign readers and isolated document roots",Ownership),
        ("page vector shadow cycle hidden invalid closure and budgets retain cached failures",Failures),
        ("page vector duplicate rotation merge rebinds resources without changing source pixels",Editing),
        ("Chinese page-local vector source and document-resource control fixtures are generated",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static void Yes(bool value){if(!value)throw new Exception("Page composite scope mismatch");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or KeyNotFoundException or ArgumentException){return;}throw new Exception("Expected scoped vector rejection");}
    static OfdReader Open(OfdPackageBuilder p,CompositeLimits? limits=null){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false),compositeLimits:limits);}
    static OfdPackageBuilder Basis()
    {
        var d=new FixedDocumentBuilder(new("owned-page-vectors169",Title:"页面矢量 Page resources",CreationDate:new(2026,11,4)),new(0,0,100,80));
        var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var image=d.AddRgbImage(2,1,[240,60,30,30,130,210]);var parent=d.AddDrawingParameters(fillColor:new(30,150,90));var pen=d.AddDrawingParameters(relative:parent,lineWidth:.5);
        var leaf=d.AddComposite(25,22,c=>{c.AddPath(Rect(25,8),new(0,0,25,8),false,true,style:new(DrawParameter:pen));c.AddImage(image,new(0,9,20,4));c.AddText("中文测试",new(0,14,25,8),font,3,x:1,y:5);});
        var branch=d.AddComposite(35,30,c=>c.AddComposite(leaf,new(3,2,25,22)));
        var t=d.AddTemplate("Page resource template",new(0,0,100,80));t.AddComposite(branch,new(55,5,35,30));
        d.AddPage().UseTemplate(t.Id).AddComposite(branch,new(5,5,35,30),new(DrawParameter:pen,Clips:ClipSet.Polygon(Rect(30,28),transformWithObject:true)));
        d.AddPage().UseTemplate(t.Id).AddComposite(branch,new(10,40,35,30),new(Transform:new(1,.1,.15,1,0,0),DrawParameter:pen));
        return d.BuildPackage();
    }
    static OfdPackageBuilder PageScoped(OfdPackageBuilder source,bool includeSecond=true)
    {
        using var r=Open(source);var p=new OfdPackageBuilder();var pageParts=new HashSet<string>{r.GetPagePath(1),r.GetTemplatePath(r.GetDocument().Templates.Single().Id)};if(includeSecond)pageParts.Add(r.GetPagePath(2));
        foreach(var path in r.Parts)
        {
            if(path=="Doc_0/PublicRes.xml")
            {var x=r.ReadXmlPart(path);x.Root!.SetAttributeValue("BaseLoc","/Doc_0/Res");p.AddXml("Doc_0/PageResources/Scoped.xml",x);}
            else if(path==r.GetDocumentPath()){var x=r.ReadXmlPart(path);x.Descendants(O+"PublicRes").Remove();p.AddXml(path,x);}
            else if(pageParts.Contains(path)){var x=r.ReadXmlPart(path);x.Root!.AddFirst(OfdXml.Element("PageRes","/Doc_0/PageResources/Scoped.xml"));p.AddXml(path,x);}
            else p.AddPart(path,r.ReadPart(path));
        }
        return p;
    }
    static OfdPackageBuilder Mutate(OfdPackageBuilder source,Action<string,XDocument> change)
    {
        using var r=Open(source);var p=new OfdPackageBuilder();foreach(var path in r.Parts)
        {if(path.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(path);change(path,x);p.AddXml(path,x);}else p.AddPart(path,r.ReadPart(path));}return p;
    }
    static OfdId Branch(OfdReader r)=>r.GetPage(1).Objects.Single().ResourceId!.Value;
    static void Scopes()
    {
        using var r=Open(PageScoped(Basis()));Yes(r.GetResources().Resources.Count==1&&r.GetResources().Resources.Single().Descriptor.Kind==ResourceKind.MultiMedia);var scope=r.GetPageResources(1);var unit=r.GetScopedComposite(Branch(r),scope);Yes(unit.Objects.Single().Kind=="CompositeObject");
        Yes(ReferenceEquals(scope,r.GetPageResources(2))&&ReferenceEquals(scope,r.GetTemplateResources(r.GetDocument().Templates.Single().Id)));
        Refuse(()=>r.GetComposite(Branch(r)));r.ValidateAllComposites();var usage=r.CompositeUsage;_=r.GetScopedComposite(Branch(r),scope);_=r.GetRenderableSequence(1);Yes(usage==r.CompositeUsage);
        using var control=Open(Basis());for(var page=1;page<=2;page++){Yes(PageRasterizer.Render(r,page,200,160).SequenceEqual(PageRasterizer.Render(control,page,200,160)));Yes(r.GetRenderableSequence(page).Sum(s=>s.Layer.Objects.Count)==6);}
        Yes(r.GetScopedComposite(Branch(r),scope).Objects.Count==1);var xml=unit.ToXml();xml.RequireElement("Content").RemoveNodes();Yes(unit.Objects.Count==1);
        _=PdfExporter.Build(r);_=SvgPageExporter.Build(r,1);
    }
    static void Visibility()
    {
        using var missing=Open(PageScoped(Basis(),false));_=missing.GetRenderableSequence(1);Refuse(()=>missing.GetRenderableSequence(2));
        using var templateMissing=Open(Mutate(PageScoped(Basis()),(path,x)=>{if(path.Contains("/Templates/",StringComparison.Ordinal))x.Root!.Elements(O+"PageRes").Remove();}));Refuse(()=>templateMissing.GetRenderableSequence(1));
        // A document-level vector cannot acquire a missing child font/image/pen
        // merely because a particular instance has a PageRes overlay.
        var doc=Basis();using var original=Open(doc);var p=new OfdPackageBuilder();
        foreach(var path in original.Parts)
        {
            if(path=="Doc_0/PublicRes.xml")
            {var x=original.ReadXmlPart(path);var units=x.Root!.Element(O+"CompositeGraphicUnits")!;units.Remove();p.AddXml(path,OfdXml.Document(OfdXml.Element("Res",units)));x.Root!.SetAttributeValue("BaseLoc","/Doc_0/Res");p.AddXml("Doc_0/PageResources/Deps.xml",x);}
            else if(path==original.GetPagePath(1)){var x=original.ReadXmlPart(path);x.Root!.AddFirst(OfdXml.Element("PageRes","/Doc_0/PageResources/Deps.xml"));p.AddXml(path,x);}
            else p.AddPart(path,original.ReadPart(path));
        }
        using var bad=Open(p);Refuse(()=>bad.GetScopedComposite(Branch(bad),bad.GetPageResources(1)));
        // The same restriction applies to nested vectors, not only binary/style dependencies.
        var nested=new OfdPackageBuilder();foreach(var path in original.Parts)
        {
            if(path=="Doc_0/PublicRes.xml")
            {var x=original.ReadXmlPart(path);var units=x.Root!.Element(O+"CompositeGraphicUnits")!;var branch=units.Elements().Last();branch.Remove();nested.AddXml(path,OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("CompositeGraphicUnits",branch))));x.Root!.SetAttributeValue("BaseLoc","/Doc_0/Res");nested.AddXml("Doc_0/PageResources/Nested.xml",x);}
            else if(path==original.GetPagePath(1)){var x=original.ReadXmlPart(path);x.Root!.AddFirst(OfdXml.Element("PageRes","/Doc_0/PageResources/Nested.xml"));nested.AddXml(path,x);}
            else nested.AddPart(path,original.ReadPart(path));
        }
        using var nestedBad=Open(nested);var nestedScope=nestedBad.GetPageResources(1);var childId=nestedScope.Resources.Single(v=>v.Descriptor.Kind==ResourceKind.CompositeGraphicUnit&&v.Descriptor.Id!=Branch(nestedBad)).Descriptor.Id;_=nestedBad.GetScopedComposite(childId,nestedScope);Refuse(()=>nestedBad.GetScopedComposite(Branch(nestedBad),nestedScope));
    }
    static void Ownership()
    {
        var source=PageScoped(Basis());using var a=Open(source);using var b=Open(source);Refuse(()=>a.GetScopedComposite(Branch(a),b.GetPageResources(1)));Refuse(()=>a.GetScopedComposite(Branch(a),null!));
        using var aliases=Open(Mutate(source,(path,x)=>{if(path=="OFD.xml")x.Root!.Add(new XElement(x.Root.Elements().Single()));}));var scope=aliases.GetPageResources(1);_=aliases.GetScopedComposite(Branch(aliases),scope,1);
        using var distinct=Open(OfdMerger.Build([new(a),new(b)]));Refuse(()=>a.GetScopedComposite(Branch(a),distinct.GetPageResources(1)));
        var two=new OfdPackageBuilder();foreach(var path in a.Parts)
        {if(path=="OFD.xml"){var x=a.ReadXmlPart(path);var body=new XElement(x.Root!.Elements().Single());body.RequireElement("DocRoot").Value="Doc_0/Other.xml";x.Root.Add(body);two.AddXml(path,x);}else two.AddPart(path,a.ReadPart(path));}
        two.AddXml("Doc_0/Other.xml",a.ReadXmlPart(a.GetDocumentPath()));using var other=Open(two);var first=other.GetPageResources(1);var second=other.GetPageResources(1,1);Yes(!ReferenceEquals(first,second));Refuse(()=>other.GetScopedComposite(Branch(other),first,1));
        // Old two-argument default calls must remain source-compatible.
        Refuse(()=>a.GetComposite(Branch(a),default));
    }
    static void Failures()
    {
        var source=PageScoped(Basis());
        foreach(var kind in new[]{"cycle","wrong","hidden"})
        {
            using var bad=Open(Mutate(source,(path,x)=>{if(path!="Doc_0/PageResources/Scoped.xml")return;var units=x.Descendants(O+"CompositeGraphicUnit").ToArray();if(kind=="cycle")units[1].Descendants(O+"CompositeObject").Single().SetAttributeValue("ResourceID",units[1].RequireAttribute("ID"));if(kind=="wrong")units[0].Descendants(O+"ImageObject").Single().SetAttributeValue("ResourceID",units[1].RequireAttribute("ID"));if(kind=="hidden")units[0].Descendants(O+"ImageObject").Single().SetAttributeValue("Visible",false);if(kind=="hidden")units[0].Descendants(O+"ImageObject").Single().SetAttributeValue("ResourceID",99999);}));
            Refuse(()=>bad.GetRenderableSequence(1));var u=bad.CompositeUsage;Refuse(()=>bad.GetRenderableSequence(1));Yes(u==bad.CompositeUsage);
        }
        using var duplicate=Open(Mutate(source,(path,x)=>{if(path=="Doc_0/PageResources/Scoped.xml"){var u=x.Descendants(O+"CompositeGraphicUnit").First();u.Descendants(O+"PathObject").Single().SetAttributeValue("ID",u.RequireAttribute("ID"));}}));Refuse(()=>duplicate.ValidateAllComposites());
        using var shadow=Open(Mutate(source,(path,x)=>{if(path=="Doc_0/PageResources/Scoped.xml")x.Descendants(O+"Font").Single().SetAttributeValue("ID",2);}));Refuse(()=>shadow.GetRenderableSequence(1));
        foreach(var limit in new[]{new CompositeLimits(MaxDependencyVisits:1),new(MaxInstances:1),new(MaxExpandedObjects:1),new(MaxAuditNodes:1),new(MaxDefinitionCharacters:1)})
        {using var bad=Open(source,limit);Refuse(()=>bad.GetRenderableSequence(1));var u=bad.CompositeUsage;Refuse(()=>bad.GetRenderableSequence(1));Yes(u==bad.CompositeUsage&&u.Instances==0);}
        using var invalidUnused=Open(Mutate(source,(path,x)=>{if(path=="Doc_0/PageResources/Scoped.xml")x.Descendants(O+"CompositeGraphicUnits").Single().Add(CompositeGraphicUnit.Create(new(900000),10,10,[new CompositeObject(new(900001),new(0,0,10,10),new(900000)).ToXml()]).ToXml());}));Refuse(()=>invalidUnused.ValidateAllComposites());Refuse(()=>OfdMerger.Build([new(invalidUnused)]));
    }
    static void Editing()
    {
        using var source=Open(PageScoped(Basis()));using var edit=Open(new OfdEditor(source,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merged=Open(OfdMerger.Build([new(source),new(edit)]));Yes(merged.GetPageCount()==5);merged.ValidateAllComposites();
        var all=merged.GetDefinitionParts().SelectMany(path=>merged.ReadXmlPart(path).Descendants().Attributes("ID").Select(a=>a.Value)).ToArray();Yes(all.Distinct().Count()==all.Length);
        for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(source,page,200,160).SequenceEqual(PageRasterizer.Render(merged,page,200,160)));
        _=PdfExporter.Build(merged);_=SvgPageExporter.Build(merged,5);Yes(source.GetDocument().Pages.Count==2&&source.GetPageResources(1).Resources.Count>0);
    }
    static void Fixture()
    {
        var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);var control=Basis();var source=PageScoped(control);source.Write(Path.Combine(folder,"page-vectors.ofd"),overwrite:true);control.Write(Path.Combine(folder,"page-vectors-control.ofd"),overwrite:true);
        using var r=Open(source);File.WriteAllBytes(Path.Combine(folder,"page-vectors.pdf"),PdfExporter.Build(r));File.WriteAllBytes(Path.Combine(folder,"page-vectors.svg"),SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,"page-vectors.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,1,200,160)));
    }
}
