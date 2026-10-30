using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;

internal static class RectangleNavigationCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4)||args.Length==4&&args[3]!="--body-only")throw new ArgumentException("create-fitr-sample <licensed-font> <new.ofd> [--body-only]");
        using var file=File.OpenRead(args[1]);var data=Ofdrw.Font.SfntFont.ReadBoundedBytes(file);var metrics=Ofdrw.Font.SfntFont.Load(data);
        foreach(var rune in "中文 OFD".EnumerateRunes())if(metrics.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks the sample's plain Han/Latin glyphs.");
        var d=new FixedDocumentBuilder(new("owned-rectangle67",Title:"中文 FitR",CreationDate:new(2026,10,30)),new(10,20,100,80));var font=d.AddEmbeddedFont("Caller licensed CJK",data);
        var p1=d.AddPage().AddText("中文 OFD",new(15,25,75,15),font,4,1,8).AddPath(PathData.Parse("M 0 0 L 40 0 L 40 25 L 0 25 C"),new(25,35,40,25),stroke:false,fill:true,fillColor:new(30,90,150));
        d.AddPage(new(0,0,100,80)).AddText("中文 OFD",new(5,5,75,15),font,4,1,8);
        var template=d.AddTemplate("Internal rectangle link");template.AddText("中文",new(65,65,20,10),font,4,1,7);p1.UseTemplate(template.Id);
        static OfdReader Open(OfdPackageBuilder b){var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
        using var body=Open(d.BuildPackage());
        var editor=new OfdAnnotationEditor(body,new(2026,10,30));editor.AddRectangle(1,new(new(75,45,10,8),new(210,80,30,128),"Owned test",new(2026,10,30),"Separate annotation appearance",ReadOnly:false));
        using var annotationBase=Open(editor.Build());using var annotated=Open(new OfdAttachmentEditor(annotationBase).Add(new("fitr-note","中文说明.txt"),Encoding.UTF8.GetBytes("中文 FitR: source / rotate / merge")).Build());OfdPackageBuilder output;
        if(args.Length==4)output=Copy(annotated);
        else
        {
            var pages=annotated.GetDocument().Pages;var rect=new OfdDestination(pages[0].Id,DestinationKind.FitR,25,35){Right=65,Bottom=60};var zero=new OfdDestination(pages[1].Id,DestinationKind.FitR){Right=40,Bottom=30};
            using var nav=Open(new OfdNavigationEditor(annotated).Set(new([new("区域 Rect",rect),new("零点 Zero",zero)],[new("中文目录",children:[new("Named",new(Bookmark:"区域 Rect")),new("Direct",new(zero))])])).Build());
            var path=nav.GetPage(1).Objects.Single(v=>v.Kind=="PathObject").Id!.Value;var text=nav.GetPage(2).Objects.Single().Id!.Value;var templ=nav.GetTemplate(template.Id).Objects.Single().Id!.Value;
            output=new OfdLinkEditor(nav).Set(1,path,new(Bookmark:"零点 Zero")).Set(2,text,new(rect)).SetTemplate(template.Id,templ,new(rect)).Build();
        }
        using(var verify=Open(output)){_=verify.GetNavigation();verify.ValidateAllLinks();_=verify.GetAnnotationAppearances();_=verify.GetAttachments();}output.Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
    private static OfdPackageBuilder Copy(OfdReader r){var b=new OfdPackageBuilder();foreach(var p in r.Parts)b.AddPart(p,r.ReadPart(p));return b;}
}
