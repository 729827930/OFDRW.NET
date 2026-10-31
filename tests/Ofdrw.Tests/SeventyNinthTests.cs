using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class SeventyNinthTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("VPreferences pinned Java getters defaults trim case and raw booleans",Defaults),
        ("VPreferences strict bounded zoom snapshot and ambiguity refusal",Zoom),
        ("VPreferences malformed duplicate namespace Unicode and XML budget refusal",Malformed),
        ("VPreferences fixed writer reader and declaration editor preserve other payloads",Editor),
        ("VPreferences PDF actual catalog modes layouts UI and first page zoom hints",PDF),
        ("VPreferences unsupported PDF semantics refuse atomically without changing native size",Refusal),
        ("VPreferences page copy rotation and merge preserve or refuse conflicts explicitly",Transforms),
        ("VPreferences editors respect existing restrictive permissions and source budgets",Limits)
    ];
    static XElement E(string name,params object[]v)=>OfdXml.Element(name,v);
    static OfdViewPreferences V(params object[]v)=>OfdViewPreferences.Parse(E("VPreferences",v));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
    static OfdReader Open(OfdPackageBuilder b){var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,leaveOpen:false);}
    static OfdReader Source(OfdViewPreferences? v=null,OfdPermissions? p=null,string? title="中文 OFD")
    {var f=new FixedDocumentBuilder(new("view79",Title:title),new(5,7,30,40)){ViewPreferences=v,Permissions=p};f.AddPage();return Open(f.BuildPackage());}
    static string XML(OfdViewPreferences v)=>OfdXml.CompactText(v.ToXml());
    static void Defaults()
    {
        var v=V();Eq(OfdPageLayout.OneColumn,v.PageLayout);Eq(OfdPageMode.None,v.PageMode);Eq(OfdTabDisplay.FileName,v.TabDisplay);Eq(false,v.HideToolbar);Eq<double?>(null,v.Zoom);Eq<OfdZoomMode?>(null,v.ZoomMode);
        foreach(var value in new[]{"OnePage"," onepage ","ONEPAGE"})Eq(OfdPageLayout.OnePage,V(E("PageLayout",value)).PageLayout);
        Eq(OfdPageLayout.OneColumn,V(E("PageLayout"," \t")).PageLayout);Eq(OfdPageMode.UseAttatchs,V(E("PageMode"," useattatchs ")).PageMode);
        Eq(OfdTabDisplay.DocTitle,V(E("TabDisplay","doctitle")).TabDisplay);Eq(OfdTabDisplay.FileName,V(E("TabDisplay","FıleName")).TabDisplay);Eq(OfdTabDisplay.DocTitle,V(E("TabDisplay","DocTİtle")).TabDisplay);Eq(OfdPageMode.UseOutlines,V(E("PageMode","UſeOutlines")).PageMode);Eq(OfdPageMode.UseBookmarks,V(E("PageMode","UseBooKmarKs")).PageMode);Refuse(()=>V(E("TabDisplay"," DocTitle ")));Refuse(()=>V(E("PageMode","UseAttachments")));Refuse(()=>V(E("PageLayout","1")));
        foreach(var value in new[]{"TRUE","true"})Eq(true,V(E("HideToolbar",value)).HideToolbar);foreach(var value in new[]{" true ","1","","\u00a0"})Eq(false,V(E("HideToolbar",value)).HideToolbar);
    }
    static void Zoom()
    {
        Eq(3.5,V(E("Zoom"," 3.5 ")).Zoom!.Value);Eq(.01,V(E("Zoom","1e-2")).Zoom!.Value);Eq(OfdZoomMode.FitWidth,V(E("ZoomMode","FitWidth")).ZoomMode!.Value);
        foreach(var value in new[]{"NaN","Infinity","-1","0","0.001","65","3.5f","0x1.0p0"})Refuse(()=>V(E("Zoom",value)));
        foreach(var value in new[]{"fitwidth"," FitWidth ",""})Refuse(()=>V(E("ZoomMode",value)));
        Refuse(()=>V(E("Zoom","2"),E("ZoomMode","Default")));Refuse(()=>new OfdViewPreferences(zoom:2,zoomMode:OfdZoomMode.Default));Refuse(()=>new OfdViewPreferences(pageMode:(OfdPageMode)99));
        var raw=E("VPreferences",new XComment("owned"),E("PageMode"," useoutlines "));var v=OfdViewPreferences.Parse(raw);var expected=XML(v);raw.RemoveNodes();v.ToXml().RemoveNodes();Eq(expected,XML(v));Eq(true,V(E("ZoomMode","Default")).HasSameEffectiveValues(V()));Eq(false,V().HasSameEffectiveValues(null));
    }
    static void Malformed()
    {
        foreach(var e in new[]{new XElement("VPreferences"),E("VPreferences",E("PageMode","None"),E("PageMode","None")),E("VPreferences",new XAttribute("Unknown",1)),E("VPreferences",E("Future")),E("VPreferences",E("HideToolbar",E("Nested"))),E("VPreferences","\u00a0"),E("VPreferences",E("PageMode",new XAttribute("x",1),"None"))})Refuse(()=>OfdViewPreferences.Parse(e));
        Refuse(()=>V(E("PageMode","\ud800")));Refuse(()=>V(E("PageMode",new string('x',8193))));Refuse(()=>V(Enumerable.Range(0,65).Select(_=>(object)new XComment("x")).ToArray()));
        using var r=Source();var d=r.GetDocument().ToXml();d.Root!.Add(E("VPreferences"),E("VPreferences"));Refuse(()=>OfdDocument.Parse(d));
    }
    static void Editor()
    {
        using var r=Source();var v=new OfdViewPreferences(pageLayout:OfdPageLayout.TwoPageR,zoom:3.5);using var a=Open(new OfdViewPreferencesEditor(r).Build(v));Eq(XML(v),XML(a.GetViewPreferences()!));foreach(var part in r.Parts.Where(n=>n!=r.GetDocumentPath()))if(!r.ReadPart(part).SequenceEqual(a.ReadPart(part)))throw new Exception("Payload changed");
        using var b=Open(new OfdViewPreferencesEditor(a).Build(null));Eq<OfdViewPreferences?>(null,b.GetViewPreferences());using var withPermissions=Open(new OfdPermissionsEditor(a).Build(new()));Eq(XML(v),XML(withPermissions.GetViewPreferences()!));
        using var nav=Open(new OfdNavigationEditor(a).Clear().Build());Eq(XML(v),XML(nav.GetViewPreferences()!));using var attach=Open(new OfdAttachmentEditor(a).Build());Eq(XML(v),XML(attach.GetViewPreferences()!));
    }
    static string Text(OfdReader r)=>Encoding.Latin1.GetString(PdfExporter.Build(r));
    static void PDF()
    {
        foreach(var(mode,pdf)in new[]{(OfdPageMode.None,"UseNone"),(OfdPageMode.FullScreen,"FullScreen"),(OfdPageMode.UseOutlines,"UseOutlines"),(OfdPageMode.UseThumbs,"UseThumbs"),(OfdPageMode.UseAttatchs,"UseAttachments")})
        {using var r=Source(new(pageMode:mode));Eq(true,Text(r).Contains("/PageMode /"+pdf));}
        foreach(var(layout,pdf)in new[]{(OfdPageLayout.OnePage,"SinglePage"),(OfdPageLayout.OneColumn,"OneColumn"),(OfdPageLayout.TwoPageL,"TwoPageLeft"),(OfdPageLayout.TwoPageR,"TwoPageRight"),(OfdPageLayout.TwoColumnL,"TwoColumnLeft"),(OfdPageLayout.TwoColumnR,"TwoColumnRight")})
        {using var r=Source(new(pageLayout:layout));Eq(true,Text(r).Contains("/PageLayout /"+pdf));}
        using var hints=Source(new(tabDisplay:OfdTabDisplay.DocTitle,hideToolbar:true,hideMenubar:true,hideWindowUI:true,zoom:3.5));var text=Text(hints);foreach(var n in new[]{"/OfdVPreferences0","/HideToolbar true","/HideMenubar true","/HideWindowUI true","/DisplayDocTitle true"," /XYZ 0 "," 3.5]"})Eq(true,text.Contains(n));Eq(false,text.Contains("/JavaScript"));Eq(false,text.Contains("/Launch"));
        using var missing=Source(new(tabDisplay:OfdTabDisplay.DocTitle),title:null);Eq(true,Text(missing).Contains("/DisplayDocTitle false"));
        foreach(var(mode,pdf)in new[]{(OfdZoomMode.FitWidth,"/FitH"),(OfdZoomMode.FitHeight,"/FitV")}){using var r=Source(new(zoomMode:mode));Eq(true,Text(r).Contains(pdf));}
        using var absent=Source();Eq(false,Text(absent).Contains("/ViewerPreferences"));
    }
    static void Refusal()
    {
        OfdViewPreferences[] values=[new(pageMode:OfdPageMode.UseLayers),new(pageMode:OfdPageMode.UseCustomTags),new(pageMode:OfdPageMode.UseBookmarks),new(zoomMode:OfdZoomMode.FitRect)];using var plain=Source();var baseline=PageRasterizer.Render(plain,1,60,80);
        foreach(var v in values){using var r=Source(v);if(!baseline.SequenceEqual(PageRasterizer.Render(r,1,60,80)))throw new Exception("UI hint changed native pixels");using var s=new MemoryStream();s.WriteByte(42);Refuse(()=>PdfExporter.Write(r,s));Eq(1L,s.Length);}
    }
    static void Transforms()
    {
        var v=V(E("PageMode"," useoutlines "),E("Zoom","2"));using var a=Source(v);using var b=Source(new(pageMode:OfdPageMode.UseOutlines,zoom:2));using var absent=Source();
        using var e=Open(new OfdEditor(a,modificationDate:new(2026,10,31)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(XML(v),XML(e.GetViewPreferences()!));Eq(2,e.GetPageCount());
        using var merged=Open(OfdMerger.Build([new(a),new(b)]));Eq(XML(v),XML(merged.GetViewPreferences()!));Refuse(()=>OfdMerger.Build([new(a),new(absent)]));Refuse(()=>new OfdEditor(a).InsertPages(2,absent).Build());
    }
    static void Limits()
    {
        using var r=Source(p:new(export:false));Refuse(()=>new OfdViewPreferencesEditor(r));using var a=Source();Refuse(()=>new OfdViewPreferencesEditor(a,new(MaxParts:1)));Refuse(()=>new OfdViewPreferencesEditor(a,new(MaxInputBytes:1)));Refuse(()=>new OfdViewPreferencesEditor(a,new(MaxOutputBytes:1)));
        using var single=Source(V(E("HideToolbar",new string('&',7000))));Refuse(()=>PdfExporter.Build(single));
        using var large=Source(V(E("HideToolbar",new string('&',3000))));var package=new OfdPackageBuilder();var root=large.Root.ToXml().Root!;var body=new XElement(root.Elements().Single());root.RemoveNodes();for(var i=0;i<80;i++){var copy=new XElement(body);copy.Element(OfdXml.Namespace+"DocInfo")!.Element(OfdXml.Namespace+"DocID")!.Value="view-budget-"+i;root.Add(copy);}
        foreach(var part in large.Parts)package.AddPart(part,part=="OFD.xml"?OfdXml.Serialize(new XDocument(root)):large.ReadPart(part));using var repeated=Open(package);using var target=new MemoryStream();target.WriteByte(17);
        try{PdfExporter.Write(repeated,target);throw new Exception("Expected aggregate view budget refusal");}catch(InvalidDataException ex)when(ex.Message.Contains("VPreferences metadata")){}Eq(1L,target.Length);
    }
}
