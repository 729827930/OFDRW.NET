using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class TextMapCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=4)throw new ArgumentException("map-text plan.json new.ofd source.ofd");
        using var input=File.OpenRead(args[1]);if(input.Length>1024*1024)throw new InvalidDataException("Text map plan exceeds1MiB.");
        var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Text map plan grew during read.");
        using var doc=JsonDocument.Parse(new UTF8Encoding(false,true).GetString(raw),new JsonDocumentOptions{MaxDepth=8});var p=doc.RootElement;
        Fields(p,"mapping pages document modificationDate requireEveryKey");var map=p.GetProperty("mapping");if(map.ValueKind!=JsonValueKind.Object)throw new JsonException("Mapping must be an object.");
        var values=new Dictionary<string,string>(StringComparer.Ordinal);long chars=0;var bounds=new TextMapLimits();
        foreach(var pair in map.EnumerateObject())
        {
            if(pair.Value.ValueKind!=JsonValueKind.String||values.Count>=bounds.MaxMappings)throw new JsonException("Text map requires at most256string values.");
            var value=pair.Value.GetString()!;chars+=(long)pair.Name.Length+value.Length;if(chars>bounds.MaxMapCharacters)throw new InvalidDataException("Text map character budget exceeded.");
            XmlConvert.VerifyXmlChars(pair.Name);XmlConvert.VerifyXmlChars(value);if(!values.TryAdd(pair.Name,value))throw new JsonException("Duplicate ordinal text map key.");
        }
        int[]? pages=null;if(p.TryGetProperty("pages",out var list))
        {
            if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength()>1000)throw new JsonException("Pages must be a bounded array.");
            pages=list.EnumerateArray().Select(v=>v.GetInt32()).ToArray();if(pages.Any(v=>v<1)||pages.Distinct().Count()!=pages.Length)throw new JsonException("Pages must be positive and unique.");
        }
        var number=p.TryGetProperty("document",out var d)?d.GetInt32():1;if(number<1)throw new JsonException("Document must be positive.");
        DateOnly? date=p.TryGetProperty("modificationDate",out var m)?DateOnly.ParseExact(m.GetString()!,"yyyy-MM-dd",CultureInfo.InvariantCulture):null;
        var required=p.TryGetProperty("requireEveryKey",out var requiredNode)&&requiredNode.GetBoolean();
        using var reader=OfdReader.Open(args[3]);var editor=new OfdEditor(reader,number-1,date);var result=editor.ReplaceTextMap(values,pages,required);
        var json=JsonSerializer.SerializeToUtf8Bytes(new{SourceDocumentNumber=number,OutputScope="one selected input document",Scope="original host complete TextCode exact ordinal matching; no substring, reflow, template or annotation replacement",result.MatchedCodes,result.MatchedObjects,result.MatchedPages,result.UnmatchedKeys},new JsonSerializerOptions{WriteIndented=true});
        if(json.Length>1024*1024)throw new InvalidDataException("Text map JSON result budget exceeded.");editor.Build().Write(args[2]);Console.WriteLine(Encoding.UTF8.GetString(json));return 0;
    }
    private static void Fields(JsonElement node,string? allowed)
    {
        if(node.ValueKind!=JsonValueKind.Object)throw new JsonException("Text map fields must be objects.");var names=allowed?.Split(' ');var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in node.EnumerateObject())if(!seen.Add(p.Name)||names!=null&&!names.Contains(p.Name))throw new JsonException("Unknown/duplicate text map field: "+p.Name);
    }
}
