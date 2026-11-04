using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;
using Ofdrw.Font;
using Ofdrw.Writer;

internal static class WriterAttachmentCommands
{
    private sealed record Plan(Item[] Attachments);
    private sealed record Item(WriterAttachmentInfo Metadata,int? Payload,bool AllowDuplicateName=false);
    private static void Unique(JsonElement e)
    {
        if(e.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in e.EnumerateObject()){if(!names.Add(p.Name))throw new ArgumentException("Duplicate writer attachment plan property.");Unique(p.Value);}}
        else if(e.ValueKind==JsonValueKind.Array)foreach(var value in e.EnumerateArray())Unique(value);
    }
    internal static int Run(string[] args)
    {
        if(args.Length is<5 or>132)throw new ArgumentException("create-attached-document <licensed-font> <plan.json> <new.ofd> <explicit-payload ...>");
        using var planInput=File.OpenRead(args[2]);if(planInput.Length>256*1024)throw new InvalidDataException("Writer attachment plan exceeds256KiB.");
        var raw=new byte[(int)planInput.Length];planInput.ReadExactly(raw);if(planInput.ReadByte()!=-1)throw new InvalidDataException("Attachment plan grew during read.");
        using(var json=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=16}))Unique(json.RootElement);
        var plan=JsonSerializer.Deserialize<Plan>(raw,new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=16})??throw new ArgumentException("Missing writer attachment plan.");
        if(plan.Attachments==null||plan.Attachments.Length is<1 or>1024||plan.Attachments.Any(a=>a==null))throw new ArgumentException("Writer attachment plan needs1..1024 operations.");
        var doc=new FixedDocumentBuilder(new("11223344556677889900AABBCCDDEEFF",Title:"中文表单 Attachments",Creator:"OFDRW.NET"));
        const string firstLabel="中文表单 Attachments",secondLabel="中文测试 Files";
        using var fontInput=File.OpenRead(args[1]);var fontBytes=SfntFont.ReadBoundedBytes(fontInput);var metrics=SfntFont.Load(fontBytes);
        foreach(var rune in (firstLabel+secondLabel).EnumerateRunes())if(metrics.GetGlyphId(rune.Value)==0)throw new NotSupportedException($"Attachment document label font has no glyph for U+{rune.Value:X}; no fallback is used.");
        var font=doc.AddEmbeddedFont("Caller-licensed CJK",fontBytes);
        var ids=new List<string>();long work=0;
        foreach(var item in plan.Attachments)
        {
            if(item.Metadata==null||item.Payload is not{}index||index<0||index>=args.Length-4)throw new ArgumentException("Attachment payload selects an explicit input file by zero-based index.");
            using var input=File.OpenRead(args[4+index]);
            if(input.Length>16*1024*1024||input.Length>128*1024*1024-work)throw new InvalidDataException("Writer attachment CLI payload/input budget exceeded.");
            var bytes=new byte[(int)input.Length];input.ReadExactly(bytes);if(input.ReadByte()!=-1)throw new InvalidDataException("Attachment payload grew during read.");work+=bytes.Length;
            ids.Add(doc.AddAttachment(item.Metadata,bytes,item.AllowDuplicateName));
        }
        doc.AddPage().AddText(firstLabel,new(20,25,170,20),font,6,y:10);
        doc.AddPage().AddText(secondLabel,new(20,25,170,20),font,6,y:10);
        doc.Write(args[3]);Console.WriteLine(JsonSerializer.Serialize(new{scope="BOUNDED_NEW_DOCUMENT_ATTACHMENTS",assignedIds=ids,usage=doc.AttachmentUsage,payloadsExecuted=false,signatureStatus="NOT_VERIFIED"}));return 0;
    }
}
