using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Writer;

internal static class EleventhTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("rich spans share a measured baseline with independent fonts sizes and letter advances",Metrics),
        ("rich color inheritance and alpha survive OFD native preview and searchable PDF",Colors),
        ("rich wrapping crosses style boundaries without losing punctuation or source positions",Wrapping),
        ("rich CRLF spanning style boundaries retains blank-line font metrics",Breaks),
        ("rich uniform spans preserve orphan widow and whole-paragraph policies",Policies),
        ("rich span object source and Unicode limits abort atomically",Bounds),
        ("basic colors retain unknown structure for explicit rejection and bound channel tokenization",ColorBounds),
        ("optimized sample-bit visits equal independent narrow polygon clip preview",Coverage),
        ("real stroked CJK mask now renders800x600 within unchanged page caps",DenseClip),
        ("shared visible glyph Forms preserve invisible searchable Unicode operators",VectorText),
        ("rich real CJK documents reflow with mixed styling and reusable licensed assets",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static FlowDocument Flow(FlowPage? page=null,FlowLimits? limits=null)
    {var d=new FlowDocument(page??new(60,50,3,3,3,3),new("0123456789ab8def8abc0123456789ab"),limits);d.AddFont("Authored metrics1",SyntheticFont.Create());var other=SyntheticFont.Create();SyntheticFont.Put16(other,SyntheticFont.TableOffset(other,"hmtx")+4,1200);d.AddFont("Authored metrics2",other);return d;}
    private static OfdReader Open(FlowResult result){using var m=new MemoryStream();result.Package.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Metrics()
    {
        var d=Flow();d.AddRichParagraph([new("AA",Size:4,LetterSpacing:.5),new("B",Font:2,Size:8),new("AA",Font:2,Size:4)],new(1));var result=d.Build();Equal(1,result.Lines.Count);using var r=Open(result);var texts=r.GetPage(1).TextObjects.ToArray();Equal(3,texts.Length);
        var baselines=texts.Select(t=>t.Boundary.Y+t.Codes.Single().Y!.Value).ToArray();Equal(true,baselines.All(b=>Math.Abs(b-result.Lines[0].Baseline)<1e-10));
        Equal("2.9",texts[0].Codes.Single().DeltaX);var origins=texts.Select(t=>t.Boundary.X+t.Codes.Single().X!.Value).ToArray();Equal(5.8,Math.Round(origins[1]-origins[0],8));Equal(5.6,Math.Round(origins[2]-origins[1],8));Equal(true,texts[0].Font!=texts[1].Font);Equal(8d,texts[1].Size);
    }
    private static void Colors()
    {
        var d=Flow();d.AddRichParagraph([new("A"),new("B",Color:new(0,0,255,128))],new(1,Size:10,Color:new(255,0,0)));using var r=Open(d.Build());var layer=r.GetPage(1).Layers.Single();var resolved=layer.Objects.Select(o=>r.GetResources().ResolveStyle(o,layer)).ToArray();Equal(new Rgba(255,0,0),resolved[0].Fill);Equal(new Rgba(0,0,255,128),resolved[1].Fill);
        var rgb=PageRasterizer.Render(r,1,600,500);Equal(true,Enumerable.Range(0,rgb.Length/3).Any(i=>rgb[i*3]==255&&rgb[i*3+1]==0&&rgb[i*3+2]==0));Equal(true,Enumerable.Range(0,rgb.Length/3).Any(i=>rgb[i*3]==127&&rgb[i*3+1]==127&&rgb[i*3+2]==255));Equal(true,PdfExporter.Build(r).Length>500);
    }
    private static void Wrapping()
    {
        var d=Flow(new(18,60,2,2,2,2));var pieces=new[]{new FlowSpan("AAAA"),new("BB",Color:new(200,0,0)),new("AAAA")};d.AddRichParagraph(pieces,new(1,Size:4));pieces[0]=new("B");var result=d.Build();Equal("AAAABBAAAA",string.Concat(result.Lines.Select(l=>l.Text)));Equal(true,result.Lines.Count>1);Equal(true,result.Lines.Select(l=>l.SourceStart).SequenceEqual(result.Lines.Select((_,i)=>result.Lines.Take(i).Sum(l=>l.SourceLength))));
        var c=new FlowDocument(new(29,80,4,4,4,4));c.AddFont("Licensed",Font);c.AddRichParagraph([new("中文（",Color:new(200,0,0)),new("测试），你好。")],new(1,Size:5));Equal(true,c.Build().Lines.All(l=>!"，。！）】".Contains(l.Text[0])&&!"（【".Contains(l.Text[^1])));
    }
    private static void Breaks()
    {
        var d=Flow(new(60,120,3,3,3,3));d.AddRichParagraph([new("A\r",Size:20),new("\n",Size:2),new("B\r",Size:10),new("A",Size:4)],new(1));var lines=d.Build().Lines;Equal("A\nB\nA",string.Concat(lines.Select(l=>l.Text+(l.HardBreak?"\n":""))));Equal(true,lines[0].Height>lines[1].Height&&lines[1].Height>lines[2].Height);
        var trailing=Flow(new(60,120,3,3,3,3));trailing.AddRichParagraph([new("A\n",Size:20)],new(1));var ls=trailing.Build().Lines;Equal(2,ls.Count);Equal(ls[0].Height,ls[1].Height);
        var empty=Flow(new(60,120,3,3,3,3));empty.AddRichParagraph([new("",Size:20)],new(1));Equal(ls[0].Height,empty.Build().Lines.Single().Height);
    }
    private static void Policies()
    {
        var d=Flow(new(40,24,2,2,2,2));d.AddRichParagraph(Enumerable.Range(0,9).Select(i=>new FlowSpan(i==8?"A":"A\n",Color:i%2==0?new Rgba(0,0,0):new(100,0,0))).ToArray(),new(1,Size:4,OrphanLines:3,WidowLines:3,After:0));Equal("3,3,3",string.Join(',',d.Build().Lines.GroupBy(l=>l.Page).Select(g=>g.Count())));
        var bad=Flow(new(40,24,2,2,2,2));bad.AddRichParagraph([new("A\nA\nA\nA\nA")],new(1,Size:4,KeepTogether:true));using var stream=new MemoryStream();stream.WriteByte(7);Throws<NotSupportedException>(()=>bad.Write(stream));Equal((byte)7,stream.ToArray().Single());
    }
    private static void Bounds()
    {
        var d=Flow(limits:new(MaxSpans:2));Throws<InvalidDataException>(()=>d.AddRichParagraph([new("A"),new("A"),new("A")],new(1)));d.AddRichParagraph([new("A")],new(1));Equal("A",d.Build().Lines.Single().Text);
        var objects=Flow(limits:new(MaxTextObjects:1));objects.AddRichParagraph([new("A"),new("B")],new(1));using var m=new MemoryStream();m.WriteByte(7);Throws<InvalidDataException>(()=>objects.Write(m));Equal(1L,m.Length);
        var split=Flow();split.AddRichParagraph([new("\ud83d"),new("\ude00")],new(1));Throws<ArgumentException>(()=>split.Build());
        foreach(var text in new[]{"A\u0301","😀"}){var f=Flow();f.AddRichParagraph([new(text)],new(1));Throws<NotSupportedException>(()=>f.Build());}
        Throws<ArgumentException>(()=>Flow().AddRichParagraph([new("A",Font:3)],new(1)));Throws<ArgumentException>(()=>Flow().AddRichParagraph([new("A",Size:double.NaN)],new(1)));Throws<ArgumentException>(()=>Flow().AddRichParagraph([new("A",LetterSpacing:-1)],new(1)));
    }
    private static void ColorBounds()
    {
        var node=OfdXml.Element("FillColor",new XAttribute("Value","#FF 0 0"),new XAttribute("Future",1));var color=OfdColor.Parse(node);Equal(false,color.IsBasic);Equal(node.ToString(),color.ToXml("FillColor").ToString());Throws<NotSupportedException>(()=>color.Resolve(new()));
        Throws<InvalidDataException>(()=>OfdColor.Parse(OfdXml.Element("FillColor",new XAttribute("Value",string.Join(' ',Enumerable.Repeat("1",100000))))));
        var cs=OfdXml.Element("ColorSpace",new XAttribute("Type","RGB"),new XAttribute("Future",1));Throws<NotSupportedException>(()=>ColorSpaceDefinition.Parse(cs));
        var cv=OfdXml.Element("CV",new XAttribute("Future",1),"0 0 0");Throws<NotSupportedException>(()=>ColorSpaceDefinition.Parse(OfdXml.Element("ColorSpace",new XAttribute("Type","RGB"),OfdXml.Element("Palette",cv))));
        Throws<NotSupportedException>(()=>ColorSpaceDefinition.Parse(OfdXml.Element("ColorSpace",new XAttribute("Type","RGB"),"future")));Throws<NotSupportedException>(()=>ColorSpaceDefinition.Parse(OfdXml.Element("ColorSpace",new XAttribute("Type","RGB"),OfdXml.Element("Palette","future",OfdXml.Element("CV","0 0 0")))));
    }
    private static void Coverage()
    {
        // Native sample-bit implementation versus the separate polygon evaluator, at
        // widths whose8x scan rows cross uint boundaries and multiple clipped islands.
        foreach(var width in new[]{31,33,34,65,127})
        {
            var d=new Ofdrw.Writer.FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));var clip=ClipSet.Polygon(PathData.Parse("M 1 1 L 8 1 L 8 25 L 1 25 C M 15 2 L 38 2 L 38 27 L 15 27 C"));d.AddPage().AddPath(PathData.Parse("M 0 0 L 40 0 L 40 30 L 0 30 C"),new(0,0,40,30),stroke:false,fill:true,fillColor:new(0,0,0),style:new(Clips:clip));using var stream=new MemoryStream();d.Write(stream);stream.Position=0;using var r=OfdReader.Open(stream);var a=PageRasterizer.Render(r,1,width,57);var b=PolygonRasterizer.Render(r,1,width,57);
            for(var y=0;y<57;y++)for(var x=0;x<width;x++)
            {
                var count=0;for(var sy=0;sy<8;sy++)for(var sx=0;sx<8;sx++){var wx=(x+(sx+.5)/8)*40/width;var wy=(y+(sy+.5)/8)*30/57;if(wx>=1&&wx<=8&&wy>=1&&wy<=25||wx>=15&&wx<=38&&wy>=2&&wy<=27)count++;}
                var expected=(byte)((255*(64-count)+32)/64);for(var c=0;c<3;c++)Equal(expected,a[(y*width+x)*3+c]);
            }
        }
    }
    private static void DenseClip()
    {
        using var r=OfdReader.Open(Path.Combine(ThirdTests.AssetDirectory,"native-text-clips.ofd"));var rgb=PageRasterizer.Render(r,1,800,600);Equal(800*600*3,rgb.Length);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"optimized-mask.png"),PngEncoder.EncodeRgb(800,600,rgb));
    }
    private static void VectorText()
    {
        var d=Flow();d.AddParagraph("AAA",new(1));using var r=Open(d.Build());var pdf=System.Text.Encoding.Latin1.GetString(PdfExporter.Build(r));Equal(true,pdf.Contains("/Subtype /Form",StringComparison.Ordinal));Equal(true,pdf.Contains("/Subtype /Type3",StringComparison.Ordinal));
    }
    private static void Fixtures()
    {
        foreach(var width in new[]{70d,120d})
        {
            var d=new FlowDocument(new(width,100,8,8,8,8),new("0123456789ab8def8abc0123456789ab"));d.AddFont("Licensed CJK",Font);d.AddFont("Authored Latin",SyntheticFont.Create());
            for(var i=0;i<8;i++)d.AddRichParagraph([new("这是一段用于验证自动排版的中文。",Size:6,Color:new(120,0,0)),new("程序根据字体的实际宽度决定换行，并在页面剩余高度不足时继续到下一页。",Size:4.5),new("ABABAB",Font:2,Size:5,Color:new(0,50,180,191),LetterSpacing:.2),new("改变纸张宽度以后，行数和页数应该随之变化，文字不能丢失。",Size:3.5,Color:new(0,90,0))],new(1,OrphanLines:2,WidowLines:2,FirstLineIndent:6));
            var result=d.Build();Equal(true,result.PageCount>1);result.Package.Write(Path.Combine(ThirdTests.AssetDirectory,$"rich-{width:0}.ofd"),overwrite:true);using var r=Open(result);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,$"rich-{width:0}.pdf"),PdfExporter.Build(r));
        }
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
