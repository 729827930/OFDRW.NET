using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Converter;

internal static class PdfTextCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is <2 or >4)throw new ArgumentException("extract-pdf-text input.pdf [--pages 1,2,...]");
        if(args.Length>2&&args[2]!="--pages")throw new ArgumentException("extract-pdf-text input.pdf [--pages 1,2,...]");
        var bytes=File.ReadAllBytes(args[1]);var result=PdfTextExtractor.Extract(bytes);
        if(args.Length==4)
        {
            var wanted=new HashSet<int>();foreach(var part in args[3].Split(',',StringSplitOptions.RemoveEmptyEntries)){if(!int.TryParse(part,NumberStyles.None,CultureInfo.InvariantCulture,out var page)||page<1)throw new ArgumentException("Pages must be positive integers.");wanted.Add(page);}
            result=result with{Pages=result.Pages.Where(p=>wanted.Contains(p.PageNumber)).ToArray()};
        }
        var text=JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true,MaxDepth=16});
        if(Encoding.UTF8.GetByteCount(text)>4*1024*1024)throw new InvalidDataException("PDF text report exceeds4MiB.");
        Console.WriteLine(text);return 0;
    }
}
