using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

/// <summary>Explicit document-level PDF1.7 embedded files, not page icons, actions or PDF/A associated files.
/// Native viewer names are generated safe names; full original OFD metadata lives in a custom Filespec dictionary.</summary>
internal sealed class PdfAttachments(PdfFile file,OfdReader reader)
{
    private readonly Dictionary<string,int> physical=new(StringComparer.Ordinal),streams=new(StringComparer.Ordinal);
    private readonly List<(string Name,int Id)> specifications=[];
    private long payloadBytes,metadataCharacters;
    private int attachmentCount,customFileCount;
    internal void AddDocument(int document)
    {
        foreach(var entry in reader.GetAttachments(document))
        {
            if(attachmentCount>=128||specifications.Count>=256)throw new InvalidDataException("PDF attachment/combined file count exceeded.");
            if(entry.PartPath==null)throw new NotSupportedException("PDF embedding cannot invent bytes for a metadata-only attachment.");
            var xml=entry.Metadata.ToXml().ToString(SaveOptions.DisableFormatting);metadataCharacters+=xml.Length;if(metadataCharacters>256*1024)throw new InvalidDataException("PDF attachment metadata exceeds256KiB.");
            if(!physical.TryGetValue(entry.PartPath,out var stream))
            {
                var bytes=reader.ReadAttachment(entry.Metadata.Id,document);var hash=Convert.ToHexString(SHA256.HashData(bytes));
                if(!streams.TryGetValue(hash,out stream))
                {
                    if(bytes.LongLength>32*1024*1024-payloadBytes)throw new InvalidDataException("PDF distinct attachment payload total exceeds32MiB.");payloadBytes+=bytes.LongLength;
                    // Format may be an arbitrary source label, so no MIME Subtype is guessed. Dates/flags
                    // differ between identical payload records: retain them per Filespec, not on the shared stream.
                    stream=file.Stream("/Type /EmbeddedFile /Params << /Size "+bytes.Length+" >>",bytes);streams.Add(hash,stream);
                }
                physical.Add(entry.PartPath,stream);
            }
            var ordinal=specifications.Count+1;var safe=SafeName(entry.Metadata.Name,ordinal);
            specifications.Add((safe,file.Add($"<< /Type /Filespec /F (attachment-{ordinal:D4}.bin) /UF {PdfFile.Unicode(safe)} /Desc {PdfFile.Unicode(entry.Metadata.Name)} /EF << /F {stream} 0 R /UF {stream} 0 R >> /OfdAttachment << /Version 1 /DocumentIndex {document} /Order {ordinal} /XML {PdfFile.Unicode(xml)} >> >>")));
            attachmentCount++;
        }
    }
    /// <summary>Passive original XML attachments, not PDF structure tags or live OFD ID bindings.</summary>
    internal void AddCustomTags(int document)
    {
        var entries=reader.GetCustomTags(document);
        for(var i=0;i<entries.Count;i++)
        {
            var entry=entries[i];Add(false);if(entry.SchemaPartPath!=null)Add(true);
            void Add(bool schema)
            {
                if(customFileCount>=128||specifications.Count>=256)throw new InvalidDataException("PDF custom XML/combined embedded file count exceeded.");
                var xml=entry.Metadata.ToXml().ToString(SaveOptions.DisableFormatting);metadataCharacters+=xml.Length;if(metadataCharacters>256*1024)throw new InvalidDataException("PDF combined embedded-file metadata exceeds256KiB.");
                var bytes=reader.ReadCustomTag(i+1,document,schema);var hash=Convert.ToHexString(SHA256.HashData(bytes));
                if(!streams.TryGetValue(hash,out var stream))
                {
                    if(bytes.LongLength>32*1024*1024-payloadBytes)throw new InvalidDataException("PDF distinct embedded payload total exceeds32MiB.");payloadBytes+=bytes.LongLength;stream=file.Stream("/Type /EmbeddedFile /Subtype /application#2Fxml /Params << /Size "+bytes.Length+" >>",bytes);streams.Add(hash,stream);
                }
                var ordinal=specifications.Count+1;var role=schema?"schema":"payload";var safe=SafeName("custom-tag-"+(i+1).ToString("D4",System.Globalization.CultureInfo.InvariantCulture)+"-"+role+".xml",ordinal);var path=schema?entry.SchemaPartPath!:entry.PartPath;
                specifications.Add((safe,file.Add($"<< /Type /Filespec /F (custom-tag-{ordinal:D4}-{role}.xml) /UF {PdfFile.Unicode(safe)} /Desc {PdfFile.Unicode(entry.Metadata.TypeId)} /EF << /F {stream} 0 R /UF {stream} 0 R >> /OfdCustomTag << /Version 1 /DocumentIndex {document} /EntryNumber {i+1} /Role /{(schema?"Schema":"Payload")} /OriginalPart {PdfFile.Unicode(path)} /XML {PdfFile.Unicode(xml)} /OFDIdsReboundToPDF false >> >>")));customFileCount++;
            }
        }
    }
    internal string CatalogNameEntries()
    {
        if(specifications.Count==0)return "";
        // UTF16BE keys share the same BOM and fixed-width ASCII ordinal prefix, hence are byte-sorted.
        // Matching UF avoids exposing a second name-tree alias in readers such as pypdf.
        var entries=string.Join(' ',specifications.Select(s=>$"{PdfFile.Unicode(s.Name)} {s.Id} 0 R"));var tree=file.Add("<< /Names ["+entries+"] >>");return $" /EmbeddedFiles {tree} 0 R";
    }
    private static string SafeName(string name,int ordinal)
    {
        var text=new StringBuilder();foreach(var rune in name.EnumerateRunes())
        {
            if(text.Length+rune.Utf16SequenceLength>120)break;
            text.Append(Rune.IsLetterOrDigit(rune)||rune.Value is '.'or'-'or'_'or' '?rune.ToString():"_");
        }
        var value=text.ToString().Trim(' ','.');while(value.Contains("..",StringComparison.Ordinal))value=value.Replace("..",".",StringComparison.Ordinal);
        return ordinal.ToString("D4",System.Globalization.CultureInfo.InvariantCulture)+"-"+(value.Length==0?"attachment.bin":value);
    }
}
