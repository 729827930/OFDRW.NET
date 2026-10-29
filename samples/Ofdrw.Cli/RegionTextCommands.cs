using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
internal static class RegionTextCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is<7 or>10)throw new ArgumentException("extract-region input.ofd page x y width height [document] [--include-templates]");
        var page=int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture);var box=new Box(OfdXml.ParseNumber(args[3]),OfdXml.ParseNumber(args[4]),OfdXml.ParseNumber(args[5]),OfdXml.ParseNumber(args[6]));var doc=0;var expanded=false;var documentSeen=false;
        for(var i=7;i<args.Length;i++)
        {
            if(args[i]=="--include-templates"){if(expanded)throw new ArgumentException("Duplicate --include-templates.");expanded=true;}
            else{if(documentSeen||args[i].StartsWith("--",StringComparison.Ordinal))throw new ArgumentException("Unknown or duplicate extract-region argument.");doc=int.Parse(args[i],System.Globalization.CultureInfo.InvariantCulture);documentSeen=true;}
        }
        using var reader=OfdReader.Open(args[1]);var hits=reader.GetPageTextInRegion(page,box,doc,expanded);var bytes=JsonSerializer.SerializeToUtf8Bytes(new{Page=page,Document=doc,Region=box,Scope=expanded?"Host/template/vector source baselines; annotations excluded":"Direct host/PageBlock source baselines",Hits=hits},new JsonSerializerOptions{WriteIndented=true});
        if(bytes.Length>2*1024*1024)throw new InvalidDataException("Region JSON output exceeds2MiB.");Console.Write(System.Text.Encoding.UTF8.GetString(bytes));return 0;
    }
}
