using System.Xml.Linq;
using System.Buffers.Binary;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class DocumentImageMaskTests
{
    internal static readonly(string,Action)[] Cases=[
        ("document binary ImageMask preserves exact RGBA and owns output without mutating inputs",Pixels),
        ("document ImageMask PNG and sequential progressive JPEG use same exact binary polarity",Codecs),
        ("document ImageMask refuses size soft colour alpha16bit codec and byte pixel work overflow",Refusals),
        ("masked image writer validates fields before identity consumption and preserves explicit references",Writer),
        ("masked image pair cache validates declarations and both resource identities",CacheIdentity),
        ("masked image renderer pair budgets admit256 and refuse257 before another decode",PairBudget),
        ("masked image parts over16MiB refuse on declared length before corrupt payload decompression",BeforeRead),
        ("masked SVG reserves encoding work and exact aggregate boundary failure preserves stream",SvgWork),
        ("masked image declaration-scoped Composite closure rejects wrong kinds and missing mask refs",ScopeFailures),
        ("Chinese masked pages templates nested Composite native PDF SVG match explicit RGBA controls",Pipeline),
        ("masked page rotate duplicate merge rebinds mask media ids with pixel and text preservation",Editing)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("ImageMask bytes differ");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException){return;}throw new Exception("Expected ImageMask refusal");}
    static byte[] Raw(){var b=new byte[8*8*4];for(var y=0;y<8;y++)for(var x=0;x<8;x++){var i=(y*8+x)*4;b[i]=(byte)(10+x*30);b[i+1]=(byte)(15+y*25);b[i+2]=80;b[i+3]=(byte)((x+y)%3==0?128:255);}return b;}
    static byte[] Mask(bool inverse=false){var b=new byte[8*8*4];for(var y=0;y<8;y++)for(var x=0;x<8;x++){var i=(y*8+x)*4;var v=(byte)(((x/2+y/2)%2==0)^inverse?255:0);b[i]=b[i+1]=b[i+2]=v;b[i+3]=255;}return b;}
    static byte[] Png(byte[] b,int w=8,int h=8)=>PngEncoder.EncodeRgba(w,h,b);
    // Deliberately separate explicit reference, not the runtime mask operation.
    static byte[] Expected(byte[] raw,bool inverse=false){var b=(byte[])raw.Clone();for(var y=0;y<8;y++)for(var x=0;x<8;x++)if(!(((x/2+y/2)%2==0)^inverse))Array.Clear(b,(y*8+x)*4,4);return b;}
    static byte[] Bytes(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static void Pixels()
    {var raw=Raw();raw[3]=0;var source=Png(raw);var mask=Png(Mask());var a=(byte[])source.Clone();var b=(byte[])mask.Clone();var r=BinaryImageMaskDecoder.Decode(source,mask);Same(Expected(raw),r.Image.Rgba);Same(source,a);Same(mask,b);Eq(192L,r.DecodedPixels);r.Image.Rgba[0]=0;Same(Expected(raw),BinaryImageMaskDecoder.Decode(source,mask).Image.Rgba);}
    static void Codecs()
    {foreach(var progressive in new[]{false,true})foreach(var components in new[]{1,3}){var jpeg=JpegFixture.Create(progressive:progressive,components:components);var expected=Enumerable.Repeat(new byte[]{128,128,128,255},64).SelectMany(v=>v).ToArray();var r=BinaryImageMaskDecoder.Decode(jpeg,Png(Mask()));Same(Expected(expected),r.Image.Rgba);Eq("JPEG",r.SourceFormat);}}
    static void Refusals()
    {
        var source=Png(Raw());var mask=Png(Mask());var r=BinaryImageMaskDecoder.Decode(source,mask);
        Refuse(()=>BinaryImageMaskDecoder.Decode(source,mask,new(MaxPixels:63)));Refuse(()=>BinaryImageMaskDecoder.Decode(source,mask,new(MaxBytes:source.Length-1)));Refuse(()=>BinaryImageMaskDecoder.Decode(source,mask,new(MaxWork:r.WorkUnits-1)));
        foreach(var edit in new Action<byte[]>[]{b=>b[0]=127,b=>b[1]=1,b=>b[3]=0}){var bad=Mask();edit(bad);Refuse(()=>BinaryImageMaskDecoder.Decode(source,Png(bad)));}
        Refuse(()=>BinaryImageMaskDecoder.Decode(source,Png([0,0,0,255],1,1)));Refuse(()=>BinaryImageMaskDecoder.Decode(source,JpegFixture.Create()));Refuse(()=>BinaryImageMaskDecoder.Decode(SixtyFirstTests.Bmp(),mask));
        var sixteen=(byte[])mask.Clone();sixteen[24]=16;Refuse(()=>BinaryImageMaskDecoder.Decode(source,sixteen));var broken=(byte[])mask.Clone();broken[^1]^=1;Refuse(()=>BinaryImageMaskDecoder.Decode(source,broken));
        Refuse(()=>BinaryImageMaskDecoder.Decode(source,mask,new(MaxPixels:0)));
    }
    static void Writer()
    {
        var d=new FixedDocumentBuilder(new("mask-writer"));var image=d.AddEncodedImage(Png(Raw()),"PNG");var mask=d.AddEncodedImage(Png(Mask()),"PNG");var p=d.AddPage();p.AddMaskedImage(image,mask,new(5,5,20,20));
        Refuse(()=>p.AddMaskedImage(image,mask,new(5,5,-1,20)));Refuse(()=>p.AddMaskedImage(image,new(999999),new(5,5,20,20)));p.AddMaskedImage(image,mask,new(30,5,20,20));using var r=Open(d.BuildPackage());var objects=r.GetPage(1).Objects;Eq(2,objects.Count);Eq(mask,objects[0].ImageMask!.Value);Eq(uint.Parse(objects[0].Id!.Value.ToString())+1,uint.Parse(objects[1].Id!.Value.ToString()));
    }
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static OfdPackageBuilder Document(bool control=false)
    {
        var d=new FixedDocumentBuilder(new("image-mask-201",Title:"中文二值蒙版",CreationDate:new(2026,11,5)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var image=d.AddEncodedImage(Png(Raw()),"PNG");var jpeg=d.AddEncodedImage(JpegFixture.Create(components:3),"JPEG");var ma=d.AddEncodedImage(Png(Mask()),"PNG");var mb=d.AddEncodedImage(Png(Mask(true)),"PNG");var ca=d.AddEncodedImage(Png(Expected(Raw())),"PNG");var cb=d.AddEncodedImage(Png(Expected(Raw(),true)),"PNG");var gray=Enumerable.Repeat(new byte[]{128,128,128,255},64).SelectMany(x=>x).ToArray();var cj=d.AddEncodedImage(Png(Expected(gray)),"PNG");
        void Put(FixedPageBuilder p,int kind,Box box,GraphicStyle? style=null){if(control)p.AddImage(kind==0?ca:kind==1?cb:cj,box,style);else p.AddMaskedImage(kind==2?jpeg:image,kind==1?mb:ma,box,style);}
        var branch=d.AddComposite(20,20,c=>{if(control)c.AddImage(ca,new(0,0,20,20));else c.AddMaskedImage(image,ma,new(0,0,20,20));});var outer=d.AddComposite(24,24,c=>c.AddComposite(branch,new(2,2,20,20)));
        var t=d.AddTemplate("中文表头");t.AddText("中文表单",new(5,2,85,12),font,5,y:8);Put(t,0,new(80,2,10,10));
        for(var page=0;page<2;page++)
        {var p=d.AddPage().UseTemplate(t.Id);p.AddPath(Rect(90,60),new(5,15,90,60),false,true,fillColor:page==0?new(30,60,90):new(240,220,200));Put(p,0,new(10,20,24,24),new(Alpha:173));Put(p,1,new(38,20,24,24));Put(p,2,new(66,20,24,24),new(Alpha:201,Clips:ClipSet.Polygon(Rect(1,.75),transformWithObject:true)));p.AddComposite(outer,new(10,48,24,24));Put(p,0,new(40,48,24,24),new(Transform:new(24,4,0,20,0,0)));}
        return d.BuildPackage();
    }
    static OfdPackageBuilder Change(OfdPackageBuilder source,Action<string,XDocument> change)
    {using var r=Open(source);var p=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);change(n,x);p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}return p;}
    static void CacheIdentity()
    {
        using var r=Open(Document());using var control=Open(Document(true));Same(PageRasterizer.Render(control,1,200,160),PageRasterizer.Render(r,1,200,160));
        var bad=Change(Document(),(n,x)=>{if(x.Root?.Name!=OfdXml.Namespace+"Res")return;var media=x.Root.Element(OfdXml.Namespace+"MultiMedias");if(media==null)return;var masks=media.Elements().Where(v=>v.Attribute("Format")?.Value=="PNG").ToArray();if(masks.Length<3)return;var ma=masks[1];var mb=masks[2];mb.SetAttributeValue("Format","JPEG");mb.RequireElement("MediaFile").Value=ma.RequireElement("MediaFile").Value;});using var broken=Open(bad);Refuse(()=>PageRasterizer.Render(broken,1,200,160));Refuse(()=>PdfExporter.Build(broken));Refuse(()=>SvgPageExporter.Build(broken,1));
    }
    static void PairBudget()
    {
        OfdPackageBuilder Many(int count)
        {var d=new FixedDocumentBuilder(new("mask-pairs"),new(0,0,10,10));var source=d.AddEncodedImage(Png(Raw()),"PNG");var page=d.AddPage();for(var i=0;i<count;i++){var mask=d.AddEncodedImage(Png(Mask()),"PNG");page.AddMaskedImage(source,mask,new(1,1,1,1));}return d.BuildPackage();}
        using var a=Open(Many(256));_=PageRasterizer.Render(a,1,20,20);_=PdfExporter.Build(a);_=SvgPageExporter.Build(a,1);
        using var b=Open(Many(257));foreach(var run in new Action[]{()=>PageRasterizer.Render(b,1,20,20),()=>PdfExporter.Build(b),()=>SvgPageExporter.Build(b,1)})
        {try{run();}catch(InvalidDataException e)when(e.Message.Contains("pair limit",StringComparison.Ordinal)){continue;}throw new Exception("Expected exact masked pair-count refusal");}
    }
    static void BeforeRead()
    {
        foreach(var mask in new[]{false,true})
        {
            using var original=Open(Document());var image=original.GetPage(1).Objects.First(v=>v.ImageMask!=null);var id=mask?image.ImageMask!.Value:image.ResourceId!.Value;var part=original.GetResources().Get(id).DataPath!;var data=Bytes(Document());var found=false;
            for(var at=0;at+46<data.Length;at++)
            {
                if(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at))!=0x02014b50)continue;
                var count=BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at+28));if(at+46+count>data.Length||Encoding.UTF8.GetString(data,at+46,count)!=part)continue;
                var local=(int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at+42));BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at+24),17*1024*1024);BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(local+22),17*1024*1024);found=true;break;
            }
            Eq(true,found);using var reader=OfdReader.Open(new MemoryStream(data,false));Eq(17L*1024*1024,reader.GetPartLength(part));
            foreach(var run in new Action[]{()=>PageRasterizer.Render(reader,1,200,160),()=>PdfExporter.Build(reader),()=>SvgPageExporter.Build(reader,1)})
            {try{run();}catch(InvalidDataException e)when(e.Message.Contains("encoded part limit exceeded before read",StringComparison.Ordinal)){continue;}throw new Exception("Expected declared-length rejection before corrupt payload access");}
        }
    }
    static void SvgWork()
    {
        var source=Png(Raw());var mask=Png(Mask());var d=new FixedDocumentBuilder(new("masked-work"),new(0,0,10,10));var a=d.AddEncodedImage(source,"PNG");var b=d.AddEncodedImage(mask,"PNG");d.AddPage().AddMaskedImage(a,b,new(1,1,8,8));using var reader=Open(d.BuildPackage());
        bool Accept(long cap){try{_=SvgPageExporter.Build(reader,1,new(){MaxWork=cap});return true;}catch(Exception e)when(e is InvalidDataException or ArgumentException){return false;}}
        long low=1,high=64L*1024*1024;Eq(true,Accept(high));while(low<high){var mid=low+(high-low)/2;if(Accept(mid))high=mid;else low=mid+1;}
        Eq(true,low>=BinaryImageMaskDecoder.Decode(source,mask).WorkUnits+64*40+8*16+4096);Eq(true,Accept(low));Eq(false,Accept(low-1));
        using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(reader,1,output,new(){MaxWork=low-1}));Eq(1L,output.Position);Same([7,8],output.ToArray());Refuse(()=>SvgPageExporter.Build(reader,1,new(){MaxWork=0}));Refuse(()=>SvgPageExporter.Build(reader,1,new(){MaxWork=64L*1024*1024+1}));
    }
    static OfdPackageBuilder Scoped(bool control=false)
    {
        using var r=Open(Document(control));var p=new OfdPackageBuilder();var paths=Enumerable.Range(1,r.GetPageCount()).Select(n=>r.GetPagePath(n)).Concat(r.GetDocument().Templates.Select(t=>r.GetTemplatePath(t.Id))).ToHashSet();
        foreach(var n in r.Parts)
        {if(n=="Doc_0/PublicRes.xml"){var x=r.ReadXmlPart(n);x.Root!.SetAttributeValue("BaseLoc","/Doc_0/Res");x.Root.Add(new XElement(r.ReadXmlPart("Doc_0/DocumentRes.xml").Root!.RequireElement("MultiMedias")));p.AddXml("Doc_0/Scoped.xml",x);}else if(n=="Doc_0/DocumentRes.xml"){var x=r.ReadXmlPart(n);x.Root!.Elements(OfdXml.Namespace+"MultiMedias").Remove();p.AddXml(n,x);}else if(n==r.GetDocumentPath()){var x=r.ReadXmlPart(n);x.Descendants(OfdXml.Namespace+"PublicRes").Remove();p.AddXml(n,x);}else if(paths.Contains(n)){var x=r.ReadXmlPart(n);x.Root!.AddFirst(OfdXml.Element("PageRes","/Doc_0/Scoped.xml"));p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}return p;
    }
    static void ScopeFailures()
    {
        foreach(var value in new[]{"999999","1"}){using var r=Open(Change(Scoped(),(n,x)=>{foreach(var image in x.Descendants(OfdXml.Namespace+"ImageObject"))if(image.Attribute("ImageMask")!=null)image.SetAttributeValue("ImageMask",value);}));Refuse(()=>PageRasterizer.Render(r,1,200,160));Refuse(()=>PdfExporter.Build(r));Refuse(()=>OfdMerger.Build([new(r)]));}
        using var a=Open(Scoped());using var b=Open(Scoped(true));var mid=a.GetPage(1).Objects.First(o=>o.ImageMask!=null).ImageMask!.Value;Refuse(()=>a.GetResources().Get(mid));Eq("Image",a.GetPageResources(1).GetMedia(mid).Type);Same(PageRasterizer.Render(b,1,200,160),PageRasterizer.Render(a,1,200,160));
    }
    static void Pipeline()
    {
        using var a=Open(Scoped());using var b=Open(Scoped(true));for(var page=1;page<=2;page++)Same(PageRasterizer.Render(b,page,200,160),PageRasterizer.Render(a,page,200,160));Eq(true,PdfExporter.Build(a).Length>1000);Eq(true,SvgPageExporter.Build(a,1).Length>1000);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"masked.ofd"),Bytes(Scoped()));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"rgba-control.ofd"),Bytes(Scoped(true)));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"source.png"),Png(Raw()));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"mask.png"),Png(Mask()));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"mask-inverse.png"),Png(Mask(true)));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"expected.png"),Png(Expected(Raw())));
    }
    static void Editing()
    {
        using var a=Open(Scoped());using var b=Open(Scoped(true));using var x=Open(new OfdEditor(a).RotatePage(1,90).DuplicatePage(1,3).Build());using var y=Open(new OfdEditor(b).RotatePage(1,90).DuplicatePage(1,3).Build());using var merged=Open(OfdMerger.Build([new(x),new(a)]));using var control=Open(OfdMerger.Build([new(y),new(b)]));Eq(5,merged.GetPageCount());for(var page=1;page<=5;page++){var box=merged.GetPageBox(page);Same(PageRasterizer.Render(control,page,(int)box.Width*2,(int)box.Height*2),PageRasterizer.Render(merged,page,(int)box.Width*2,(int)box.Height*2));Eq(string.Concat(control.GetPageText(page)),string.Concat(merged.GetPageText(page)));}
    }
}
