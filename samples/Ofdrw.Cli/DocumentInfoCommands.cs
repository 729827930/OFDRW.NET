using System.Text.Json;
using Ofdrw.Tool;
using Ofdrw.Reader;

internal static class DocumentInfoCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=4)throw new ArgumentException("edit-document-info plan.json new.ofd input.ofd");
        if(File.Exists(args[2])||Directory.Exists(args[2]))throw new IOException("Document-info destination already exists.");
        using var source=File.OpenRead(args[1]);if(source.Length>256*1024)throw new InvalidDataException("Metadata plan exceeds256KiB.");
        var bytes=new byte[(int)source.Length];source.ReadExactly(bytes);if(source.ReadByte()!=-1)throw new InvalidDataException("Metadata plan grew while reading.");
        using var plan=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=8});
        static Dictionary<string,JsonElement> Object(JsonElement e,string[] allowed)
        {
            if(e.ValueKind!=JsonValueKind.Object)throw new JsonException("Expected metadata JSON object.");var fields=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var p in e.EnumerateObject())if(!allowed.Contains(p.Name)||!fields.TryAdd(p.Name,p.Value))throw new JsonException("Unknown or duplicate metadata property: "+p.Name);return fields;
        }
        var top=Object(plan.RootElement,["expectedDocId","changes"]);
        if(top.Count!=2||top["expectedDocId"].ValueKind!=JsonValueKind.String)throw new JsonException("Metadata plan requires expectedDocId and changes.");
        var changes=Object(top["changes"],["title","author","subject","abstract","creator","creatorVersion","keywords"]);
        if(changes.Count<1)throw new JsonException("Metadata plan requires a nonempty change object.");
        using var reader=OfdReader.Open(args[3]);var editor=new OfdDocumentInfoEditor(reader);
        if(editor.Info.DocId!=top["expectedDocId"].GetString())throw new ArgumentException("Original DocID does not equal explicit precondition.");
        var textFields=new Dictionary<DocumentInfoTextField,string?>();string[]? words=null;var replaceWords=false;
        foreach(var(name,value)in changes)
        {
            if(name=="keywords")
            {
                replaceWords=true;
                if(value.ValueKind==JsonValueKind.Null)words=null;
                else if(value.ValueKind==JsonValueKind.Array)
                {if(value.GetArrayLength()>128)throw new InvalidDataException("Metadata keyword count bound exceeded.");words=value.EnumerateArray().Select(e=>e.ValueKind==JsonValueKind.String?e.GetString()!:throw new JsonException("Keyword must be string.")).ToArray();}
                else throw new JsonException("Keywords must be null or array.");
            }
            else
            {
                if(value.ValueKind is not(JsonValueKind.Null or JsonValueKind.String))throw new JsonException("Metadata scalar must be null or string.");
                var field=name switch{"title"=>DocumentInfoTextField.Title,"author"=>DocumentInfoTextField.Author,"subject"=>DocumentInfoTextField.Subject,"abstract"=>DocumentInfoTextField.Abstract,"creator"=>DocumentInfoTextField.Creator,_=>DocumentInfoTextField.CreatorVersion};
                textFields.Add(field,value.ValueKind==JsonValueKind.Null?null:value.GetString());
            }
        }
        editor.Patch(textFields,replaceWords,words);
        var target=Path.GetFullPath(args[2]);
        if(1024+12L*(target.Length+editor.Info.DocId.Length)>2*1024*1024)throw new InvalidDataException("Metadata response reservation exceeds2MiB.");
        var report=JsonSerializer.SerializeToUtf8Bytes(new{Path=target,DocID=editor.Info.DocId,Changed=changes.Keys,Scope="Only raw DocInfo fields; no timestamp/layout/redaction/signature claim"});
        if(report.Length>2*1024*1024)throw new InvalidDataException("Metadata response exceeds2MiB.");
        editor.Build().Write(target);Console.WriteLine(System.Text.Encoding.UTF8.GetString(report));return 0;
    }
}
