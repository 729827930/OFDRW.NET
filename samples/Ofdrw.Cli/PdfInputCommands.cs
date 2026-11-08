using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Converter;

internal static class PdfInputCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is <2 or >4)throw new ArgumentException("inspect-pdf input.pdf [--pages 1,2,...]");
        var pagesArg=args.Length==4&&args[2]=="--pages"?args[3]:args.Length==3&&args[2]=="--pages"?null:null;
        if(args.Length==3&&args[2]!="--pages")throw new ArgumentException("inspect-pdf input.pdf [--pages 1,2,...]");
        if(args.Length==4&&args[2]!="--pages")throw new ArgumentException("inspect-pdf input.pdf [--pages 1,2,...]");
        var bytes=File.ReadAllBytes(args[1]);var info=PdfInput.Inspect(bytes);
        if(pagesArg!=null)
        {
            var wanted=new HashSet<int>();foreach(var part in pagesArg.Split(',',StringSplitOptions.RemoveEmptyEntries)){if(!int.TryParse(part,NumberStyles.None,CultureInfo.InvariantCulture,out var page)||page<1)throw new ArgumentException("Pages must be positive integers.");wanted.Add(page);}
            info=info with{Pages=info.Pages.Where(p=>wanted.Contains(p.PageNumber)).ToArray()};
        }
        var text=JsonSerializer.Serialize(info,new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}});
        if(Encoding.UTF8.GetByteCount(text)>4*1024*1024)throw new InvalidDataException("PDF inspect report exceeds4MiB.");
        Console.WriteLine(text);return 0;
    }
}
