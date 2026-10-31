using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class CustomTagCommands
{
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-custom-tags")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-custom-tags source.ofd [one-based-document]");var doc=args.Length==3?Positive(args[2]):1;using var reader=OfdReader.Open(args[1]);var entries=reader.GetCustomTags(doc-1);
            var output=JsonSerializer.SerializeToUtf8Bytes(new{DocumentNumber=doc,Scope="passive detached XML declarations; no schema validation or OFD/PDF object-ID rebinding",Entries=entries.Select((e,i)=>new{EntryNumber=i+1,e.Metadata.TypeId,e.Metadata.NameSpace,e.Metadata.FileLocation,e.Metadata.SchemaLocation,e.PartPath,e.ByteLength,e.SchemaPartPath,e.SchemaByteLength})},new JsonSerializerOptions{WriteIndented=true});if(output.Length>1024*1024)throw new InvalidDataException("Custom tag inspection output exceeds1MiB.");Console.WriteLine(Encoding.UTF8.GetString(output));return 0;
        }
        if(args[0]=="extract-custom-tag")
        {
            if(args.Length is <4 or >6)throw new ArgumentException("extract-custom-tag source.ofd entry-number new.xml [document-number] [--schema]");var entry=Positive(args[2]);var doc=1;var schema=false;var numbered=false;
            foreach(var option in args.Skip(4))if(option=="--schema"&&!schema)schema=true;else if(!numbered&&option!="--schema"){doc=Positive(option);numbered=true;}else throw new ArgumentException("Duplicate/unknown custom tag extraction option.");
            using var reader=OfdReader.Open(args[1]);var bytes=reader.ReadCustomTag(entry,doc-1,schema);using var file=new FileStream(args[3],FileMode.CreateNew,FileAccess.Write);file.Write(bytes);Console.WriteLine("Extracted original custom XML bytes");return 0;
        }
        if(args.Length is <4 or >20)throw new ArgumentException("edit-custom-tags plan.json new.ofd source.ofd [explicit-xml ... up to16]");
        var raw=Read(args[1],1024*1024);using var plan=JsonDocument.Parse(new UTF8Encoding(false,true).GetString(raw),new JsonDocumentOptions{MaxDepth=8});var node=plan.RootElement;Fields(node,"entries");var rows=node.GetProperty("entries");if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()>64)throw new JsonException("Custom tag entries must be an array of at most64.");
        var definitions=new List<(string Type,string? Namespace,int Payload,int? Schema)>();var sizes=new Dictionary<int,int>();var paths=args.Skip(4).ToArray();
        int Index(JsonElement value,bool schema)
        {var i=value.GetInt32();if(i<1||i>paths.Length)throw new JsonException("Custom XML file index outside explicit payload list.");var limit=schema?256*1024:2*1024*1024;sizes[i]=Math.Min(sizes.GetValueOrDefault(i,limit),limit);return i;}
        foreach(var row in rows.EnumerateArray())
        {
            Fields(row,"typeId nameSpace payload schema");var type=row.GetProperty("typeId").GetString()??throw new JsonException("TypeID cannot be null.");var ns=row.TryGetProperty("nameSpace",out var n)&&n.ValueKind!=JsonValueKind.Null?n.GetString():null;var payload=Index(row.GetProperty("payload"),false);var schema=row.TryGetProperty("schema",out var s)&&s.ValueKind!=JsonValueKind.Null?Index(s,true):(int?)null;_=new OfdCustomTag(type,"content.xml",ns,schema==null?null:"schema.xml");definitions.Add((type,ns,payload,schema));
        }
        var files=new Dictionary<int,byte[]>();long total=0;foreach(var kv in sizes){var bytes=Read(paths[kv.Key-1],kv.Value);total+=bytes.Length;if(total>16*1024*1024)throw new InvalidDataException("Custom XML aggregate file bytes exceed16MiB.");files.Add(kv.Key,bytes);}
        var content=definitions.Select(d=>new CustomTagContent(d.Type,files[d.Payload],d.Namespace,d.Schema is{}s?files[s]:null)).ToArray();using var source=OfdReader.Open(args[3]);new OfdCustomTagsEditor(source).Build(content).Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{Entries=content.Length,Scope="single unsigned document; page/object IDs unchanged; old unreferenced parts retained, not redaction"}));return 0;
    }
    private static int Positive(string value){var n=int.Parse(value,NumberStyles.None,CultureInfo.InvariantCulture);return n>0?n:throw new ArgumentOutOfRangeException(nameof(value));}
    private static byte[] Read(string path,int limit)
    {using var stream=File.OpenRead(path);if(stream.Length>limit)throw new InvalidDataException("Custom XML/plan file exceeds byte budget.");var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);if(stream.ReadByte()!=-1)throw new InvalidDataException("Custom XML/plan grew during bounded read.");return bytes;}
    private static void Fields(JsonElement node,string allowed)
    {if(node.ValueKind!=JsonValueKind.Object)throw new JsonException("Custom tag plan item must be an object.");var names=allowed.Split(' ');var seen=new HashSet<string>(StringComparer.Ordinal);foreach(var p in node.EnumerateObject())if(!seen.Add(p.Name)||!names.Contains(p.Name))throw new JsonException("Unknown/duplicate custom tag plan field: "+p.Name);}
}
