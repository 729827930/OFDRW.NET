using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class EditCommands
{
    private sealed record Plan(IReadOnlyList<JsonElement> Operations,int Document=1,DateOnly? ModificationDate=null,JsonElement? Metadata=null);
    private static void Fields(JsonElement element,string allowed)
    {
        if(element.ValueKind!=JsonValueKind.Object)throw new JsonException("Edit item must be an object.");var names=allowed.Split(' ');var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var property in element.EnumerateObject())if(!seen.Add(property.Name)||!names.Contains(property.Name,StringComparer.Ordinal))throw new JsonException("Unknown/duplicate edit property: "+property.Name);
    }
    private static int Number(JsonElement e,string name,int? fallback=null)=>e.TryGetProperty(name,out var value)?value.GetInt32():fallback??throw new JsonException("Missing edit property: "+name);
    private static int[] Pages(JsonElement e,string name)
    {
        var value=e.GetProperty(name);if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>1000)throw new JsonException("Edit page list requires at most1000integers.");return value.EnumerateArray().Select(v=>v.GetInt32()).ToArray();
    }
    private static DateOnly? Date(JsonElement e)=>e.ValueKind==JsonValueKind.Null?null:DateOnly.ParseExact(e.GetString()??throw new JsonException("Date cannot be empty."),"yyyy-MM-dd",CultureInfo.InvariantCulture);
    internal static int Edit(string[] args)
    {
        if(args.Length>19)throw new ArgumentException("edit-ofd accepts1..16explicit source files.");using var input=File.OpenRead(args[1]);if(input.Length>1024*1024)throw new InvalidDataException("Edit JSON input exceeds1MiB.");var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Edit input grew during bounded read.");
        var text=new UTF8Encoding(false,true).GetString(raw);if(text.StartsWith('\uFEFF'))text=text[1..];var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,MaxDepth=32,AllowDuplicateProperties=false};
        var plan=JsonSerializer.Deserialize<Plan>(text,options)??throw new JsonException("Edit plan cannot be null.");if(plan.Operations==null||plan.Operations.Count>10000)throw new InvalidDataException("Edit operation count exceeds10000.");
        var readers=new List<OfdReader>();long bytes=0;
        try
        {
            foreach(var path in args.Skip(3))
            {
                var remaining=128*1024*1024-bytes;if(remaining<=0)throw new InvalidDataException("Edit compressed-input budget exhausted.");using var file=File.OpenRead(path);readers.Add(OfdReader.Open(file,new PackageLimits{MaxArchiveBytes=Math.Min(100*1024*1024,remaining)}));bytes+=file.Position;
                if(readers[^1].Root.Documents.Any(d=>d.Signatures!=null))throw new NotSupportedException("edit-ofd refuses declared signed source files.");
            }
            var editor=new OfdEditor(readers[0],plan.Document-1,plan.ModificationDate);
            if(plan.Metadata is{}metadata)
            {
                Fields(metadata,"title author creator creatorVersion creationDate");var info=editor.Metadata;
                foreach(var property in metadata.EnumerateObject())info=property.Name switch{"title"=>info with{Title=property.Value.GetString()},"author"=>info with{Author=property.Value.GetString()},"creator"=>info with{Creator=property.Value.GetString()},"creatorVersion"=>info with{CreatorVersion=property.Value.GetString()},"creationDate"=>info with{CreationDate=Date(property.Value),OriginalCreationDate=null},_=>throw new JsonException("Unknown edit metadata.")};
                editor.SetMetadata(info);
            }
            foreach(var operation in plan.Operations)
            {
                var action=operation.GetProperty("action").GetString();
                switch(action)
                {
                    case"remove":Fields(operation,"action pages");editor.RemovePages(Pages(operation,"pages"));break;
                    case"move":Fields(operation,"action page to");editor.MovePage(Number(operation,"page"),Number(operation,"to"));break;
                    case"reorder":Fields(operation,"action pages");editor.Reorder(Pages(operation,"pages"));break;
                    case"duplicate":Fields(operation,"action page before");editor.DuplicatePage(Number(operation,"page"),Number(operation,"before"));break;
                    case"rotate":Fields(operation,"action page degrees");editor.RotatePage(Number(operation,"page"),Number(operation,"degrees"));break;
                    case"overlay":
                        Fields(operation,"action page source sourcePage document dx dy behind");var overlaySource=Number(operation,"source");if(overlaySource<1||overlaySource>readers.Count)throw new ArgumentOutOfRangeException(nameof(args),"Edit source indices start at one.");
                        editor.OverlayPage(Number(operation,"page"),readers[overlaySource-1],Number(operation,"sourcePage"),Number(operation,"document",1)-1,operation.TryGetProperty("dx",out var dx)?dx.GetDouble():0,operation.TryGetProperty("dy",out var dy)?dy.GetDouble():0,operation.TryGetProperty("behind",out var behind)&&behind.GetBoolean());break;
                    case"insert":
                        Fields(operation,"action source document pages before");var source=Number(operation,"source");if(source<1||source>readers.Count)throw new ArgumentOutOfRangeException(nameof(args),"Edit source indices start at one.");
                        editor.InsertPages(Number(operation,"before"),readers[source-1],Number(operation,"document",1)-1,operation.TryGetProperty("pages",out _)?Pages(operation,"pages"):null);break;
                    case"crop":
                        Fields(operation,"action page box");var array=operation.GetProperty("box");if(array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()!=4)throw new JsonException("Crop box requires[x,y,width,height].");var v=array.EnumerateArray().Select(e=>e.GetDouble()).ToArray();editor.CropPage(Number(operation,"page"),new(v[0],v[1],v[2],v[3]));break;
                    default:throw new NotSupportedException("Unknown edit operation: "+action);
                }
            }
            editor.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{PageCount=editor.PageCount}));return 0;
        }
        finally{foreach(var reader in readers)reader.Dispose();}
    }
}
