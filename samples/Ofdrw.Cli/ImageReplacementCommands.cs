using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class ImageReplacementCommands
{
    private sealed record Binding(string ResourcePart,uint Image,string ExpectedDataPath,string File);
    private sealed record Plan(Binding[] Replacements,int MaxInputBytes=32*1024*1024);
    internal static int Run(string[] args)
    {
        var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=16};
        if(args[0]=="inspect-image-bindings")
        {
            if(args.Length!=2)throw new ArgumentException("inspect-image-bindings input.ofd");using var r=OfdReader.Open(args[1]);var declarations=new OfdImageReplacementEditor(r).GetDeclarations();
            long reservation=1024;foreach(var d in declarations){reservation+=512+12L*(d.ResourcePart.Length+d.DataPath.Length+d.Type.Length+(d.Format?.Length??0));if(reservation>2*1024*1024)throw new InvalidDataException("Image inspection output budget exceeded.");}
            Console.WriteLine(JsonSerializer.Serialize(new{Images=declarations.Select(d=>new{d.ResourcePart,Image=d.Id.Value,d.Type,d.Format,d.DataPath}),Scope="Raw scoped declarations; replacing one changes every use of that declaration, not all IDs of the same number"}));return 0;
        }
        if(args.Length!=4)throw new ArgumentException("replace-images plan.json new.ofd input.ofd");var destination=Path.GetFullPath(args[2]);if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("Image replacement output already exists.");
        var planPath=Path.GetFullPath(args[1]);using var f=File.OpenRead(planPath);if(f.Length>512*1024)throw new InvalidDataException("Image replacement plan exceeds512KiB.");var raw=new byte[(int)f.Length];f.ReadExactly(raw);if(f.ReadByte()!=-1)throw new InvalidDataException("Plan grew during read.");
        var plan=JsonSerializer.Deserialize<Plan>(raw,options)??throw new JsonException("Missing image replacement plan.");if(plan.Replacements==null||plan.Replacements.Length is<1 or>16||plan.MaxInputBytes is<1 or>32*1024*1024)throw new InvalidDataException("Image plan requires1..16 replacements and1..32MiB input allowance.");
        using var source=OfdReader.Open(args[3]);var editor=new OfdImageReplacementEditor(source);long bytes=0;
        foreach(var item in plan.Replacements)
        {
            if(item==null||item.ResourcePart==null||item.ExpectedDataPath==null||item.File==null)throw new JsonException("Null image replacement field.");using var input=File.OpenRead(Path.GetFullPath(item.File,Path.GetDirectoryName(planPath)!));
            if(input.Length<1||input.Length>8*1024*1024||input.Length>plan.MaxInputBytes-bytes)throw new InvalidDataException("Replacement file input budget exceeded.");var data=new byte[(int)input.Length];input.ReadExactly(data);if(input.ReadByte()!=-1)throw new InvalidDataException("Replacement file grew during read.");bytes+=data.Length;editor.Replace(item.ResourcePart,new(item.Image),item.ExpectedDataPath,data);
        }
        var report=JsonSerializer.SerializeToUtf8Bytes(new{Changes=editor.Changes,InputBytes=bytes,Scope="All uses of selected Image declarations; geometry and old bytes retained, not redaction"});if(report.Length>2*1024*1024)throw new InvalidDataException("Image replacement report budget exceeded.");
        editor.Build().Write(destination);Console.WriteLine(System.Text.Encoding.UTF8.GetString(report));return 0;
    }
}
