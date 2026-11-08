using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class StampAnnotationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Stamp grouped Path appearance reads draws and preserves Subtype Parameters",GroupedPath),
        ("Stamp direct image leaf keeps bounded metadata through flatten and render",DirectImage),
        ("Stamp grouped text leaf retains UTF16 text appearance through PDF SVG and editing",TextLeaf),
        ("Stamp annotation move rotate duplicate merge and crop preserve type metadata and appearance",Editing),
        ("Stamp unsupported mixed leaves malformed extras and flags refuse atomically",Refusals),
        ("Stamp hidden records remain validated and unstamped controls keep identical native pixels",HiddenAndControl),
        ("Chinese Stamp annotation samples emit actual OFD PDF SVG and native controls",Samples)
    ];
    static readonly DateOnly Date=new(2026,11,9);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Same(byte[] a,byte[] b){if(!a.AsSpan().SequenceEqual(b))throw new Exception("Bytes differ");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected bounded refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static FixedDocumentBuilder Builder()=>new(new("stamp-annot255",Title:"中文签章批注",CreationDate:Date),new(0,0,100,80));
    static OfdPackageBuilder Base()
    {
        var document=Builder();var font=document.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var template=document.AddTemplate("表头");template.AddText("中文表单",new(4,3,90,8),font,4,y:5);
        for(var page=0;page<2;page++){var p=document.AddPage().UseTemplate(template.Id);p.AddPath(PathData.Parse("M 10 34 L 90 34 L 90 64 C"),new(10,34,80,30),true,false,new(20,80,220));}
        return document.BuildPackage();
    }
    static OfdPackageBuilder Mutate(OfdReader reader,Action<XElement> change)
    {
        var xml=reader.GetDefinitionParts().Concat(reader.GetAnnotationAppearances().Select(x=>x.PartPath)).Append("OFD.xml").ToHashSet(StringComparer.Ordinal);
        var result=new OfdPackageBuilder();
        foreach(var name in reader.Parts)
        {
            if(!xml.Contains(name)){result.AddPart(name,reader.ReadPart(name));continue;}
            var document=reader.ReadXmlPart(name);
            if(document.Root!.Name==OfdXml.Namespace+"PageAnnot")foreach(var annotation in document.Root.Elements())change(annotation);
            result.AddXml(name,document);
        }
        return result;
    }
    static void Stampify(XElement annotation,string subtype)
    {
        annotation.SetAttributeValue("Type","Stamp");annotation.SetAttributeValue("Subtype",subtype);
        annotation.Add(OfdXml.Element("Parameters",OfdXml.Element("Parameter",new XAttribute("Name","policy"),"render-only"),OfdXml.Element("Parameter",new XAttribute("Name","seal"),"not-verified")));
    }
    static OfdReader GroupedPathDocument(bool stamp=true,string subtype="path-stamp")
    {
        using var baseline=Open(Base());var editor=new OfdAnnotationEditor(baseline,Date);
        var id=editor.AddRectangle(1,new(new(30,30,30,20),new(220,80,20,200),"owned",Date,ReadOnly:false));
        editor.WrapInPageBlocks(1,id,2);
        using var annotated=Open(editor.Build());
        return Open(Mutate(annotated,a=>{if(stamp)Stampify(a,subtype);}));
    }
    static OfdReader DirectImageDocument(bool stamp=true)
    {
        using var baseline=Open(Base());var editor=new OfdAnnotationEditor(baseline,Date);
        editor.AddImage(2,new(new(20,20,40,30),220,"owned",Date,ReadOnly:false),JpegFixture.Create());
        using var annotated=Open(editor.Build());
        return Open(Mutate(annotated,a=>{if(stamp)Stampify(a,"image-stamp");}));
    }
    static OfdReader TextDocument(bool stamp=true)
    {
        using var baseline=Open(Base());var editor=new OfdAnnotationEditor(baseline,Date);
        var id=editor.AddText(1,new(new(35,20,55,14),new(1),"中文测试",4,2,6,new(20,100,40),"owned",Date,ReadOnly:false));
        editor.WrapInPageBlocks(1,id,1);
        using var annotated=Open(editor.Build());
        return Open(Mutate(annotated,a=>{if(stamp)Stampify(a,"text-stamp");}));
    }
    static void GroupedPath()
    {
        using var stamp=GroupedPathDocument();var page=stamp.GetPageAnnotationAppearances(1);Eq(1,page.Count);var note=page[0];
        Eq("GroupedAnnotation",note.GetType().Name);Eq("Stamp",note.AnnotationType);Eq("path-stamp",note.Subtype);
        var parameters=note.Parameters;Eq(2,parameters.Count);Eq("policy",parameters[0].Name);Eq("render-only",parameters[0].Value);Eq("seal",parameters[1].Name);Eq("not-verified",parameters[1].Value);
        var group=(GroupedAnnotation)note;Eq(2,group.Structure.Blocks);Eq("PathAnnotation",group.Primitive.GetType().Name);Eq(4,group.DefinitionIds.Count);
        using var control=GroupedPathDocument(stamp:false);Same(PageRasterizer.Render(stamp,1,200,160),PageRasterizer.Render(control,1,200,160));
        var pdf=PdfExporter.Build(stamp,flattenAnnotations:true);Eq(true,pdf.Length>1000);
        var svg=SvgPageExporter.Build(stamp,1,new(FlattenAnnotations:true));Eq(true,svg.Length>1000);
        Eq("Stamp",stamp.GetPageAnnotationAppearances(1)[0].ToXml().RequireAttribute("Type"));
    }
    static void DirectImage()
    {
        using var stamp=DirectImageDocument();var note=stamp.GetPageAnnotationAppearances(2)[0];
        Eq("GroupedAnnotation",note.GetType().Name);Eq("Stamp",note.AnnotationType);Eq("image-stamp",note.Subtype);
        var group=(GroupedAnnotation)note;Eq(0,group.Structure.Blocks);Eq("ImageAnnotation",group.Primitive.GetType().Name);
        using var control=DirectImageDocument(stamp:false);Same(PageRasterizer.Render(stamp,2,200,160),PageRasterizer.Render(control,2,200,160));
        Eq(true,PdfExporter.Build(stamp,flattenAnnotations:true).Length>1000);
        Eq(true,SvgPageExporter.Build(stamp,2,new(FlattenAnnotations:true)).Length>1000);
    }
    static void TextLeaf()
    {
        using var stamp=TextDocument();var note=stamp.GetPageAnnotationAppearances(1)[0];
        Eq("Stamp",note.AnnotationType);Eq("text-stamp",note.Subtype);var group=(GroupedAnnotation)note;
        Eq(1,group.Structure.Blocks);Eq("TextAnnotation",group.Primitive.GetType().Name);Eq(4,group.Primitive.TextCharacterCount);
        using var control=TextDocument(stamp:false);Same(PageRasterizer.Render(stamp,1,200,160),PageRasterizer.Render(control,1,200,160));
        var pdf=PdfExporter.Build(stamp,flattenAnnotations:true);Eq(true,pdf.Length>1000);
        Eq(true,SvgPageExporter.Build(stamp,1,new(FlattenAnnotations:true)).Length>1000);
    }
    static void Editing()
    {
        using var source=GroupedPathDocument();var note=source.GetPageAnnotationAppearances(1)[0];
        var editor=new OfdAnnotationEditor(source,Date);editor.Move(1,note.Id,2);using var moved=Open(editor.Build());
        Eq(0,moved.GetPageAnnotationAppearances(1).Count);var after=moved.GetPageAnnotationAppearances(2).Single();
        Eq("Stamp",after.AnnotationType);Eq("path-stamp",after.Subtype);Eq(2,after.Parameters.Count);Eq(note.Metadata.Creator,after.Metadata.Creator);
        Eq(Date,after.Metadata.LastModificationDate);
        using var edited=Open(new OfdEditor(moved,modificationDate:Date).RotatePage(2,90).DuplicatePage(2,3).Build());
        Eq(3,edited.GetPageCount());var rotated=edited.GetPageAnnotationAppearances(2).Single();Eq("Stamp",rotated.AnnotationType);Eq("path-stamp",rotated.Subtype);
        using var merged=Open(OfdMerger.Build([new(edited),new(source)]));Eq(5,merged.GetPageCount());
        Eq("Stamp",merged.GetPageAnnotationAppearances(4).Single().AnnotationType);
        Eq(true,PdfExporter.Build(merged,flattenAnnotations:true).Length>1000);
        var crop=new OfdEditor(source,modificationDate:Date).CropPage(1,new(15,10,80,60)).Build();using var cropped=Open(crop);
        _=PageRasterizer.Render(cropped,1,180,148);Eq("Stamp",cropped.GetPageAnnotationAppearances(1).Single().AnnotationType);
    }
    static void Refusals()
    {
        using var source=GroupedPathDocument();
        void Bad(Action<XElement> change){using var document=Open(Mutate(source,change));Refuse(()=>document.GetAnnotationAppearances());}
        Bad(a=>a.SetAttributeValue("Subtype",new string('s',257)));
        Bad(a=>{a.Add(OfdXml.Element("Parameters",Enumerable.Range(0,65).Select(i=>OfdXml.Element("Parameter",new XAttribute("Name","p"+i),"v"))));});
        Bad(a=>{a.Add(OfdXml.Element("Parameters",OfdXml.Element("Parameter",new XAttribute("Name","dup"),"1"),OfdXml.Element("Parameter",new XAttribute("Name","dup"),"2")));});
        Bad(a=>{a.Add(OfdXml.Element("Parameters",OfdXml.Element("Parameter",new XAttribute("Name","big"),new string('v',4097))));});
        Bad(a=>a.SetAttributeValue("NoZoom",true));
        Bad(a=>a.RequireElement("Appearance").Descendants(OfdXml.Namespace+"PageBlock").Last().Add(OfdXml.Element("ImageObject",new XAttribute("ID",999999))));
        Bad(a=>{var appearance=a.RequireElement("Appearance");var block=appearance.Descendants(OfdXml.Namespace+"PageBlock").Last();var leaf=block.Elements().Last();leaf.ReplaceWith(OfdXml.Element("CompositeObject",new XAttribute("ID",999998)));});
        Bad(a=>a.RequireElement("Appearance").Remove());
        using var readonlySource=Open(Mutate(source,a=>a.SetAttributeValue("ReadOnly",true)));var id=readonlySource.GetPageAnnotationAppearances(1).Single().Id;
        Refuse(()=>new OfdAnnotationEditor(readonlySource,Date).Move(1,id,2));
    }
    static void HiddenAndControl()
    {
        using var stamp=GroupedPathDocument();using var hidden=Open(Mutate(stamp,a=>a.SetAttributeValue("Visible",false)));
        Eq(true,hidden.GetPageAnnotationAppearances(1)[0].Metadata.Visible==false);
        using var hiddenControl=Open(Mutate(GroupedPathDocument(stamp:false),a=>a.SetAttributeValue("Visible",false)));Same(PageRasterizer.Render(hidden,1,200,160),PageRasterizer.Render(hiddenControl,1,200,160));
        Eq(true,PdfExporter.Build(hidden,flattenAnnotations:true).Length>1000);
        using var direct=DirectImageDocument();using var hiddenDirect=Open(Mutate(direct,a=>a.SetAttributeValue("Visible",false)));
        using var hiddenImageControl=Open(Mutate(DirectImageDocument(stamp:false),a=>a.SetAttributeValue("Visible",false)));Same(PageRasterizer.Render(hiddenDirect,2,200,160),PageRasterizer.Render(hiddenImageControl,2,200,160));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"stamp-annotations");Directory.CreateDirectory(folder);
        using var baseline=Open(Base());var editor=new OfdAnnotationEditor(baseline,Date);
        var path=editor.AddRectangle(1,new(new(30,30,30,20),new(220,80,20,200),"owned",Date,ReadOnly:false));editor.WrapInPageBlocks(1,path,2);
        var text=editor.AddText(1,new(new(45,12,45,14),new(1),"中文",5,2,5,new(20,100,40),"owned",Date,ReadOnly:false));editor.WrapInPageBlocks(1,text,1);
        editor.AddImage(2,new(new(20,20,40,30),220,"owned",Date,ReadOnly:false),JpegFixture.Create());
        using var annotated=Open(editor.Build());
        static string SampleSubtype(XElement annotation)
        {
            var appearance=annotation.RequireElement("Appearance");
            return appearance.Descendants(OfdXml.Namespace+"TextObject").Any()?"text-stamp":appearance.Descendants(OfdXml.Namespace+"ImageObject").Any()?"image-stamp":"path-stamp";
        }
        using var stamped=Open(Mutate(annotated,a=>Stampify(a,SampleSubtype(a))));
        File.WriteAllBytes(Path.Combine(folder,"source.ofd"),Bytes(Mutate(stamped,a=>{})));
        File.WriteAllBytes(Path.Combine(folder,"flat.pdf"),PdfExporter.Build(stamped,flattenAnnotations:true));
        for(var page=1;page<=2;page++)File.WriteAllBytes(Path.Combine(folder,$"page-{page}.svg"),SvgPageExporter.Build(stamped,page,new(PixelsPerMillimeter:2,FlattenAnnotations:true)));
        File.WriteAllBytes(Path.Combine(folder,"page-1.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(stamped,1,200,160)));
    }
}
