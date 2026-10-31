using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class ViewPreferenceCommands
{
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-view")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-view input.ofd [one-based-document-number]");
            var number=args.Length==3?int.Parse(args[2],NumberStyles.None,CultureInfo.InvariantCulture):1;if(number<1)throw new ArgumentOutOfRangeException(nameof(args));
            using var reader=OfdReader.Open(args[1]);var value=reader.GetViewPreferences(number-1);
            Console.WriteLine(JsonSerializer.Serialize(new{DocumentNumber=number,Present=value!=null,Effective=value,RawXml=value==null?null:OfdXml.CompactText(value.ToXml()),Scope="Initial-view hints, not enforcement; explicit render size ignores UI hints. PDF GUI adoption unverified."},new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}}));return 0;
        }
        if(args.Length!=4)throw new ArgumentException("edit-view plan.json new.ofd source.ofd");
        using var input=File.OpenRead(args[1]);if(input.Length>16384)throw new InvalidDataException("View plan exceeds16KiB.");var bytes=new byte[(int)input.Length];input.ReadExactly(bytes);if(input.ReadByte()!=-1)throw new InvalidDataException("View plan grew.");
        using var plan=JsonDocument.Parse(new UTF8Encoding(false,true).GetString(bytes),new JsonDocumentOptions{MaxDepth=8});Fields(plan.RootElement,"viewPreferences");if(!plan.RootElement.TryGetProperty("viewPreferences",out var node))throw new JsonException("Explicit viewPreferences required; null clears hints.");
        var declaration=node.ValueKind==JsonValueKind.Null?null:Read(node);using var source=OfdReader.Open(args[3]);new OfdViewPreferencesEditor(source).Build(declaration).Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
    private static void Fields(JsonElement node,string names)
    {if(node.ValueKind!=JsonValueKind.Object)throw new JsonException("View plan requires an object.");var allowed=names.Split(' ');var seen=new HashSet<string>(StringComparer.Ordinal);foreach(var p in node.EnumerateObject())if(!seen.Add(p.Name)||!allowed.Contains(p.Name))throw new JsonException("Unknown/duplicate view field: "+p.Name);}
    private static OfdViewPreferences Read(JsonElement node)
    {
        Fields(node,"pageMode pageLayout tabDisplay hideToolbar hideMenubar hideWindowUI zoom zoomMode");
        T? EnumValue<T>(string name)where T:struct,Enum
        {if(!node.TryGetProperty(name,out var value))return null;if(value.ValueKind!=JsonValueKind.String||!Enum.GetNames<T>().Contains(value.GetString()))throw new JsonException("View enum requires an exact named value: "+name);return Enum.Parse<T>(value.GetString()!);}
        bool? Flag(string name){if(!node.TryGetProperty(name,out var v))return null;if(v.ValueKind is not(JsonValueKind.True or JsonValueKind.False))throw new JsonException("View flag requires boolean.");return v.GetBoolean();}
        double? zoom=null;if(node.TryGetProperty("zoom",out var z)){if(z.ValueKind!=JsonValueKind.Number||!z.TryGetDouble(out var n))throw new JsonException("View zoom requires finite decimal number.");zoom=n;}
        return new(EnumValue<OfdPageMode>("pageMode"),EnumValue<OfdPageLayout>("pageLayout"),EnumValue<OfdTabDisplay>("tabDisplay"),Flag("hideToolbar"),Flag("hideMenubar"),Flag("hideWindowUI"),zoom,EnumValue<OfdZoomMode>("zoomMode"));
    }
}
