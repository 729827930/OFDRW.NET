using System.Globalization;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Writer;

internal static class TotalPageTextTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Total page bands use final count across decimal boundaries without repaginating body",Counts),
        ("Escaped total token and cleared configuration preserve legacy non-template output",Escapes),
        ("Total page bands include leading consecutive blank pages and omit unused trailing page",Breaks),
        ("Total page bands reserve full-page background templates before host drawings",Order),
        ("Final total width overflow refuses instead of clipping or changing body layout",Overflow),
        ("Deferred total bands share original scalar line glyph object decoration and work budgets",Budgets),
        ("Total page band templates enforce their independent1000 slot cap",SlotCap),
        ("Total page configuration build and immutable trace snapshots remain atomic",Snapshots),
        ("Total page templates survive PDF page editing merge and preserve literal numbers",Pipeline)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected total-page refusal");}
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    static FlowDocument Empty(FlowLimits? limits=null,FlowPage? page=null){var d=new FlowDocument(page??new(80,30,5,12,5,12),new("owned-total157"),limits);d.AddFont("Owned CJK",Font());return d;}
    static FlowDocument Lines(int n,FlowLimits? limits=null,FlowPage? page=null)=>Empty(limits,page).AddParagraph(string.Join('\n',Enumerable.Repeat("A",n)),new(1,3,After:0));
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Read(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static string Expanded(OfdReader r,int page)=>string.Concat(r.GetPageTextInRegion(page,r.GetPageBox(page),includeTemplatesAndComposites:true).Select(x=>x.Text));
    static void Counts()
    {
        var old=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=new("fa-IR");var control=Lines(100).Build();var actual=Lines(100).SetHeaderFooter(new("中文表单",1),new("页 {page}/{pages}",1)).Build();Eq(100,actual.PageCount);Eq(true,control.Lines.SequenceEqual(actual.Lines));Eq(200,actual.PageTexts!.Count);
            using var r=Read(actual.Package);Eq(100,r.GetDocument().Templates.Count);
            foreach(var p in new[]{1,9,10,99,100})
            {
                var t=actual.PageTexts.Where(x=>x.Page==p).ToArray();Eq("中文表单",t[0].Text);Eq("页 "+p.ToString(CultureInfo.InvariantCulture)+"/100",t[1].Text);Eq("A",string.Concat(r.GetPageText(p)));Eq("中文表单"+t[1].Text+"A",Expanded(r,p));Eq(LayerType.Background,r.GetPage(p).Templates.Single().Order);
            }
        }
        finally{CultureInfo.CurrentCulture=old;}
    }
    static void Escapes()
    {
        var escaped=Lines(2).SetHeaderFooter(footer:new("{{pages}} {page}",1)).Build();using var r=Read(escaped.Package);Eq(0,r.GetDocument().Templates.Count);Eq("{pages} 1",escaped.PageTexts![0].Text);
        var f=Lines(2);var old=Bytes(f.Build().Package);f.SetHeaderFooter(new("H {pages}",1)).SetHeaderFooter();Eq(true,old.SequenceEqual(Bytes(f.Build().Package)));
        foreach(var text in new[]{"{total}","{pages:00}","{pages", "{PAGES}","{{pages}"})Refuse(()=>f.SetHeaderFooter(new(text,1)));
    }
    static void Breaks()
    {
        var f=Empty().SetHeaderFooter(footer:new("{page}/{pages}",1)).AddPageBreak().AddPageBreak().AddParagraph("A",new(1,3,After:0)).AddPageBreak();var b=f.Build();Eq(3,b.PageCount);Eq(true,b.PageTexts!.Select(t=>t.Text).SequenceEqual(new[]{"1/3","2/3","3/3"}));using var r=Read(b.Package);Eq("1/3",Expanded(r,1));Eq("2/3",Expanded(r,2));Eq("3/3A",Expanded(r,3));
    }
    static void Order()
    {
        var f=Empty(page:new(80,50,5,12,5,12)).SetHeaderFooter(new("H {pages}",1),new("F {page}/{pages}",1)).AddParagraph("A",new(1,3,After:0));
        f.AddPositionedImage(new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[220,30,40])),new(0,0,80,50));var b=f.Build();using var r=Read(b.Package);var scene=r.GetDrawingSequence(1);Eq(true,scene[0].IsTemplate);Eq(false,scene[^1].IsTemplate);Eq("H 1F 1/1A",Expanded(r,1));var pixels=PageRasterizer.Render(r,1,160,100);for(var i=0;i<pixels.Length;i+=3)if(pixels[i]!=220||pixels[i+1]!=30||pixels[i+2]!=40)throw new Exception("Page bands painted above opaque host image");
    }
    static void Overflow()
    {
        var p=new FlowPage(3,30,0,12,0,12);var nine=Lines(9,page:p).SetHeaderFooter(footer:new("{pages}",1)).Build();Eq(9,nine.PageCount);var ten=Lines(10,page:p).SetHeaderFooter(footer:new("{pages}",1));Refuse(()=>ten.Build());ten.SetHeaderFooter(footer:new("1",1));Eq(10,ten.Build().PageCount);
    }
    static void Budgets()
    {
        foreach(var l in new[]{new FlowLimits(MaxScalars:6),new(MaxLines:2),new(MaxOutputGlyphs:6),new(MaxTextObjects:2),new FlowLimits(){MaxDecorations=1}})
        {Lines(1,l).Build();Refuse(()=>Lines(1,l).SetHeaderFooter(new("H {pages}",1),new("F {page}",1)).Build());}
        Refuse(()=>Lines(2,new(MaxPages:1)).SetHeaderFooter(footer:new("{pages}",1)).Build());
        long lo=0,hi=65536;while(hi-lo>1){var mid=(lo+hi)/2;try{Lines(1,new(MaxWork:mid)).Build();hi=mid;}catch(InvalidDataException){lo=mid;}}
        Lines(1,new(MaxWork:hi)).Build();Refuse(()=>Lines(1,new(MaxWork:hi)).SetHeaderFooter(footer:new("{pages}",1)).Build());
    }
    static void SlotCap()
    {
        var f=Empty(new(MaxPages:1001)).SetHeaderFooter(footer:new("{pages}",1));for(var n=0;n<1000;n++)f.AddPageBreak();var b=f.Build();Eq(1000,b.PageCount);Eq(1000,b.PageTexts!.Count);Eq("1000",b.PageTexts[^1].Text);f.AddPageBreak();Refuse(()=>f.Build());
    }
    static void Snapshots()
    {
        var f=Lines(3).SetHeaderFooter(new("H {pages}",1),new("F {page}",1));var first=f.Build();var raw=Bytes(first.Package);Eq(true,raw.SequenceEqual(Bytes(f.Build().Package)));Refuse(()=>((IList<FlowPageTextLine>)first.PageTexts!)[0]=new(1,true,"mutated",0,0,1,1,0));
        Refuse(()=>f.SetHeaderFooter(new("H {pages}",1),new("{bad}",1)));Eq(true,raw.SequenceEqual(Bytes(f.Build().Package)));f.SetHeaderFooter(footer:new("constant",1));using var r=Read(f.Build().Package);Eq(0,r.GetDocument().Templates.Count);Eq("H 3",first.PageTexts![0].Text);Eq(true,raw.SequenceEqual(Bytes(first.Package)));
    }
    static void Pipeline()
    {
        var p=Lines(3).SetHeaderFooter(footer:new("P {page}/{pages}",1)).Build().Package;using var r=Read(p);Eq(true,PdfExporter.Build(r).Length>500);
        using var edited=Read(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(4,edited.GetPageCount());Eq("P 1/3A",Expanded(edited,1));Eq("P 1/3A",Expanded(edited,2));_=PageRasterizer.Render(edited,2,120,320);_=PdfExporter.Build(edited);
        using var merged=Read(OfdMerger.Build([new(r),new(edited)]));Eq(7,merged.GetPageCount());Eq("P 1/3A",Expanded(merged,4));_=PdfExporter.Build(merged);
    }
}
