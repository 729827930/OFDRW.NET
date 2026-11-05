using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Png=Ofdrw.Imaging.PngImage;

internal static class PngIccTests
{
 internal static readonly(string,Action)[] Cases=[
 ("PNG ICC RGB RGBA indexed and Adam7 transform after transparency",Pixels),
 ("PNG ICC keyword ordering duplicates conflicts and invalid compression refuse",Structure),
 ("PNG ICC bounded exact zlib payload length checksum and trailing data refuse",Streams),
 ("PNG ICC unsupported gray wide profiles intents and LUT refuse without fallback",Profiles),
 ("PNG ICC metadata precedence import original bytes and normalization exactly once",Import),
 ("Chinese ICC PNG templates annotations edited and merged documents render",Documents)];
 static void Yes(bool value){if(!value)throw new Exception("PNG ICC assertion failed");}
 static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
 static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or IOException){return;}throw new Exception("Expected PNG ICC refusal");}
 internal static List<(string Name,byte[] Data)> Chunks(byte[] png){var list=new List<(string,byte[])>();for(var p=8;p<png.Length;){var n=(int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(p));list.Add((Encoding.ASCII.GetString(png,p+4,4),png.AsSpan(p+8,n).ToArray()));p+=n+12;}return list;}
 internal static byte[] Pack(IEnumerable<(string Name,byte[] Data)> c)=>new byte[]{137,80,78,71,13,10,26,10}.Concat(c.SelectMany(c=>PngWideTests.Chunk(c.Name,c.Data))).ToArray();
 static byte[] Zip(byte[] bytes){using var m=new MemoryStream();using(var z=new ZLibStream(m,CompressionLevel.Optimal,true))z.Write(bytes);return m.ToArray();}
 static byte[] Data(byte[] profile)=>new byte[]{73,67,67,0,0}.Concat(Zip(profile)).ToArray();
 internal static byte[] Tagged(byte[] png,byte[]? profile=null){var c=Chunks(png);c.Insert(1,("iCCP",Data(profile??IccFixture.Create())));return Pack(c);}
 static byte[] Plain()=>PngEncoder.EncodeRgba(3,2,[10,20,30,0,40,50,60,128,70,80,90,255,90,80,70,255,60,50,40,128,30,20,10,0]);
 static IEnumerable<(string Name,byte[] Bytes)> Inputs()
 {
  var dir=Path.Combine(AppContext.BaseDirectory,"Fixtures/PngAdam7");using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,"manifest.json")));
  foreach(var row in doc.RootElement.GetProperty("cases").EnumerateArray().Where(x=>x.GetProperty("type").GetInt32() is 2 or 3 or 6 && x.GetProperty("depth").GetInt32()<=8))
  {var name=row.GetProperty("name").GetString()!;yield return(name,File.ReadAllBytes(Path.Combine(dir,name+".png")));if(row.TryGetProperty("plainSHA256",out _))yield return(name+"-plain",File.ReadAllBytes(Path.Combine(dir,name+"-plain.png")));}
  yield return("rgba",Plain());
 }
 static byte[] Expected(byte[] plain,byte[]? profile=null){var p=Png.Decode(plain);IccRgbProfile.Load(profile??IccFixture.Create()).ConvertRgba(p.Rgba);return p.Rgba;}
 static void Pixels(){foreach(var(_,bytes)in Inputs()){Same(Expected(bytes),Png.Decode(Tagged(bytes)).Rgba);var a=Png.Decode(bytes).Rgba;var b=Png.Decode(Tagged(bytes)).Rgba;for(var i=3;i<a.Length;i+=4)Yes(a[i]==b[i]);}Same(Expected(Plain(),IccFixture.Create(2.2)),Png.Decode(Tagged(Plain(),IccFixture.Create(2.2))).Rgba);}
 static void Structure()
 {
  foreach(var name in new byte[][]{[],[32,65],[65,32],[65,32,32,66],[127],[160],Enumerable.Repeat((byte)65,80).ToArray()}){var c=Chunks(Plain());c.Insert(1,("iCCP",name.Concat(new byte[]{0,0}).Concat(Zip(IccFixture.Create())).ToArray()));Reject(()=>Png.Decode(Pack(c)));}
  foreach(var name in new byte[][]{[161,255],Enumerable.Repeat((byte)65,79).ToArray()}){var c=Chunks(Plain());c.Insert(1,("iCCP",name.Concat(new byte[]{0,0}).Concat(Zip(IccFixture.Create())).ToArray()));Same(Expected(Plain()),Png.Decode(Pack(c)).Rgba);}
  foreach(var data in new byte[][]{[65,0],[65,0,0], [65,0,1,1],Data(IccFixture.Create()).Select((v,i)=>i==4?(byte)1:v).ToArray()}){var c=Chunks(Plain());c.Insert(1,("iCCP",data));Reject(()=>Png.Decode(Pack(c)));}
  foreach(var at in new[]{1,2}){var c=Chunks(Tagged(Plain()));c.Insert(at,("sRGB",[0]));Reject(()=>Png.Decode(Pack(c)));}
  var dup=Chunks(Tagged(Plain()));dup.Insert(1,dup[1]);Reject(()=>Png.Decode(Pack(dup)));
  var late=Chunks(Plain());late.Insert(late.Count-1,("iCCP",Data(IccFixture.Create())));Reject(()=>Png.Decode(Pack(late)));
  var pal=Chunks(Plain());pal.InsertRange(1,[("PLTE",new byte[]{0,0,0}),("iCCP",Data(IccFixture.Create()))]);Reject(()=>Png.Decode(Pack(pal)));
 }
 static void Streams()
 {
  var zip=Zip(IccFixture.Create());var corrupt=zip.ToArray();corrupt[^1]^=1;
  foreach(var stream in new[]{zip[..^1],zip.Concat(new byte[]{0}).ToArray(),zip.Concat(zip).ToArray(),corrupt,new byte[IccRgbProfile.MaxBytes+65537]}){var c=Chunks(Plain());c.Insert(1,("iCCP",new byte[]{65,0,0}.Concat(stream).ToArray()));Reject(()=>Png.Decode(Pack(c)));}
  foreach(var length in new uint[]{0,131,IccRgbProfile.MaxBytes+1,311,313}){var profile=IccFixture.Create();BinaryPrimitives.WriteUInt32BigEndian(profile,length);Reject(()=>Png.Decode(Tagged(Plain(),profile)));}
  var over=IccFixture.Create().Concat(new byte[2*1024*1024]).ToArray();Reject(()=>Png.Decode(Tagged(Plain(),over)));
 }
 static void Profiles()
 {
  foreach(var name in new[]{"t0-d8","t4-d8"})Reject(()=>Png.Decode(Tagged(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/PngAdam7",name+".png")))));
  foreach(var type in new[]{0,2})Reject(()=>Png.Decode(Tagged(PngWideTests.Create(type).Bytes)));
  foreach(var type in new[]{4,6})Reject(()=>Png.Decode(Tagged(PngAlpha16Tests.Create(type).Png)));
  foreach(var intent in new uint[]{0,2,3,4}){var p=IccFixture.Create();BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(64),intent);Reject(()=>Png.Decode(Tagged(Plain(),p)));}
  foreach(var pair in new[]{(16,"GRAY"),(12,"prtr"),(132,"A2B0")}){var p=IccFixture.Create();Encoding.ASCII.GetBytes(pair.Item2).CopyTo(p,pair.Item1);Reject(()=>Png.Decode(Tagged(Plain(),p)));}
 }
 static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
 static byte[] Stored(ImageConversionResult r){using var p=Open(r.Package);return p.GetPageResources(1).ReadImageData(r.Pages[0].ResourceId);}
 static void Import()
 {
  var input=Tagged(Plain());var raw=ImageConverter.Build([new(input)]);Same(input,Stored(raw));var n=ImageConverter.Build([new(input)],new(){NormalizePng=true});Same(Expected(Plain()),Png.Decode(Stored(n)).Rgba);Yes(!Chunks(Stored(n)).Any(c=>c.Name=="iCCP"));
  var twice=ImageConverter.Build([new(input),new(input)],new(){NormalizePng=true});Yes(n.DecodeWork==twice.DecodeWork&&n.TranscodedBytes==twice.TranscodedBytes);Reject(()=>Png.Decode(input,5));
  foreach(var reverse in new[]{false,true}){var c=Chunks(input);c.Insert(1,("gAMA",new byte[]{0,1,134,160}));c.Insert(1,("cHRM",new uint[]{31270,32900,70800,29200,17000,79700,13100,4600}.SelectMany(v=>new[]{(byte)(v>>24),(byte)(v>>16),(byte)(v>>8),(byte)v}).ToArray()));if(reverse)c.Reverse(1,3);Same(Expected(Plain()),Png.Decode(Pack(c)).Rgba);c.RemoveAll(x=>x.Name=="iCCP");Reject(()=>Png.Decode(Pack(c)));}
 }
 static void Documents()
 {
  var dir=Path.Combine(ThirdTests.AssetDirectory,"png-icc");Directory.CreateDirectory(dir);File.WriteAllBytes(Path.Combine(dir,"linear-rgb.icc"),IccFixture.Create());var cases=new List<object>();
  foreach(var(name,png)in Inputs()){var d=Png.Decode(png);File.WriteAllBytes(Path.Combine(dir,name+".png"),Tagged(png));File.WriteAllBytes(Path.Combine(dir,name+"-bare.png"),png);File.WriteAllBytes(Path.Combine(dir,name+"-converted.png"),PngEncoder.EncodeRgba(d.Width,d.Height,Expected(png)));cases.Add(new{name});}File.WriteAllText(Path.Combine(dir,"cases.json"),JsonSerializer.Serialize(cases));
  foreach(var control in new[]{false,true})
  {
   var label=control?"control":"source";var d=new FixedDocumentBuilder(new("png-icc234",Title:"中文色彩表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var png=control?PngEncoder.EncodeRgba(3,2,Expected(Plain())):Tagged(Plain());var image=d.AddEncodedImage(png,"PNG");var t=d.AddTemplate();t.AddImage(image,new(2,2,8,8));for(var i=0;i<2;i++)d.AddPage().UseTemplate(t.Id).AddText("中文表单",new(15,5,55,10),font,4,y:5).AddImage(image,new(10,20,40,25));
   using var plain=Open(d.BuildPackage());var annotations=new OfdAnnotationEditor(plain,new(2026,11,5));annotations.AddImage(1,new(new(55,20,18,18),203,"owned",new(2026,11,5)),png);var p=annotations.Build();p.Write(Path.Combine(dir,label+".ofd"),true);using var r=Open(p);var ed=new OfdEditor(r,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();ed.Write(Path.Combine(dir,label+"-edited.ofd"),true);using var er=Open(ed);OfdMerger.Build([new(r,Pages:[2]),new(er,Pages:[3])]).Write(Path.Combine(dir,label+"-merged.ofd"),true);
   File.WriteAllBytes(Path.Combine(dir,label+".pdf"),PdfExporter.Build(r,flattenAnnotations:true));
  }
  foreach(var suffix in new[]{"","-edited","-merged"}){using var a=OfdReader.Open(Path.Combine(dir,"source"+suffix+".ofd"));using var b=OfdReader.Open(Path.Combine(dir,"control"+suffix+".ofd"));for(var i=1;i<=a.GetPageCount();i++)Same(PageRasterizer.Render(a,i,160,120),PageRasterizer.Render(b,i,160,120));}
 }
}
