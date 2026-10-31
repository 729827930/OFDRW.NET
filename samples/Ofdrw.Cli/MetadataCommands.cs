using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;

internal static class MetadataCommands
{
    internal static DocumentInfo Apply(DocumentInfo basis,JsonElement patch)
    {
        Fields(patch,"title author creator creatorVersion creationDate subject abstract keywords customData docUsage");var info=basis;
        foreach(var property in patch.EnumerateObject())
        {
            var value=property.Value;
            string? Text()=>value.ValueKind is JsonValueKind.String or JsonValueKind.Null?value.GetString():throw new JsonException("Metadata scalar must be string or null.");
            info=property.Name switch
            {
                "title"=>info with{Title=Text()},"author"=>info with{Author=Text()},"creator"=>info with{Creator=Text()},"creatorVersion"=>info with{CreatorVersion=Text()},
                "creationDate"=>info with{CreationDate=value.ValueKind==JsonValueKind.Null?null:DateOnly.ParseExact(Text()??throw new JsonException("Empty date."),"yyyy-MM-dd",CultureInfo.InvariantCulture),OriginalCreationDate=null},
                "subject"=>info with{Subject=Text()},"abstract"=>info with{Abstract=Text()},
                "keywords"=>info with{Keywords=Keywords(value)},"customData"=>info with{CustomData=Custom(value)},
                "docUsage"=>info with{DocUsage=Usage(value)},
                _=>throw new JsonException("Unknown metadata field.")
            };
        }
        DocumentMetadata.ValidateForEdit(info);return info;
    }
    private static string? Usage(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.Null)return null;
        if(value.ValueKind!=JsonValueKind.String)throw new JsonException("docUsage requires a known name or null.");
        var text=value.GetString();if(text is null||text.Length>256||!DocumentUsages.TryParse(text,out var usage))throw new JsonException("Unknown docUsage: expected Normal/EBook/ENewsPaper/EMagzine.");
        try{System.Xml.XmlConvert.VerifyXmlChars(text);}catch(System.Xml.XmlException e){throw new JsonException("docUsage contains non-XML Unicode.",e);}
        return usage.ToString();
    }
    private static IReadOnlyList<string>? Keywords(JsonElement e)
    {
        if(e.ValueKind==JsonValueKind.Null)return null;
        if(e.ValueKind!=JsonValueKind.Array||e.GetArrayLength()>DocumentMetadata.MaxKeywords)throw new JsonException("keywords requires null or at most128strings.");
        return e.EnumerateArray().Select(s=>s.ValueKind==JsonValueKind.String?s.GetString()!:throw new JsonException("Keyword must be a string.")).ToArray();
    }
    private static IReadOnlyList<DocumentCustomData>? Custom(JsonElement e)
    {
        if(e.ValueKind==JsonValueKind.Null)return null;
        if(e.ValueKind!=JsonValueKind.Array||e.GetArrayLength()>DocumentMetadata.MaxCustomData)throw new JsonException("customData requires null or at most64name/value entries.");
        return e.EnumerateArray().Select(item=>
        {
            Fields(item,"name value");
            if(!item.TryGetProperty("name",out var name)||!item.TryGetProperty("value",out var value)||name.ValueKind!=JsonValueKind.String||value.ValueKind!=JsonValueKind.String)throw new JsonException("Custom metadata requires string name/value.");
            return new DocumentCustomData(name.GetString()!,value.GetString()!);
        }).ToArray();
    }
    private static void Fields(JsonElement e,string names)
    {
        if(e.ValueKind!=JsonValueKind.Object)throw new JsonException("Metadata must be an object.");var allowed=names.Split(' ');var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in e.EnumerateObject())if(!seen.Add(p.Name)||!allowed.Contains(p.Name))throw new JsonException("Unknown/duplicate metadata field: "+p.Name);
    }
    internal static int Inspect(string[] args)
    {
        if(args.Length is<2 or>3)throw new ArgumentException("inspect-metadata input.ofd [one-based-document-number]");
        var index=args.Length==3?int.Parse(args[2],NumberStyles.None,CultureInfo.InvariantCulture)-1:0;if(index<0)throw new ArgumentOutOfRangeException(nameof(args));
        using var reader=OfdReader.Open(args[1]);if(index>=reader.Root.Documents.Count)throw new ArgumentOutOfRangeException(nameof(args));var body=reader.Root.Documents[index];var info=body.Info;
        var rootBody=reader.ReadXmlPart("OFD.xml").Root!.Elements(OfdXml.Namespace+"DocBody").ElementAt(index);
        if(rootBody.Elements(OfdXml.Namespace+"DocInfo").Count()!=1)throw new InvalidDataException("Ambiguous DocInfo count.");
        var xml=rootBody.RequireElement("DocInfo");
        var supported="DocID Title Author Creator CreatorVersion CreationDate ModDate Subject Abstract Keywords CustomDatas DocUsage".Split(' ');
        if(xml.Attributes().Any(a=>!a.IsNamespaceDeclaration)||xml.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||!supported.Contains(e.Name.LocalName)))throw new NotSupportedException("inspect-metadata refuses unported DocInfo fields such as Cover.");
        if(xml.Elements().GroupBy(e=>e.Name).Any(g=>g.Count()>1))throw new InvalidDataException("Duplicate DocInfo scalar/container.");
        if(xml.Elements().Where(e=>e.Name.LocalName is not("Keywords"or"CustomDatas")).Any(e=>e.HasElements||e.Attributes().Any(a=>!a.IsNamespaceDeclaration)))throw new NotSupportedException("Unsupported scalar DocInfo markup.");
        long chars=DocumentMetadata.ExtendedCharacterCount(info);foreach(var s in new[]{info.DocId,info.Title,info.Author,info.Creator,info.CreatorVersion})chars+=s?.Length??0;
        if(chars>32768)throw new InvalidDataException("Metadata inspection exceeds32768UTF16units.");
        const string scope="supported plain DocInfo metadata only; exact ordered keywords/custom data, no font/page/binary signature processing";
        // Keep the existing absent-field wire output stable. When a category is
        // actually declared, expose both its exact text and the upstream fallback.
        var bytes=info.DocUsage is null
            ?JsonSerializer.SerializeToUtf8Bytes(new{Document=index+1,Info=info,DeclaredSignatures=body.Signatures!=null,SignatureVerificationPerformed=false,Scope=scope})
            :JsonSerializer.SerializeToUtf8Bytes(new{Document=index+1,Info=info,DeclaredSignatures=body.Signatures!=null,SignatureVerificationPerformed=false,Scope=scope,DocUsageEffective=info.EffectiveDocUsage.ToString(),DocUsageIsKnown=DocumentUsages.TryParse(info.DocUsage,out _)});
        if(bytes.Length>256*1024)throw new InvalidDataException("Metadata inspection output exceeds256KiB.");Console.WriteLine(Encoding.UTF8.GetString(bytes));return 0;
    }
}
