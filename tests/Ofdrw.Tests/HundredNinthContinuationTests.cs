using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class HundredNinthContinuationTests
{
    internal static readonly(string,Action)[] Cases=
    [
        ("scene text export keeps default ABI and template/composite occurrence order",Order),
        ("scene text export exact repeated code/UTF8 budgets and filter conflicts are atomic",Budgets),
        ("scene text export refuses broken resources annotations and restricted permission",Invalid)
    ];
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}");}
    static void Reject(Action action){try{action();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected explicit source text refusal");}
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("text109c",Title:"源文字"),new(0,0,100,80));var f=d.AddFont("Declared source font");var t=d.AddTemplate("source",new(0,0,100,80));t.AddText("模板",new(5,5,30,10),f,4,x:0,y:5);
        var c=d.AddComposite(30,10,b=>b.AddText("组件",new(0,0,30,10),f,4,x:0,y:5));var p=d.AddPage().UseTemplate(t.Id,LayerType.Background).UseTemplate(t.Id,LayerType.Foreground);p.AddText("正文",new(5,20,30,10),f,4,x:0,y:5);p.AddComposite(c,new(5,35,30,10));d.AddPage().UseTemplate(t.Id,LayerType.Foreground).AddText("第二页",new(5,20,30,10),f,4,x:0,y:5);return Open(d.BuildPackage());
    }
    static void Order()
    {
        Eq(true,typeof(TextExportOptions).GetConstructor([typeof(int),typeof(IReadOnlyList<int>),typeof(int),typeof(int)])!=null);var old=new TextExportOptions();old.Deconstruct(out var d,out var p,out var bytes,out var codes);Eq(0,d);Eq(null,p);Eq(false,old.IncludeTemplatesAndComposites);
        using var r=Source();Eq("正文\n第二页\n",Encoding.UTF8.GetString(TextExporter.Build(r)));Eq("模板\n正文\n组件\n模板\n第二页\n模板\n",Encoding.UTF8.GetString(TextExporter.Build(r,new(){IncludeTemplatesAndComposites=true})));
        Eq("第二页\n模板\n模板\n正文\n组件\n模板\n第二页\n模板\n",Encoding.UTF8.GetString(TextExporter.Build(r,new(PageIndexes:[1,0,1]){IncludeTemplatesAndComposites=true})));
    }
    static void Budgets()
    {
        using var r=Source();var expected=Encoding.UTF8.GetBytes("模板\n正文\n组件\n模板\n");var options=new TextExportOptions(PageIndexes:[0],MaxCodes:4,MaxOutputBytes:expected.Length){IncludeTemplatesAndComposites=true};Eq(true,expected.SequenceEqual(TextExporter.Build(r,options)));
        foreach(var o in new[]{options with{MaxCodes=3},options with{MaxOutputBytes=expected.Length-1},options with{PageIndexes=[0,0]}}){using var stream=new MemoryStream();Reject(()=>TextExporter.Write(r,stream,o));Eq(0L,stream.Length);}
        var callbacks=0;using var output=new MemoryStream();Reject(()=>TextExporter.Write(r,output,options with{Filter=(_,c)=>{callbacks++;return c.Text;}}));Eq(0,callbacks);Eq(0L,output.Length);Eq(0L,r.TextExtractionUsage.Queries);
    }
    static OfdReader Mutate(OfdReader r,Action<string,XDocument> change)
    {var b=new OfdPackageBuilder();foreach(var name in r.Parts){if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);change(name,x);b.AddXml(name,x);}else b.AddPart(name,r.ReadPart(name));}return Open(b);}
    static void Invalid()
    {
        using var source=Source();using var bad=Mutate(source,(n,x)=>{foreach(var c in x.Descendants(OfdXml.Namespace+"CompositeObject"))c.SetAttributeValue("ResourceID","999999");});using var output=new MemoryStream();Reject(()=>TextExporter.Write(bad,output,new(){IncludeTemplatesAndComposites=true}));Eq(0L,output.Length);Eq("正文\n第二页\n",Encoding.UTF8.GetString(TextExporter.Build(bad)));
        using var annotations=Mutate(source,(n,x)=>{if(x.Root!.Name==OfdXml.Namespace+"Document")x.Root.Add(OfdXml.Element("Annotations","missing.xml"));});Reject(()=>TextExporter.Write(annotations,output,new(){IncludeTemplatesAndComposites=true}));Eq(0L,output.Length);
        using var restricted=Open(new Ofdrw.Tool.OfdPermissionsEditor(source).Build(new(export:false)));Reject(()=>TextExporter.Write(restricted,output,new(){IncludeTemplatesAndComposites=true}));Eq(0L,output.Length);
    }
}
