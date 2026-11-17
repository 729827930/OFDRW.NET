using System.Globalization;
using Ofdrw.Converter;
using Ofdrw.Reader;

internal static class HtmlExportCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length<3)throw new ArgumentException("export-html input.ofd new.html [--pages 1,2,...] [--document N] [--width PX] [--flatten-annotations]");
        var options=new HtmlExportOptions();var seen=new HashSet<string>(StringComparer.Ordinal);
        static int Positive(string text)=>int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&n>0?n:throw new ArgumentException("HTML indexes and width must be positive integers.");
        for(var i=3;i<args.Length;i++)
        {
            var flag=args[i];if(!seen.Add(flag))throw new ArgumentException("Duplicate HTML option.");string Value()=>++i<args.Length?args[i]:throw new ArgumentException("Missing HTML option value.");
            switch(flag)
            {
                case "--pages":var value=Value();if(value.Length>352)throw new ArgumentException("HTML page selection too long.");var tokens=value.Split(',');if(tokens.Length>32)throw new ArgumentException("HTML occurrence limit32 exceeded.");options=options with{PageIndexes=tokens.Select(t=>Positive(t)-1).ToArray()};break;
                case "--document":options=options with{DocumentIndex=Positive(Value())-1};break;
                case "--width":options=options with{WidthPixels=Positive(Value())};break;
                case "--flatten-annotations":options=options with{FlattenAnnotations=true};break;
                case "--flatten-signatures":options=options with{FlattenSignatures=true};break;
                case "--omit-document-extensions":options=options with{OmitDocumentExtensions=true};break;
                default:throw new ArgumentException("Unknown export-html option: "+flag);
            }
        }
        using var reader=OfdReader.Open(args[1]);HtmlExporter.Write(reader,args[2],options);Console.WriteLine("Exported offline static HTML with outlined text; no selectable text layer or interactive navigation. NOT_VERIFIED.");return 0;
    }
}
