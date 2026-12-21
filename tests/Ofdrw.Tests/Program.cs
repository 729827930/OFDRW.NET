using System.Diagnostics;
using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

var tests = new (string Name, Action Run)[]
{
    ("box parsing is invariant and accepts XML whitespace", BoxCulture),
    ("invalid geometry and IDs are rejected", InvalidBasicTypes),
    ("DTD and external entities are rejected", XmlDtd),
    ("XML document character bound is enforced", XmlLimit),
    ("foreign namespace cannot masquerade as OFD", XmlNamespace),
    ("OFD version doc type and multiple entries round trip", RootModel),
    ("package paths resolve relative absolute and parent locations", RelativePaths),
    ("package paths reject root escape and OS or URI paths", UnsafePaths),
    ("ZIP entry names reject traversal and ambiguous aliases", UnsafeZipEntries),
    ("duplicate ZIP entry is rejected", DuplicateZip),
    ("ZIP directory entries are accepted without extraction", DirectoryEntries),
    ("archive byte limit handles nonseekable input", ArchiveLimit),
    ("entry count size and aggregate limits are enforced", EntryLimits),
    ("package XML character bound is enforced", PackageXmlLimit),
    ("package lookup is case sensitive and missing parts fail", CaseSensitiveLookup),
    ("package input ownership and disposed behavior are explicit", StreamOwnership),
    ("upstream XML fixture metadata page text resources are readable", UpstreamFixture),
    ("writer output independently contains valid IDs resources and page paths", WriterStructure),
    ("Chinese XML escaping two page boxes and scalar advances round trip", WriterRoundTrip),
    ("package generation is deterministic for the same document", DeterministicOutput),
    ("multi document selection resolves relocated and rooted pages", MultipleDocuments),
    ("nested PageBlock text keeps XML order", NestedPageText),
    ("blank pages have no text", BlankPage),
    ("undeclared template references fail explicitly", TemplateArea),
    ("missing default area uses documented A4 fallback", DefaultArea),
    ("page XML snapshot retains unknown nodes and resists external mutation", PageSnapshot),
    ("one based page and document indexes reject invalid values", ReaderIndexes),
    ("writer rejects missing fonts bad geometry size and advances", WriterValidation),
    ("file generation protects existing targets and cleans temporary files", AtomicFileWrite),
    ("incomplete XML and missing package parts fail", IncompleteDocuments),
    ("builder clones binary data and refuses duplicate or unsafe parts", BuilderParts),
    ("finite numbers including tiny dimensions serialize losslessly without exponents", NumberPrecision),
    ("default value types cannot generate zero IDs or zero boxes", DefaultValueTypes),
    ("ZIP central directory counts are checked before entry materialization", DirectoryCounts),
    ("ZIP preflight and BCL cannot select different EOCD records", AmbiguousEndRecord),
    ("ZIP64 and multidisk ZIP are explicitly unsupported", UnsupportedZip)
}.Concat(IncrementTests.Cases).Concat(ThirdTests.Cases).Concat(DrawingTests.Cases).Concat(FourthTests.Cases).Concat(FifthTests.Cases).Concat(SixthTests.Cases).Concat(SeventhTests.Cases).Concat(EighthTests.Cases).Concat(NinthTests.Cases).Concat(TenthTests.Cases).Concat(EleventhTests.Cases).Concat(TwelfthTests.Cases).Concat(ThirteenthTests.Cases).Concat(FourteenthTests.Cases).Concat(FifteenthTests.Cases).Concat(SixteenthTests.Cases).Concat(SeventeenthTests.Cases).Concat(EighteenthTests.Cases).Concat(NineteenthTests.Cases).Concat(TwentiethTests.Cases).Concat(TwentyFirstTests.Cases).Concat(TwentySecondTests.Cases).Concat(TwentyThirdTests.Cases).Concat(TwentyFourthTests.Cases).Concat(TwentyFifthTests.Cases).Concat(TwentySixthTests.Cases).Concat(TwentySeventhTests.Cases).Concat(TwentyEighthTests.Cases).Concat(TwentyNinthTests.Cases).Concat(ThirtiethTests.Cases).Concat(ThirtyFirstTests.Cases).Concat(ThirtyThirdTests.Cases).Concat(ThirtyFourthTests.Cases).Concat(ThirtyFifthTests.Cases).Concat(ThirtySixthTests.Cases).Concat(ThirtySeventhTests.Cases).Concat(ThirtyEighthTests.Cases).Concat(ThirtyNinthTests.Cases).Concat(FortiethTests.Cases).Concat(FortyFirstTests.Cases).Concat(FortySecondTests.Cases).Concat(FortyThirdTests.Cases).Concat(FortyFourthTests.Cases).Concat(FortyFifthTests.Cases).Concat(FortySixthTests.Cases).Concat(FortySeventhTests.Cases).Concat(FortyEighthTests.Cases).Concat(FortyNinthTests.Cases).Concat(FiftiethTests.Cases).Concat(FiftyFirstTests.Cases).Concat(FiftySecondTests.Cases).Concat(FiftyThirdTests.Cases).Concat(FiftyFourthTests.Cases).Concat(FiftyFifthTests.Cases).Concat(FiftySixthTests.Cases).Concat(FiftySeventhTests.Cases).Concat(FiftyEighthTests.Cases).Concat(FiftyNinthTests.Cases).Concat(SixtiethTests.Cases).Concat(SixtyFirstTests.Cases).Concat(SixtySecondTests.Cases).Concat(SixtyFourthTests.Cases).Concat(SixtyFifthTests.Cases.Concat(SixtySixthTests.Cases).Concat(SixtySeventhTests.Cases).Concat(SixtyEighthTests.Cases).Concat(SixtyNinthTests.Cases).Concat(SeventiethTests.Cases).Concat(SeventyFirstTests.Cases).Concat(SeventySecondTests.Cases).Concat(SeventyFourthTests.Cases).Concat(SeventyFifthTests.Cases).Concat(SeventySixthTests.Cases).Concat(SeventySeventhTests.Cases).Concat(SeventyEighthTests.Cases).Concat(SeventyNinthTests.Cases).Concat(EightiethTests.Cases).Concat(EightyFirstTests.Cases).Concat(EightySecondTests.Cases).Concat(EightyThirdTests.Cases).Concat(EightyFourthTests.Cases).Concat(EightyFifthTests.Cases).Concat(EightySixthTests.Cases).Concat(EightyEighthTests.Cases).Concat(EightyNinthTests.Cases).Concat(NinetiethTests.Cases).Concat(NinetyFirstTests.Cases).Concat(NinetySecondTests.Cases).Concat(NinetyThirdTests.Cases).Concat(NinetyFifthTests.Cases).Concat(NinetySixthTests.Cases).Concat(NinetySeventhTests.Cases).Concat(NinetyEighthTests.Cases).Concat(NinetyNinthTests.Cases).Concat(HundredthTests.Cases).Concat(HundredFirstTests.Cases).Concat(HundredSecondTests.Cases).Concat(HundredFourthTests.Cases).Concat(HundredFifthTests.Cases).Concat(HundredSeventhTests.Cases).Concat(HundredEighthTests.Cases).Concat(HundredNinthTests.Cases).Concat(HundredNinthContinuationTests.Cases).Concat(HundredTenthTests.Cases).Concat(HundredEleventhTests.Cases).Concat(HundredTwelfthTests.Cases).Concat(HundredThirteenthTests.Cases).Concat(HundredFourteenthTests.Cases).Concat(HundredFifteenthTests.Cases).Concat(HundredSixteenthTests.Cases).Concat(HundredEighteenthTests.Cases).Concat(HundredNineteenthTests.Cases).Concat(HundredTwentiethTests.Cases).Concat(HundredTwentyThirdTests.Cases).Concat(ObjectOrderTests.Cases).Concat(FontEmbeddingTests.Cases)).ToArray();

tests=tests.Concat(DocumentInfoEditorTests.Cases).ToArray();
tests=tests.Concat(VectorCanvasTests.Cases).ToArray();
tests=tests.Concat(CanvasClipTests.Cases).ToArray();
tests=tests.Concat(CanvasCurveClipTests.Cases).ToArray();
tests=tests.Concat(ImageMaskTests.Cases).ToArray();
tests=tests.Concat(PositionedParagraphTests.Cases).ToArray();
tests=tests.Concat(PositionedImageTests.Cases).ToArray();
tests=tests.Concat(CanvasPenTests.Cases).ToArray();
tests=tests.Concat(StrokePrecisionTests.Cases).ToArray();
tests=tests.Concat(StrokeBoundaryTests.Cases).ToArray();
tests=tests.Concat(PngBackgroundTests.Cases).ToArray();
tests=tests.Concat(FlowImageBlockTests.Cases).ToArray();
tests=tests.Concat(DraftStreamImportTests.Cases).ToArray();
tests=tests.Concat(SourcePageSearchTests.Cases).ToArray();
tests=tests.Concat(TextTraversalTests.Cases).ToArray();
tests=tests.Concat(BmpExportTests.Cases).ToArray();
tests=tests.Concat(CanvasImageTests.Cases).ToArray();
tests=tests.Concat(CanvasReuseTests.Cases).ToArray();
tests=tests.Concat(CanvasTextTests.Cases).ToArray();
tests=tests.Concat(PdfGlyphIsolationTests.Cases).ToArray();
tests=tests.Concat(PdfRedundantClipTests.Cases).ToArray();
tests=tests.Concat(CanvasTextAlignmentTests.Cases).ToArray();
tests=tests.Concat(CanvasDirectionTests.Cases).ToArray();
tests=tests.Concat(PngAdam7Tests.Cases).ToArray();
tests=tests.Concat(PngNormalizationTests.Cases).ToArray();
tests=tests.Concat(PositionedUnderlineTests.Cases).ToArray();
tests=tests.Concat(EntryManifestTests.Cases).ToArray();
tests=tests.Concat(WriterAttachmentTests.Cases).ToArray();
tests=tests.Concat(TotalPageTextTests.Cases).ToArray();
tests=tests.Concat(GlyphBatchTests.Cases).ToArray();
tests=tests.Concat(GlyphClusterPositionTests.Cases).ToArray();
tests=tests.Concat(RoundDotTests.Cases).ToArray();
tests=tests.Concat(MissingAdvanceTests.Cases).ToArray();
tests=tests.Concat(PdfRoundDotTests.Cases).ToArray();
tests=tests.Concat(PdfCurveDotTests.Cases).ToArray();
tests=tests.Concat(SvgAxialTests.Cases).ToArray();
tests=tests.Concat(SvgPatternTests.Cases).ToArray();
tests=tests.Concat(SvgDiagonalTests.Cases).ToArray();
tests=tests.Concat(SvgRadialTests.Cases).ToArray();
tests=tests.Concat(ZeroSegmentTests.Cases).ToArray();
tests=tests.Concat(SvgExtentTests.Cases).ToArray();
tests=tests.Concat(PageCompositeScopeTests.Cases).ToArray();
tests=tests.Concat(AxialParameterTests.Cases).ToArray();
tests=tests.Concat(ImageInheritedPaintTests.Cases).ToArray();
tests=tests.Concat(MonoColourMetadataTests.Cases).ToArray();
tests=tests.Concat(RadialParameterTests.Cases).ToArray();
tests=tests.Concat(SvgTextClipTests.Cases).ToArray();
tests=tests.Concat(SvgStrokeClipTests.Cases).ToArray();
tests=tests.Concat(XyzDefaultAxesTests.Cases).ToArray();
tests=tests.Concat(CollectionMonoMetadataTests.Cases).ToArray();
tests=tests.Concat(BmpIndexedTests.Cases).ToArray();
tests=tests.Concat(BmpBitfieldTests.Cases).ToArray();
tests=tests.Concat(ImageInheritedRadialTests.Cases).ToArray();
tests=tests.Concat(SvgRadialExtentTests.Cases).ToArray();
tests=tests.Concat(SvgRadialHoleTests.Cases).ToArray();
tests=tests.Concat(PaintMetadataCacheTests.Cases).ToArray();
tests=tests.Concat(ParagraphMarginTests.Cases).ToArray();
tests=tests.Concat(CanvasRotationTests.Cases).ToArray();
tests=tests.Concat(SupersampleReductionTests.Cases).ToArray();
tests=tests.Concat(OverlayNavigationTests.Cases).ToArray();
tests=tests.Concat(JpegAnnotationTests.Cases).ToArray();
tests=tests.Concat(RasterAnnotationTests.Cases).ToArray();
tests=tests.Concat(PathAppearanceTests.Cases).ToArray();
tests=tests.Concat(HighlightAnnotationTests.Cases).ToArray();
tests=tests.Concat(Cmap10Tests.Cases).ToArray();
tests=tests.Concat(DocumentImageMaskTests.Cases).ToArray();
tests=tests.Concat(PositionedReplacementTests.Cases).ToArray();
tests=tests.Concat(BilevelTiffTests.Cases).ToArray();
tests=tests.Concat(Group4TiffTests.Cases).ToArray();
tests=tests.Concat(T4TiffTests.Cases).ToArray();
tests=tests.Concat(JpegExportTests.Cases).ToArray();
tests=tests.Concat(ExifOrientationTests.Cases).ToArray();
tests=tests.Concat(LegacyZipNamesTests.Cases).ToArray();
tests=tests.Concat(PngWideTests.Cases).ToArray();
tests=tests.Concat(PngAlpha16Tests.Cases).ToArray();
tests=tests.Concat(PngSrgbTests.Cases).ToArray();
tests=tests.Concat(PngIccTests.Cases).ToArray();
tests=tests.Concat(ImageSubstitutionTests.Cases).ToArray();
tests=tests.Concat(PaletteTiffTests.Cases).ToArray();
tests=tests.Concat(UnpaintedTextTests.Cases).ToArray();
tests=tests.Concat(OrientedTiffTests.Cases).ToArray();
tests=tests.Concat(LegacyKernTests.Cases).ToArray();
tests=tests.Concat(SinglePositionTests.Cases).ToArray();
tests=tests.Concat(PageFitTests.Cases).ToArray();
tests=tests.Concat(SvgObjectLinkTests.Cases).ToArray();
tests=tests.Concat(AnnotationFitTests.Cases).ToArray();
tests=tests.Concat(RleBmpTests.Cases).ToArray();
tests=tests.Concat(VariationCmapTests.Cases).ToArray();
tests=tests.Concat(VariationFlowTests.Cases).ToArray();
tests=tests.Concat(TiffDocumentTests.Cases).ToArray();
tests=tests.Concat(AttachmentMergeTests.Cases).ToArray();
tests=tests.Concat(RichVariationTests.Cases).ToArray();
tests=tests.Concat(AnnotationContextTests.Cases).ToArray();
tests=tests.Concat(CanvasRasterTests.Cases).ToArray();
tests=tests.Concat(SvgContextTests.Cases).ToArray();

// Optional developer subset: the default invocation still executes every case.
tests=tests.Concat(IdentityMergeTests.Cases).ToArray();
tests=tests.Concat(XmlCacheTests.Cases).ToArray();
tests=tests.Concat(DraftDirectoryRemovalTests.Cases).ToArray();
tests=tests.Concat(MultiCodeAnnotationTests.Cases).ToArray();
tests=tests.Concat(XmlDirectoryFlushTests.Cases).ToArray();
tests=tests.Concat(ShapedFlowTests.Cases).ToArray();
tests=tests.Concat(ImageReplacementTests.Cases).ToArray();
tests=tests.Concat(SplitTableTests.Cases).ToArray();
tests=tests.Concat(SplitContentTableTests.Cases).ToArray();
tests=tests.Concat(ShapedTableTests.Cases).ToArray();
tests=tests.Concat(ObjectImageTests.Cases).ToArray();
tests=tests.Concat(MaskedImageReplacementTests.Cases).ToArray();
tests=tests.Concat(RgbaTiffTests.Cases).ToArray();
tests=tests.Concat(GrayAlphaTiffTests.Cases).ToArray();
tests=tests.Concat(TextCodeEditorTests.Cases).ToArray();
tests=tests.Concat(CompositionShapingTests.Cases).ToArray();
tests=tests.Concat(MultiHeaderTableTests.Cases).ToArray();
tests=tests.Concat(DecompositionClusterTests.Cases).ToArray();
tests=tests.Concat(ExpandedScalarTextTests.Cases).Concat(OverlapClusterTextTests.Cases).ToArray();
tests=tests.Concat(Gray16TiffTests.Cases).ToArray();
tests=tests.Concat(ReadingDirectionReplacementTests.Cases).ToArray();
tests=tests.Concat(PathCollectionAnnotationTests.Cases).ToArray();
tests=tests.Concat(GroupedPathCollectionTests.Cases).ToArray();
tests=tests.Concat(PdfScopedNavigationTests.Cases).ToArray();
tests=tests.Concat(PortableArchiveTests.Cases).ToArray();
tests=tests.Concat(StampAnnotationTests.Cases).ToArray();
tests=tests.Concat(UriActionTests.Cases).ToArray();
tests=tests.Concat(UnsupportedActionTests.Cases).ToArray();
tests=tests.Concat(HeaderRowSpanTests.Cases).ToArray();
tests=tests.Concat(ClusterRegionTests.Cases).ToArray();
tests=tests.Concat(ReferenceClosureTests.Cases).ToArray();
tests=tests.Concat(ExtensionsVersionsTests.Cases).ToArray();
tests=tests.Concat(SignatureDiagnosticsTests.Cases).ToArray();
tests=tests.Concat(SignatureExtraSummaryTests.Cases).ToArray();
tests=tests.Concat(SignatureDigestChainTests.Cases).ToArray();
tests=tests.Concat(SignatureMultiDocumentTests.Cases).ToArray();
tests=tests.Concat(FontSubsetReportTests.Cases).ToArray();
tests=tests.Concat(TtfSubsetterTests.Cases).ToArray();
tests=tests.Concat(OfdFontSubsetTests.Cases).ToArray();
tests=tests.Concat(CffSubsetterTests.Cases).ToArray();
tests=tests.Concat(PdfInputTests.Cases).ToArray();
tests=tests.Concat(PdfTextExtractionTests.Cases).ToArray();
tests=tests.Concat(PdfOfdConversionTests.Cases).ToArray();
tests=tests.Concat(SesStructureTests.Cases).ToArray();
tests=tests.Concat(SesV4StructureTests.Cases).ToArray();
tests=tests.Concat(SesV5StructureTests.Cases).ToArray();
tests=tests.Concat(SesStructureBuilderTests.Cases).ToArray();
tests=tests.Concat(X509StructureTests.Cases).ToArray();
tests=tests.Concat(Sm4CipherTests.Cases).ToArray();
tests=tests.Concat(Sm2SignatureTests.Cases).ToArray();
tests=tests.Concat(Sm2EncryptionTests.Cases).ToArray();
tests=tests.Concat(Sm2CipherStructureTests.Cases).ToArray();
tests=tests.Concat(OfdFekProtectionTests.Cases).ToArray();
tests=tests.Concat(OfdDecryptSeedTests.Cases).ToArray();
tests=tests.Concat(OfdEncryptionsTests.Cases).ToArray();
tests=tests.Concat(OfdEntriesMapTests.Cases).ToArray();
tests=tests.Concat(OfdDocumentCryptoTests.Cases).ToArray();
tests=tests.Concat(OfdDocumentSigningTests.Cases).ToArray();
tests=tests.Concat(OfdIntegrityProtectionTests.Cases).ToArray();
tests=tests.Concat(OfdCertificateTrustTests.Cases).ToArray();
tests=tests.Concat(Sm2KeyExchangeTests.Cases).ToArray();
tests=tests.Concat(SesV1AndPkcs12Tests.Cases).ToArray();
tests=tests.Concat(SplitRowSpanAndVersionsTests.Cases).ToArray();
tests=tests.Concat(KeywordPositionsTests.Cases).ToArray();
tests=tests.Concat(SignatureVisualOverlayTests.Cases).ToArray();
tests=tests.Concat(ArchiveNormalizationAndPdfGraphicsTests.Cases).ToArray();
tests=tests.Concat(P0BugFixRegressionTests.Cases).ToArray();
tests=tests.Concat(OfdrwNetFacadeTests.Cases).ToArray();
tests=tests.Concat(RealWorldInteropTests.Cases).ToArray();
tests=tests.Concat(PdfDeepEngineTests.Cases).ToArray();
tests=tests.Concat(Tier2CryptoSignInteropTests.Cases).ToArray();
tests=tests.Concat(Tier3And4FeaturesTests.Cases).ToArray();
tests=tests.Concat(Tier5ArchiveNormalizerTests.Cases).ToArray();
tests=tests.Concat(CryptoHardeningTests.Cases).ToArray();
tests=tests.Concat(SignedDataStructureTests.Cases).ToArray();
tests=tests.Concat(SignedDataBuilderTests.Cases).ToArray();
tests=tests.Concat(SignedDataVerifyTests.Cases).ToArray();
tests=tests.Concat(SignedDataSignerTests.Cases).ToArray();
tests=tests.Concat(PdfFontFidelityTests.Cases).ToArray();
tests=tests.Concat(OfdHMedicalTests.Cases).ToArray();
tests=tests.Concat(M03InternationalSigningTests.Cases).ToArray();
tests=tests.Concat(M04PdfToleranceTests.Cases).ToArray();
tests=tests.Concat(M05LayoutAndMarkupTests.Cases).ToArray();
tests=tests.Concat(M06AdvancedGraphicsTests.Cases).ToArray();
tests=tests.Concat(M07DomAndMultiDocTests.Cases).ToArray();
tests=tests.Concat(M08StreamingZip64Tests.Cases).ToArray();
tests=tests.Concat(M09Jpeg2000Tests.Cases).ToArray();
tests=tests.Concat(M10Jbig2Tests.Cases).ToArray();
if(args.Length!=0&&args.Length!=1&&args.Length!=3){Console.Error.WriteLine("tests [results.xml [--class ExactDeclaringType]]");return 2;}
if(args.Length==3)
{
    if(args[1]!="--class"||args[2].Length is<1 or>256){Console.Error.WriteLine("Expected --class ExactDeclaringType.");return 2;}
    tests=tests.Where(t=>t.Item2.Method.DeclaringType?.Name==args[2]).ToArray();
    if(tests.Length==0){Console.Error.WriteLine("No tests match the requested declaring type.");return 2;}
}

var results = new List<XElement>();
var failed = 0;
var clock = Stopwatch.StartNew();
foreach (var (name, run) in tests)
{
    var testClock = Stopwatch.StartNew();
    var result = new XElement("testcase", new XAttribute("name", name), new XAttribute("classname", "Ofdrw.Foundation"));
    try { run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception error)
    {
        failed++;
        result.Add(new XElement("failure", new XAttribute("type", error.GetType().Name), error.ToString()));
        Console.WriteLine($"FAIL {name}\n{error}");
    }
    result.SetAttributeValue("time", testClock.Elapsed.TotalSeconds.ToString("F6", CultureInfo.InvariantCulture));
    results.Add(result);
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed in {clock.Elapsed.TotalSeconds:F2}s");
if (args.Length > 0)
{
    var report = Path.GetFullPath(args[0]);
    Directory.CreateDirectory(Path.GetDirectoryName(report)!);
    new XDocument(new XElement("testsuite", new XAttribute("name", "Ofdrw.Foundation"), new XAttribute("tests", tests.Length),
        new XAttribute("failures", failed), new XAttribute("time", clock.Elapsed.TotalSeconds.ToString("F6", CultureInfo.InvariantCulture)), results)).Save(report);
}
return failed == 0 ? 0 : 1;

static void BoxCulture()
{
    var previous = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        Equal(new Box(1.5, -2, 210, 297), Box.Parse(" 1.5\t-2\n210   297 "));
        Equal("1.5 -2 210 297", new Box(1.5, -2, 210, 297).ToString());
    }
    finally { CultureInfo.CurrentCulture = previous; }
}

static void InvalidBasicTypes()
{
    Throws<ArgumentOutOfRangeException>(() => new Box(0, 0, 0, 1));
    Throws<ArgumentOutOfRangeException>(() => new Box(double.NaN, 0, 1, 1));
    Throws<FormatException>(() => Box.Parse("0 0 1"));
    Throws<FormatException>(() => Box.Parse("0 0 NaN 1"));
    Throws<ArgumentOutOfRangeException>(() => new OfdId(0));
    Throws<FormatException>(() => OfdId.Parse("-1"));
}

static void XmlDtd() => Throws<XmlException>(() => OfdXml.Parse("<!DOCTYPE x [<!ENTITY a SYSTEM 'file:///nonexistent-ofdrw-test'>]><x>&a;</x>"));
static void XmlLimit() => Throws<XmlException>(() => OfdXml.Parse("<x>" + new string('a', 300) + "</x>", 100));
static void XmlNamespace() => Throws<InvalidDataException>(() => OfdRoot.Parse(OfdXml.Parse("<OFD Version='1.2' DocType='OFD'/>")));

static void RootModel()
{
    var info = new DocumentInfo("0123456789abcdef0123456789abcdef", "title & 标题", "Author", "Creator", "1", new DateOnly(2026, 10, 27));
    var root = new OfdRoot([new(info, "A/Document.xml"), new(info with { DocId = "other" }, "B/Document.xml", "Signs/Signatures.xml")], "1.0", "OFD-A");
    var parsed = OfdRoot.Parse(OfdXml.Parse(Encoding.UTF8.GetString(OfdXml.Serialize(root.ToXml()))));
    Equal("1.0", parsed.Version);
    Equal("OFD-A", parsed.DocType);
    Equal(2, parsed.Documents.Count);
    Equal(info, parsed.Documents[0].Info);
    Equal("Signs/Signatures.xml", parsed.Documents[1].Signatures);
}

static void RelativePaths()
{
    Equal("Doc/Pages/P/Content.xml", PackagePath.Resolve("Doc", "./Pages/P/Content.xml"));
    Equal("Res/Font.otf", PackagePath.Resolve("Doc/Pages", "../../Res/Font.otf"));
    Equal("Root.xml", PackagePath.Resolve("Doc", "/Root.xml"));
    Equal("", PackagePath.Directory("OFD.xml"));
}

static void UnsafePaths()
{
    foreach (var path in new[] { "../x", "/../../x", "C:/x", "x\\y", "https://x", "a\0b", "x?y" })
        Throws<InvalidDataException>(() => PackagePath.Resolve("", path));
}

static void UnsafeZipEntries()
{
    foreach (var name in new[] { "../evil.xml", "/absolute.xml", "a/../OFD.xml", "a//b.xml", "./OFD.xml", "C:/x", "a\\b" })
    {
        using var stream = Zip([(name, "bad")]);
        Throws<InvalidDataException>(() => OfdPackage.Open(stream));
    }
}

static void DuplicateZip()
{
    using var stream = Zip([("OFD.xml", "a"), ("OFD.xml", "b")]);
    Throws<InvalidDataException>(() => OfdPackage.Open(stream));
}

static void DirectoryEntries()
{
    using var stream = Zip([("Doc/", ""), ("Doc/part.xml", "<x/>")]);
    using var package = OfdPackage.Open(stream);
    Equal(1, package.Parts.Count);
    Equal("<x/>", Encoding.UTF8.GetString(package.ReadPart("/Doc/part.xml")));
}

static void ArchiveLimit()
{
    using var seekable = Zip([("x", "abc")]);
    using var nonseekable = new NonSeekableStream(seekable);
    Throws<InvalidDataException>(() => OfdPackage.Open(nonseekable, new PackageLimits { MaxArchiveBytes = 10 }));
}

static void EntryLimits()
{
    using var data = Zip([("a", "123456"), ("b", "123456")]);
    Throws<InvalidDataException>(() => OfdPackage.Open(data, new PackageLimits { MaxEntries = 1 }));
    data.Position = 0;
    Throws<InvalidDataException>(() => OfdPackage.Open(data, new PackageLimits { MaxEntryBytes = 5 }));
    data.Position = 0;
    Throws<InvalidDataException>(() => OfdPackage.Open(data, new PackageLimits { MaxTotalUncompressedBytes = 10 }));
    data.Position = 0;
    Throws<ArgumentOutOfRangeException>(() => OfdPackage.Open(data, new PackageLimits { MaxEntries = 0 }));
}

static void PackageXmlLimit()
{
    using var data = Zip([("x.xml", "<x>" + new string('x', 300) + "</x>")]);
    using var package = OfdPackage.Open(data, new PackageLimits { MaxXmlCharacters = 100 });
    Throws<XmlException>(() => package.ReadXml("x.xml"));
}

static void CaseSensitiveLookup()
{
    using var data = Zip([("OFD.xml", "<x/>")]);
    using var package = OfdPackage.Open(data);
    Equal(true, package.Contains("OFD.xml"));
    Equal(false, package.Contains("ofd.xml"));
    Throws<FileNotFoundException>(() => package.ReadPart("ofd.xml"));
}

static void StreamOwnership()
{
    using var data = Zip([("x", "a")]);
    var package = OfdPackage.Open(data);
    package.Dispose();
    package.Dispose();
    Equal(true, data.CanRead);
    Throws<ObjectDisposedException>(() => package.ReadPart("x"));
    data.Position = 0;
    using var owned = OfdPackage.Open(data, leaveOpen: false);
    Equal(false, data.CanRead);
    Equal("a", Encoding.UTF8.GetString(owned.ReadPart("x")));
}

static void UpstreamFixture()
{
    var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "UpstreamHelloWorld");
    var builder = new OfdPackageBuilder();
    foreach (var file in Directory.EnumerateFiles(fixture, "*.xml", SearchOption.AllDirectories))
        builder.AddPart(Path.GetRelativePath(fixture, file).Replace('\\', '/'), File.ReadAllBytes(file));
    using var data = new MemoryStream();
    builder.Write(data);
    data.Position = 0;
    using var reader = OfdReader.Open(data);
    Equal("1.0", reader.Root.Version);
    Equal("56222d46e57c418c950e697b7d913508", reader.Root.Documents[0].Info.DocId);
    Equal(1, reader.GetPageCount());
    Equal(Box.A4, reader.GetPageBox(1));
    Equal("你好呀，OFD Reader&Writer！", reader.GetPageText(1).Single());
    Equal("Doc_0/Pages/Page_0/Content.xml", reader.GetPagePath(1));
    Equal("Doc_0/PublicRes.xml", reader.GetResourcePaths().Single());
    var fonts = OfdResources.ReadFonts(reader.ReadXmlPart(reader.GetResourcePaths().Single()));
    Equal("Noto Serif CJK SC", fonts.Single().FontName);
    Equal("NotoSerifCJKsc-Regular.otf", fonts.Single().FontFile);
}

static FixedDocumentBuilder SampleDocument()
{
    var document = new FixedDocumentBuilder(new DocumentInfo("0123456789abcdef0123456789abcdef", "标题 & <xml>", "Tester"));
    var font = document.AddFont("Example Sans", "sans-serif");
    document.AddPage().AddText("中文 & < > 😀", new Box(10, 20, 150, 10), font, 4,
        advances: Enumerable.Repeat(4d, "中文 & < > 😀".EnumerateRunes().Count() - 1).ToArray());
    document.AddPage(new Box(0, 0, 148, 210)).AddText("Page 2", new Box(5, 5, 100, 8), font, 3);
    return document;
}

static MemoryStream Generated(FixedDocumentBuilder document)
{
    var data = new MemoryStream();
    document.Write(data);
    data.Position = 0;
    return data;
}

static void WriterStructure()
{
    using var data = Generated(SampleDocument());
    using var zip = new ZipArchive(data, ZipArchiveMode.Read, true);
    XNamespace ns = "http://www.ofdspec.org/2016";
    XDocument Load(string name) { using var part = zip.GetEntry(name)!.Open(); return XDocument.Load(part); }
    var root = Load("OFD.xml").Root!;
    Equal("1.2", (string?)root.Attribute("Version"));
    Equal("OFD", (string?)root.Attribute("DocType"));
    Equal("Doc_0/Document.xml", root.Element(ns + "DocBody")!.Element(ns + "DocRoot")!.Value);
    var document = Load("Doc_0/Document.xml").Root!;
    var max = uint.Parse(document.Element(ns + "CommonData")!.Element(ns + "MaxUnitID")!.Value, CultureInfo.InvariantCulture);
    var ids = new List<uint>();
    foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".xml", StringComparison.Ordinal)))
        ids.AddRange(Load(entry.FullName).Descendants().Attributes("ID").Select(a => uint.Parse(a.Value, CultureInfo.InvariantCulture)));
    Equal(ids.Count, ids.Distinct().Count());
    Equal(max, ids.Max());
    foreach (var page in document.Element(ns + "Pages")!.Elements(ns + "Page"))
        Equal(true, zip.GetEntry("Doc_0/" + page.Attribute("BaseLoc")!.Value) is not null);
    var fonts = Load("Doc_0/PublicRes.xml").Descendants(ns + "Font").Select(e => e.Attribute("ID")!.Value).ToHashSet();
    foreach (var entry in zip.Entries.Where(e => e.Name == "Content.xml"))
        foreach (var text in Load(entry.FullName).Descendants(ns + "TextObject"))
            Equal(true, fonts.Contains(text.Attribute("Font")!.Value));
}

static void WriterRoundTrip()
{
    using var data = Generated(SampleDocument());
    using var reader = OfdReader.Open(data);
    Equal("标题 & <xml>", reader.Root.Documents[0].Info.Title);
    Equal(2, reader.GetPageCount());
    Equal(Box.A4, reader.GetPageBox(1));
    Equal(new Box(0, 0, 148, 210), reader.GetPageBox(2));
    Sequence(new[] { "中文 & < > 😀", "Page 2" }, reader.ExtractText());
    Equal("4 4 4 4 4 4 4 4 4", reader.GetPage(1).TextObjects.Single().Codes.Single().DeltaX);
}

static void DeterministicOutput()
{
    var document = SampleDocument();
    using var first = Generated(document);
    using var second = Generated(document);
    Equal(true, first.ToArray().SequenceEqual(second.ToArray()));
}

static OfdPackageBuilder Minimal(string pageXml, Box? defaultBox = null)
{
    return new OfdPackageBuilder()
        .AddXml("OFD.xml", new OfdRoot([new(new DocumentInfo("d"), "D/Document.xml")]).ToXml())
        .AddXml("D/Document.xml", new OfdDocument(10, defaultBox, [new(new OfdId(1), "Pages/P.xml")]).ToXml())
        .AddXml("D/Pages/P.xml", OfdXml.Parse(pageXml));
}

static OfdReader OpenBuilder(OfdPackageBuilder builder)
{
    using var data = new MemoryStream();
    builder.Write(data);
    data.Position = 0;
    return OfdReader.Open(data);
}

static void MultipleDocuments()
{
    var builder = new OfdPackageBuilder()
        .AddXml("OFD.xml", new OfdRoot([new(new DocumentInfo("one"), "/A/Document.xml"), new(new DocumentInfo("two"), "B/Nested/Document.xml")]).ToXml())
        .AddXml("A/Document.xml", new OfdDocument(2, Box.A4, [new(new OfdId(1), "/Shared/Page.xml")]).ToXml())
        .AddXml("B/Nested/Document.xml", new OfdDocument(2, Box.A4, [new(new OfdId(1), "../../Shared/Page.xml")]).ToXml())
        .AddXml("Shared/Page.xml", OfdPage.Create(new OfdId(2), []).ToXml());
    using var reader = OpenBuilder(builder);
    Equal("Shared/Page.xml", reader.GetPagePath(1, 0));
    Equal("Shared/Page.xml", reader.GetPagePath(1, 1));
    Equal(1, reader.GetPageCount(1));
}

static void NestedPageText()
{
    using var reader = OpenBuilder(Minimal("<ofd:Page xmlns:ofd='http://www.ofdspec.org/2016'><ofd:Content><ofd:Layer ID='2'><ofd:PageBlock ID='3'><ofd:TextObject ID='4' Boundary='0 0 10 10' Font='5' Size='3'><ofd:TextCode X='0' Y='3'>first</ofd:TextCode><ofd:TextCode>second</ofd:TextCode></ofd:TextObject></ofd:PageBlock></ofd:Layer></ofd:Content></ofd:Page>"));
    Sequence(new[] { "first", "second" }, reader.GetPageText(1));
    Equal<double?>(null, reader.GetPage(1).TextObjects.Single().Codes[1].X);
    Equal<double?>(null, reader.GetPage(1).TextObjects.Single().Codes[1].Y);
}

static void BlankPage()
{
    var document = new FixedDocumentBuilder();
    document.AddPage();
    using var data = Generated(document);
    using var reader = OfdReader.Open(data);
    Equal(0, reader.GetPageText(1).Count);
    Equal(0, reader.GetResourcePaths().Count);
}

static void TemplateArea()
{
    using var reader = OpenBuilder(Minimal("<Page xmlns='http://www.ofdspec.org/2016'><Template TemplateID='3'/></Page>", Box.A4));
    Throws<InvalidDataException>(() => reader.GetPageBox(1));
}

static void DefaultArea()
{
    using var reader = OpenBuilder(Minimal("<Page xmlns='http://www.ofdspec.org/2016'/>"));
    Equal(Box.A4, reader.GetPageBox(1));
}

static void PageSnapshot()
{
    var source = OfdXml.Parse("<Page xmlns='http://www.ofdspec.org/2016'><Extension value='kept'/></Page>");
    var page = OfdPage.Parse(source);
    source.Root!.RemoveNodes();
    Equal("kept", (string?)page.ToXml().Root!.Element(OfdXml.Namespace + "Extension")!.Attribute("value"));
    page.ToXml().Root!.RemoveNodes();
    Equal(1, page.ToXml().Root!.Elements().Count());
}

static void ReaderIndexes()
{
    using var data = Generated(SampleDocument());
    var reader = OfdReader.Open(data);
    Throws<ArgumentOutOfRangeException>(() => reader.GetPage(0));
    Throws<ArgumentOutOfRangeException>(() => reader.GetPage(3));
    Throws<ArgumentOutOfRangeException>(() => reader.GetDocument(-1));
    reader.Dispose();
    Throws<ObjectDisposedException>(() => reader.GetPageCount());
}

static void WriterValidation()
{
    var document = new FixedDocumentBuilder();
    Throws<InvalidOperationException>(() => document.BuildPackage());
    Throws<ArgumentOutOfRangeException>(() => new FixedDocumentBuilder(defaultPageBox: default(Box)));
    var page = document.AddPage();
    var font = document.AddFont("Sans");
    Throws<ArgumentException>(() => page.AddText("x", Box.A4, new OfdId(99), 3));
    Throws<ArgumentOutOfRangeException>(() => page.AddText("x", Box.A4, font, 0));
    Throws<ArgumentOutOfRangeException>(() => page.AddText("x", default, font, 3));
    Throws<ArgumentException>(() => page.AddText("😀中", Box.A4, font, 3, advances: [1, 2]));
    Throws<ArgumentOutOfRangeException>(() => page.AddText("ab", Box.A4, font, 3, advances: [double.NaN]));
}

static void AtomicFileWrite()
{
    var directory = Path.Combine(Path.GetTempPath(), "ofdrw-test-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    try
    {
        var target = Path.Combine(directory, "test.ofd");
        File.WriteAllText(target, "original");
        var document = SampleDocument();
        Throws<IOException>(() => document.Write(target));
        Equal("original", File.ReadAllText(target));
        Equal(1, Directory.GetFiles(directory).Length);
        document.Write(target, overwrite: true);
        using var reader = OfdReader.Open(target);
        Equal(2, reader.GetPageCount());
        Equal(1, Directory.GetFiles(directory).Length);
    }
    finally { Directory.Delete(directory, true); }
}

static void IncompleteDocuments()
{
    using var missingRoot = Zip([("x.xml", "<x/>")]);
    Throws<FileNotFoundException>(() => OfdReader.Open(missingRoot));
    Throws<InvalidDataException>(() => OfdDocument.Parse(OfdXml.Parse("<Document xmlns='http://www.ofdspec.org/2016'/>")));
    Throws<InvalidDataException>(() => OfdRoot.Parse(OfdXml.Parse("<OFD xmlns='http://www.ofdspec.org/2016' Version='1.2' DocType='OFD'/>")));
    using var missingPage = OpenBuilder(new OfdPackageBuilder()
        .AddXml("OFD.xml", new OfdRoot([new(new DocumentInfo("d"), "D.xml")]).ToXml())
        .AddXml("D.xml", new OfdDocument(1, Box.A4, [new(new OfdId(1), "missing.xml")]).ToXml()));
    Throws<FileNotFoundException>(() => missingPage.GetPage(1));
}

static void BuilderParts()
{
    var bytes = Encoding.UTF8.GetBytes("original");
    var builder = new OfdPackageBuilder().AddPart("data.bin", bytes);
    bytes[0] = 0;
    Throws<InvalidOperationException>(() => builder.AddPart("data.bin", bytes));
    Throws<InvalidDataException>(() => builder.AddPart("../bad", bytes));
    using var data = new MemoryStream();
    builder.Write(data);
    data.Position = 0;
    using var package = OfdPackage.Open(data);
    Equal("original", Encoding.UTF8.GetString(package.ReadPart("data.bin")));
}

static void NumberPrecision()
{
    foreach (var value in new[] { 1e-20, double.Epsilon, double.MaxValue, -1e100, Math.PI, 1.2345678901234567 })
    {
        var text = OfdXml.Number(value);
        Equal(false, text.Contains('E'));
        Equal(value, OfdXml.ParseNumber(text));
    }
    var tiny = new Box(0, 0, 1e-20, 1);
    Equal(tiny, Box.Parse(tiny.ToString()));
}

static void DefaultValueTypes()
{
    Throws<ArgumentOutOfRangeException>(() => OfdPage.Create(default, []));
    Throws<ArgumentOutOfRangeException>(() => new OfdDocument(1, null, [new(default, "p.xml")]));
    Throws<ArgumentOutOfRangeException>(() => new OfdDocument(1, default(Box), []));
    Throws<ArgumentOutOfRangeException>(() => OfdResources.CreateFonts([new(default, "Sans")]));
}

static void DirectoryCounts()
{
    using var data = Zip([("a", ""), ("b", "")]);
    var bytes = data.ToArray();
    // Falsify both EOCD counts while retaining two real central directory records.
    var end = bytes.Length - 22;
    bytes[end + 8] = bytes[end + 10] = 1;
    using var falseCount = new MemoryStream(bytes);
    Throws<InvalidDataException>(() => OfdPackage.Open(falseCount, new PackageLimits { MaxEntries = 1 }));
    using var truncated = new MemoryStream(bytes[..^1]);
    Throws<InvalidDataException>(() => OfdPackage.Open(truncated));
}

static void AmbiguousEndRecord()
{
    using var original = Zip([("entry0", ""), ("entry1", ""), ("entry2", "")]);
    var bytes = original.ToArray();
    var end = bytes.Length - 22;
    var central = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(end + 16));
    var firstLength = 46 + BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(central + 28));
    using var forged = new MemoryStream();
    forged.Write(bytes.AsSpan(0, end));
    forged.Write(new byte[4]);
    var alternate = (uint)forged.Position;
    forged.Write(bytes.AsSpan(central, firstLength));
    var allowed = bytes.AsSpan(end, 22).ToArray();
    BinaryPrimitives.WriteUInt16LittleEndian(allowed.AsSpan(8), 1);
    BinaryPrimitives.WriteUInt16LittleEndian(allowed.AsSpan(10), 1);
    BinaryPrimitives.WriteUInt32LittleEndian(allowed.AsSpan(12), (uint)firstLength);
    BinaryPrimitives.WriteUInt32LittleEndian(allowed.AsSpan(16), alternate);
    BinaryPrimitives.WriteUInt16LittleEndian(allowed.AsSpan(20), 23);
    forged.Write(allowed);
    forged.Write(bytes.AsSpan(end, 22));
    forged.WriteByte(0);
    // This must fail in the guard itself, before ZipArchive can materialize the hidden three-entry directory.
    Throws<InvalidDataException>(() => ZipDirectoryGuard.Validate(forged, 1));
    forged.Position = 0;
    Throws<InvalidDataException>(() => OfdPackage.Open(forged, new PackageLimits { MaxEntries = 1 }));
}

static void UnsupportedZip()
{
    using var original = Zip([("x", "")]);
    var bytes = original.ToArray();
    var end = bytes.Length - 22;
    bytes[end + 4] = 1;
    using var multidisk = new MemoryStream(bytes);
    Throws<NotSupportedException>(() => OfdPackage.Open(multidisk));
    bytes[end + 4] = 0;
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(end + 10), ushort.MaxValue);
    using var zip64 = new MemoryStream(bytes);
    Throws<NotSupportedException>(() => OfdPackage.Open(zip64));
}

static MemoryStream Zip(IEnumerable<(string Name, string Content)> parts)
{
    var data = new MemoryStream();
    using (var archive = new ZipArchive(data, ZipArchiveMode.Create, true))
        foreach (var (name, content) in parts)
        {
            using var stream = archive.CreateEntry(name).Open();
            stream.Write(Encoding.UTF8.GetBytes(content));
        }
    data.Position = 0;
    return data;
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, actual {actual}.");
}
static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual)
{
    if (!expected.SequenceEqual(actual)) throw new Exception("Sequences differ.");
}
static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}.");
}

sealed class NonSeekableStream(Stream inner) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override int Read(Span<byte> buffer) => inner.Read(buffer);
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
