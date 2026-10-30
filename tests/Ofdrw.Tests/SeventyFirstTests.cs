using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Layout;

internal static class SeventyFirstTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("Integrity defaults preserve rich-span ABI JSON and package bytes",Defaults),
        ("Integrity moves complete Latin and CJK fragments without source loss",Whole),
        ("Integrity preserves explicit hard breaks CRLF and separate span identity",Breaks),
        ("Integrity rejects overwide fragments indent conflicts and missing glyphs",Refusals),
        ("Integrity applies to rich and ordered-content table cells",Cells),
        ("Integrity retains font color spacing underline and immutable snapshots",Styles),
        ("Integrity respects scalar line span object and work budgets",Budgets)
    ];
    static FlowDocument Create(double width=10,FlowLimits? limits=null)
    {var f=new FlowDocument(new(width+4,100,2,2,2,2),new("owned-integrity71"),limits);f.AddFont("Owned licensed CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));return f;}
    static FlowResult Build(FlowSpan[] spans,double width=10,ParagraphStyle? style=null,FlowLimits? limits=null)
    =>Create(width,limits).AddRichParagraph(spans,style??new(1,3,After:0)).Build();
    static byte[] Bytes(FlowResult r){using var m=new MemoryStream();r.Package.Write(m);return m.ToArray();}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected explicit refusal");}
    static string Source(FlowResult r)=>string.Concat(r.Lines.Select(v=>v.Text+(v.HardBreak?"\n":"")));
    static void Defaults()
    {
        var a=new FlowSpan("AA 12345");var(text,font,size,color,spacing)=a;Eq("AA 12345",text);Eq(false,a.Integrity);
        Eq(false,JsonSerializer.Serialize(a).Contains("Integrity"));Eq(true,JsonSerializer.Serialize(a with{Integrity=true}).Contains("Integrity"));
        Eq(true,Bytes(Build([a])).SequenceEqual(Bytes(Build([a with{Integrity=false}]))));
    }
    static void Whole()
    {
        foreach(var fragment in new[]{"12345","中文表"})
        {
            var a=Build([new("AAA"),new(fragment){Integrity=true},new(" A")]);var b=Build([new("AAA"),new(fragment),new(" A")]);
            Eq(true,a.Lines.Any(v=>v.Text.Contains(fragment,StringComparison.Ordinal)));Eq(false,b.Lines.Any(v=>v.Text.Contains(fragment,StringComparison.Ordinal)));
            Eq("AAA"+fragment+" A",Source(a));Eq(true,a.Lines.All(v=>v.Width<=10+1e-9));
            var at=0;foreach(var l in a.Lines){Eq(at,l.SourceStart);Eq(l.Text.Length,l.SourceLength);at+=l.SourceLength;}
        }
    }
    static void Breaks()
    {
        var a=Build([new("中文\r"){Integrity=true},new("\n表单\n\n"){Integrity=true}]);Eq("中文\n表单\n\n",Source(a));Eq(4,a.Lines.Count);
        var b=Build([new("123"){Integrity=true},new(""),new("456"){Integrity=true}],width:8);Eq("123456",Source(b));Eq(2,b.Lines.Count);Eq("123",b.Lines[0].Text);Eq("456",b.Lines[1].Text);
        var c=Build([new(""){Integrity=true},new("A")]);Eq("A",Source(c));Eq(1,c.Lines.Count);
    }
    static void Refusals()
    {
        Refuse(()=>Build([new("123456789"){Integrity=true}]));Refuse(()=>Build([new("中文表"){Integrity=true}],style:new(1,3,FirstLineIndent:2)));
        Refuse(()=>Build([new("第"){Integrity=true}]));Refuse(()=>Build([new("A\u0301"){Integrity=true}]));Refuse(()=>Build([new("\ud800"){Integrity=true}]));
        // Hard fragments are validated individually, not the full newline-separated span.
        Eq("12345\n12345",Source(Build([new("12345\n12345"){Integrity=true}])));
    }
    static void Cells()
    {
        FlowSpan[] spans=[new("AA "),new("中文表"){Integrity=true}];
        foreach(var content in new[]{false,true})
        {
            var cell=content?new FlowTableCell(""){Content=[new FlowCellBlock(Spans:spans)]}:new FlowTableCell(""){Spans=spans};
            var f=Create();f.AddStyledTable([new[]{cell}],[1],new(1,3),padding:0,repeatHeader:false);var r=f.Build();
            Eq("AA 中文表",Source(r));Eq(true,r.Lines.Any(l=>l.Text=="中文表"));Eq(true,r.Lines.All(l=>(l.ContentIndex==0)==content));
        }
    }
    static void Styles()
    {
        FlowSpan[] spans=[new("AA "),new("1234",Color:new Rgba(10,20,30),LetterSpacing:.1){Integrity=true,Underline=new(Offset:.5)}];
        var f=Create().AddRichParagraph(spans,new(1,3,After:0));var a=f.Build();spans[1]=new("第");Eq("AA 1234",Source(a));Eq(true,a.Lines.Any(l=>l.Text=="1234"));
        Eq(true,Bytes(a).SequenceEqual(Bytes(f.Build())));
    }
    static void Budgets()
    {
        FlowSpan[] spans=[new("AA "),new("12345"){Integrity=true}];Build(spans);
        foreach(var limits in new[]{new FlowLimits(MaxScalars:7),new(MaxLines:1),new(MaxSpans:1),new(MaxTextObjects:1),new(MaxWork:1)})Refuse(()=>Build(spans,limits:limits));
        Refuse(()=>Build([new(new string('1',10000)){Integrity=true}],limits:new(MaxWork:100)));
    }
}
