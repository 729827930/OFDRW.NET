using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

try
{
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

    if (args.Length == 2 && args[0] == "inspect")
    {
        using var reader = OfdReader.Open(args[1]);
        var documents = Enumerable.Range(0, reader.Root.Documents.Count).Select(i => new
        {
            info = reader.Root.Documents[i].Info,
            path = reader.GetDocumentPath(i),
            pageCount = reader.GetPageCount(i),
            text = reader.ExtractText(i)
        }).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new { reader.Root.Version, reader.Root.DocType, documents },
            new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    Console.Error.WriteLine("Usage: Ofdrw.Cli create <new-file.ofd> | inspect <file.ofd>");
    return 2;
}
catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException or FormatException or NotSupportedException or System.Xml.XmlException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
