using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Converter;

internal static class PdfOfdCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=5||args[3]!="--font")throw new ArgumentException("pdf-to-ofd input.pdf new.ofd --font licensed.ttf");
        var pdf=File.ReadAllBytes(args[1]);var font=File.ReadAllBytes(args[4]);var result=PdfOfdConverter.Convert(pdf,font);
        result.Package.Write(args[2],false);
        var summary=JsonSerializer.Serialize(new{result.PageCount,Pages=result.Pages},new JsonSerializerOptions{WriteIndented=true});
        if(Encoding.UTF8.GetByteCount(summary)>4*1024*1024)throw new InvalidDataException("PDF conversion summary exceeds4MiB.");
        Console.WriteLine(summary);return 0;
    }
}
