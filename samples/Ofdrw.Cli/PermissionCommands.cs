using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class PermissionCommands
{
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-permissions")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-permissions input.ofd [one-based-document-number]");
            var index=args.Length==3?int.Parse(args[2],NumberStyles.None,CultureInfo.InvariantCulture)-1:0;if(index<0)throw new ArgumentOutOfRangeException(nameof(args));
            using var reader=OfdReader.Open(args[1]);var value=reader.GetPermissions(index);
            Console.WriteLine(JsonSerializer.Serialize(new{DocumentNumber=index+1,Present=value!=null,Effective=value??new OfdPermissions(),RawXml=value==null?null:OfdXml.CompactText(value.ToXml()),Policy="Only effective-unrestricted declarations without ValidPeriod are supported by bounded transformations; no DRM or print/capture enforcement."},new JsonSerializerOptions{WriteIndented=true}));return 0;
        }
        if(args.Length!=4)throw new ArgumentException("edit-permissions plan.json new.ofd source.ofd");
        using var input=File.OpenRead(args[1]);if(input.Length>16384)throw new InvalidDataException("Permission JSON plan exceeds16KiB.");var bytes=new byte[(int)input.Length];input.ReadExactly(bytes);if(input.ReadByte()!=-1)throw new InvalidDataException("Permission JSON plan grew.");
        using var plan=JsonDocument.Parse(new UTF8Encoding(false,true).GetString(bytes),new JsonDocumentOptions{MaxDepth=8});Fields(plan.RootElement,"permissions");
        if(!plan.RootElement.TryGetProperty("permissions",out var node))throw new JsonException("permissions is required; explicit null clears only an unrestricted source declaration.");
        var declaration=node.ValueKind==JsonValueKind.Null?null:Read(node);
        using var source=OfdReader.Open(args[3]);new OfdPermissionsEditor(source).Build(declaration).Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
    private static void Fields(JsonElement e,string allowed)
    {
        if(e.ValueKind!=JsonValueKind.Object)throw new JsonException("Permissions requires an object.");var names=allowed.Split(' ');var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in e.EnumerateObject())if(!seen.Add(p.Name)||!names.Contains(p.Name))throw new JsonException("Unknown/duplicate permission field: "+p.Name);
    }
    private static OfdPermissions Read(JsonElement e)
    {
        Fields(e,"edit annot export signature watermark printScreen print validPeriod");
        bool? Flag(JsonElement source,string name)=>source.TryGetProperty(name,out var value)?value.ValueKind is JsonValueKind.True or JsonValueKind.False?value.GetBoolean():throw new JsonException("Permission flag must be boolean."):null;
        OfdPrintPermission? print=null;OfdValidityPeriod? period=null;
        if(e.TryGetProperty("print",out var p))
        {
            Fields(p,"printable copies");var copies=-1;if(p.TryGetProperty("copies",out var c)&&!c.TryGetInt32(out copies))throw new JsonException("Copies requires an Int32 integer.");print=new(Flag(p,"printable")??true,copies);
        }
        if(e.TryGetProperty("validPeriod",out var v))
        {
            Fields(v,"startDate endDate");DateTime? Date(string name)
            {
                if(!v.TryGetProperty(name,out var value))return null;if(value.ValueKind!=JsonValueKind.String||!DateTime.TryParseExact(value.GetString(),"yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out var dt))throw new JsonException("Validity dates require real ISO local whole seconds, without timezone or rollover.");return DateTime.SpecifyKind(dt,DateTimeKind.Unspecified);
            }
            period=new(Date("startDate"),Date("endDate"));
        }
        return new(Flag(e,"edit"),Flag(e,"annot"),Flag(e,"export"),Flag(e,"signature"),Flag(e,"watermark"),Flag(e,"printScreen"),print,period);
    }
}
