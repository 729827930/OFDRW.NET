using System.Globalization;
using System.Text.Json;
using Ofdrw.Reader;

internal static class KeywordPositionCommands
{
    internal static int Run(string[] args)
    {
        if (args.Length < 3 || args[0] != "find-keyword-positions")
            throw new ArgumentException("find-keyword-positions <input.ofd> <keyword> [--keyword=<k>]... [--pages=1,2,...] [--document=N] [--include-templates]");

        var keywords = new List<string> { args[2] };
        int[]? pages = null;
        var docIndex = 0;
        var includeTemplates = false;

        foreach (var a in args.Skip(3))
        {
            if (a.StartsWith("--keyword=", StringComparison.Ordinal)) keywords.Add(a[10..]);
            else if (a.StartsWith("--pages=", StringComparison.Ordinal))
                pages = a[8..].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            else if (a.StartsWith("--document=", StringComparison.Ordinal))
                docIndex = int.Parse(a[11..], CultureInfo.InvariantCulture);
            else if (a == "--include-templates") includeTemplates = true;
            else throw new ArgumentException($"Unknown find-keyword-positions option: {a}");
        }

        using var reader = OfdReader.Open(args[1]);
        var positions = KeywordsExtractor.GetKeyWordPositionList(reader, keywords, pages, docIndex, includeTemplates);
        var report = new
        {
            Kind = "KeywordPositions",
            DocumentIndex = docIndex,
            PageCount = reader.GetPageCount(docIndex),
            Keywords = keywords,
            MatchCount = positions.Count,
            Positions = positions.Select(p => new
            {
                p.PageNumber,
                p.Keyword,
                Box = new { p.Box.X, p.Box.Y, p.Box.Width, p.Box.Height },
                ObjectId = p.ObjectId.ToString(),
                p.CodeIndex,
                p.Utf16Start,
                p.Utf16Length
            }).ToArray()
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
}
