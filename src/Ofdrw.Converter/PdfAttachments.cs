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
    internal void AddDocument(int document)
    {
        foreach(var entry in reader.GetAttachments(document))
        {
            if(specifications.Count>=128)throw new InvalidDataException("PDF attachment count exceeds128.");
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
        }
    }
    internal string CatalogNames()
    {
        if(specifications.Count==0)return "";
        // UTF16BE keys share the same BOM and fixed-width ASCII ordinal prefix, hence are byte-sorted.
        // Matching UF avoids exposing a second name-tree alias in readers such as pypdf.
        var entries=string.Join(' ',specifications.Select(s=>$"{PdfFile.Unicode(s.Name)} {s.Id} 0 R"));var tree=file.Add("<< /Names ["+entries+"] >>");return $" /Names << /EmbeddedFiles {tree} 0 R >>";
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
