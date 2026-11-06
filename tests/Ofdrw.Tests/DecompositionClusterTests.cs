using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;
internal static class DecompositionClusterTests
{
 internal static readonly(string,Action)[] Cases=[("Multiple substitutions expose shared immutable source clusters without recursive lookup reapplication",Expand),("Partial recomposition propagates overlap while full recomposition retains one source character",Recompose),("Expansion and cluster normalization obey exact layout work and output bounds",Bounds),("Expanded writer and flow clusters refuse before duplicating source text or publishing IDs",Consumers),("Recomposed Chinese document keeps searchable source through flow PDF and editmerge",Samples)];
 static byte[] B(string n)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition",n+".ttf"));
 static void Yes(bool b){if(!b)throw new Exception("Decomposition cluster assertion failed");}
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected bounded cluster refusal");}
 static void Expand(){foreach(var name in new[]{"multiple","self"}){var f=SfntFont.Load(B(name));var r=f.ShapeSimpleHorizontal("AA",10);Yes(r.Glyphs.Count==4&&r.Clusters.Count==2);for(var i=0;i<2;i++){var c=r.Clusters[i];Yes(c.Utf16Start==i&&c.Utf16Length==1&&c.GlyphStart==i*2&&c.GlyphCount==2&&c.Advance==r.Glyphs.Skip(i*2).Take(2).Sum(g=>g.Advance));}Yes(r.Clusters is System.Collections.ObjectModel.ReadOnlyCollection<ShapedCluster>);}}
 static void Recompose(){var supplementary=SfntFont.Load(B("supplementary")).ShapeSimpleHorizontal("\U00020000A",10);Yes(supplementary.Clusters.Count==2&&supplementary.Clusters[0].Utf16Length==2&&supplementary.Clusters[1].Utf16Start==2);var f=SfntFont.Load(B("recompose"));var r=f.ShapeSimpleHorizontal("AA",10);Yes(r.Glyphs.Count==2&&r.Clusters.All(c=>c.GlyphCount==1&&c.Utf16Length==1));var partial=SfntFont.Load(B("overlap")).ShapeSimpleHorizontal("AV",10);Yes(partial.Glyphs.Count==2&&partial.Clusters.Single().Utf16Start==0&&partial.Clusters.Single().Utf16Length==2&&partial.Glyphs.All(g=>g.Utf16Length==2));}
 static void Bounds(){var f=SfntFont.Load(B("self"));var r=f.ShapeSimpleHorizontal("AA",10,"latn",1000000,out var used);_=f.ShapeSimpleHorizontal("AA",10,"latn",used,out var exact);Yes(exact==used);Refuse(()=>f.ShapeSimpleHorizontal("AA",10,"latn",used-1,out _));Refuse(()=>f.ShapeSimpleHorizontal(new string('A',16384),10));foreach(var s in new[]{"\uD800","A\u0301"})Refuse(()=>f.ShapeSimpleHorizontal(s,10));}
 static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
 static FixedDocumentBuilder Builder()=>new(new("cluster251",CreationDate:new(2026,11,6)));
 static void Consumers(){var d=Builder();var font=d.AddEmbeddedFont("owned",B("multiple"));var p=d.AddPage();Refuse(()=>p.AddShapedText("A",new(0,0,30,20),font,6));p.AddText("A",new(0,0,30,20),font,6);var c=Builder();var cf=c.AddEmbeddedFont("owned",B("multiple"));c.AddPage().AddText("A",new(0,0,30,20),cf,6);Yes(Bytes(d.BuildPackage()).SequenceEqual(Bytes(c.BuildPackage())));var flow=new FlowDocument();flow.AddFont("owned",B("multiple"));Refuse(()=>flow.AddShapedParagraph("A",new(1)).Build());}
 static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
 static void Samples(){var flow=new FlowDocument(new(55,42,5,5,5,5),new("cluster251",Title:"中文字体分解重组",CreationDate:new(2026,11,6)));var font=flow.AddFont("owned",B("recompose"));var cjk=flow.AddFont("OFL",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));flow.AddParagraph("中文表单",new(cjk,4));flow.AddShapedParagraph(string.Join('\n',Enumerable.Repeat("AA AV AA",8)),new(font,6,After:0));var result=flow.Build();var dir=Path.Combine(ThirdTests.AssetDirectory,"decomposition-clusters");Directory.CreateDirectory(dir);result.Package.Write(Path.Combine(dir,"source.ofd"),true);using var r=Open(result.Package);Yes(string.Concat(Enumerable.Range(1,r.GetPageCount()).SelectMany(p=>r.GetPageText(p))).Contains("AA"));File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(r));var edited=new OfdEditor(r,modificationDate:new(2026,11,6)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var m=OfdMerger.Build([new(er),new(r,Pages:[1])]);m.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(m);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));}
}
