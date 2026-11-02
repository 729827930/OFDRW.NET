using System.Globalization;
using System.Text.Json;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;

internal static class PlainTextCommands
{
    internal static int Run(string[] args)
    {
        static int Integer(string s){if(!int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var n)||n<1)throw new ArgumentException("Expected positive one-based integer.");return n;}
        if(args[0]=="export-text")
        {
            if(args.Length<3)throw new ArgumentException("export-text input.ofd new.txt [pages1,2,...] [--document N] [--objects id,id,...] [--include-templates-and-composites]");int? document=null;int[]? pages=null;var includeScene=false;var i=3;
            if(i<args.Length&&!args[i].StartsWith("--",StringComparison.Ordinal)){if(args[i].Length>8192)throw new InvalidDataException("Text export page plan budget exceeded.");var tokens=args[i++].Split(',');if(tokens.Length>1000)throw new InvalidDataException("Text export page count budget exceeded.");pages=tokens.Select(s=>Integer(s)-1).ToArray();}
            HashSet<OfdId>? objects=null;var seenOptions=new HashSet<string>(StringComparer.Ordinal);
            while(i<args.Length)
            {
                var flag=args[i++];if(!seenOptions.Add(flag))throw new ArgumentException("Duplicate text export option.");
                if(flag=="--include-templates-and-composites"){includeScene=true;continue;}
                if(i>=args.Length)throw new ArgumentException("Incomplete text export option.");
                if(flag=="--document")document=Integer(args[i++])-1;
                else if(flag=="--objects")
                {var plan=args[i++];if(plan.Length>8192)throw new InvalidDataException("Text object selection plan budget exceeded.");var ids=plan.Split(',');if(ids.Length>1024)throw new InvalidDataException("At most1024 explicit source text IDs.");objects=[];foreach(var id in ids)if(!objects.Add(OfdId.Parse(id)))throw new ArgumentException("Duplicate source text ID.");}
                else throw new ArgumentException("Unknown text export option.");
            }
            ExtractorFilter? filter=objects is null?null:(text,code)=>objects.Contains(text.Id)?code.Text:null;
            using var reader=OfdReader.Open(args[1]);TextExporter.Write(reader,args[2],new(DocumentIndex:document??0,PageIndexes:pages){Filter=filter,IncludeTemplatesAndComposites=includeScene});Console.WriteLine(includeScene?"Exported supported template/composite/body source TextCode occurrences; not OCR, visible ink, or authentication.":"Exported host source TextCode values; not OCR, visual reading order, or authentication.");return 0;
        }
        if(args.Length<4)throw new ArgumentException("convert-text licensed-font new.ofd unicode.txt [more.txt...] [--page width height] [--size mm]");
        var inputs=new List<string>();var next=3;while(next<args.Length&&!args[next].StartsWith("--",StringComparison.Ordinal)){if(inputs.Count>=16)throw new InvalidDataException("At most16 explicit text inputs.");inputs.Add(args[next++]);}if(inputs.Count==0)throw new ArgumentException("Explicit text input required.");var page=new FlowPage();var size=3d;var seen=new HashSet<string>(StringComparer.Ordinal);
        while(next<args.Length)
        {
            var flag=args[next++];if(!seen.Add(flag))throw new ArgumentException("Duplicate text conversion option.");
            double Number(){if(next>=args.Length||!double.TryParse(args[next++],NumberStyles.Float,CultureInfo.InvariantCulture,out var n)||!double.IsFinite(n))throw new ArgumentException("Finite text conversion number required.");return n;}
            if(flag=="--size")size=Number();else if(flag=="--page")page=new(Number(),Number());else throw new ArgumentException("Unknown text conversion option.");
        }
        if(size is<.1 or>100)throw new ArgumentException("Text size must be0.1..100mm.");_=new FlowDocument(page);var bytes=new List<ReadOnlyMemory<byte>>();var total=0;
        foreach(var name in inputs){using var s=File.OpenRead(name);var data=TextConverter.ReadInput(s,1024*1024-total);total+=data.Length;bytes.Add(data);}
        using var font=File.OpenRead(args[1]);var result=TextConverter.Build(bytes,Ofdrw.Font.SfntFont.ReadBoundedBytes(font,new(MaxBytes:16*1024*1024)),new(page,size));result.Flow.Package.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{result.Flow.PageCount,result.Encodings,result.LinesPerInput,Scope="one logical input line per measured paragraph; explicit font, no fallback/OCR"}));return 0;
    }
}
