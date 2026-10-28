using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class AnnotationCommands
{
    private sealed record Plan(string ModificationDate,Operation[] Operations);
    private sealed record Operation(string Action,int Page,uint? Id=null,int? Destination=null,double[]? Boundary=null,int[]? Color=null,
        string? Creator=null,string? LastModDate=null,string? Remark=null,bool? Visible=null,bool? ReadOnly=null);
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-annots")
        {
            if(args.Length!=2)throw new ArgumentException("inspect-annots input.ofd");using var r=OfdReader.Open(args[1]);
            if(r.Root.Documents.Count>16)throw new InvalidDataException("Annotation inspection document limit exceeded.");long chars=0,count=0,pageCount=0;
            for(var d=0;d<r.Root.Documents.Count;d++)foreach(var page in r.GetAnnotations(d))
            {
                chars+=page.PartPath.Length;if(++pageCount>1000||chars>256*1024)throw new InvalidDataException("Annotation inspection aggregate page/path limit exceeded.");
                foreach(var a in page.Annotations){chars+=a.Rectangle.Creator.Length+(a.Rectangle.Remark?.Length??0);if(++count>4096||chars>256*1024)throw new InvalidDataException("Annotation inspection aggregate metadata limit exceeded.");}
            }
            var output=JsonSerializer.Serialize(Enumerable.Range(0,r.Root.Documents.Count).Select(d=>new{Document=d,Pages=r.GetAnnotations(d).Select(p=>new{PageID=p.PageId.Value,p.PartPath,Annotations=p.Annotations.Select(a=>new{ID=a.Id.Value,GraphicID=a.GraphicId.Value,a.Rectangle})})}));
            if(System.Text.Encoding.UTF8.GetByteCount(output)>2*1024*1024)throw new InvalidDataException("Annotation inspection output limit exceeded.");Console.WriteLine(output);return 0;
        }
        if(args.Length!=4)throw new ArgumentException("edit-annots plan.json output.ofd input.ofd");
        using var stream=File.OpenRead(args[1]);if(stream.Length>1024*1024)throw new InvalidDataException("Annotation plan exceeds1MiB.");var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);if(stream.ReadByte()!=-1)throw new InvalidDataException("Annotation plan grew during read.");
        using(var check=JsonDocument.Parse(bytes,new(){MaxDepth=16}))Duplicates(check.RootElement);
        var plan=JsonSerializer.Deserialize<Plan>(bytes,new JsonSerializerOptions{PropertyNameCaseInsensitive=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=16})??throw new ArgumentException("Null annotation plan.");
        if(plan.Operations==null||plan.Operations.Length is <1 or >10000)throw new ArgumentException("Annotation plan requires1..10000 operations.");
        using var reader=OfdReader.Open(args[3]);var editor=new OfdAnnotationEditor(reader,Date(plan.ModificationDate));var added=new List<uint>();
        foreach(var op in plan.Operations)
        {
            if(op==null)throw new ArgumentException("Null annotation operation.");
            if(op.Action is "add" or "update")
            {
                if(op.Destination!=null||op.Action=="add"&&op.Id!=null||op.Action=="update"&&op.Id==null||op.Boundary?.Length!=4||op.Color?.Length!=4||op.Color.Any(c=>c is <0 or >255)||op.Creator==null||op.LastModDate==null)throw new ArgumentException("Incomplete/invalid rectangle operation.");
                var b=op.Boundary;var c=op.Color;var rectangle=new RectangleAnnotation(new(b[0],b[1],b[2],b[3]),new((byte)c[0],(byte)c[1],(byte)c[2],(byte)c[3]),op.Creator,Date(op.LastModDate),op.Remark,op.Visible??true,op.ReadOnly??true);
                if(op.Action=="add")added.Add(editor.AddRectangle(op.Page,rectangle).Value);else editor.UpdateRectangle(op.Page,new(op.Id!.Value),rectangle);
            }
            else
            {
                if(op.Id==null||op.Boundary!=null||op.Color!=null||op.Creator!=null||op.LastModDate!=null||op.Remark!=null||op.Visible!=null||op.ReadOnly!=null)throw new ArgumentException("Invalid move/remove operation fields.");
                if(op.Action=="move"&&op.Destination is{}destination)editor.Move(op.Page,new(op.Id.Value),destination);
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
