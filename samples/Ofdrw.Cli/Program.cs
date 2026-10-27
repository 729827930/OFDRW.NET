using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

try
{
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

    if (args.Length == 2 && args[0] == "inspect")
    {
        using var reader = OfdReader.Open(args[1]);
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

    Console.Error.WriteLine("Usage: Ofdrw.Cli create|create-graphics <new-file.ofd> | inspect <file.ofd>");
    return 2;
}
catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException or FormatException or NotSupportedException or System.Xml.XmlException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
