using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Imaging;

internal static class AnnotationFitTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Page fit scales rectangle image text path and grouped highlight appearances with body geometry",Scale),
        ("Annotation fit preserves source metadata raw colors resources and text baseline advances",Metadata),
        ("Annotation fit retains crop viewports hidden state and duplicate merge identities",Lifecycle),
        ("Annotation fit rejects lossy path scaling and unsupported geometry without spending operations",Refusals),
        ("Annotation fit keeps nozoom norotate flags and output budgets as explicit refusals",Safety),
        ("Chinese annotated page fit and independent body controls are emitted",Fixtures)];
    static readonly DateOnly Date=new(2026,11,5);static readonly Box Original=new(10,20,100,80);
    static void Yes(bool x){if(!x)throw new Exception("Annotation fit assertion failed");}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected annotation fit refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static OfdPackageBuilder Copy(OfdReader r){var b=new OfdPackageBuilder();foreach(var p in r.Parts)b.AddPart(p,r.ReadPart(p));return b;}
    static OfdPackageBuilder Mutate(OfdReader r,Action<string,XDocument> edit){var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);edit(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return b;}
    static OfdPackageBuilder Source()
    {
        var d=new FixedDocumentBuilder(new("annotation-fit228",Title:"中文表单注释",CreationDate:Date),Original);var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        d.AddPage().AddText("中文表单",new(15,22,80,12),font,4,y:8);d.AddPage().AddText("中文测试",new(15,22,80,12),font,4,y:8);
        using var raw=Open(d.BuildPackage());var e=new OfdAnnotationEditor(raw,Date);
        for(var page=1;page<=2;page++){
            e.AddRectangle(page,new(new(15,38,20,12),new(100,180,20,128),"owned",Date,"rectangle",ReadOnly:false));
            e.AddImage(page,new(new(40,38,24,16),173,"owned",Date,"image",ReadOnly:false,Rotation:90),PngEncoder.EncodeRgb(2,2,[255,0,0,0,180,0,0,0,255,200,180,0]));
            e.AddText(page,new(new(70,35,30,40),font,"中文测试",4,1,7,new(20,50,100,190),"owned",Date,"text",ReadOnly:false,Rotation:90));
            e.AddRectangle(page,new(new(15,62,40,24),new(10,20,30),"owned",Date,"path",ReadOnly:false));
            e.AddRectangle(page,new(new(60,78,36,16),new(10,20,30),"owned",Date,"highlight",ReadOnly:false));
        }
        using var notes=Open(e.Build());using var shaped=Open(Mutate(notes,(_,x)=>{if(x.Root!.Name!=OfdXml.Namespace+"PageAnnot")return;foreach(var a in x.Root.Elements()){
            var name=a.Element(OfdXml.Namespace+"Remark")?.Value;if(name is not("path"or"highlight"))continue;var p=a.RequireElement("Appearance").RequireElement("PathObject");p.SetAttributeValue("Stroke",name=="path");p.SetAttributeValue("Fill",true);p.SetAttributeValue("LineWidth",1);p.SetAttributeValue("Join","Round");p.SetAttributeValue("Alpha",173);p.RequireElement("FillColor").SetAttributeValue("Alpha",128);
            if(name=="path"){p.Add(new XElement(OfdXml.Namespace+"StrokeColor",new XAttribute("Value","60 80 100")));p.RequireElement("AbbreviatedData").Value="M 3 3 L 36 3 Q 38 10 30 18 B 20 20 10 20 3 16 C";}else{a.SetAttributeValue("Type","Highlight");p.RequireElement("AbbreviatedData").Value="M 2 2 L 32 2 L 30 14 L 4 14 C";}
        }}));var groups=new OfdAnnotationEditor(shaped,Date);foreach(var page in new[]{1,2}){var h=shaped.GetPageAnnotationAppearances(page).Single(n=>n.Metadata.Remark=="highlight");groups.WrapInPageBlocks(page,h.Id,2);}return groups.Build();
    }
    static OfdPackageBuilder BodyControl(OfdReader r)
    {
        var next=r.GetDocument().MaxUnitId;var pages=Enumerable.Range(1,r.GetPageCount()).ToDictionary(n=>r.GetPagePath(n),n=>n);return Mutate(r,(p,x)=>{
            if(p==r.GetDocumentPath()){x.Root!.Element(OfdXml.Namespace+"Annotations")?.Remove();x.Root.RequireElement("CommonData").RequireElement("MaxUnitID").Value=(next+100).ToString();}
            if(pages.TryGetValue(p,out var number))foreach(var note in r.GetPageAnnotationAppearances(number)){if(!note.Metadata.Visible)continue;var g=note.DrawingObject.ToXml();g.SetAttributeValue("ID",++next);x.Root!.RequireElement("Content").Add(OfdXml.Element("Layer",new XAttribute("ID",++next),new XAttribute("Type","Body"),g));}
        });
    }
    static void Scale()
    {
        using var r=Open(Source());using var b=Open(BodyControl(r));foreach(var s in new[]{.5,2d})foreach(var turn in new[]{0,90,180,270}){
            var e=new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,100*s,80*s));var c=new OfdEditor(b,modificationDate:Date).FitPage(1,new(0,0,100*s,80*s));if(turn!=0){e.RotatePage(1,turn);c.RotatePage(1,turn);}using var fit=Open(e.Build());using var control=Open(c.Build());var w=turn%180==0?400:320;var h=turn%180==0?320:400;Yes(PageRasterizer.Render(fit,1,w,h).SequenceEqual(PageRasterizer.Render(control,1,w,h)));Eq(5,fit.GetPageAnnotationAppearances(1).Count);_=PdfExporter.Build(fit,flattenAnnotations:true);_=SvgPageExporter.Build(fit,1,new(FlattenAnnotations:true));
        }
    }
    static void Metadata()
    {
        using var r=Open(Source());var old=r.Parts.ToDictionary(p=>p,p=>r.ReadPart(p));using var fit=Open(new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,200,160)).Build());var before=r.GetPageAnnotationAppearances(1);var after=fit.GetPageAnnotationAppearances(1);Yes(after.All(n=>n.Viewport==null));for(var i=0;i<before.Count;i++){Eq(before[i].Metadata,after[i].Metadata);Eq(before[i].AnnotationType,after[i].AnnotationType);Eq(before[i].Boundary.Width*2,after[i].Boundary.Width);Eq(before[i].Boundary.Height*2,after[i].Boundary.Height);}
        var text=(TextAnnotation)after.Single(n=>n.Metadata.Remark=="text");var original=(TextAnnotation)before.Single(n=>n.Metadata.Remark=="text");Eq(original.Text.Size*2,text.Text.Size);Eq(original.Text.X*2,text.Text.X);Eq(original.Text.Y*2,text.Text.Y);Yes(text.Advances.SequenceEqual(original.Advances.Select(v=>2*v)));Eq(2,((GroupedAnnotation)after.Last()).Structure.Blocks);Eq("2",after.Single(n=>n.Metadata.Remark=="path").DrawingObject.ToXml().RequireAttribute("LineWidth"));
        foreach(var p in old)Yes(p.Value.SequenceEqual(r.ReadPart(p.Key)));foreach(var bytes in old.Where(p=>!p.Key.EndsWith(".xml")).Select(p=>p.Value))Yes(fit.Parts.Any(p=>fit.ReadPart(p).SequenceEqual(bytes)));
    }
    static void Lifecycle()
    {
        using var r=Open(Source());using var body=Open(BodyControl(r));using var fit=Open(new OfdEditor(r,modificationDate:Date).CropPage(1,new(20,30,70,60)).FitPage(1,new(0,0,140,120)).DuplicatePage(1,3).Build());using var control=Open(new OfdEditor(body,modificationDate:Date).CropPage(1,new(20,30,70,60)).FitPage(1,new(0,0,140,120)).DuplicatePage(1,3).Build());Yes(fit.GetPageAnnotationAppearances(1).Any(n=>n.Viewport!=null));Yes(PageRasterizer.Render(fit,1,280,240).SequenceEqual(PageRasterizer.Render(control,1,280,240)));using var merged=Open(OfdMerger.Build([new(fit),new(r,Pages:[2])]));Eq(4,merged.GetPageCount());Eq(20,merged.GetAnnotationAppearances().Sum(a=>a.Annotations.Count));_=PdfExporter.Build(merged,flattenAnnotations:true);
        using var hidden=Open(Mutate(r,(_,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")x.Root.Elements().First().SetAttributeValue("Visible",false);}));using var h=Open(new OfdEditor(hidden,modificationDate:Date).FitPage(1,new(0,0,200,160)).Build());Eq(false,h.GetPageAnnotationAppearances(1).First().Metadata.Visible);
    }
    static void Refusals()
    {
        using var r=Open(Source());var editor=new OfdEditor(r,modificationDate:Date,limits:new(MaxOperations:1));Refuse(()=>editor.FitPage(1,new(0,0,130,104)));editor.RotatePage(1,90);_=editor.Build();
        var note=r.GetPageAnnotationAppearances(1).Single(n=>n.Metadata.Remark=="text");foreach(var m in new[]{new AffineMatrix(2,0,0,3,0,0),new(1,.1,0,1,0,0),new(0,0,0,0,0,0),new(1001,0,0,1001,0,0)})Refuse(()=>note.ReframePage(note.Id,note.GraphicId,note.Boundary,null,true,m));
        var limited=new OfdEditor(r,modificationDate:Date,limits:new(MaxOperationWork:1));Refuse(()=>limited.FitPage(1,new(0,0,200,160)));limited.ClearNavigation();_=limited.Build();
    }
    static void Safety()
    {
        using var r=Open(Source());foreach(var flag in new[]{"NoZoom","NoRotate"}){using var bad=Open(Mutate(r,(_,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")x.Root.Elements().First().SetAttributeValue(flag,true);}));Refuse(()=>new OfdEditor(bad,modificationDate:Date).FitPage(1,new(0,0,200,160)));}
        using var fit=Open(new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,200,160)).Build());using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(fit,1,output,new(FlattenAnnotations:true,MaxOutputBytes:1)));Eq(1L,output.Position);Yes(output.ToArray().SequenceEqual(new byte[]{7,8}));
    }
    static void Fixtures()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"annotation-fit");Directory.CreateDirectory(dir);using var r=Open(Source());Copy(r).Write(Path.Combine(dir,"source.ofd"),overwrite:true);BodyControl(r).Write(Path.Combine(dir,"control.ofd"),overwrite:true);new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,200,160)).FitPage(2,new(0,0,200,160)).RotatePage(2,90).Build().Write(Path.Combine(dir,"fitted.ofd"),overwrite:true);
    }
}
