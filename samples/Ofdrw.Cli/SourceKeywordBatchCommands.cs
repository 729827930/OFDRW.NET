using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;

internal static class SourceKeywordBatchCommands
{
    internal static int Run(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("search-source-many input.ofd plan.json");
        using var input = File.OpenRead(args[2]);
        if (input.Length > 65536) throw new InvalidDataException("Keyword batch plan exceeds64KiB.");
        var data = new byte[(int)input.Length]; input.ReadExactly(data);
        if (input.ReadByte() != -1) throw new InvalidDataException("Keyword batch plan grew during read.");
        using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 8 });
        var plan = doc.RootElement;
        if (plan.ValueKind != JsonValueKind.Object) throw new ArgumentException("Keyword batch plan must be an object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in plan.EnumerateObject())
            if (!seen.Add(property.Name) || property.Name is not ("page" or "document" or "region" or "keywords" or "includeTemplatesAndComposites"))
                throw new ArgumentException("Unknown or duplicate keyword batch plan field.");
        var page = plan.GetProperty("page").GetInt32(); var document = plan.TryGetProperty("document", out var d) ? d.GetInt32() : 0;
        var expanded = plan.TryGetProperty("includeTemplatesAndComposites", out var e) && e.GetBoolean();
        var region = plan.GetProperty("region"); var words = plan.GetProperty("keywords");
        if (region.ValueKind != JsonValueKind.Array || region.GetArrayLength() != 4 ||
            words.ValueKind != JsonValueKind.Array || words.GetArrayLength() is < 1 or > 16)
            throw new ArgumentException("Invalid keyword batch region or keyword count.");
        var box = new Box(region[0].GetDouble(), region[1].GetDouble(), region[2].GetDouble(), region[3].GetDouble());
        var keywords = new List<string>();
        foreach (var word in words.EnumerateArray())
        {
            if (word.ValueKind != JsonValueKind.String || word.GetString() is not { } text || text.Length is < 1 or > 256)
                throw new ArgumentException("Invalid source keyword string.");
            keywords.Add(text);
        }
        OfdReader.ValidateSourceKeywordBatchInput(page, box, keywords, document);
        using var reader = OfdReader.Open(args[1]);
        var hits = reader.FindSourceKeywordsInRegion(page, box, keywords, document, expanded);
        var output = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Page = page, Document = document, Region = box, Keywords = keywords,
            Scope = "Same complete TextCode source baselines; source/code then input keyword order; no cross-code/glyph boxes/OCR/redaction",
            IncludeTemplatesAndComposites = expanded, AnnotationsIncluded = false, Matches = hits,
            BatchUsage = reader.SourceKeywordBatchUsage, SearchUsage = reader.SourceTextSearchUsage, RegionUsage = reader.TextRegionUsage
        }, new JsonSerializerOptions { WriteIndented = true });
        if (output.Length > 2 * 1024 * 1024) throw new InvalidDataException("Keyword batch JSON output exceeds2MiB.");
        Console.Write(Encoding.UTF8.GetString(output)); return 0;
    }
}
