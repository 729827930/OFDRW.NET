using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Packaging;

try
{
    if(args.Length>0&&args[0]=="create-round-dots")return RoundDotCommands.Run(args);
    if(args.Length>0&&args[0]=="create-glyph-batch")return GlyphBatchCommands.Run(args);
    if(args.Length>0&&args[0]=="create-attached-document")return WriterAttachmentCommands.Run(args);
    if(args.Length>0&&args[0]=="create-image-canvas")return CanvasImageCommands.Run(args);
    if(args.Length>0&&args[0]=="create-reusable-canvas")return CanvasReuseCommands.Run(args);
    if(args.Length>0&&args[0]=="create-text-canvas")return CanvasTextCommands.Run(args);
    if(args.Length>0&&args[0]=="create-directed-canvas")return CanvasDirectionCommands.Run(args);
    if(args.Length>0&&args[0]=="create-aligned-canvas")return CanvasTextAlignmentCommands.Run(args);
    if(args.Length>0&&args[0]=="create-stroked-canvas")return CanvasPenCommands.Run(args);
    if(args.Length>0&&args[0]=="create-vector-canvas")return VectorCanvasCommands.Run(args);
    if(args.Length>0&&args[0]=="create-clipped-canvas")return CanvasClipCommands.Run(args);
    if(args.Length>0&&args[0]is "image-clear-white" or "image-mask" or "create-image-mask-sample")return ImageMaskCommands.Run(args);
    if(args.Length>0&&args[0]=="edit-document-info")return DocumentInfoCommands.Run(args);
    if(args.Length>0&&args[0]=="create-writer-links")return WriterLinkCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-font-bindings" or "embed-fonts" or "create-unembedded-sample")return FontEmbeddingCommands.Run(args);
    if(args.Length>0&&args[0]=="create-navigation-sample")return WriterNavigationCommands.Run(args);
    if(args.Length>0&&args[0]=="inspect-entries")return EntryManifestCommands.Run(args);
    if(args.Length>0&&args[0]=="verify-package")return PackageIntegrityCommands.Run(args);
    if(args.Length>0&&args[0]=="export-part")return PackagePartCommands.Run(args);
    if(args.Length>0&&args[0]=="create-container-sample")return PackageDraftCommands.Run(args);
    if(args.Length>0&&args[0]=="repack-ofd")return PackageRepackCommands.Run(args);
    if(args.Length>0&&args[0]=="import-part")return DraftStreamCommands.Run(args);
    if(args.Length>0&&args[0]=="remove-draft-directory")return DraftDirectoryCommands.Run(args);
    if(args.Length>0&&args[0]=="inspect-directory")return PackageDirectoryCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-archive" or "normalize-archive")return ArchiveCommands.Run(args);
    if(args.Length>0&&args[0]=="export-html")return HtmlExportCommands.Run(args);
    if(args.Length>0&&args[0] is "edit-object-order" or "inspect-object-order" or "create-order-sample")return ObjectOrderCommands.Run(args);
    if(args.Length>0&&args[0]=="export-svg")return SvgExportCommands.Run(args);
    if(args.Length>0&&args[0]=="export-bmp")return BmpExportCommands.Run(args);
    if(args.Length>0&&args[0]=="export-jpeg")return JpegExportCommands.Run(args);
    if(args.Length>0&&args[0]=="export-png")return PngExportCommands.Run(args);
    if(args.Length>0&&args[0]=="convert-images")return ImagePageCommands.Run(args);
    if(args.Length>0&&args[0] is "convert-text"or"export-text")return PlainTextCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-custom-tags"or"edit-custom-tags"or"extract-custom-tag")return CustomTagCommands.Run(args);
    if(args.Length>0&&args[0]=="map-text")return TextMapCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-signatures"or"inspect-signature-chains"or"compare-reference-digests"or"compare-signature-reference-digests")return SignatureReferenceCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-view"or"edit-view")return ViewPreferenceCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-permissions"or"edit-permissions")return PermissionCommands.Run(args);
    if(args.Length>0&&args[0]=="inspect-pdf")return PdfInputCommands.Run(args);
if(args.Length>0&&args[0]=="extract-pdf-text")return PdfTextCommands.Run(args);
if(args.Length>0&&args[0]=="pdf-to-ofd")return PdfOfdCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-ses"or"build-ses")return SesCommands.Run(args);
if(args.Length>0&&args[0]=="inspect-cert")return CertCommands.Run(args);
if(args.Length>0&&args[0]is"sm4-kat"or"sm4-cipher")return Sm4Commands.Run(args);
if(args.Length>0&&args[0]is"sm2-kat"or"sm2-keygen"or"sm2-sign"or"sm2-sign-fixed"or"sm2-verify")return Sm2Commands.Run(args);
if(args.Length>0&&args[0]is"sm2-enc-kat"or"sm2-enc-keygen"or"sm2-encrypt"or"sm2-enc-fixed"or"sm2-decrypt")return Sm2EncCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-sm2-cipher"or"sm2-cipher-wrap"or"sm2-cipher-unwrap")return Sm2CipherCommands.Run(args);
if(args.Length>0&&args[0]is"fek-kat"or"fek-wrap"or"fek-unwrap")return OfdFekCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-decrypt-seed"or"build-decrypt-seed")return OfdDecryptSeedCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-encryptions"or"build-encryptions")return OfdEncryptionsCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-entries-map"or"build-entries-map")return OfdEntriesMapCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-encrypted-ofd"or"encrypt-ofd"or"decrypt-ofd")return OfdDocumentCryptoCommands.Run(args);
if(args.Length>0&&args[0]is"create-ses-seal"or"sign-ofd"or"validate-ofd-signatures")return OfdDocumentSigningCommands.Run(args);
if(args.Length>0&&args[0]is"protect-ofd-integrity"or"verify-ofd-integrity")return OfdIntegrityCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-pem"or"create-sm2-cert"or"create-sm2-crl"or"verify-cert-chain"or"export-sm2-p12"or"inspect-sm2-p12")return OfdCertCommands.Run(args);
if(args.Length>0&&args[0]is"sm2-kx-kat"or"sm2-kx"or"hmac-sm3")return Sm2KeyExchangeCommands.Run(args);
if(args.Length>0&&args[0]is"inspect-signed-data"or"build-signed-data"or"verify-signed-data"or"sign-signed-data")return SignedDataCommands.Run(args);
if(args.Length>0&&args[0]=="inspect-font-subset")return FontSubsetCommands.Run(args);
if(args.Length>0&&args[0]=="subset-fonts")return FontSubsetPackageCommands.Run(args);
if(args.Length>0&&args[0] is "font-collection-info"or"font-extract-face"or"inspect-fonts"or"inspect-font-aliases")return FontCollectionCommands.Run(args);
    if(args.Length>0&&args[0]=="create-direction-sample")return DirectionCommands.Run(args);
    if(args.Length>0&&args[0]=="create-reading-sample")return ReadingCommands.Run(args);
    if(args.Length>0&&args[0]=="create-fitr-sample")return RectangleNavigationCommands.Run(args);
    if(args.Length>0&&args[0]=="inspect-metadata")return MetadataCommands.Inspect(args);
    if(args.Length>0&&args[0]=="merge-pages")return PageMergeCommands.Run(args);
    if(args.Length>0&&args[0]=="merge-ofd")return MergeCommands.Run(args);
    if(args.Length>0&&args[0]=="extract-region")return RegionTextCommands.Run(args);
    if(args.Length>0&&args[0] is "search-source" or "search-source-spans")return SourceSearchCommands.Run(args);
    if(args.Length>0&&args[0]=="search-source-many")return SourceKeywordBatchCommands.Run(args);
    if(args.Length>0&&args[0]=="search-source-pages")return SourcePageSearchCommands.Run(args);
    if(args.Length>0&&args[0]=="find-keyword-positions")return KeywordPositionCommands.Run(args);
    if(args.Length>0&&args[0]=="traverse-text")return TextTraversalCommands.Run(args);
    if(args.Length>0&&args[0]=="layout-table")return TableCommands.Layout(args);
    if(args.Length>0&&args[0]=="create-pattern-sample")return PatternCommands.Run(args);
    if(args.Length>0&&args[0]=="create-affine-composite")return AffineCompositeCommands.Run(args);
    if(args.Length>0&&args[0]=="create-multistop-sample")return MultiStopCommands.Run(args);
    if(args.Length>0&&args[0]=="create-radial-sample")return RadialCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-image-bindings"or"replace-images")return ImageReplacementCommands.Run(args);
    if(args.Length>0&&args[0]=="create-nested-composite")return NestedCompositeCommands.Run(args);
    if(args.Length>0&&args[0] is "create-axial-sample"or"inspect-paints")return AxialCommands.Run(args);
    if(args.Length>0&&args[0]=="create-precision-sample")return PrecisionCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-styles"or"create-style-sample")return StyleCommands.Run(args);
    if(args.Length>0&&args[0] is "create-block-sample"or"inspect-blocks")return PageBlockCommands.Run(args);
    if(args.Length>0&&args[0] is "create-composite"or"create-grouped-sample"or"inspect-composites")return CompositeCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-links"or"edit-links"or"inspect-templates")return LinkCommands.Run(args);
    if(args.Length>0&&args[0] is "inspect-navigation"or"edit-navigation")return NavigationCommands.Run(args);
    if(args.Length>=1&&args[0] is "inspect-attachments" or "extract-attachment" or "edit-attachments")return AttachmentCommands.Run(args);
    if(args.Length>=2&&args[0] is "inspect-annots" or "edit-annots")return AnnotationCommands.Run(args);
    if(args.Length>=4&&args[0]=="edit-ofd")return EditCommands.Edit(args);
    if(args.Length is 3 or 4&&args[0]=="inspect-objects")return EditCommands.InspectObjects(args);
    if(args.Length>=3&&args[0]=="layout-rich")return RichCommands.Layout(args);
    if(args.Length>=4&&args[0]=="layout-text")
    {
        var next=4;Ofdrw.Layout.FlowPage? page=null;
        if(next<args.Length&&!args[next].StartsWith("--",StringComparison.Ordinal))
        {
            if(next+1>=args.Length)throw new ArgumentException("layout-text width requires height.");page=new(OfdXml.ParseNumber(args[next]),OfdXml.ParseNumber(args[next+1]),8,8,8,8);next+=2;
        }
        var keep=false;var variations=false;string? shaping=null;var orphans=1;var widows=1;var options=new HashSet<string>(StringComparer.Ordinal);
        while(next<args.Length)
        {
            var flag=args[next++];if(!options.Add(flag))throw new ArgumentException("Duplicate layout-text option: "+flag);
            if(flag=="--keep-together"){keep=true;continue;}
            if(flag=="--unicode-variations"){variations=true;continue;}
            if(flag=="--shape-simple")
            {if(next>=args.Length||args[next] is not("latn"or"hani"))throw new ArgumentException("--shape-simple requires latn or hani.");shaping=args[next++];continue;}
            if(flag is not("--orphans" or "--widows")||next>=args.Length)throw new ArgumentException("Unknown or incomplete layout-text option: "+flag);
            var value=int.Parse(args[next++],System.Globalization.CultureInfo.InvariantCulture);if(value is <1 or >1000)throw new ArgumentOutOfRangeException(nameof(args),"Layout line minima must be1..1000.");if(flag=="--orphans")orphans=value;else widows=value;
        }
        if(variations&&shaping!=null)throw new ArgumentException("Choose either nominal Unicode variation flow or simple-shaped flow; shaping already handles declared UVS.");
        using var input=File.OpenRead(args[2]);if(input.Length>1024*1024)throw new InvalidDataException("Flow UTF8 input exceeds1MiB.");var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Flow input grew during bounded read.");
        var text=new UTF8Encoding(false,true).GetString(raw);if(text.StartsWith('\uFEFF'))text=text[1..];text=text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n');
        var flow=new Ofdrw.Layout.FlowDocument(page);
        using var font=File.OpenRead(args[1]);var id=flow.AddFont("Caller licensed font",Ofdrw.Font.SfntFont.ReadBoundedBytes(font));foreach(var paragraph in text.Split("\n\n",StringSplitOptions.None))
        {
            var style=new Ofdrw.Layout.ParagraphStyle(id,FirstLineIndent:9,KeepTogether:keep,OrphanLines:orphans,WidowLines:widows);
            if(shaping!=null)flow.AddShapedParagraph(paragraph,style,shaping);else if(variations)flow.AddVariationParagraph(paragraph,style);else flow.AddParagraph(paragraph,style);
        }
        var result=flow.Build();result.Package.Write(args[3]);Console.WriteLine(JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count}));return 0;
    }
    if(args.Length==3&&args[0]=="create-layout-sample")
    {
        var flow=new Ofdrw.Layout.FlowDocument(new(120,100,8,8,8,8));using var font=File.OpenRead(args[1]);var id=flow.AddFont("Ofdrw Layout CJK",Ofdrw.Font.SfntFont.ReadBoundedBytes(font));
        using var asset=typeof(Program).Assembly.GetManifestResourceStream("Ofdrw.Cli.Assets.layout-sample.txt")!;using var reader=new StreamReader(asset,Encoding.UTF8);var paragraphs=reader.ReadToEnd().Split("\n\n",StringSplitOptions.None);
        for(var i=0;i<paragraphs.Length;i++)
        {
            flow.AddParagraph(paragraphs[i],new(id,FirstLineIndent:9));if(i==1)flow.AddImage(PngEncoder.EncodeRgb(2,1,[220,40,20,20,150,210]),width:60);
        }
        IReadOnlyList<string>[] rows=[new[]{"编号","内容","说明"},..Enumerable.Range(1,12).Select(i=>(IReadOnlyList<string>)new[]{i.ToString(System.Globalization.CultureInfo.InvariantCulture),"中文表格自动分页，内容不能丢失。","示例项目 "+i})];
        flow.AddTable(rows,[1,3,2],new(id,Size:4));flow.AddParagraph("分页结束。",new(id));var result=flow.Build();result.Package.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count}));return 0;
    }

    if(args.Length==3 && args[0] is "decode-jpeg" or "decode-bmp" or "decode-png" or "decode-gif" or "decode-tiff")
    {
        using var input=File.OpenRead(args[1]);using var data=new MemoryStream();var buffer=new byte[81920];int read;
        while((read=input.Read(buffer))!=0){if(data.Length+read>32*1024*1024)throw new InvalidDataException("Image byte limit exceeded.");data.Write(buffer,0,read);}
        var bytes=data.ToArray();
        var decoded=args[0] switch{"decode-bmp"=>Ofdrw.Imaging.BmpDecoder.Decode(bytes),"decode-png"=>DecodePng(bytes),"decode-gif"=>DecodeGif(bytes),"decode-tiff"=>DecodeTiff(bytes),_=>DecodeJpeg(bytes)};var png=PngEncoder.EncodeRgba(decoded.Width,decoded.Height,decoded.Rgba);
        static Ofdrw.Imaging.BmpDecodedImage DecodeJpeg(byte[] data){var d=Ofdrw.Imaging.JpegDecoder.Decode(data);return new(d.Width,d.Height,d.Rgba,d.WorkUnits);}
        static Ofdrw.Imaging.BmpDecodedImage DecodeTiff(byte[] data){var d=Ofdrw.Imaging.TiffDecoder.Decode(data);return new(d.Width,d.Height,d.Rgba,d.WorkUnits);}
        static Ofdrw.Imaging.BmpDecodedImage DecodeGif(byte[] data){var d=Ofdrw.Imaging.GifDecoder.Decode(data);return new(d.Width,d.Height,d.Rgba,d.WorkUnits);}
        static Ofdrw.Imaging.BmpDecodedImage DecodePng(byte[] data){var d=Ofdrw.Imaging.PngImage.Decode(data);return new(d.Width,d.Height,d.Rgba,0);}
        using var output=new FileStream(args[2],FileMode.CreateNew,FileAccess.Write);output.Write(png);Console.WriteLine($"Decoded {decoded.Width}x{decoded.Height} image to {Path.GetFullPath(args[2])}");return 0;
    }
    if (args.Length is 3 or 4 && args[0] == "font-probe")
    {
        using var input = File.OpenRead(args[1]); var font = Ofdrw.Font.SfntFont.Load(input);
        if (args[2].Length > 4096) throw new InvalidDataException("Font probe text limit exceeded.");
        var glyphs = new List<object>(); var commands = 0; long decodingWork = 0;
        var outlines = new Dictionary<ushort, Ofdrw.Font.GlyphOutline>();
        foreach (var rune in args[2].EnumerateRunes())
        {
            var gid = font.GetGlyphId(rune.Value);
            if (!outlines.TryGetValue(gid, out var outline))
            {
                outline = font.GetOutline(gid); decodingWork += outline.DecodingWork;
                if (decodingWork > 64 * 1024 * 1024) throw new InvalidDataException("Font probe decoding work limit exceeded.");
                outlines.Add(gid, outline);
            }
            commands += outline.Commands.Count;
            if (commands > 250000) throw new InvalidDataException("Font probe outline limit exceeded.");
            glyphs.Add(new { codePoint = rune.Value, glyphId = gid, outline });
        }
        var shaped = args.Length == 4 && args[3] == "--shape" ? font.ShapeSimpleHorizontal(args[2], font.UnitsPerEm) : null;
        if (args.Length == 4 && args[3] != "--shape") throw new ArgumentException("Unknown font-probe option.");
        Console.WriteLine(JsonSerializer.Serialize(new { font.UnitsPerEm, glyphs, shaped })); return 0;
    }
    if(args.Length==4 && args[0]=="create-image-sample")
    {
        using var fontInput=File.OpenRead(args[1]);using var imageInput=File.OpenRead(args[2]);using var data=new MemoryStream();var buffer=new byte[81920];int read;
        while((read=imageInput.Read(buffer))!=0){if(data.Length+read>32*1024*1024)throw new InvalidDataException("Encoded image byte limit exceeded.");data.Write(buffer,0,read);}
        var document=new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"),Title:"中文图片与字形缩放"),new Box(0,0,120,80));
        var font=document.AddEmbeddedFont("Ofdrw Test CJK",Ofdrw.Font.SfntFont.ReadBoundedBytes(fontInput));var image=document.AddEncodedImage(data.ToArray(),"JPEG");
        document.AddPage().SetArea(new(new Box(0,0,120,80),new Box(0,0,120,80),new Box(4,4,112,72),new Box(1,1,118,78)))
            .AddShapedText("中文绘制测试",new Box(8,4,104,20),font,10,y:13,script:"hani",horizontalScale:.75)
            .AddShapedText("AV office",new Box(8,25,104,15),font,8,y:10,horizontalScale:1.2)
            .AddImage(image,new Box(8,45,50,27));
        document.AddPage().SetArea(new(new Box(20,30,120,80),new Box(25,35,100,65),new Box(30,40,90,55),new Box(21,31,118,78)))
            .AddShapedText("你好世界",new Box(28,36,104,18),font,10,y:13,script:"hani",horizontalScale:.6)
            .AddImage(image,new Box(23,65,60,25),new(Alpha:192,Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 40 0 L 40 25 L 0 25 C"))));
        document.Write(args[3]);Console.WriteLine($"Created {Path.GetFullPath(args[3])}");return 0;
    }
    if (args.Length is 3 or 4 && args[0] == "create-pdf-sample")
    {
        using var fontInput = File.OpenRead(args[1]);
        var document = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "中文矢量 PDF"),new Box(0,0,120,80));
        var font = document.AddEmbeddedFont("Ofdrw Test CJK",Ofdrw.Font.SfntFont.ReadBoundedBytes(fontInput));
        var image = document.AddRgbImage(2,1,[255,0,0,0,255,0]);
        var rgba = document.AddRgbaImage(2,1,[255,0,0,128,0,255,0,128]);
        var dashed = document.AddDrawingParameters(lineWidth:1.5,cap:"Round",join:"Round",dashPattern:[3,2],dashOffset:1);
        document.AddPage().AddShapedText("中文绘制测试",new Box(8,4,104,20),font,10,y:13,script:"hani")
            .AddShapedText("AV office",new Box(8,25,104,15),font,8,y:10)
            .AddPath(PathData.Parse("M 0 10 A 10 10 0 0 1 20 10 A 10 10 0 0 1 0 10 C"),new Box(8,46,24,24),fill:true,strokeColor:new(0,0,0),fillColor:new(0,70,220),style:new(LineWidth:0.5))
            .AddPath(PathData.Parse("M 0 2 L 30 2 L 30 15 L 0 15"),new Box(48,46,40,24),strokeColor:new(0,0,0),style:new(DrawParameter:dashed));
        System.Xml.Linq.XElement Area(string path) => ClipSet.Polygon(PathData.Parse(path)).ToXml().Element(OfdXml.Namespace+"Clip")!.Element(OfdXml.Namespace+"Area")!;
        var union = new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",Area("M 0 0 L 15 0 L 15 20 L 0 20 C"),Area("M 10 0 L 10 20 L 25 20 L 25 0 C")),OfdXml.Element("Clip",Area("M 5 0 L 30 0 L 30 20 L 5 20 C"))));
        var textClip = new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",OfdXml.Element("Text",new System.Xml.Linq.XAttribute("Font",font),new System.Xml.Linq.XAttribute("Size",12),new System.Xml.Linq.XAttribute("Fill",true),new System.Xml.Linq.XAttribute("Stroke",false),OfdXml.Element("TextCode",new System.Xml.Linq.XAttribute("X",0),new System.Xml.Linq.XAttribute("Y",13),new System.Xml.Linq.XAttribute("DeltaX",12),"中文"))))));
        var page2 = document.AddPage(new Box(20,30,120,80)).AddShapedText("你好世界",new Box(28,34,104,18),font,10,y:13,script:"hani")
            .AddPath(PathData.Parse("M 0 0 L 40 0 L 40 20 L 0 20 C"),new Box(28,58,40,20),stroke:false,fill:true,fillColor:new(220,0,0),style:new(Clips:union))
            .AddPath(PathData.Parse("M 0 0 L 40 0 L 40 22 L 0 22 C"),new Box(80,55,40,22),stroke:false,fill:true,fillColor:new(0,70,220),style:new(Clips:textClip))
            .AddImage(image,new Box(28,86,30,12)).AddImage(rgba,new Box(65,86,30,12),new(Alpha:128,Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 15 0 L 15 12 L 0 12 C"))));
        if(args.Length==4)
        {
            using var input=File.OpenRead(args[3]);using var imageBytes=new MemoryStream();var buffer=new byte[81920];int read;
            while((read=input.Read(buffer))!=0){if(imageBytes.Length+read>32*1024*1024)throw new InvalidDataException("Encoded image byte limit exceeded.");imageBytes.Write(buffer,0,read);}var encoded=imageBytes.ToArray();
            var jpeg=document.AddEncodedImage(encoded,"JPEG");page2.AddImage(jpeg,new Box(102,86,30,12));
        }
        document.Write(args[2]);Console.WriteLine($"Created {Path.GetFullPath(args[2])}");return 0;
    }
    if (args.Length == 3 && args[0] == "create-drawing")
    {
        var document = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "中文绘制测试"), new Box(0, 0, 120, 80));
        using var fontInput = File.OpenRead(args[1]); var font = document.AddEmbeddedFont("OfdrwTestCJK-Regular", Ofdrw.Font.SfntFont.ReadBoundedBytes(fontInput));
        var image = document.AddRgbImage(2, 1, [255, 0, 0, 0, 255, 0]);
        document.AddPage().AddShapedText("中文绘制测试", new Box(8, 4, 104, 20), font, 10, y: 13, script: "hani")
            .AddShapedText("AV office", new Box(8, 25, 104, 15), font, 8, y: 10)
            .AddPath(PathData.Parse("M 0 10 B 0 0 20 0 20 10 Q 10 24 0 10 C"), new Box(8, 46, 22, 25), stroke: false, fill: true, fillColor: new(0, 70, 220))
            .AddImage(image, new Box(50, 48, 40, 20));
        document.Write(args[2]); Console.WriteLine($"Created {Path.GetFullPath(args[2])}"); return 0;
    }
    if (args.Length>=6 && args[0] == "render")
    {
        var quadrantRoundStrokes=false;var rule=StrokeBoundaryRule.DeviceSpace;var background=new Rgba(255,255,255);var textAdvances=TextAdvanceMode.DeclaredOffsets;var imageSources=ImageSourceMode.RejectSubstitution;var flags=new HashSet<string>(StringComparer.Ordinal);
        if(args.Length>16||(args.Length-6)%2!=0)throw new ArgumentException("Invalid/incomplete render options.");
        for(var i=6;i<args.Length;i+=2)
        {
            if(!flags.Add(args[i]))throw new ArgumentException("Duplicate render option.");
            switch(args[i])
            {
                case "--round-strokes":quadrantRoundStrokes=args[i+1]switch{"legacy"=>false,"quadrants"=>true,_=>throw new ArgumentException("Round strokes must be legacy or quadrants.")};break;
                case "--stroke-boundaries":rule=args[i+1]switch{"device"=>StrokeBoundaryRule.DeviceSpace,"source"=>StrokeBoundaryRule.SourceSpace,_=>throw new ArgumentException("Stroke boundaries must be device or source.")};break;
                case "--image-source":imageSources=ImageSourceArguments.Parse(args[i+1]);break;
                case "--background":background=BackgroundColorText.Parse(args[i+1]);break;
                case "--missing-deltax":textAdvances=TextAdvanceArguments.Parse(args[i+1]);break;
                default:throw new ArgumentException("Unknown render option.");
            }
        }
        using var reader = OfdReader.Open(args[1]);
        var page = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
        var width = int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture); var height = int.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
        var png = PngEncoder.EncodeRgb(width, height, PageRasterizer.RenderWithOptions(reader,page,width,height,new(StrokeBoundaries:rule){QuadrantRoundStrokes=quadrantRoundStrokes,Background=background,TextAdvances=textAdvances,ImageSources=imageSources}));
        using var output = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write); output.Write(png);
        Console.WriteLine($"Rendered {Path.GetFullPath(args[5])}"); return 0;
    }
    if (args.Length == 4 && args[0] == "create-measured")
    {
        var document = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "Measured embedded font"));
        using var fontInput = File.OpenRead(args[1]);
        var font = document.AddEmbeddedFont("EmbeddedFont", Ofdrw.Font.SfntFont.ReadBoundedBytes(fontInput));
        document.AddPage().AddText(args[3], new Box(10, 10, 180, 30), font, 10);
        document.Write(args[2]);
        Console.WriteLine($"Created {Path.GetFullPath(args[2])}"); return 0;
    }
    if (args.Length == 6 && args[0] == "render-polygons")
    {
        using var reader = OfdReader.Open(args[1]);
        var page = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
        var width = int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture); var height = int.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
        var png = PngEncoder.EncodeRgb(width, height, PolygonRasterizer.Render(reader, page, width, height));
        using var output = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write); output.Write(png);
        Console.WriteLine($"Rendered filled polygon preview {Path.GetFullPath(args[5])}"); return 0;
    }
    if (args.Length >= 3 && args[0] is "convert-pdf" or "convert-to-pdf")
    {
        return PdfPageCommands.Run(args);
    }
    if (args.Length == 2 && args[0] == "create-graphics")
    {
        var document = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "Native mixed graphics"));
        var font = document.AddFont("Noto Sans CJK SC");
        var image = document.AddRgbImage(2, 1, [255, 0, 0, 0, 255, 0]);
        var header = document.AddTemplate("Header", new Box(0, 0, 210, 297));
        header.AddText("OFDRW.NET", new Box(20, 10, 150, 10), font, 5);
        document.AddPage().UseTemplate(header.Id, LayerType.Background)
            .AddText("文字、路径、图片 / Mixed objects", new Box(20, 30, 170, 10), font, 4)
            .AddPath(PathData.Parse("M 0 0 L 60 0 L 60 20 L 0 20 C"), new Box(20, 50, 60, 20),
                fill: true, strokeColor: new RgbColor(0, 0, 0), fillColor: new RgbColor(30, 120, 220), style: new(LineWidth: 0.5))
            .AddImage(image, new Box(20, 90, 80, 40));
        document.Write(args[1]);
        Console.WriteLine($"Created {Path.GetFullPath(args[1])}");
        return 0;
    }
    if (args.Length == 2 && args[0] == "create")
    {
        var document = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"),
            Title: "OFDRW.NET native sample", Creator: "OFDRW.NET", CreatorVersion: "0.1.0"));
        var font = document.AddFont("Noto Sans CJK SC", "sans-serif");
        document.AddPage().AddText("你好，OFD / Hello .NET", new Box(20, 20, 170, 12), font, 5,
            advances: Enumerable.Repeat(5d, "你好，OFD / Hello .NET".Length - 1).ToArray());
        document.AddPage(new Box(0, 0, 148, 210)).AddText("Page 2", new Box(20, 20, 100, 10), font, 4,
            advances: [4, 4, 4, 4, 4]);
        document.Write(args[1]);
        Console.WriteLine($"Created {Path.GetFullPath(args[1])}");
        return 0;
    }

    if (args.Length >= 2 && args[0] == "inspect")
    {
        var options = new OfdParsingOptions();
        foreach (var option in args.Skip(2)) options = option switch
        {
            "--legacy-namespace" => options with { AllowLegacyNamespace = true },
            "--strict-dates" => options with { AllowNonPaddedDates = false },
            _ => throw new ArgumentException($"Unknown inspect option: {option}.")
        };
        using var reader = OfdReader.Open(args[1], parsing: options);
        var documents = Enumerable.Range(0, reader.Root.Documents.Count).Select(i => new
        {
            info = reader.Root.Documents[i].Info,
            path = reader.GetDocumentPath(i),
            pageCount = reader.GetPageCount(i),
            text = reader.ExtractText(i),
            templateCount = reader.GetDocument(i).Templates.Count
        }).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new { reader.Root.Version, reader.Root.DocType, documents },
            new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    Console.Error.WriteLine("Usage: remove-draft-directory <input.ofd> <parent-directory> <direct-child-name> <new.ofd> | inspect-image-bindings <input.ofd> | replace-images <plan.json> <new.ofd> <input.ofd> | create-directed-canvas <new.ofd> <caller-licensed-font> | export-jpeg input.ofd new.zip [--quality 1..100] [page/rotation/background options] | create-round-dots <new.ofd> <caller-licensed-cjk.otf> | create-glyph-batch <licensed-font> <new.ofd> [--nominal-control] | create-attached-document <licensed-font> <plan.json> <new.ofd> <explicit-payload ...> | create-aligned-canvas <new.ofd> <caller-licensed-font> [--position-control] | create-stroked-canvas <new.ofd> <caller-licensed-cjk.otf> | create-writer-links <caller-licensed-font> <new.ofd> [--body-only] [--grouped] | create-navigation-sample <caller-licensed-font> <new.ofd> [--body-only] | inspect-archive <input.ofd> [--rules R1,R2,...] | normalize-archive <input.ofd> <output.ofd> [--strict] [--prune-orphans] [--remove-permissions] | export-html <input.ofd> <new.html> [--pages 1,2,...] [--document N] [--width PX] [--flatten-annotations] | export-svg <input.ofd> <new.zip> [--pages 1,2,...] [--document N] | inspect-pdf <input.pdf> | extract-pdf-text <input.pdf> | pdf-to-ofd <input.pdf> <new.ofd> [font] | inspect-entries <input.ofd-or-zip> | verify-package <input.zip-or-ofd> [--max-total-bytes N] | export-part <input.zip-or-ofd> <part-location> <new-file> [--max-bytes N] | create-container-sample <licensed-font> <new.ofd> [--baseline|--cached-xml] | repack-ofd <input.ofd> <new.ofd> [--legacy-entry-names gbk] | inspect-directory <input.zip-or-ofd> [package-directory] | merge-pages <plan.json> <new.ofd> <explicit-input.ofd> [more...] | convert-pdf <input.ofd> <new.pdf> [--pages 1,2,...] [--document N] [--flatten-annotations] [--embed-attachments] [--embed-custom-tags] [--namespace-bookmarks] | export-png <input.ofd> <new.zip> [--pages 1,2,...] [--document N] [--ppm N] [--rotation 0|90|180|270] [--index-base page|sequence] [--background RRGGBB] | convert-images <new.ofd> <png-jpeg-bmp-static-gif-tiff> [more...] [--page W H] [--ppm N] [--normalize-png] [--apply-jpeg-exif-orientation] [--expand-tiff-pages] | convert-text <licensed-font> <new.ofd> <unicode.txt> [more.txt...] [--page W H] [--size MM] | export-text <input.ofd> <new.txt> [pages1,2,...] [--document N] [--objects id,id,...] [--include-templates-and-composites] | inspect-custom-tags <source.ofd> [document] | edit-custom-tags <plan.json> <new.ofd> <source.ofd> [explicit-xml...] | extract-custom-tag <source.ofd> <entry> <new.xml> [document] [--schema] | map-text <plan.json> <new.ofd> <input.ofd> | inspect-signatures <input.ofd> [one-based-document-number] | compare-reference-digests <input.ofd> <untrusted-references.xml> | compare-signature-reference-digests <input.ofd> [one-based-document-number] | inspect-view <input.ofd> [one-based-document-number] | edit-view <plan.json> <new.ofd> <input.ofd> | inspect-permissions <input.ofd> [one-based-document-number] | edit-permissions <plan.json> <new.ofd> <input.ofd> | create-fitr-sample <licensed-font> <new.ofd> [--body-only] | create-reading-sample <licensed-font> <new.ofd> [--position-control] | decode-png <input.png> <new.png> | create-direction-sample <licensed-font> <new.ofd> [--affine-control] | inspect-metadata <input.ofd> [document] | search-source-many <input.ofd> <plan.json> | search-source-spans <input.ofd> <page> <x> <y> <width> <height> <keyword> [document] [--include-templates] | search-source <input.ofd> <page> <x> <y> <width> <height> <keyword> [document] [--include-templates] | inspect-font-subset <input.ofd> [document] | subset-fonts <input.ofd> <new.ofd> | inspect-font-aliases <input.ofd> [document] | inspect-fonts <input.ofd> [document] | font-collection-info <collection.ttc-or-otc> | font-extract-face <collection> <new.ttf-or-otf> <zero-based-index> | extract-region <input.ofd> <page> <x> <y> <width> <height> [document] [--include-templates] | create-pattern-sample <new.ofd> [caller-licensed-font] | create-affine-composite <new.ofd> [caller-licensed-font] | create-multistop-sample <new.ofd> [caller-licensed-font] | create-radial-sample <new.ofd> [caller-licensed-font] | create-nested-composite <new.ofd> [caller-licensed-font] | create-axial-sample <new.ofd> [caller-licensed-font] | inspect-paints <input.ofd> | create-precision-sample <new.ofd> [caller-licensed-font] | create-style-sample <new.ofd> [caller-licensed-font] | inspect-styles <input.ofd> [document] | create-grouped-sample <new.ofd> [caller-licensed-font] | create-block-sample <new.ofd> [caller-licensed-font] | inspect-blocks <input.ofd> [document] [--strict-blocks] | create-composite <new.ofd> [caller-licensed-font] | inspect-composites <input.ofd> [document] | inspect-templates <input.ofd> [document] | inspect-links <input.ofd> [document] | edit-links <plan.json> <new.ofd> <input.ofd> | inspect-navigation <input.ofd> [document] | edit-navigation <plan.json> <new.ofd> <input.ofd> | inspect-attachments <input.ofd> [document] | extract-attachment <input.ofd> <id> <new.file> [document] | edit-attachments <plan.json> <new.ofd> <input.ofd> [explicit-payload ...] | inspect-annots <input.ofd> | edit-annots <plan.json> <new.ofd> <input.ofd> [explicit-image.png|jpg|bmp|gif|tif ...] | inspect-objects <input.ofd> <page> [document] | edit-ofd <plan.json> <new.ofd> <base.ofd> [insert-sources...] | layout-rich <utf8.json> <new.ofd> [explicit-font ...] | layout-text <font> <utf8.txt> <new.ofd> [width height] [--unicode-variations|--shape-simple latn|hani] [--keep-together] [--orphans N] [--widows N] | create-layout-sample <font> <new.ofd> | merge-ofd <new.ofd> <input.ofd> [more.ofd ...] [--metadata-source source[:document]] | create-image-sample <font> <image.jpg> <new.ofd> | decode-tiff <input.tif> <new.png> | decode-gif <input.gif> <new.png> | decode-bmp <input.bmp> <new.png> | decode-jpeg <input.jpg> <new.png> | create-pdf-sample <font> <new.ofd> [jpeg] | font-probe <font> <text> [--shape] | create-drawing <font> <new.ofd> | render <file.ofd> <page> <width> <height> <new.png> [--stroke-boundaries device|source] [--round-strokes legacy|quadrants] [--background RRGGBB] | create|create-graphics <new.ofd> | create-measured <font.ttf> <new.ofd> <text> | inspect <file.ofd> [--legacy-namespace] [--strict-dates] | inspect-ses <seal-or-signature.dat> [--signature] | build-ses <input.dat> [outFile.der] [--signature] | inspect-cert <certificate.der> | inspect-signed-data <signed-data.der> | build-signed-data <plaintextFile> <signatureFile> <certFile> [outFile.der] | verify-signed-data <originalFile> <signedValue.der> | sign-signed-data <originalFile> <privateKeyHex> <certFile> [outFile.der] [--base64] [--k=<kHex>] | sm4-kat | sm4-cipher <encrypt|decrypt> <keyHex> <ivHex> <dataHex> | sm2-kat | sm2-keygen | sm2-sign <privHex> <msgHex> [idHex] | sm2-sign-fixed <privHex> <msgHex> <kHex> [idHex] | sm2-verify <pubHex> <msgHex> <sigHex> [idHex] | sm2-enc-kat | sm2-enc-keygen | sm2-encrypt <pubHex> <msgHex> | sm2-enc-fixed <pubHex> <msgHex> <kHex> | sm2-decrypt <privHex> <cipherHex> | fek-kat | fek-wrap password <password> <fekHex> <ivHex> <userName> [userType] | fek-wrap cert <pubHex> <fekHex> <ivHex> <userCertHex> <userName> [userType] [--k=<kHex>] | fek-unwrap password <password> <ivHex> <encryptedWkHex> | fek-unwrap cert <privHex> <ivHex> <encryptedWkHex> | inspect-decrypt-seed <input.dat> | build-decrypt-seed <input.json> [out.dat] | inspect-encryptions <input.xml> | build-encryptions <input.json> [out.xml] | inspect-entries-map <input.xml> | build-entries-map <input.json> [out.xml] | inspect-encrypted-ofd <input.ofd> | encrypt-ofd <input.ofd> <out.ofd> <spec.json> | decrypt-ofd <input.ofd> <out.ofd> <spec.json> | create-ses-seal <spec.json> <out.der> [--k=<kHex>] | sign-ofd <input.ofd> <out.ofd> <spec.json> [--k=<kHex>] | validate-ofd-signatures <input.ofd> [docIndex] [--skip-seal] | protect-ofd-integrity <input.ofd> <out.ofd> <spec.json> [--k=<kHex>] | verify-ofd-integrity <input.ofd> [--trust-anchor=...] | inspect-pem <file.pem> | create-sm2-cert <spec.json> <out> [--pem] | create-sm2-crl <spec.json> <out> [--pem] | verify-cert-chain <leaf> <trustAnchor> | export-sm2-p12 <key.pem> <cert> <password> <out.p12> | inspect-sm2-p12 <in.p12> <password> | sm2-kx-kat | sm2-kx <spec.json> [--out=<path>] | hmac-sm3 <keyHex> <dataHex> | find-keyword-positions <input.ofd> <keyword> [--pages=1,2,...] | render-polygons <file.ofd> <page> <width> <height> <new.png>");
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or FormatException or OverflowException or KeyNotFoundException or NotSupportedException or System.Xml.XmlException or JsonException)
{
    Console.Error.WriteLine(error is NotSupportedException ? "Unsupported: " + error.Message : error.Message);
    return 1;
}
