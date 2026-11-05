using System.Text.Json;
using Ofdrw.Imaging;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Tool;
using Ofdrw.Packaging;
internal static class RgbaTiffTests
{
 internal static readonly(string,Action)[] Cases=[
 ("TIFF straight RGBA preserves every code value across endian codecs predictors and planes",Pixels),
 ("TIFF straight alpha orientation and independently encoded multipage inputs retain RGBA",Documents),
 ("TIFF alpha declarations unknown associated missing and truncated planes refuse",Malformed),
 ("TIFF RGBA exact byte pixel strip work and document budgets include fourth plane",Budgets),
 ("TIFF RGBA registration and mutation isolation hold after refusal",Isolation),
 ("Chinese TIFF RGBA documents remain transparent through PDF SVG native editing and merging",Samples)];
 static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures/RgbaTiff");
 static byte[] B(string name)=>File.ReadAllBytes(Path.Combine(Root,name+".tif"));
 static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("RGBA TIFF bytes differ");}
 static void Yes(bool v){if(!v)throw new Exception("RGBA TIFF assertion failed");}
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected RGBA TIFF refusal");}
 static void Pixels(){using var j=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root,"manifest.json")));foreach(var c in j.RootElement.GetProperty("cases").EnumerateArray()){var d=TiffDecoder.Decode(B(c.GetProperty("name").GetString()!));Yes(d.Width==c.GetProperty("width").GetInt32()&&d.Height==c.GetProperty("height").GetInt32());Same(d.Rgba,Convert.FromHexString(c.GetProperty("rgba").GetString()!));}}
 static void Documents(){var bytes=B("document");Refuse(()=>TiffDecoder.Decode(bytes));var d=TiffDecoder.DecodeDocument(bytes);using var j=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root,"manifest.json")));var rows=j.RootElement.GetProperty("document").EnumerateArray().ToArray();Yes(d.Pages.Count==2);for(var i=0;i<2;i++)Same(d.Pages[i].Image.Rgba,Convert.FromHexString(rows[i].GetProperty("rgba").GetString()!));var converted=ImageConverter.Build([new(bytes)],new(80,60,2){ExpandTiffPages=true});Yes(converted.Pages.Count==2);}
 static void Malformed(){foreach(var file in Directory.GetFiles(Root,"bad-*.tif")){try{Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(file)));}catch(Exception e){throw new Exception(file,e);}}var bytes=B("bad-document-tail");Refuse(()=>TiffDecoder.DecodeDocument(bytes));Refuse(()=>ImageConverter.Build([new(bytes)],new(){ExpandTiffPages=true}));}
 static void Budgets(){foreach(var name in new[]{"ii-p1-c1-pred1","mm-p1-c8-pred2","ii-p0-c5-pred2"}){var b=B(name);var d=TiffDecoder.Decode(b);_=TiffDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:35,MaxStrips:name.Contains("p1")?12:3,MaxWork:d.WorkUnits));foreach(var l in new[]{new TiffDecodeLimits(MaxBytes:b.Length-1),new(MaxPixels:34),new(MaxStrips:name.Contains("p1")?11:2),new(MaxWork:d.WorkUnits-1),new(MaxEntries:1)})Refuse(()=>TiffDecoder.Decode(b,l));}
 var doc=B("document");var value=TiffDecoder.DecodeDocument(doc);_=TiffDecoder.DecodeDocument(doc,new(MaxPages:2,MaxTotalPixels:70,MaxTotalWork:value.WorkUnits));foreach(var l in new[]{new TiffDocumentLimits(MaxPages:1),new(MaxTotalPixels:69),new(MaxTotalWork:value.WorkUnits-1)})Refuse(()=>TiffDecoder.DecodeDocument(doc,l));var raw=B("ii-p1-c1-pred1");for(var n=0;n<raw.Length;n++)Refuse(()=>TiffDecoder.Decode(raw.AsSpan(0,n)));}
 static void Isolation(){var raw=B("ii-p1-c1-pred1");var before=raw.ToArray();var d=TiffDecoder.Decode(raw);Array.Fill<byte>(d.Rgba,0);Yes(TiffDecoder.Decode(raw).Rgba[0]==20);Same(raw,before);var doc=new FixedDocumentBuilder(new("rgba239"));Refuse(()=>doc.AddEncodedImage(B("bad-associated"),"TIFF"));var id=doc.AddEncodedImage(raw,"TIFF");Yes(id==new FixedDocumentBuilder(new("rgba239")).AddEncodedImage(raw,"TIFF"));}
 static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
 static void Samples(){var path=Path.Combine(ThirdTests.AssetDirectory,"rgba-tiff");Directory.CreateDirectory(path);var d=new FixedDocumentBuilder(new("rgba-tiff239",Title:"中文透明图片",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
 foreach(var name in new[]{"mm-p1-c8-pred2","orientation6"}){var image=d.AddEncodedImage(B(name),"TIFF");var p=d.AddPage();p.AddText("中文表单",new(5,3,60,10),font,4,y:5);p.AddImage(image,new(10,20,35,25));}var package=d.BuildPackage();package.Write(Path.Combine(path,"source.ofd"),true);using var s=Open(package);File.WriteAllBytes(Path.Combine(path,"source.pdf"),PdfExporter.Build(s));var edited=new OfdEditor(s,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(path,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(s,Pages:[2])]);merged.Write(Path.Combine(path,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(path,"merged.pdf"),PdfExporter.Build(mr));}
}
