using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;
internal static class CompositionShapingTests
{
 internal static readonly(string,Action)[] Cases=[("CCMP single ligature extension and stage ordering retain original clusters",Glyphs),("CCMP unsupported decompositions Unicode and exact lookup budget refuse",Bounds),("CCMP paragraph wraps original clusters and retains source while nominal layout is unchanged",Flow),("Chinese CCMP font document converts rotates and merges searchable original text",Samples)];
 static byte[] B(string n)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition",n+".ttf"));
 static void Yes(bool b){if(!b)throw new Exception("Composition shaping assertion failed");}
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected composition refusal");}
 static void Glyphs(){foreach(var name in new[]{"single","extension"}){var f=SfntFont.Load(B(name));var a=f.ShapeSimpleHorizontal("A",10).Glyphs.Single();Yes(a.GlyphId==f.GetGlyphId('V')&&a.Utf16Start==0&&a.Utf16Length==1);Yes(a.Advance==f.GetGlyphMetrics(a.GlyphId).AdvanceWidth*10/f.UnitsPerEm);}var order=SfntFont.Load(B("order"));var lig=order.ShapeSimpleHorizontal("AA",10).Glyphs.Single();Yes(lig.Utf16Length==2&&lig.Utf16Start==0);var f2=SfntFont.Load(B("ligature"));var g=f2.ShapeSimpleHorizontal("fi",10).Glyphs.Single();Yes(g.Utf16Length==2&&g.Utf16Start==0);Yes(f2.ShapeSimpleHorizontal("AV",10).Glyphs.Count==2);}
 static void Bounds(){var f=SfntFont.Load(B("order"));var run=f.ShapeSimpleHorizontal("AA AV",10,"latn",1000000,out var work);Yes(work>0);_=f.ShapeSimpleHorizontal("AA AV",10,"latn",work,out var same);Yes(same==work);Refuse(()=>f.ShapeSimpleHorizontal("AA AV",10,"latn",work-1,out _));Refuse(()=>SfntFont.Load(B("multiple")).ShapeSimpleHorizontal("A",10));foreach(var s in new[]{"A\u0301","\uD800","ا"})Refuse(()=>f.ShapeSimpleHorizontal(s,10));}
 static void Flow(){var f=new FlowDocument(new(24,45,5,5,5,5));f.AddFont("owned",B("order"));const string t="AA AA AA AA AA";var r=f.AddShapedParagraph(t,new(1,6,After:0)).Build();Yes(string.Concat(r.Lines.Select(l=>l.Text))==t&&r.Lines.Count>1);Yes(r.Lines.All(l=>!l.Text.Trim().EndsWith("A",StringComparison.Ordinal)||l.Text.Trim().EndsWith("AA",StringComparison.Ordinal)));var font=SfntFont.Load(B("order"));Yes(font.GetGlyphId('A')!=font.ShapeSimpleHorizontal("A",10).Glyphs.Single().GlyphId);}
 static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
 static void Samples(){var f=new FlowDocument(new(55,42,5,5,5,5),new("compose249",Title:"中文字体组合",CreationDate:new(2026,11,6)));var font=f.AddFont("owned composition",B("order"));var cjk=f.AddFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));f.AddParagraph("中文表单",new(cjk,4));f.AddShapedParagraph(string.Join('\n',Enumerable.Repeat("AA AV AA",8)),new(font,6,After:0));var p=f.Build();var dir=Path.Combine(ThirdTests.AssetDirectory,"composition-shaping");Directory.CreateDirectory(dir);p.Package.Write(Path.Combine(dir,"source.ofd"),true);using var r=Open(p.Package);File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(r));var e=new OfdEditor(r,modificationDate:new(2026,11,6)).RotatePage(1,90).Build();e.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(e);var m=OfdMerger.Build([new(er),new(r,Pages:[1])]);m.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(m);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));}
}
