using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Converter;

internal static class ParagraphMarginTests
{
    internal static readonly (string Name,Action Run)[] Cases=[
        ("Box margins reserve external blank space and preserve paint order",Geometry),
        ("Box margins change real wrapping and unsplit pagination",Pagination),
        ("Box margin validation and rejected registration preserve shared budgets",Validation),
        ("Margin geometry follows serialized operands and refuses unrepresentable sums",Precision),
        ("Zero margins preserve five argument ABI JSON and original output",Compatibility),
        ("Box margins retain rich spans placeholders indent alignment and Unicode",Rich),
        ("Chinese margin boxes match an independent shifted body control",Workflow)
    ];
    private static readonly string Font=Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf");
    private static FlowDocument New(FlowPage? page=null,FlowLimits? limits=null)
    {var d=new FlowDocument(page??new(100,96,8,10,8,10),new("margin182",CreationDate:new(2026,11,4)),limits);d.AddFont("Owned OFL layout",File.ReadAllBytes(Font));return d;}
    private static ParagraphStyle Style=>new(1,4,Before:1,After:2,KeepTogether:true);
    private static FlowParagraphBox Frame=>new(Padding:new(2,3,2,3),BorderWidth:.5,Background:new(235,245,255),BorderColor:new(0,70,130)){MarginLeft=12,MarginRight=10};
    private static void Eq<T>(T x,T y){if(!EqualityComparer<T>.Default.Equals(x,y))throw new Exception($"Expected {x}, actual {y}");}
    private static void Refuse(Action run){try{run();}catch(Exception e)when(e is ArgumentException or NotSupportedException or InvalidDataException or InvalidOperationException){return;}throw new Exception("Expected refusal");}
    private static OfdReader Open(FlowResult r){using var s=new MemoryStream();r.Package.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static byte[] Bytes(FlowResult r){using var s=new MemoryStream();r.Package.Write(s);return s.ToArray();}
    private static void Geometry()
    {
        var r=New().AddBoxedParagraph("中文表单",Style,Frame).Build();var b=r.Boxes!.Single();
        Eq(20d,b.Outer.X);Eq(62d,b.Outer.Width);Eq(55d,b.Content.Width);Eq(23.5,b.Content.X);Eq(11d,b.Outer.Y);Eq(20.5,b.Padding.X);Eq(61d,b.Padding.Width);
        using var reader=Open(r);var o=reader.GetPage(1).Objects;Eq("PathObject",o[0].Kind);Eq(b.Padding,o[0].Boundary!.Value);Eq(b.Outer,o[1].Boundary!.Value);Eq("TextObject",o[2].Kind);
        var explicitBox=New().AddBoxedParagraph("中文",Style,Frame with{Width=30}).Build().Boxes!.Single();Eq(37d,explicitBox.Outer.Width);Eq(20d,explicitBox.Outer.X);
    }
    private static void Pagination()
    {
        var text=string.Concat(Enumerable.Repeat("中文表单测试",8));var narrow=New().AddBoxedParagraph(text,Style,Frame).AddBoxedParagraph(text,Style,Frame).AddBoxedParagraph(text,Style,Frame).Build();
        var wide=New().AddBoxedParagraph(text,Style,Frame with{MarginLeft=0,MarginRight=0}).Build();Eq(true,narrow.Boxes![0].Lines>wide.Boxes![0].Lines);Eq(true,narrow.PageCount>1);Eq(text+text+text,string.Concat(narrow.Lines.Select(l=>l.Text)));Eq(3,narrow.Boxes.Count);Eq(11d,narrow.Boxes.Last().Outer.Y);
        var header=New();header.SetHeaderFooter(new("中文",1,3),new("{page}",1,3));var result=header.AddPageBreak().AddBoxedParagraph("中文",Style,Frame).AddPageBreak().Build();Eq(2,result.PageCount);Eq(2,result.Boxes!.Single().Page);Eq(4,result.PageTexts!.Count);
        Refuse(()=>New(new(100,25,8,4,8,4)).AddBoxedParagraph(text,Style,Frame).Build());
    }
    private static void Validation()
    {
        var d=New(limits:new(MaxBlocks:1,MaxScalars:2,MaxSpans:1));
        foreach(var v in new[]{-1d,double.NaN,double.PositiveInfinity,.0001,5001})
        {Refuse(()=>d.AddBoxedParagraph("中文",Style,Frame with{MarginLeft=v}));Refuse(()=>d.AddBoxedRichParagraph([new("中文")],Style,Frame with{MarginRight=v}));}
        Refuse(()=>d.AddBoxedParagraph("中文",Style,Frame with{Width=56}));Refuse(()=>d.AddBoxedRichParagraph([new("中文")],Style,Frame with{MarginLeft=80}));Eq(1,d.AddBoxedRichParagraph([new("中文")],Style,Frame).Build().PageCount);
        Refuse(()=>New(limits:new(){MaxDecorations=1}).AddBoxedParagraph("中文",Style,Frame).Build());Refuse(()=>New(limits:new(MaxWork:1)).AddBoxedParagraph("中文",Style,Frame).Build());Refuse(()=>New().AddBoxedParagraph("\ud800",Style,Frame).Build());
    }
    private static void Precision()
    {
        var b=new FlowParagraphBox(Width:1){MarginLeft=.1,MarginRight=.2};var r=New(new(2,60,.2,8,.5,8)).AddBoxedParagraph("",Style with{Before=0,After=0},b).Build();Eq(.3,r.Boxes!.Single().Outer.X);Eq(1d,r.Boxes!.Single().Outer.Width);
        Refuse(()=>New(new(2,60,.2,8,.5,8)).AddBoxedParagraph("",Style,b with{Width=1.0000000000000002}));
        // These exact decimal operands cannot be stored as one round-trip double X.
        Refuse(()=>New(new(100,60,.10000000000000002,8,8,8)).AddBoxedParagraph("",Style,new(Width:10){MarginLeft=.1}).Build());
        Refuse(()=>New(new(20,60,0,8,1e-28,8)).AddBoxedParagraph("",Style,new(Width:19.999){MarginLeft=.001}));
        Refuse(()=>New(new(20,60,0,8,1e-29,8)).AddBoxedParagraph("",Style,new(Width:10){MarginLeft=.001}));
    }
    private static void Compatibility()
    {
        var legacy=new FlowParagraphBox(30,new(1,2,3,4),.5,new(235,245,255),new(0,70,130));var(w,p,b,c,s)=legacy;Eq(30d,w!.Value);Eq(4d,p!.Left);Eq(.5,b);Eq(new Rgba(235,245,255),c!.Value);Eq(new Rgba(0,70,130),s!.Value);
        var json=JsonSerializer.Serialize(legacy);Eq(false,json.Contains("Margin",StringComparison.Ordinal));Eq(json,JsonSerializer.Serialize(legacy with{MarginLeft=0,MarginRight=0}));
        Eq(true,Bytes(New().AddBoxedParagraph("中文",Style,legacy).Build()).SequenceEqual(Bytes(New().AddBoxedParagraph("中文",Style,legacy with{MarginLeft=0,MarginRight=0}).Build())));
    }
    private static void Rich()
    {
        FlowSpan[] spans=[new("中文",Color:new(180,0,0)){Integrity=true},new(""){PlaceholderWidth=3},new("表单",Size:3){Underline=new(1.2,.2)}];
        foreach(var align in new[]{FlowAlignment.Left,FlowAlignment.Center,FlowAlignment.Right})
        {var d=New().AddBoxedRichParagraph(spans,Style with{Alignment=align,FirstLineIndent=4},Frame);var r=d.Build();Eq("中文表单",string.Concat(r.Lines.Select(l=>l.Text)));Eq(true,r.Lines[0].X>=r.Boxes![0].Content.X+4);using var reader=Open(r);Eq("中文表单",string.Concat(reader.ExtractText()));}
        var frozen=New().AddBoxedRichParagraph(spans,Style,Frame);spans[0]=new("测试");Eq("中文表单",frozen.Build().Lines.Single().Text);
    }
    private static void Workflow()
    {
        var a=New();var c=New(new(100,96,20,10,18,10));var text=string.Concat(Enumerable.Repeat("中文表单测试",8));
        for(var i=0;i<6;i++)
        {var s=Style with{Alignment=(FlowAlignment)(i%3)};FlowSpan[] spans=[new("中文",Color:new(0,60,140)),new(text[2..])];a.AddBoxedRichParagraph(spans,s,Frame);c.AddBoxedRichParagraph(spans,s,Frame with{MarginLeft=0,MarginRight=0});}
        var result=a.Build();var control=c.Build();Eq(3,result.PageCount);Eq(JsonSerializer.Serialize(result.Boxes),JsonSerializer.Serialize(control.Boxes));Eq(JsonSerializer.Serialize(result.Lines),JsonSerializer.Serialize(control.Lines));using var reader=Open(result);_=PdfExporter.Build(reader);
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);result.Package.Write(Path.Combine(dir,"paragraph-margins.ofd"),overwrite:true);control.Package.Write(Path.Combine(dir,"paragraph-margins-control.ofd"),overwrite:true);File.WriteAllText(Path.Combine(dir,"paragraph-margins.json"),JsonSerializer.Serialize(new{result.PageCount,result.Boxes,result.Lines,text},new JsonSerializerOptions{WriteIndented=true}));
    }
}
