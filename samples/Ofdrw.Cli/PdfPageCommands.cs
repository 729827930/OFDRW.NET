using System.Globalization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Converter;

internal static class PdfPageCommands
{
    internal static int Run(string[] args)
    {
        var parsing=new OfdParsingOptions();var options=new PdfExportOptions();int? document=null;var seen=new HashSet<string>(StringComparer.Ordinal);
        static int Index(string text)=>int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&n>0?n-1:throw new ArgumentException("PDF CLI indexes must be positive one-based integers.");
        for(var i=3;i<args.Length;i++)
        {
            var flag=args[i];if(!seen.Add(flag))throw new ArgumentException("Duplicate convert-pdf option.");
            string Value()=>++i<args.Length?args[i]:throw new ArgumentException("Missing PDF option value.");
            switch(flag)
            {
                case "--pages":var value=Value();if(value.Length>11000)throw new ArgumentException("PDF page selection too long.");var tokens=value.Split(',');if(tokens.Length>1000)throw new ArgumentException("PDF occurrence limit1000 exceeded.");options=options with{PageIndexes=tokens.Select(Index).ToArray()};break;
                case "--document":document=Index(Value());break;
                case "--flatten-annotations":options=options with{FlattenAnnotations=true};break;
                case "--flatten-signatures":options=options with{FlattenSignatures=true};break;
                case "--embed-attachments":options=options with{EmbedAttachments=true};break;
                case "--namespace-bookmarks":options=options with{NamespaceBookmarks=true};break;
                case "--embed-custom-tags":options=options with{EmbedCustomTags=true};break;
                case "--omit-document-extensions":options=options with{OmitDocumentExtensions=true};break;
                case "--image-source":options=options with{ImageSources=ImageSourceArguments.Parse(Value())};break;
                case "--missing-deltax":options=options with{TextAdvances=TextAdvanceArguments.Parse(Value())};break;
                case "--round-dots":options=options with{RoundDots=Value()switch{"pdf"=>PdfRoundDotMode.PdfDashes,"source"=>PdfRoundDotMode.SourceCircles,_=>throw new ArgumentException("Round dots mode must be pdf or source.")}};break;
                case "--round-dot-flatness":options=options with{RoundDotFlatnessMm=double.TryParse(Value(),NumberStyles.Float,CultureInfo.InvariantCulture,out var flatness)?flatness:throw new ArgumentException("Round dot flatness must be a finite local-mm number.")};break;
                case "--legacy-namespace":parsing=parsing with{AllowLegacyNamespace=true};break;
                case "--strict-dates":parsing=parsing with{AllowNonPaddedDates=false};break;
                default:throw new ArgumentException("Unknown convert-pdf option: "+flag);
            }
        }
        using var reader=OfdReader.Open(args[1],parsing:parsing);PdfExporter.WriteWithOptions(reader,args[2],options,document);
        Console.WriteLine($"Exported {Path.GetFullPath(args[2])}");return 0;
    }
}
