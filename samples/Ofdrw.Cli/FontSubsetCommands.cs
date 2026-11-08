using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Reader;

internal static class FontSubsetCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("inspect-font-subset input.ofd [one-based-document-number]");
        var document=args.Length==3?int.Parse(args[2],NumberStyles.None,CultureInfo.InvariantCulture)-1:0;
        if(document<0)throw new ArgumentOutOfRangeException(nameof(args));
        using var reader=OfdReader.Open(args[1]);var report=reader.ReadFontSubsetReport(document);
        var text=JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true,MaxDepth=16,Converters={new JsonStringEnumConverter()}});
        if(Encoding.UTF8.GetByteCount(text)>4*1024*1024)throw new InvalidDataException("Font subset report exceeds4MiB.");
        Console.WriteLine(text);return 0;
    }
}
