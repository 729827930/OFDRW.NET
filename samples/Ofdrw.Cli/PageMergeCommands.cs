using System.Text.Json;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Tool;

/// <summary>Explicit source/document/page selection; no paths or action execution from JSON.</summary>
internal static class PageMergeCommands
{
    private sealed record Selection(int Source,int Document,int[]? Pages);
    internal static int Run(string[] args)
    {
        if(args.Length is<4 or>19)throw new ArgumentException("merge-pages plan.json new.ofd explicit-input.ofd [more inputs]; at most16 inputs.");
        var names=args[3..];if(names.Any(n=>n.StartsWith("--",StringComparison.Ordinal)))throw new ArgumentException("Only explicit input files follow the merge plan.");
        using var planStream=File.OpenRead(args[1]);if(planStream.Length>256*1024)throw new InvalidDataException("Page merge plan exceeds256KiB.");var bytes=new byte[(int)planStream.Length];planStream.ReadExactly(bytes);if(planStream.ReadByte()!=-1)throw new InvalidDataException("Page merge plan grew during read.");
        using var json=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=8});
        static Dictionary<string,JsonElement> Object(JsonElement value,params string[] allowed)
        {
            if(value.ValueKind!=JsonValueKind.Object)throw new ArgumentException("Merge plan object required.");var result=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var p in value.EnumerateObject())if(!allowed.Contains(p.Name,StringComparer.Ordinal)||!result.TryAdd(p.Name,p.Value))throw new ArgumentException("Unknown or duplicate merge plan property: "+p.Name);return result;
        }
        static int Positive(JsonElement value){if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out var n)||n<1)throw new ArgumentException("Positive one-based merge index required.");return n;}
        (int Source,int Document) Scope(Dictionary<string,JsonElement> fields)
        {
            if(!fields.TryGetValue("source",out var source))throw new ArgumentException("Merge source index required.");var index=Positive(source)-1;if(index>=names.Length)throw new ArgumentException("Merge source index exceeds explicit inputs.");var doc=fields.TryGetValue("document",out var document)?Positive(document)-1:0;return(index,doc);
        }
        var root=Object(json.RootElement,"selections","metadataSource","namespaceAttachments","namespaceBookmarks");if(!root.TryGetValue("selections",out var rows)||rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength() is<1 or>128)throw new ArgumentException("Merge plan requires1..128 selections.");
        var namespaceAttachments=false;
        if(root.TryGetValue("namespaceAttachments",out var ns))
        {if(ns.ValueKind is not(JsonValueKind.True or JsonValueKind.False))throw new ArgumentException("namespaceAttachments must be a Boolean.");namespaceAttachments=ns.GetBoolean();}
        var namespaceBookmarks=false;
        if(root.TryGetValue("namespaceBookmarks",out var nb))
        {if(nb.ValueKind is not(JsonValueKind.True or JsonValueKind.False))throw new ArgumentException("namespaceBookmarks must be a Boolean.");namespaceBookmarks=nb.GetBoolean();}
        var selections=new List<Selection>();var explicitPages=0;
        foreach(var row in rows.EnumerateArray())
        {
            var fields=Object(row,"source","document","pages");var scope=Scope(fields);int[]? pages=null;
            if(fields.TryGetValue("pages",out var value)&&value.ValueKind!=JsonValueKind.Null)
            {
                if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>1000)throw new ArgumentException("Merge pages must be an array of at most1000 indices.");explicitPages+=value.GetArrayLength();if(explicitPages>1000)throw new InvalidDataException("Merge plan exceeds1000 explicit page occurrences.");pages=value.EnumerateArray().Select(Positive).ToArray();if(pages.Length==0)pages=null;
            }
            selections.Add(new(scope.Source,scope.Document,pages));
        }
        (int Source,int Document)? metadata=null;if(root.TryGetValue("metadataSource",out var meta))metadata=Scope(Object(meta,"source","document"));
        if(metadata is{}scopeMetadata&&!selections.Any(s=>s.Source==scopeMetadata.Source&&s.Document==scopeMetadata.Document))throw new ArgumentException("Metadata source must name a selected document.");
        long compressed=0;foreach(var name in names){var length=new FileInfo(name).Length;if(length>128*1024*1024-compressed)throw new InvalidDataException("Explicit merge input total exceeds128MiB.");compressed+=length;}
        var readers=new List<OfdReader>();
        try
        {
            long copied=0;foreach(var name in names){using var input=File.OpenRead(name);var remaining=128*1024*1024-copied;if(remaining<=0)throw new InvalidDataException("Merge input budget exhausted.");readers.Add(OfdReader.Open(input,new PackageLimits{MaxArchiveBytes=Math.Min(100*1024*1024,remaining)}));copied+=input.Position;}
            var sources=new List<MergeSource>();var occurrences=0;
            foreach(var selection in selections)
            {
                var reader=readers[selection.Source];var count=reader.GetPageCount(selection.Document);if(selection.Pages?.Any(p=>p>count)==true)throw new ArgumentOutOfRangeException(nameof(args),"Selected page exceeds its document.");occurrences+=selection.Pages?.Length??count;if(occurrences>1000)throw new InvalidDataException("Resolved merge plan exceeds1000 page occurrences.");sources.Add(new(reader,selection.Document,selection.Pages));
            }
            var info=metadata is{}chosen?readers[chosen.Source].Root.Documents[chosen.Document].Info:null;
            var namespaced=namespaceAttachments||namespaceBookmarks?OfdMerger.BuildWithIdentityNamespaces(sources,namespaceBookmarks,namespaceAttachments,info):null;
            var output=namespaced?.Package??(info!=null?OfdMerger.BuildWithMetadata(sources,info):OfdMerger.Build(sources));
            output.Write(args[2]);
            Console.WriteLine(JsonSerializer.Serialize(new{PageCount=occurrences,Selections=selections.Count,ExplicitInputs=names.Length,
                AttachmentIdentities=namespaced?.Attachments.Select(a=>new{Selection=a.SourceIndex+1,Source=selections[a.SourceIndex].Source+1,Document=a.DocumentIndex+1,a.OriginalId,a.OutputId}),
                BookmarkIdentities=namespaced?.Bookmarks.Select(b=>new{Selection=b.SourceIndex+1,Source=selections[b.SourceIndex].Source+1,Document=b.DocumentIndex+1,b.OriginalName,b.OutputName}),
                Scope="Ordered one-based page selection; explicit bookmark namespaces retain source-scoped targets; explicit attachment namespaces do not rewrite opaque payload contents; no signature authentication or redaction"}));return 0;
        }
        finally{foreach(var reader in readers)reader.Dispose();}
    }
}
