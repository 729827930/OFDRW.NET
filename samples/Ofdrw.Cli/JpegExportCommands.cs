using System.Globalization;
using Ofdrw.Converter;
using Ofdrw.Reader;

internal static class JpegExportCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length<3)throw new ArgumentException("export-jpeg input.ofd new.zip [--pages 1,2,...] [--document N] [--ppm N] [--rotation 0|90|180|270] [--index-base page|sequence] [--background RRGGBB] [--quality 1..100]");
        var options=new CanvasJpegOptions();var seen=new HashSet<string>(StringComparer.Ordinal);
        static int Positive(string s){if(!int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var n)||n<1)throw new ArgumentException("Expected positive one-based index.");return n;}
        for(var i=3;i<args.Length;)
        {
            var flag=args[i++];if(!seen.Add(flag))throw new ArgumentException("Duplicate JPEG export option.");
            if(flag=="--flatten-signatures"){options=options with{FlattenSignatures=true};continue;}
            if(i>=args.Length)throw new ArgumentException("Incomplete JPEG export option.");var value=args[i++];
            switch(flag)
            {
                case "--pages":if(value.Length>2048)throw new ArgumentException("JPEG page selection too long.");var tokens=value.Split(',');if(tokens.Length>32)throw new ArgumentException("At most32 page occurrences.");options=options with{PageIndexes=tokens.Select(s=>Positive(s)-1).ToArray()};break;
                case "--document":options=options with{DocumentIndex=Positive(value)-1};break;
                case "--ppm":if(!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var ppm)||!double.IsFinite(ppm))throw new ArgumentException("Finite JPEG density required.");options=options with{PixelsPerMillimeter=ppm};break;
                case "--rotation":if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var degrees))throw new ArgumentException("Quarter-turn required.");options=options with{Rotation=degrees};break;
                case "--index-base":options=options with{IndexBase=value switch{"page"=>ImageIndexBase.Page,"sequence"=>ImageIndexBase.Sequence,_=>throw new ArgumentException("Index base must be page or sequence.")}};break;
                case "--quality":options=options with{Quality=Positive(value)};break;
                case "--background":options=options with{Background=BackgroundColorText.Parse(value)};break;
                default:throw new ArgumentException("Unknown JPEG export option.");
            }
        }
        if(options.Quality is<1 or>100)throw new ArgumentException("JPEG quality must be1..100.");
        if(options.Rotation is not(0 or 90 or 180 or 270)||options.PixelsPerMillimeter is<.001 or>1000)throw new ArgumentException("JPEG rotation must be0/90/180/270 and density0.001..1000 pixels/mm.");
        using var reader=OfdReader.Open(args[1]);CanvasJpegExporter.WriteArchive(reader,args[2],options);Console.WriteLine("Exported bounded lossy RGB JPEG snapshots to ZIP; no signature authentication or redaction.");return 0;
    }
}
