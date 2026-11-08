using Ofdrw.Core;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Ofdrw.Converter;

/// <summary>Original bounded classic PDF object/xref writer. All callers supply escaped ASCII syntax.</summary>
internal sealed class PdfFile
{
    private const int MaximumBytes = 128 * 1024 * 1024;
    private readonly List<byte[]?> objects = [];
    private long objectBytes;
    internal int Reserve()
    {
        if (objects.Count >= 50000) throw new InvalidDataException("PDF object count limit exceeded.");
        objects.Add(null); return objects.Count;
    }
    internal int Add(string syntax) { var id = Reserve(); Set(id, syntax); return id; }
    internal void Set(int id, string syntax) => Set(id, Encoding.ASCII.GetBytes(syntax));
    private void Set(int id, byte[] data)
    {
        if (id < 1 || id > objects.Count || objects[id-1] is not null) throw new InvalidOperationException("PDF object was not reserved or was already assigned.");
        objectBytes += data.Length;
        if (objectBytes > MaximumBytes) throw new InvalidDataException("PDF object byte limit exceeded.");
        objects[id-1] = data;
    }
    internal int Stream(string dictionary, byte[] bytes, bool compress = true)
    {
        if (bytes.Length > 32 * 1024 * 1024) throw new InvalidDataException("PDF stream byte limit exceeded.");
        // ZLibStream may emit no zlib member for a zero-byte write. A FlateDecode
        // stream with no member is invalid even if a tolerant reader returns empty.
        if (compress && bytes.Length>0)
        {
            using var compressed = new MemoryStream();
            using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, true)) z.Write(bytes);
            bytes = compressed.ToArray(); dictionary += " /Filter /FlateDecode";
        }
        using var output = new MemoryStream();
        output.Write(Encoding.ASCII.GetBytes($"<< {dictionary} /Length {bytes.Length} >>\nstream\n"));
        output.Write(bytes); output.Write("\nendstream"u8);
        var id = Reserve(); Set(id, output.ToArray()); return id;
    }
    internal int Stream(string dictionary, string syntax) => Stream(dictionary, Encoding.ASCII.GetBytes(PortableSyntax(syntax)));
    /// <summary>StringBuilder.AppendLine in the exporter follows the host newline; PDF content
    /// streams stay LF so the same input produces the same bytes on every supported host.</summary>
    internal static string PortableSyntax(string syntax) => syntax.Replace("\r\n", "\n", StringComparison.Ordinal);
    internal byte[] Finish(int catalog, int info)
    {
        using var output = new MemoryStream(); output.Write(new byte[] { 37,80,68,70,45,49,46,55,10,37,226,227,207,211,10 });
        var offsets = new long[objects.Count+1];
        for (var i=0;i<objects.Count;i++)
        {
            if (objects[i] is not { } data) throw new InvalidOperationException("Unassigned PDF object.");
            offsets[i+1]=output.Position; output.Write(Encoding.ASCII.GetBytes($"{i+1} 0 obj\n")); output.Write(data); output.Write("\nendobj\n"u8);
        }
        var xref=output.Position; output.Write(Encoding.ASCII.GetBytes($"xref\n0 {offsets.Length}\n0000000000 65535 f \n"));
        foreach(var offset in offsets.Skip(1)) output.Write(Encoding.ASCII.GetBytes(offset.ToString("0000000000",CultureInfo.InvariantCulture)+" 00000 n \n"));
        output.Write(Encoding.ASCII.GetBytes($"trailer\n<< /Size {offsets.Length} /Root {catalog} 0 R /Info {info} 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        if(output.Length>MaximumBytes)throw new InvalidDataException("PDF output byte limit exceeded.");return output.ToArray();
    }
    internal static string Number(double value)
    {
        if(!double.IsFinite(value)||Math.Abs(value)>1e9)throw new InvalidDataException("PDF coordinate/number limit exceeded.");
        if(value!=0&&Math.Abs(value)<1e-37)throw new NotSupportedException("PDF numbers smaller than1e-37 are outside this exporter range.");
        return OfdXml.Number(value);
    }
    /// <summary>PDF literal string for already validated printable-ASCII URI/Base references.</summary>
    internal static string Literal(string value)
    {
        if(value.Any(c=>c is <' ' or >'~'))throw new InvalidDataException("PDF literal strings require printable ASCII.");
        var result=new StringBuilder(value.Length+2);result.Append('(');
        foreach(var c in value){if(c is'\\'or'('or')')result.Append('\\');result.Append(c);}
        result.Append(')');return result.ToString();
    }
    internal static string Unicode(string value, bool bom = true)
    {
        if(value.Length>16383)throw new InvalidDataException("PDF string limit exceeded.");
        // Throw on invalid UTF-16 instead of replacing source text.
        var bytes=new UnicodeEncoding(true,false,true).GetBytes(value);
        return "<"+(bom?"FEFF":"")+Convert.ToHexString(bytes)+">";
    }
    internal static string Name(string name) => "/"+string.Concat(Encoding.UTF8.GetBytes(name).Select(b => b is >=33 and <=126 && !"#%()/<>[]{}".Contains((char)b) ? ((char)b).ToString() : "#"+b.ToString("X2",CultureInfo.InvariantCulture)));
}
