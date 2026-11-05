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
    internal static int InspectObjects(string[] args)
    {
        using var reader=OfdReader.Open(args[1]);var page=int.Parse(args[2],CultureInfo.InvariantCulture);var document=args.Length==4?int.Parse(args[3],CultureInfo.InvariantCulture)-1:0;var objects=reader.GetPage(page,document).Objects;
        if(objects.Count>4096)throw new InvalidDataException("inspect-objects output is limited to4096direct objects.");
        if(objects.Any(o=>o.Name.Namespace!=OfdXml.Namespace||o.Name.LocalName is not("TextObject"or"PathObject"or"ImageObject")))throw new NotSupportedException("inspect-objects supports direct OFD TextObject,PathObject and ImageObject only.");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new{Page=page,Document=document+1,Scope="original direct host objects; templates excluded",Objects=objects.Select(o=>new{Id=o.Id?.Value,o.Kind,o.Boundary,Transform=o.Style.Transform,Font=o.Kind=="TextObject"?OfdId.Parse(o.ToXml().RequireAttribute("Font")).Value:(uint?)null,Resource=o.Kind=="ImageObject"?o.ResourceId?.Value:null})},new JsonSerializerOptions{WriteIndented=true});
        if(bytes.Length>2*1024*1024)throw new InvalidDataException("inspect-objects JSON output exceeds2MiB.");Console.WriteLine(Encoding.UTF8.GetString(bytes));return 0;
    }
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
        if(plan.Metadata is{}patch)_=MetadataCommands.Apply(new DocumentInfo("metadata-preflight"),patch);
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
                editor.SetMetadata(MetadataCommands.Apply(editor.Metadata,metadata));
            }
            foreach(var operation in plan.Operations)
            {
                var action=operation.GetProperty("action").GetString();
                switch(action)
                {
                    case"clear-navigation":Fields(operation,"action");editor.ClearNavigation();break;
                    case"remove":Fields(operation,"action pages");editor.RemovePages(Pages(operation,"pages"));break;
                    case"move":Fields(operation,"action page to");editor.MovePage(Number(operation,"page"),Number(operation,"to"));break;
                    case"reorder":Fields(operation,"action pages");editor.Reorder(Pages(operation,"pages"));break;
                    case"duplicate":Fields(operation,"action page before");editor.DuplicatePage(Number(operation,"page"),Number(operation,"before"));break;
                    case"rotate":Fields(operation,"action page degrees");editor.RotatePage(Number(operation,"page"),Number(operation,"degrees"));break;
                    case"remove-object":Fields(operation,"action page object");editor.RemoveObject(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()));break;
                    case"transform-object":
                        Fields(operation,"action page object matrix");var values=operation.GetProperty("matrix");if(values.ValueKind!=JsonValueKind.Array||values.GetArrayLength()!=6)throw new JsonException("Object matrix requires[a,b,c,d,e,f].");var m=values.EnumerateArray().Select(v=>v.GetDouble()).ToArray();
                        editor.TransformObject(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()),new(m[0],m[1],m[2],m[3],m[4],m[5]));break;
                    case"set-appearance":
                        Fields(operation,"action page object fill stroke lineWidth alpha visible");
                        Rgba? Color(string name)
                        {
                            if(!operation.TryGetProperty(name,out var value))return null;
                            if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()is not(3 or 4))throw new JsonException("Appearance color requires[r,g,b]or[r,g,b,a]bytes.");
                            var channels=value.EnumerateArray().Select(c=>c.GetByte()).ToArray();return new(channels[0],channels[1],channels[2],channels.Length==4?channels[3]:(byte)255);
                        }
                        editor.SetObjectAppearance(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()),new(Color("fill"),Color("stroke"),operation.TryGetProperty("lineWidth",out var width)?width.GetDouble():null,operation.TryGetProperty("alpha",out var opacity)?opacity.GetByte():null,operation.TryGetProperty("visible",out var visibility)?visibility.GetBoolean():null));break;
                    case"replace-image":
                        Fields(operation,"action page object file mask");var imageFile=operation.GetProperty("file").GetString()??throw new JsonException("Image file path required.");
                        using(var imageInput=File.OpenRead(Path.GetFullPath(imageFile,Path.GetDirectoryName(Path.GetFullPath(args[1]))!)))
                        {
                            if(imageInput.Length is<1 or>8*1024*1024)throw new InvalidDataException("Image replacement input exceeds8MiB.");
                            var imageBytes=new byte[(int)imageInput.Length];imageInput.ReadExactly(imageBytes);if(imageInput.ReadByte()!=-1)throw new InvalidDataException("Image replacement input grew during read.");
                            var maskMode=operation.TryGetProperty("mask",out var maskValue)?maskValue.GetString() switch {"reject"=>ImageReplacementMaskMode.Reject,"preserve-binary"=>ImageReplacementMaskMode.PreserveBinary,_=>throw new JsonException("Image mask policy must be reject or preserve-binary.")}:ImageReplacementMaskMode.Reject;
                            editor.ReplaceImage(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()),imageBytes,maskMode);
                        }
                        break;
                    case"replace-text":
                        Fields(operation,"action page object text");var replacement=operation.GetProperty("text");if(replacement.ValueKind!=JsonValueKind.String)throw new JsonException("Replacement text must be a string.");editor.ReplaceText(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()),replacement.GetString()!);break;
                    case"replace-positioned-text":
                    case"replace-reading-text":
                    case"replace-text-codes":
                        Fields(operation,"action page object texts");var contents=operation.GetProperty("texts");if(contents.ValueKind!=JsonValueKind.Array||contents.GetArrayLength()<1||contents.GetArrayLength()>new EditLimits().MaxTextCodes)throw new JsonException("Replacement texts require a nonempty bounded array.");
                        var texts=contents.EnumerateArray().Select(v=>v.ValueKind==JsonValueKind.String?v.GetString()!:throw new JsonException("Each replacement TextCode must be a string.")).ToArray();if(action=="replace-positioned-text")editor.ReplaceTextCodesKeepingPositions(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()),texts);else if(action=="replace-reading-text")editor.ReplaceTextCodesAlongReadingDirection(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()),texts);else editor.ReplaceTextCodes(Number(operation,"page"),new OfdId(operation.GetProperty("object").GetUInt32()),texts);break;
                    case"overlay":
                        Fields(operation,"action page source sourcePage document dx dy behind annotationLayers");var overlaySource=Number(operation,"source");if(overlaySource<1||overlaySource>readers.Count)throw new ArgumentOutOfRangeException(nameof(args),"Edit source indices start at one.");
                        editor.OverlayPage(Number(operation,"page"),readers[overlaySource-1],Number(operation,"sourcePage"),Number(operation,"document",1)-1,operation.TryGetProperty("dx",out var dx)?dx.GetDouble():0,operation.TryGetProperty("dy",out var dy)?dy.GetDouble():0,operation.TryGetProperty("behind",out var behind)&&behind.GetBoolean(),operation.TryGetProperty("annotationLayers",out var tiers)&&tiers.GetBoolean());break;
                    case"insert":
                        Fields(operation,"action source document pages before");var source=Number(operation,"source");if(source<1||source>readers.Count)throw new ArgumentOutOfRangeException(nameof(args),"Edit source indices start at one.");
                        editor.InsertPages(Number(operation,"before"),readers[source-1],Number(operation,"document",1)-1,operation.TryGetProperty("pages",out _)?Pages(operation,"pages"):null);break;
                    case"fit-page":
                    case"crop":
                        Fields(operation,"action page box");var array=operation.GetProperty("box");if(array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()!=4)throw new JsonException("Crop box requires[x,y,width,height].");var v=array.EnumerateArray().Select(e=>e.GetDouble()).ToArray();if(action=="fit-page")editor.FitPage(Number(operation,"page"),new(v[0],v[1],v[2],v[3]));else editor.CropPage(Number(operation,"page"),new(v[0],v[1],v[2],v[3]));break;
                    default:throw new NotSupportedException("Unknown edit operation: "+action);
                }
            }
            editor.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{PageCount=editor.PageCount}));return 0;
        }
        finally{foreach(var reader in readers)reader.Dispose();}
    }
}
