using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class FontSubsetPackageCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4))throw new ArgumentException("subset-fonts input.ofd new.ofd [one-based-document-number]");
        var document=args.Length==4?int.Parse(args[3],NumberStyles.None,CultureInfo.InvariantCulture)-1:0;
        if(document<0)throw new ArgumentOutOfRangeException(nameof(args));
        using var reader=OfdReader.Open(args[1]);var result=OfdFontSubsetter.Build(reader,document);
        result.Package.Write(args[2],false);
        var summary=JsonSerializer.Serialize(new{result.DocumentIndex,result.ReplacedFonts,result.SkippedFonts,result.OriginalFontBytes,result.SubsetFontBytes,result.Parts},new JsonSerializerOptions{WriteIndented=true});
        if(Encoding.UTF8.GetByteCount(summary)>4*1024*1024)throw new InvalidDataException("Font subset summary exceeds4MiB.");
        Console.WriteLine(summary);return 0;
    }
}
