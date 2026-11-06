using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class AnnotationCommands
{
    private sealed record Plan(string ModificationDate,Operation[] Operations);
    private sealed record Code(string Text,double? X,double? Y);
    private sealed record Operation(string Action,int Page,uint? Id=null,int? Destination=null,double[]? Boundary=null,int[]? Color=null,
        string? Creator=null,string? LastModDate=null,string? Remark=null,bool? Visible=null,bool? ReadOnly=null,
        int? Image=null,byte? Alpha=null,int? Rotation=null,double[]? Viewport=null,bool? AppearanceVisible=null,
        string? Text=null,uint? Font=null,double? Size=null,double? X=null,double? Y=null,int? Depth=null,Code[]? Codes=null);
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-annots")
        {
            if(args.Length!=2)throw new ArgumentException("inspect-annots input.ofd");using var r=OfdReader.Open(args[1]);
            if(r.Root.Documents.Count>16)throw new InvalidDataException("Annotation inspection document limit exceeded.");long chars=0,count=0,pageCount=0,reserved=1024;
            for(var d=0;d<r.Root.Documents.Count;d++)foreach(var page in r.GetAnnotationAppearances(d))
            {
                chars+=page.PartPath.Length;reserved+=512+6L*page.PartPath.Length;if(reserved>2*1024*1024)throw new InvalidDataException("Annotation inspection output reservation exceeded.");if(++pageCount>1000||chars>256*1024)throw new InvalidDataException("Annotation inspection aggregate page/path limit exceeded.");
                foreach(var a in page.Annotations){if(GroupedAnnotation.Unwrap(a) is MultiCodeTextAnnotation multi)reserved+=multi.Codes.Sum(c=>256L+48L*c.Advances.Count);chars+=a.Metadata.Creator.Length+(a.Metadata.Remark?.Length??0)+a.TextCharacterCount;reserved+=512+48L*a.DefinitionIds.Count+6L*(a.Metadata.Creator.Length+(a.Metadata.Remark?.Length??0)+a.TextCharacterCount);if(++count>4096||chars>256*1024||reserved>2*1024*1024)throw new InvalidDataException("Annotation inspection aggregate metadata limit exceeded.");}
            }
            var output=JsonSerializer.Serialize(Enumerable.Range(0,r.Root.Documents.Count).Select(d=>new{Document=d,Pages=r.GetAnnotationAppearances(d).Select(p=>new{PageID=p.PageId.Value,p.PartPath,Annotations=p.Annotations.Select(a=>new{ID=a.Id.Value,GraphicID=a.GraphicId.Value,Type=a.AnnotationType,AppearanceKind=GroupedAnnotation.Unwrap(a) is PathCollectionAnnotation?"PathCollection":a.DrawingObject.Kind,PathCount=(GroupedAnnotation.Unwrap(a) as PathCollectionAnnotation)?.DrawingObjectCount,GroupBlocks=(a as GroupedAnnotation)?.Structure.Blocks,Text=(GroupedAnnotation.Unwrap(a) as TextAnnotation)?.Text,FontID=(GroupedAnnotation.Unwrap(a) as TextAnnotation)?.Text.Font.Value??(GroupedAnnotation.Unwrap(a) as MultiCodeTextAnnotation)?.Codes[0].Text.Font.Value,TextCodes=(GroupedAnnotation.Unwrap(a) as MultiCodeTextAnnotation)?.Codes.Select(c=>new{c.Text.Text,c.Text.X,c.Text.Y,DeltaX=c.Advances}),Rectangle=(GroupedAnnotation.Unwrap(a) as PathAnnotation)?.Rectangle,PathBoundary=GroupedAnnotation.Unwrap(a) is PathAppearanceAnnotation or HighlightAnnotation or PathCollectionAnnotation? a.Boundary:(Box?)null,PathCommands=(GroupedAnnotation.Unwrap(a) as PathCollectionAnnotation)?.CommandCount??(GroupedAnnotation.Unwrap(a) as PathAppearanceAnnotation)?.CommandCount??(GroupedAnnotation.Unwrap(a) as HighlightAnnotation)?.CommandCount,Image=(GroupedAnnotation.Unwrap(a) as ImageAnnotation)?.Image,ResourceID=(GroupedAnnotation.Unwrap(a) as ImageAnnotation)?.ResourceId.Value,ImageInfo=GroupedAnnotation.Unwrap(a) is ImageAnnotation image?r.GetAnnotationImageInfo(image.ResourceId,d):null})})}),new JsonSerializerOptions{DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull});
            if(System.Text.Encoding.UTF8.GetByteCount(output)>2*1024*1024)throw new InvalidDataException("Annotation inspection output limit exceeded.");Console.WriteLine(output);return 0;
        }
        if(args.Length is <4 or >20)throw new ArgumentException("edit-annots plan.json output.ofd input.ofd [explicit-image.png|jpg|bmp|gif|tif ... up to16]");
        using var stream=File.OpenRead(args[1]);if(stream.Length>1024*1024)throw new InvalidDataException("Annotation plan exceeds1MiB.");var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);if(stream.ReadByte()!=-1)throw new InvalidDataException("Annotation plan grew during read.");
        using(var check=JsonDocument.Parse(bytes,new(){MaxDepth=16}))Duplicates(check.RootElement);
        var plan=JsonSerializer.Deserialize<Plan>(bytes,new JsonSerializerOptions{PropertyNameCaseInsensitive=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=16})??throw new ArgumentException("Null annotation plan.");
        if(plan.Operations==null||plan.Operations.Length is <1 or >10000)throw new ArgumentException("Annotation plan requires1..10000 operations.");
        using var reader=OfdReader.Open(args[3]);var editor=new OfdAnnotationEditor(reader,Date(plan.ModificationDate));var added=new List<uint>();var images=new Dictionary<int,byte[]>();long imageBytes=0;
        byte[] ImageData(int number)
        {
            if(number<1||number>args.Length-4)throw new ArgumentException("Image index must select an explicit supported raster argument starting at one.");
            if(images.TryGetValue(number,out var cached))return cached;using var input=File.OpenRead(args[number+3]);
            if(input.Length>Math.Min(16*1024*1024,32*1024*1024-imageBytes))throw new InvalidDataException("Annotation supported raster arguments exceed encoded input budget.");
            var data=new byte[(int)input.Length];input.ReadExactly(data);if(input.ReadByte()!=-1)throw new InvalidDataException("Image argument grew during bounded read.");imageBytes+=data.Length;images.Add(number,data);return data;
        }
        static Box? View(Operation op)
        {if(op.Viewport==null)return null;if(op.Viewport.Length!=4)throw new ArgumentException("Viewport requires four numbers.");return new(op.Viewport[0],op.Viewport[1],op.Viewport[2],op.Viewport[3]);}
        foreach(var op in plan.Operations)
        {
            if(op==null)throw new ArgumentException("Null annotation operation.");
            if(op.Codes!=null&&op.Action is not("add-text-codes"or"update-text-codes"))throw new ArgumentException("Codes applies only to multi-code text operations.");
            if(op.Depth!=null&&op.Action!="wrap-blocks")throw new ArgumentException("Depth applies only to wrap-blocks.");
            if(op.Action is "add" or "update")
            {
                if(op.Text!=null||op.Font!=null||op.Size!=null||op.X!=null||op.Y!=null||op.Image!=null||op.Alpha!=null||op.Rotation!=null||op.Destination!=null||op.Action=="add"&&op.Id!=null||op.Action=="update"&&op.Id==null||op.Boundary?.Length!=4||op.Color?.Length!=4||op.Color.Any(c=>c is <0 or >255)||op.Creator==null||op.LastModDate==null)throw new ArgumentException("Incomplete/invalid rectangle operation.");
                var b=op.Boundary;var c=op.Color;var rectangle=new RectangleAnnotation(new(b[0],b[1],b[2],b[3]),new((byte)c[0],(byte)c[1],(byte)c[2],(byte)c[3]),op.Creator,Date(op.LastModDate),op.Remark,op.Visible??true,op.ReadOnly??true,View(op),op.AppearanceVisible??true);
                if(op.Action=="add")added.Add(editor.AddRectangle(op.Page,rectangle).Value);else editor.UpdateRectangle(op.Page,new(op.Id!.Value),rectangle);
            }
            else if(op.Action is "add-image"or"update-image")
            {
                if(op.Text!=null||op.Font!=null||op.Size!=null||op.X!=null||op.Y!=null||op.Color!=null||op.Destination!=null||op.Action=="add-image"&&(op.Id!=null||op.Image==null)||op.Action=="update-image"&&op.Id==null||op.Boundary?.Length!=4||op.Creator==null||op.LastModDate==null)throw new ArgumentException("Incomplete/invalid image annotation operation.");
                var b=op.Boundary;var definition=new ImageAnnotationDefinition(new(b[0],b[1],b[2],b[3]),op.Alpha??255,op.Creator,Date(op.LastModDate),op.Remark,op.Visible??true,op.ReadOnly??true,View(op),op.AppearanceVisible??true,op.Rotation??0);
                if(op.Action=="add-image")added.Add(editor.AddImage(op.Page,definition,ImageData(op.Image!.Value)).Value);
                else if(op.Image is{}number)editor.UpdateImage(op.Page,new(op.Id!.Value),definition,ImageData(number));else editor.UpdateImage(op.Page,new(op.Id!.Value),definition);
            }
            else if(op.Action is "add-text"or"update-text"or"add-text-codes"or"update-text-codes")
            {
                if(op.Image!=null||op.Alpha!=null||op.Destination!=null||op.Action.StartsWith("add-text",StringComparison.Ordinal)&&op.Id!=null||op.Action.StartsWith("update-text",StringComparison.Ordinal)&&op.Id==null||op.Boundary?.Length!=4||op.Color?.Length!=4||op.Color.Any(c=>c is <0 or >255)||op.Creator==null||op.LastModDate==null||(op.Codes==null?op.Text==null:op.Text!=null||op.Codes.Length is <2 or >32||op.Codes.Any(c=>c==null||c.X==null||c.Y==null))||op.Action.EndsWith("-codes",StringComparison.Ordinal)!=(op.Codes!=null)||op.Font==null||op.Size==null||(op.Codes==null?op.X==null||op.Y==null:op.X!=null||op.Y!=null))throw new ArgumentException("Incomplete/invalid text annotation operation.");
                var b=op.Boundary;var c=op.Color;var definition=new TextAnnotationDefinition(new(b[0],b[1],b[2],b[3]),new(op.Font.Value),op.Text??"",op.Size.Value,op.X??0,op.Y??0,new((byte)c[0],(byte)c[1],(byte)c[2],(byte)c[3]),op.Creator,Date(op.LastModDate),op.Remark,op.Visible??true,op.ReadOnly??true,View(op),op.AppearanceVisible??true,op.Rotation??0);
                if(op.Codes is{}codes){var definitions=codes.Select(c=>definition with{Text=c.Text,X=c.X!.Value,Y=c.Y!.Value}).ToArray();if(op.Action=="add-text-codes")added.Add(editor.AddTextCodes(op.Page,definitions).Value);else editor.UpdateTextCodes(op.Page,new(op.Id!.Value),definitions);}
                else if(op.Action=="add-text")added.Add(editor.AddText(op.Page,definition).Value);else editor.UpdateText(op.Page,new(op.Id!.Value),definition);
            }
            else
            {
                if(op.Text!=null||op.Font!=null||op.Size!=null||op.X!=null||op.Y!=null||op.Image!=null||op.Alpha!=null||op.Rotation!=null||op.Viewport!=null||op.AppearanceVisible!=null||op.Id==null||op.Boundary!=null||op.Color!=null||op.Creator!=null||op.LastModDate!=null||op.Remark!=null||op.Visible!=null||op.ReadOnly!=null)throw new ArgumentException("Invalid move/remove operation fields.");
                if(op.Action=="wrap-blocks"&&op.Destination==null&&op.Depth is{}depth)editor.WrapInPageBlocks(op.Page,new(op.Id.Value),depth);
                else if(op.Action=="unwrap-blocks"&&op.Destination==null&&op.Depth==null)editor.UnwrapPageBlocks(op.Page,new(op.Id.Value));
                else if(op.Action=="move"&&op.Destination is{}destination)editor.Move(op.Page,new(op.Id.Value),destination);
                else if(op.Action=="remove"&&op.Destination==null)editor.Remove(op.Page,new(op.Id.Value));
                else throw new ArgumentException("Unknown/incomplete annotation operation.");
            }
        }
        editor.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{AddedIds=added}));return 0;
    }
    private static DateOnly Date(string value)=>DateOnly.ParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static void Duplicates(JsonElement element)
    {
        if(element.ValueKind==JsonValueKind.Object){var seen=new HashSet<string>(StringComparer.Ordinal);foreach(var p in element.EnumerateObject()){if(!seen.Add(p.Name))throw new ArgumentException("Duplicate annotation plan property.");Duplicates(p.Value);}}
        if(element.ValueKind==JsonValueKind.Array)foreach(var item in element.EnumerateArray())Duplicates(item);
    }
}
