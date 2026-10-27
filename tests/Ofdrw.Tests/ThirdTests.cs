using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class ThirdTests
{
    internal static string AssetDirectory => Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR") ?? Path.Combine(Path.GetTempPath(), "ofdrw-third-assets-" + Environment.ProcessId);
    public static readonly (string Name, Action Run)[] Cases =
    [
        ("SFNT Unicode cmap12 maps BMP supplementary and missing glyphs", Cmap12),
        ("SFNT cmap4 handles direct deltas ranged glyphs and supplementary fallback", Cmap4),
        ("horizontal metrics include inherited final advance and signed side bearings", HorizontalMetrics),
        ("font measurement scales per Unicode scalar without shaping claims", Measurement),
        ("font structural extents duplicates overlaps and invalid metrics fail", FontStructure),
        ("cmap malformed counts segments ranges and glyph overflow fail", CmapMalformed),
        ("font byte table and group resource limits are enforced", FontBounds),
        ("embedding uses explicit OS2 flags and rejects restricted fonts", EmbeddingFlags),
        ("embedded font drives writer spacing and reader metrics roundtrip", EmbeddedRoundTrip),
        ("date compatibility is explicit culture invariant and preserves raw lexical form", DateCompatibility),
        ("legacy namespace opt-in is exact and refuses mixed or foreign aliases", NamespaceCompatibility),
        ("legacy compatibility preserves mandatory DTD prohibition", CompatibilitySecurity),
        ("deep XML is rejected before namespace and page snapshot cloning", XmlDepth)
    ];

    private static void Cmap12()
    {
        var font = SfntFont.Load(SyntheticFont.Create()); Equal(12, font.CmapFormat); Equal((ushort)1000, font.UnitsPerEm);
        Equal((ushort)1, font.GetGlyphId('A')); Equal((ushort)2, font.GetGlyphId('B')); Equal((ushort)3, font.GetGlyphId('中'));
        Equal((ushort)4, font.GetGlyphId(0x1f600)); Equal((ushort)0, font.GetGlyphId('x'));
        Throws<ArgumentOutOfRangeException>(() => font.GetGlyphId(0xd800));
    }
    private static void Cmap4()
    {
        var font = SfntFont.Load(SyntheticFont.Create(format12: false)); Equal(4, font.CmapFormat);
        Equal((ushort)1, font.GetGlyphId('A')); Equal((ushort)2, font.GetGlyphId('B')); Equal((ushort)3, font.GetGlyphId('中'));
        Equal((ushort)0, font.GetGlyphId(0x1f600)); Equal((ushort)0, font.GetGlyphId(65535));
        var bytes = SyntheticFont.Create(format12: false); var cmap = SyntheticFont.TableOffset(bytes, "cmap") + 12;
        SyntheticFont.Put16(bytes, cmap + 30, 1); SyntheticFont.Put16(bytes, cmap + 40, 2);
        Equal((ushort)3, SfntFont.Load(bytes).GetGlyphId('中'));
        SyntheticFont.Put16(bytes, cmap + 40, 0); Equal((ushort)0, SfntFont.Load(bytes).GetGlyphId('中'));
    }
    private static void HorizontalMetrics()
    {
        var font = SfntFont.Load(SyntheticFont.Create(trailingMetrics: true));
        Equal(new GlyphMetrics(4, 700, -20), font.GetGlyphMetrics(4)); Equal((short)800, font.Ascender); Equal((short)-200, font.Descender);
        Throws<ArgumentOutOfRangeException>(() => font.GetGlyphMetrics(5));
    }
    private static void Measurement()
    {
        var font = SfntFont.Load(SyntheticFont.Create()); var run = font.Measure("AB中😀", 10);
        Equal(4, run.Glyphs.Count); Equal(32d, run.Advance); Equal(0.2, run.Glyphs[0].LeftSideBearing);
        Sequence(new double[] { 6, 7, 10, 9 }, run.Glyphs.Select(g => g.Advance));
        Throws<ArgumentOutOfRangeException>(() => font.Measure("A", double.NaN)); Equal(0d, font.Measure("", 10).Advance);
    }
    private static void FontStructure()
    {
        var original = SyntheticFont.Create();
        foreach (var size in new[] { 0, 1, 11, 50, 100, original.Length - 1 }) Throws<InvalidDataException>(() => SfntFont.Load(original.AsSpan(0, size)));
        var bad = (byte[])original.Clone(); SyntheticFont.Put32(bad, 20, uint.MaxValue); Throws<InvalidDataException>(() => SfntFont.Load(bad));
        bad = (byte[])original.Clone(); bad.AsSpan(12, 4).CopyTo(bad.AsSpan(28)); Throws<InvalidDataException>(() => SfntFont.Load(bad));
        bad = (byte[])original.Clone(); SyntheticFont.Put32(bad, 36, (uint)SyntheticFont.TableOffset(bad, "head")); Throws<InvalidDataException>(() => SfntFont.Load(bad));
        bad = (byte[])original.Clone(); SyntheticFont.Put16(bad, SyntheticFont.TableOffset(bad, "head") + 18, 0); Throws<InvalidDataException>(() => SfntFont.Load(bad));
        bad = (byte[])original.Clone(); SyntheticFont.Put16(bad, SyntheticFont.TableOffset(bad, "hhea") + 34, 6); Throws<InvalidDataException>(() => SfntFont.Load(bad));
        Throws<NotSupportedException>(() => SfntFont.Load(Encoding.ASCII.GetBytes("ttcf0123456789")));
    }
    private static void CmapMalformed()
    {
        foreach (var (relative, value) in new[] { (36, 65534), (16, 60), (40, 60000), (18, 65534) })
        {
            var bad = SyntheticFont.Create(format12: false); var cmap = SyntheticFont.TableOffset(bad, "cmap") + 12;
            SyntheticFont.Put16(bad, cmap + relative, value); Throws<InvalidDataException>(() => SfntFont.Load(bad));
        }
        var twelve = SyntheticFont.Create(format4: false); var at = SyntheticFont.TableOffset(twelve, "cmap") + 12;
        SyntheticFont.Put32(twelve, at + 12, uint.MaxValue); Throws<InvalidDataException>(() => SfntFont.Load(twelve));
        twelve = SyntheticFont.Create(format4: false); at = SyntheticFont.TableOffset(twelve, "cmap") + 12;
        SyntheticFont.Put32(twelve, at + 24, uint.MaxValue); Throws<InvalidDataException>(() => SfntFont.Load(twelve));
        twelve = SyntheticFont.Create(format4: false); at = SyntheticFont.TableOffset(twelve, "cmap") + 12;
        SyntheticFont.Put32(twelve, at + 28, 60); Throws<InvalidDataException>(() => SfntFont.Load(twelve));
    }
    private static void FontBounds()
    {
        var font = SyntheticFont.Create();
        Throws<InvalidDataException>(() => SfntFont.Load(font, new FontLimits(MaxBytes: 20)));
        Throws<InvalidDataException>(() => SfntFont.Load(font, new FontLimits(MaxTables: 2)));
        Throws<InvalidDataException>(() => SfntFont.Load(font, new FontLimits(MaxCmapGroups: 2)));
        using var stream = new MemoryStream(font);
        Throws<InvalidDataException>(() => SfntFont.ReadBoundedBytes(stream, new FontLimits(MaxBytes: 20)));
        Equal(true, stream.CanRead); stream.Position = 0;
        Equal((ushort)1000, SfntFont.Load(stream).UnitsPerEm);
        using var source = new MemoryStream(font); using var nonseekable = new NonSeekableStream(source);
        Throws<InvalidDataException>(() => SfntFont.ReadBoundedBytes(nonseekable, new FontLimits(MaxBytes: 20)));
    }
    private static void EmbeddingFlags()
    {
        Equal(true, SfntFont.Load(SyntheticFont.Create()).CanEmbedOutlines);
        foreach (var flags in new ushort[] { 2, 0x200 })
        {
            Equal(false, SfntFont.Load(SyntheticFont.Create(embeddingFlags: flags)).CanEmbedOutlines);
            Throws<NotSupportedException>(() => new FixedDocumentBuilder().AddEmbeddedFont("test", SyntheticFont.Create(embeddingFlags: flags)));
        }
    }
    private static void EmbeddedRoundTrip()
    {
        var fontBytes = SyntheticFont.Create(); var document = new FixedDocumentBuilder(new DocumentInfo("font-test"));
        var id = document.AddEmbeddedFont("OFDRW Synthetic", fontBytes); fontBytes[0] = 0xff;
        document.AddPage().AddText("AB中😀", new Box(10, 10, 100, 20), id, 10);
        using var reader = Open(document.BuildPackage());
        Equal("6 7 10", reader.GetPage(1).TextObjects.Single().Codes.Single().DeltaX);
        Equal(32d, reader.GetFontMetrics(id).Measure("AB中😀", 10).Advance);
        Equal(true, ReferenceEquals(reader.GetFontMetrics(id), reader.GetPageFontMetrics(1, id)));
        var output = AssetDirectory; Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(output, "synthetic.ttf"), SyntheticFont.Create());
        File.WriteAllBytes(Path.Combine(output, "synthetic-cmap4.ttf"), SyntheticFont.Create(format12: false));
        document.Write(Path.Combine(output, "measured.ofd"), overwrite: true);
    }
    private static string Root(string date, string ns = "http://www.ofdspec.org/2016") => $"<OFD xmlns='{ns}' Version='1.0' DocType='OFD'><DocBody><DocInfo><DocID>d</DocID><CreationDate>{date}</CreationDate></DocInfo><DocRoot>D.xml</DocRoot></DocBody></OFD>";
    private static void DateCompatibility()
    {
        var xml = OfdXml.Parse(Root("2023-7-12")); var parsed = OfdRoot.Parse(xml);
        Equal(new DateOnly(2023, 7, 12), parsed.Documents.Single().Info.CreationDate); Equal("2023-7-12", parsed.Documents.Single().Info.OriginalCreationDate);
        Equal("2023-07-12", parsed.ToXml().Descendants(OfdXml.Namespace + "CreationDate").Single().Value);
        Throws<FormatException>(() => OfdRoot.Parse(xml, OfdParsingOptions.Strict));
        foreach (var bad in new[] { "2023-2-29", "2023-7-12T00:00:00", "12/7/2023", "2023-13-1" }) Throws<FormatException>(() => OfdRoot.Parse(OfdXml.Parse(Root(bad))));
    }
    private static void NamespaceCompatibility()
    {
        var options = new OfdParsingOptions { AllowLegacyNamespace = true };
        Equal("d", OfdRoot.Parse(OfdXml.Parse(Root("2023-07-12", OfdParsingOptions.LegacyNamespace)), options).Documents.Single().Info.DocId);
        Throws<InvalidDataException>(() => OfdRoot.Parse(OfdXml.Parse(Root("2023-07-12", OfdParsingOptions.LegacyNamespace))));
        foreach (var ns in new[] { "http://www.ofdspec.org.evil", "urn:foreign", "" }) Throws<InvalidDataException>(() => OfdRoot.Parse(OfdXml.Parse(Root("2023-07-12", ns)), options));
        var mixed = OfdXml.Parse(Root("2023-07-12", OfdParsingOptions.LegacyNamespace).Replace("<DocRoot>", "<DocRoot xmlns='http://www.ofdspec.org/2016'>", StringComparison.Ordinal));
        Throws<InvalidDataException>(() => OfdRoot.Parse(mixed, options));
    }
    private static void CompatibilitySecurity()
    {
        var builder = new OfdPackageBuilder().AddPart("OFD.xml", Encoding.UTF8.GetBytes("<!DOCTYPE OFD [<!ENTITY x SYSTEM 'file:///no-such-test'>]>" + Root("2023-7-12", OfdParsingOptions.LegacyNamespace)));
        Throws<XmlException>(() => Open(builder, new OfdParsingOptions { AllowLegacyNamespace = true }));
    }
    private static void XmlDepth()
    {
        var deep = string.Concat(Enumerable.Repeat("<x>", 1000)) + "v" + string.Concat(Enumerable.Repeat("</x>", 1000));
        Throws<XmlException>(() => OfdXml.Parse(deep));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<x><y>safe</y></x>"));
        Equal("safe", OfdXml.Load(stream, maxDepth: 2).Root!.Value);
        using var data = new MemoryStream(); new OfdPackageBuilder().AddPart("x.xml", Encoding.UTF8.GetBytes(deep)).Write(data); data.Position = 0;
        using var package = OfdPackage.Open(data); Throws<XmlException>(() => package.ReadXml("x.xml"));
    }
    private static OfdReader Open(OfdPackageBuilder builder, OfdParsingOptions? options = null) { using var data = new MemoryStream(); builder.Write(data); data.Position = 0; return OfdReader.Open(data, parsing: options); }
    private static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, actual {actual}."); }
    private static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual) { if (!expected.SequenceEqual(actual)) throw new Exception("Sequences differ."); }
    private static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
