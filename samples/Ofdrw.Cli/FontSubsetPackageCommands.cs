using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class FontSubsetPackageCommands
{
    internal static int Run(string[] args)
    {
        var operands=args.Skip(1).ToList();var prune=operands.Remove("--prune-cmap");var compact=operands.Remove("--compact-glyphs");var skipUnsupported=operands.Remove("--skip-unsupported-fonts");
        if(operands.Count is not(2 or 3))throw new ArgumentException("subset-fonts input.ofd new.ofd [one-based-document-number] [--prune-cmap] [--compact-glyphs]");
        var document=operands.Count==3?int.Parse(operands[2],NumberStyles.None,CultureInfo.InvariantCulture)-1:0;
        if(document<0)throw new ArgumentOutOfRangeException(nameof(args));
        var limits=(prune||compact||skipUnsupported)?new OfdFontSubsetLimits(TtfOptions:new(PruneCmap:prune,RenumberGlyphs:compact),SkipUnsupportedFonts:skipUnsupported):null;
        using var reader=OfdReader.Open(operands[0]);var result=OfdFontSubsetter.Build(reader,document,limits);
        result.Package.Write(operands[1],false);
        var summary=JsonSerializer.Serialize(new{result.DocumentIndex,result.ReplacedFonts,result.SkippedFonts,result.OriginalFontBytes,result.SubsetFontBytes,result.Parts},new JsonSerializerOptions{WriteIndented=true});
        if(Encoding.UTF8.GetByteCount(summary)>4*1024*1024)throw new InvalidDataException("Font subset summary exceeds4MiB.");
        Console.WriteLine(summary);return 0;
    }
}
