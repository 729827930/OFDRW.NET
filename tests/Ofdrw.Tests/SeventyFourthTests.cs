using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;

internal static class SeventyFourthTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Manual page breaks retain leading consecutive and filler-only blank pages",Blanks),
        ("Manual trailing page break is lazy but a filled page opens a blank page",Trailing),
        ("Manual page breaks compose with repeated table headers image and page bands",Mixed),
        ("Manual page breaks share block page work and margin-text budgets",Budgets),
        ("Manual page break builds and body traces retain stable source identity",Stable)
    ];
    static FlowDocument Create(FlowLimits? limits=null)
    {var f=new FlowDocument(new(60,50,5,10,5,10),new("owned-page-break74"),limits);f.AddFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));return f;}
    static byte[] Bytes(FlowResult r){using var m=new MemoryStream();r.Package.Write(m);return m.ToArray();}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected refusal");}
    static void P(FlowDocument f,string s="中文表单")=>f.AddParagraph(s,new(1,3,After:0));
    static void Blanks()
    {
        for(var count=1;count<=4;count++)
        {
            var f=Create();for(var n=0;n<count;n++)f.AddPageBreak();var blank=f.Build();Eq(count,blank.PageCount);Eq(0,blank.Lines.Count);
            P(f);var r=f.Build();Eq(count+1,r.PageCount);Eq(count+1,r.Lines.Single().Page);
            using var stream=new MemoryStream(Bytes(r));using var reader=OfdReader.Open(stream);
            for(var n=1;n<=count;n++)Eq(0,reader.GetPage(n).Objects.Count);
        }
    }
    static void Trailing()
    {
        var f=Create();P(f);var before=f.Build();f.AddPageBreak();Eq(1,f.Build().PageCount);Eq(true,Bytes(before).SequenceEqual(Bytes(f.Build())));
        // A square picture exactly exhausts a10mm body; the analyzer creates the
        // next page before it examines the following filler, even if it is last.
        var full=new FlowDocument(new(12,12,1,1,1,1),new("owned-full74"));
        full.AddImage(Ofdrw.Writer.PngEncoder.EncodeRgb(1,1,[20,40,60]),10,0);
        Eq(1,full.Build().PageCount);full.AddPageBreak();Eq(2,full.Build().PageCount);
    }
    static void Mixed()
    {
        var f=Create().SetHeaderFooter(new("H {page}",1,3),new("页 {page}",1,3));P(f);f.AddPageBreak();
        var rows=Enumerable.Range(0,14).Select(i=>(IReadOnlyList<string>)new[]{i==0?"ID":i.ToString(),"中文"}).ToArray();
        f.AddTable(rows,[1,2],new(1,3),padding:1,repeatHeader:true);f.AddPageBreak();P(f,"END");var r=f.Build();
        Eq(1,r.Lines.First().Page);Eq(r.PageCount,r.Lines.Last().Page);Eq("END",r.Lines.Last().Text);
        Eq(r.PageCount*2,r.PageTexts!.Count);Eq(true,r.Lines.Where(x=>x.Block==2).Select(x=>x.Page).Distinct().All(page=>r.Lines.Any(x=>x.Block==2&&x.Page==page&&x.Header)));
        Eq("页 "+r.PageCount,r.PageTexts.Last().Text);
    }
    static void Budgets()
    {
        var f=Create(new(MaxBlocks:1)).AddPageBreak();Refuse(()=>f.AddPageBreak());Eq(1,f.Build().PageCount);
        Refuse(()=>Create(new(MaxPages:1)).AddPageBreak().AddPageBreak().Build());
        Refuse(()=>Create(new(MaxWork:1)).AddPageBreak().AddPageBreak().Build());
        Refuse(()=>Create(new(MaxTextObjects:1)).SetHeaderFooter(new("H",1,3)).AddPageBreak().AddPageBreak().Build());
        Eq(2,Create(new(MaxPages:2)).AddPageBreak().AddPageBreak().Build().PageCount);
    }
    static void Stable()
    {
        var f=Create();P(f,"A");f.AddPageBreak();P(f,"B");var a=f.Build();Eq(true,Bytes(a).SequenceEqual(Bytes(f.Build())));
        Eq(2,a.Lines[1].Block);Eq(0,a.Lines[1].SourceStart);Eq(1,a.Lines[1].SourceLength);Eq(2,a.Lines[1].Page);
        var(package,pages,lines)=a;Eq(2,pages);Eq(a.Package,package);Eq(a.Lines,lines);
    }
}
