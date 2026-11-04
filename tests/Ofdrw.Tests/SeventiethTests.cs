using System.Globalization;
using System.Text.Json;
using System.Xml;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;

internal static class SeventiethTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("Page text absent and cleared retains old flow ABI JSON and package bytes",Disabled),
        ("Measured CJK margin text repeats without moving or repaginating body",Repeated),
        ("Current page tokens cross9 10 99 100 with invariant digits and literal braces",Numbers),
        ("Header footer configuration validation is atomic and rejects unsupported formats",Atomic),
        ("Page text refuses horizontal vertical glyph script and margin overflow",Overflow),
        ("Repeated page text shares scalar glyph line object decoration and work budgets",Budgets),
        ("Page text build and returned traces are deterministic and isolated",Isolation)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    static FlowDocument Create(FlowLimits? limits=null,FlowPage? page=null,string text="A")
    {var flow=new FlowDocument(page??new(80,50,5,12,5,12),new("owned-page-text70"),limits);flow.AddFont("Owned licensed CJK",Font());flow.AddParagraph(text,new(1,3,After:0));return flow;}
    static byte[] Bytes(FlowResult result){using var m=new MemoryStream();result.Package.Write(m);return m.ToArray();}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or XmlException){return;}throw new Exception("Expected explicit refusal");}
    static void Disabled()
    {
        var clean=Create().Build();var configured=Create().SetHeaderFooter(new("H {page}",1),new("F {page}",1)).SetHeaderFooter().Build();
        Eq(true,Bytes(clean).SequenceEqual(Bytes(configured)));Eq<IReadOnlyList<FlowPageTextLine>?>(null,clean.PageTexts);
        var(package,count,lines)=clean;Eq(1,count);Eq(1,lines.Count);Eq(clean.Package,package);
        var json=JsonSerializer.Serialize(new FlowResult(null!,0,Array.Empty<FlowLine>()));Eq(false,json.Contains("PageTexts",StringComparison.Ordinal));
    }
    static void Repeated()
    {
        var text=string.Join('\n',Enumerable.Repeat("中文表单",36));var control=Create(text:text).Build();var r=Create(text:text).SetHeaderFooter(new("中文表单",1),new("页 {page}",1)).Build();
        Eq(control.PageCount,r.PageCount);Eq(true,control.Lines.SequenceEqual(r.Lines));Eq(r.PageCount*2,r.PageTexts!.Count);
        using var stream=new MemoryStream(Bytes(r));using var reader=OfdReader.Open(stream);
        for(var p=1;p<=r.PageCount;p++)
        {
            var traces=r.PageTexts.Where(x=>x.Page==p).ToArray();Eq("中文表单",traces[0].Text);Eq("页 "+p,traces[1].Text);
            Eq(true,traces[0].Y>=1&&traces[0].Y+traces[0].Height<=11+1e-9);Eq(true,traces[1].Y>=39&&traces[1].Y+traces[1].Height<=49+1e-9);
            foreach(var t in traces){Eq(true,t.X>=5&&t.X+t.Width<=75+1e-9);Eq(true,t.Baseline>=t.Y&&t.Baseline<=t.Y+t.Height);}
            var actual=reader.GetPage(p).TextObjects.SelectMany(x=>x.Codes).Select(x=>x.Text).ToArray();Eq("中文表单",actual[0]);Eq("页 "+p,actual[1]);
        }
    }
    static void Numbers()
    {
        var prior=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=new("fa-IR");var r=Create(page:new(80,30,5,12,5,12),text:string.Join('\n',Enumerable.Repeat("A",100))).SetHeaderFooter(footer:new("{{页}} {page}",1)).Build();
            Eq(100,r.PageCount);Eq(100,r.PageTexts!.Count);foreach(var p in new[]{1,9,10,99,100})Eq("{页} "+p.ToString(CultureInfo.InvariantCulture),r.PageTexts[p-1].Text);
        }
        finally{CultureInfo.CurrentCulture=prior;}
    }
    static void Atomic()
    {
        var f=Create().SetHeaderFooter(footer:new("F {page}",1));var before=Bytes(f.Build());
        // Increment157 supersedes ONLY the historical {pages} refusal; unknown total/format syntax still refuses.
        foreach(var text in new[]{"", " ","{total}","{page:00}","{page","}","x\ny","x\ty",new string('A',257),"\ud800"})Refuse(()=>f.SetHeaderFooter(new(text,1),new("replaced",1)));
        Refuse(()=>f.SetHeaderFooter(new("H",2)));Refuse(()=>f.SetHeaderFooter(new("H",1,Size:double.NaN)));Refuse(()=>f.SetHeaderFooter(new("H",1,Alignment:(FlowAlignment)99)));Refuse(()=>f.SetHeaderFooter(new("H",1,Padding:double.PositiveInfinity)));
        Eq(true,before.SequenceEqual(Bytes(f.Build())));
    }
    static void Overflow()
    {
        Refuse(()=>Create().SetHeaderFooter(new(new string('A',200),1)).Build());Refuse(()=>Create().SetHeaderFooter(new("A",1,Size:40,Padding:0)).Build());
        Refuse(()=>Create().SetHeaderFooter(new("第",1)).Build());Refuse(()=>Create().SetHeaderFooter(new("A\u0301",1)).Build());Refuse(()=>Create().SetHeaderFooter(new("अ",1)).Build());
        Refuse(()=>Create(page:new(80,50,5,0,5,12)).SetHeaderFooter(new("H",1)));Refuse(()=>Create().SetHeaderFooter(new("H",1,Padding:6)));
    }
    static FlowResult Limited(FlowLimits limits,bool bands=true)
    {var f=Create(limits);if(bands)f.SetHeaderFooter(new("H",1),new("F",1));return f.Build();}
    static void Budgets()
    {
        foreach(var limit in new[]{new FlowLimits(MaxScalars:2),new(MaxOutputGlyphs:2),new(MaxLines:2),new(MaxTextObjects:2),new FlowLimits(){MaxDecorations=1}})
        {Limited(limit,false);Refuse(()=>Limited(limit));}
        var lo=0L;var hi=65536L;Limited(new(MaxWork:hi),false);
        while(hi-lo>1){var mid=(lo+hi)/2;try{Limited(new(MaxWork:mid),false);hi=mid;}catch(InvalidDataException){lo=mid;}}
        Limited(new(MaxWork:hi),false);Refuse(()=>Limited(new(MaxWork:hi)));
    }
    static void Isolation()
    {
        var f=Create(text:"中文表单").SetHeaderFooter(new("H {page}",1),new("F {page}",1));var first=f.Build();var bytes=Bytes(first);Eq(true,bytes.SequenceEqual(Bytes(f.Build())));
        Refuse(()=>((IList<FlowPageTextLine>)first.PageTexts!)[0]=new(1,true,"mutated",0,0,1,1,0));
        f.SetHeaderFooter(footer:new("New {page}",1));Eq("H 1",first.PageTexts![0].Text);Eq(true,bytes.SequenceEqual(Bytes(first)));Eq(1,f.Build().PageTexts!.Count);
    }
}
