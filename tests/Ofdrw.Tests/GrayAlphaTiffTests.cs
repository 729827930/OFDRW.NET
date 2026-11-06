using System.Text.Json;
using Ofdrw.Imaging;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Tool;
using Ofdrw.Packaging;
internal static class GrayAlphaTiffTests
{
 internal static readonly(string,Action)[] Cases=[
 ("GrayAlpha TIFF endian photometric codecs predictor and orientation retain independent formula pixels",Pixels),
 ("GrayAlpha TIFF alpha declarations plane layout truncation and exact budgets reject safely",Bounds),
 ("GrayAlpha TIFF refused registration leaves writer state unchanged and decoding is isolated",Isolation),
 ("Chinese gray transparent scan survives PDF SVG native rotation and merge",Samples)];
 static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures/GrayAlphaTiff");
 static byte[] B(string n)=>File.ReadAllBytes(Path.Combine(Root,n+".tif"));
 static void Yes(bool b){if(!b)throw new Exception("GrayAlpha TIFF assertion failed");}
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected GrayAlpha refusal");}
 static void Pixels(){using var j=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root,"manifest.json")));foreach(var c in j.RootElement.GetProperty("cases").EnumerateArray()){var d=TiffDecoder.Decode(B(c.GetProperty("name").GetString()!));Yes(d.Width==c.GetProperty("width").GetInt32()&&d.Height==c.GetProperty("height").GetInt32());Yes(d.Rgba.SequenceEqual(Convert.FromHexString(c.GetProperty("rgba").GetString()!)));}}
 static void Bounds(){foreach(var f in Directory.GetFiles(Root,"bad-*.tif"))Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(f)));var b=B("II-photo1-c1-p1");var d=TiffDecoder.Decode(b);_=TiffDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:35,MaxStrips:3,MaxWork:d.WorkUnits));foreach(var l in new[]{new TiffDecodeLimits(MaxBytes:b.Length-1),new(MaxPixels:34),new(MaxStrips:2),new(MaxWork:d.WorkUnits-1)})Refuse(()=>TiffDecoder.Decode(b,l));for(var n=0;n<b.Length;n++)Refuse(()=>TiffDecoder.Decode(b.AsSpan(0,n)));}
 static void Isolation(){var b=B("II-photo1-c1-p1");var before=b.ToArray();var d=TiffDecoder.Decode(b);Array.Fill<byte>(d.Rgba,0);Yes(TiffDecoder.Decode(b).Rgba.Any(v=>v!=0));Yes(b.SequenceEqual(before));var doc=new FixedDocumentBuilder(new("grayalpha247"));Refuse(()=>doc.AddEncodedImage(B("bad-associated"),"TIFF"));Yes(doc.AddEncodedImage(b,"TIFF")==new FixedDocumentBuilder(new("grayalpha247")).AddEncodedImage(b,"TIFF"));}
 static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
 static void Samples(){var path=Path.Combine(ThirdTests.AssetDirectory,"gray-alpha-tiff");Directory.CreateDirectory(path);var d=new FixedDocumentBuilder(new("gray-alpha-tiff239",Title:"中文透明图片",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
 foreach(var name in new[]{"MM-photo1-c8-p2","orientation6"}){var image=d.AddEncodedImage(B(name),"TIFF");var p=d.AddPage();p.AddText("中文表单",new(5,3,60,10),font,4,y:5);p.AddImage(image,new(10,20,35,25));}var package=d.BuildPackage();package.Write(Path.Combine(path,"source.ofd"),true);using var s=Open(package);File.WriteAllBytes(Path.Combine(path,"source.pdf"),PdfExporter.Build(s));var edited=new OfdEditor(s,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(path,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(s,Pages:[2])]);merged.Write(Path.Combine(path,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(path,"merged.pdf"),PdfExporter.Build(mr));}
}
