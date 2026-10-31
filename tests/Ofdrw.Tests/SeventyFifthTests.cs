using System.Text.Json;
using Ofdrw.Layout;
using Ofdrw.Reader;

internal static class SeventyFifthTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Placeholder absent preserves span ABI JSON and ordinary package bytes",Defaults),
        ("Placeholder reserves exact width with no phantom source text or objects",Width),
        ("Placeholder is atomic across wrapping hard breaks CRLF and empty lines",Wrap),
        ("Placeholder rich cells and ordered content retain source identity",Cells),
        ("Placeholder registration validation snapshots and failed adds are atomic",Reject),
        ("Placeholder-only runs share spans lines work pages without consuming glyphs",Budgets)
    ];
    static FlowDocument Create(FlowLimits? limits=null,double width=40)
    {var f=new FlowDocument(new(width+4,80,2,2,2,2),new("owned-placeholder75"),limits);f.AddFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));return f;}
    static FlowSpan Gap(double w=10)=>new(""){PlaceholderWidth=w};
    static ParagraphStyle Style=>new(1,3,After:0);
    static byte[] Bytes(FlowResult r){using var m=new MemoryStream();r.Package.Write(m);return m.ToArray();}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected refusal");}
    static string Source(FlowResult r)=>string.Concat(r.Lines.Select(x=>x.Text+(x.HardBreak?"\n":"")));
    static void Defaults()
    {
        var s=new FlowSpan("AB");var(text,font,size,color,space)=s;Eq("AB",text);Eq<double?>(null,s.PlaceholderWidth);Eq(false,JsonSerializer.Serialize(s).Contains("PlaceholderWidth"));
        Eq(true,Bytes(Create().AddRichParagraph([s],Style).Build()).SequenceEqual(Bytes(Create().AddRichParagraph([s with{PlaceholderWidth=null}],Style).Build())));
    }
    static void Width()
    {
        var a=Create().AddRichParagraph([new("A"),Gap(10),new("B")],Style).Build();var b=Create().AddRichParagraph([new("A"),Gap(3),new("B")],Style).Build();Eq("AB",Source(a));Eq(7d,a.Lines[0].Width-b.Lines[0].Width);
        using var mem=new MemoryStream(Bytes(a));using var r=OfdReader.Open(mem);Eq(2,r.GetPage(1).TextObjects.Count);Eq("AB",string.Concat(r.GetPageText(1)));
        var only=Create().AddRichParagraph([Gap(10),Gap(5)],Style).Build();Eq("",Source(only));Eq(15d,only.Lines.Single().Width);using var m=new MemoryStream(Bytes(only));using var rr=OfdReader.Open(m);Eq(0,rr.GetPage(1).Objects.Count);
    }
    static void Wrap()
    {
        var f=Create(width:10).AddRichParagraph([Gap(10),new("A")],Style).Build();Eq(2,f.Lines.Count);Eq("",f.Lines[0].Text);Eq("A",f.Lines[1].Text);Eq(0,f.Lines[1].SourceStart);
        var b=Create().AddRichParagraph([new("A\r"),Gap(8),new("\nB")],Style).Build();Eq("A\nB",Source(b));Eq(2,b.Lines.Count);Eq(2,b.Lines[1].SourceStart);Eq(1,b.Lines[1].SourceLength);
        Refuse(()=>Create(width:5).AddRichParagraph([Gap(6)],Style).Build());
        var trailing=Create().AddRichParagraph([new("A\n"),Gap(8)],Style).Build();Eq(2,trailing.Lines.Count);Eq(0,trailing.Lines[1].SourceLength);Eq("A\n",Source(trailing));
    }
    static void Cells()
    {
        foreach(var block in new[]{false,true})
        {
            FlowSpan[] spans=[new("A"),Gap(8),new("中文")];var cell=block?new FlowTableCell(""){Content=[new(Spans:spans)]}:new FlowTableCell(""){Spans=spans};var r=Create().AddStyledTable([new[]{cell}],[1],new(1,3),padding:0,repeatHeader:false).Build();Eq("A中文",Source(r));Eq(block?0:(int?)null,r.Lines.Single().ContentIndex);Eq(0,r.Lines[0].SourceStart);Eq(3,r.Lines[0].SourceLength);
        }
    }
    static void Reject()
    {
        var f=Create();foreach(var s in new[]{Gap(0),Gap(1e-300),Gap(-1),Gap(double.NaN),Gap(double.PositiveInfinity),Gap(5001),Gap()with{Text="A"},Gap()with{Underline=new()},Gap()with{LetterSpacing=1}})Refuse(()=>f.AddRichParagraph([s],Style));
        FlowSpan[] spans=[new("A"),Gap(8),new("B")];f.AddRichParagraph(spans,Style);spans[1]=new("INVALID");Eq("AB",Source(f.Build()));Eq(true,Bytes(f.Build()).SequenceEqual(Bytes(f.Build())));
        // Existing explicit indent remains additive to explicit placeholder width.
        Refuse(()=>Create(width:10).AddRichParagraph([Gap(8)],Style with{FirstLineIndent=3}).Build());
    }
    static void Budgets()
    {
        Eq(1,Create(new(MaxScalars:1,MaxOutputGlyphs:1,MaxTextObjects:1)).AddRichParagraph([Gap(10),Gap(10)],Style).Build().Lines.Count);
        Refuse(()=>Create(new(MaxSpans:1)).AddRichParagraph([Gap(),Gap()],Style));
        Refuse(()=>Create(new(MaxLines:1),width:10).AddRichParagraph([Gap(),Gap()],Style).Build());
        Refuse(()=>Create(new(MaxWork:1)).AddRichParagraph([Gap()],Style).Build());
        var source=Create(new(MaxScalars:1,MaxOutputGlyphs:1)).AddRichParagraph([Gap(8),new("A"),Gap(8)],Style).Build();Eq("A",Source(source));
    }
}
