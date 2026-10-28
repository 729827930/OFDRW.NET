using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class AttachmentCommands
{
    private sealed record Plan(Operation[] Operations);
    private sealed record Operation(string Action,string Id,string? Name=null,int? Payload=null,string? Format=null,
        string? CreationDate=null,string? ModificationDate=null,bool? Visible=null,string? Usage=null);
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-attachments")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-attachments input.ofd [documentIndex]");
            using var reader=OfdReader.Open(args[1]);var doc=args.Length==3?int.Parse(args[2],CultureInfo.InvariantCulture):0;
            Console.WriteLine(JsonSerializer.Serialize(reader.GetAttachments(doc),new JsonSerializerOptions{WriteIndented=true}));return 0;
        }
        if(args[0]=="extract-attachment")
        {
            if(args.Length is not(4 or 5))throw new ArgumentException("extract-attachment input.ofd exactId new.file [documentIndex]");
            using var reader=OfdReader.Open(args[1]);var bytes=reader.ReadAttachment(args[2],args.Length==5?int.Parse(args[4],CultureInfo.InvariantCulture):0);
            var target=Path.GetFullPath(args[3]);var temporary=Path.Combine(Path.GetDirectoryName(target)!,".ofdrw-attachment-"+Guid.NewGuid().ToString("N")+".tmp");
            try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes);File.Move(temporary,target,false);}
            finally{if(File.Exists(temporary))File.Delete(temporary);}
            Console.WriteLine($"Extracted {bytes.Length} bytes to {target}");return 0;
        }
        if(args.Length<4||args.Length>132)throw new ArgumentException("edit-attachments plan.json new.ofd input.ofd [explicit-payload.file ...]");
        using var planFile=File.OpenRead(args[1]);if(planFile.Length>256*1024)throw new InvalidDataException("Attachment plan exceeds256KiB.");var raw=new byte[(int)planFile.Length];planFile.ReadExactly(raw);if(planFile.ReadByte()!=-1)throw new InvalidDataException("Attachment plan grew during read.");
        var plan=JsonSerializer.Deserialize<Plan>(raw,new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow})??throw new ArgumentException("Missing attachment plan.");
        if(plan.Operations==null||plan.Operations.Length is <1 or >1024||plan.Operations.Any(o=>o==null))throw new ArgumentException("Attachment plan needs1..1024operations.");
        using var source=OfdReader.Open(args[3]);var editor=new OfdAttachmentEditor(source);long inputWork=0;
        foreach(var op in plan.Operations)
        {
            if(op.Action=="remove")
            {if(op.Name!=null||op.Payload!=null||op.Format!=null||op.CreationDate!=null||op.ModificationDate!=null||op.Visible!=null||op.Usage!=null)throw new ArgumentException("Remove accepts only Action and Id.");editor.Remove(op.Id);continue;}
            if(op.Action is not("add"or"replace"or"metadata")||op.Name==null)throw new ArgumentException("Unknown or incomplete attachment operation.");
            var metadata=new OfdAttachment(op.Id,op.Name,Format:op.Format,CreationDate:op.CreationDate,ModificationDate:op.ModificationDate,Visible:op.Visible??true,Usage:op.Usage??"none");
            if(op.Action=="metadata"){if(op.Payload!=null)throw new ArgumentException("Metadata operation cannot carry a payload.");editor.UpdateMetadata(metadata);continue;}
            if(op.Payload is not{}index||index<0||index>=args.Length-4)throw new ArgumentException("Payload must select an explicitly supplied file by zero-based index.");
            using var input=File.OpenRead(args[4+index]);if(input.Length>16*1024*1024||input.Length>128*1024*1024-inputWork)throw new InvalidDataException("Attachment CLI payload byte/work limit exceeded.");
            var payload=new byte[(int)input.Length];input.ReadExactly(payload);if(input.ReadByte()!=-1)throw new InvalidDataException("Attachment payload grew during read.");inputWork+=payload.Length;
            if(op.Action=="add")editor.Add(metadata,payload);else editor.Replace(metadata,payload);
        }
        editor.Build().Write(args[2]);Console.WriteLine($"Wrote {Path.GetFullPath(args[2])}");return 0;
    }
}
