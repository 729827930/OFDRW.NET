using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using System.Xml;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public sealed record FontEmbeddingDeclaration(string ResourcePart,OfdId Id,string FontName,string? FamilyName,string? DataPath);
public sealed record EmbeddedFontChange(string ResourcePart,OfdId Id,string FontName,string DataPath,int Bytes,string SHA256,string OutlineKind);
public sealed record FontEmbeddingLimits(int MaxBindings=32,int MaxOperations=128,int MaxFontBytes=16*1024*1024,
    long MaxTotalFontBytes=32L*1024*1024,long MaxInputWork=128L*1024*1024,long MaxPackageBytes=64L*1024*1024,int MaxParts=10000);

/// <summary>Explicit caller-selected standalone font bytes for existing declarations without FontFile.
/// No discovery, fallback, substitution of existing data, coordinate/text edit, or proof that the
/// supplied face is the original named font. Caller must hold rights; OS/2 flags are only an admission check.
/// SFNT metrics/cmap/directory and glyph0 outline are checked; full glyph/shaping validity is not claimed.</summary>
public sealed class OfdFontEmbeddingEditor
{
    public const int MaxBindings=32, MaxOperations=128, MaxFontBytes=16*1024*1024;
    private const long MaxFonts=32L*1024*1024, MaxPackage=64L*1024*1024, MaxWork=128L*1024*1024;
    private readonly OfdReader reader;
    private readonly FontEmbeddingLimits limits;
    private readonly long originalBytes;
    private readonly Dictionary<string,XDocument> originals=new(StringComparer.Ordinal);
    private sealed record Change(XDocument Xml,byte[] Encoded);
    private readonly Dictionary<string,Change> changes=new(StringComparer.Ordinal);
    private readonly Dictionary<string,byte[]> payloads=new(StringComparer.Ordinal);
    private readonly Dictionary<string,(string Path,byte[] Bytes)> fontHashes=new(StringComparer.Ordinal);
    private readonly Dictionary<(string,OfdId),EmbeddedFontChange> bindings=[];
    private readonly HashSet<string> reserved;
    private readonly HashSet<string> nonResourceRoles=new(StringComparer.Ordinal){"OFD.xml"};
    private readonly ResourcePartInspection resources;
    private long work,fontBytes; private int operations;

    public OfdFontEmbeddingEditor(OfdReader reader,FontEmbeddingLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;
        this.limits=limits??new();var l=this.limits;
        if(l.MaxBindings is<1 or>MaxBindings||l.MaxOperations is<1 or>MaxOperations||l.MaxFontBytes is<1 or>MaxFontBytes||l.MaxTotalFontBytes is<1 or>MaxFonts||l.MaxInputWork is<1 or>MaxWork||l.MaxPackageBytes is<1 or>MaxPackage||l.MaxParts is<1 or>10000)throw new ArgumentOutOfRangeException(nameof(limits));
        originalBytes=reader.Parts.Sum(reader.GetPartLength);
        if(originalBytes>l.MaxPackageBytes||reader.Parts.Count>l.MaxParts)throw new InvalidDataException("Font embedding source package budget exceeded.");
        Charge(originalBytes);_=new OfdNavigationEditor(reader);
        if(reader.GetPageCount()>2048||reader.GetDocument().Templates.Count>1024)throw new InvalidDataException("Font embedding page/template bound exceeded.");
        reserved=reader.Parts.ToHashSet(StringComparer.Ordinal);nonResourceRoles.Add(reader.GetDocumentPath());
        for(var n=1;n<=reader.GetPageCount();n++)nonResourceRoles.Add(reader.GetPagePath(n));
        foreach(var t in reader.GetDocument().Templates)nonResourceRoles.Add(reader.GetTemplatePath(t.Id));
        foreach(var a in reader.GetAttachments())if(a.PartPath is{}p)nonResourceRoles.Add(p);
        foreach(var t in reader.GetCustomTags())
        {nonResourceRoles.Add(t.PartPath);if(t.SchemaPartPath is{}p)nonResourceRoles.Add(p);}
        // Inspect annotation XML roles without requiring its fonts to be embedded already.
        if(reader.GetDocument().Annotations is{}ann)
        {
            var index=PackagePath.Resolve(PackagePath.Directory(reader.GetDocumentPath()),ann.Trim());nonResourceRoles.Add(index);
            var root=OfdXml.RequireRoot(Read(index),"Annotations");
            foreach(var page in root.Elements())
            {
                if(page.Name!=OfdXml.Namespace+"Page")throw new NotSupportedException("Unknown annotation index field during font embedding.");
                var files=page.Elements(OfdXml.Namespace+"FileLoc").ToArray();
                if(files.Length!=1||page.Elements().Count()!=1)throw new InvalidDataException("Ambiguous annotation FileLoc.");
                nonResourceRoles.Add(PackagePath.Resolve(PackagePath.Directory(index),files[0].Value.Trim()));
            }
        }
        resources=ResourcePartInspector.Inspect(reader,Read);
        nonResourceRoles.UnionWith(resources.Payloads);
        // A declared-but-missing payload must stay missing; creating its path
        // would silently repair a different font/image/profile declaration.
        reserved.UnionWith(nonResourceRoles);
    }
    private void Begin()
    {if(operations>=limits.MaxOperations)throw new InvalidDataException("Font embedding operation/input-work budget exceeded.");operations++;}
    private void Charge(long bytes)
    {if(bytes<0||bytes>limits.MaxInputWork-work)throw new InvalidDataException("Font embedding operation/input-work budget exceeded.");work+=bytes;}
    private XDocument Read(string path)
    {
        if(originals.TryGetValue(path,out var old))return old;
        Charge(reader.GetPartLength(path));using var stream=new MemoryStream(reader.ReadPart(path),false);var xml=OfdXml.Load(stream);
        if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Font embedding requires original canonical2016 XML.");
        originals.Add(path,xml);return xml;
    }
    private static IEnumerable<XElement> Fonts(XDocument xml)=>OfdXml.RequireRoot(xml,"Res").Elements(OfdXml.Namespace+"Fonts").Elements(OfdXml.Namespace+"Font");
    private XDocument Current(string path)=>changes.TryGetValue(path,out var value)?value.Xml:originals[path];
    private long CurrentBytes(string path)=>changes.TryGetValue(path,out var value)?value.Encoded.LongLength:reader.GetPartLength(path);
    private sealed class CountedXmlStream(Action<long> charge,long maximum):Stream
    {
        private long length;
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>true;
        public override long Length=>length;public override long Position{get=>length;set=>throw new NotSupportedException();}
        public override void Flush(){}
        public override int Read(byte[] b,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] b,int offset,int count)=>Write(b.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> data)
        {if(data.Length>maximum-length)throw new InvalidDataException("Prospective resource XML exceeds package bound.");charge(data.Length);length+=data.Length;}
    }
    private byte[] SerializeProposal(XDocument xml)
    {
        // First pass counts exactly with bounded writer buffers and charges each
        // attempted UTF8 chunk. Reserve the second pass before its byte allocation.
        using var counter=new CountedXmlStream(Charge,limits.MaxPackageBytes);
        using(var writer=XmlWriter.Create(counter,new XmlWriterSettings{Encoding=new UTF8Encoding(false,true),Indent=false,NewLineHandling=NewLineHandling.Entitize,CloseOutput=false}))xml.Save(writer);
        Charge(counter.Length);var bytes=OfdXml.Serialize(xml);
        if(bytes.LongLength!=counter.Length)throw new InvalidDataException("Font resource serialized length changed.");return bytes;
    }
    private static string PathInput(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if(PackagePath.Resolve("",path)!=path)throw new ArgumentException("Use the exact canonical resource part from inspection.",nameof(path));return path;
    }
    public IReadOnlyList<FontEmbeddingDeclaration> GetDeclarations()
    {
        Begin();Charge(resources.Parts.Sum(CurrentBytes));var result=new List<FontEmbeddingDeclaration>();
        foreach(var path in resources.Parts.Order(StringComparer.Ordinal))
        {
            var xml=Current(path);
            var basis=PackagePath.ResolveDirectory(PackagePath.Directory(path),(string?)xml.Root!.Attribute("BaseLoc")??".");
            foreach(var row in Fonts(xml))
            {
                if(result.Count>=10000)throw new InvalidDataException("Font declaration inspection exceeds10000 entries.");
                var location=row.Element(OfdXml.Namespace+"FontFile")?.Value.Trim();
                result.Add(new(path,OfdId.Parse(row.RequireAttribute("ID")),row.RequireAttribute("FontName"),(string?)row.Attribute("FamilyName"),location==null?null:PackagePath.Resolve(basis,location)));
            }
        }
        return result.AsReadOnly();
    }
    public IReadOnlyList<EmbeddedFontChange> Changes=>Array.AsReadOnly(bindings.Values.ToArray());

    /// <summary>Bind only an unembedded declaration; prior successful proposals survive refusal.
    /// The expected declaration name is ordinal and is not a fuzzy match or font-identity proof.</summary>
    public OfdFontEmbeddingEditor Embed(string resourcePart,OfdId fontId,string expectedFontName,ReadOnlySpan<byte> licensedFont)
    {
        Begin();resourcePart=PathInput(resourcePart);fontId.Validate();ArgumentException.ThrowIfNullOrWhiteSpace(expectedFontName);
        if(expectedFontName.Length>4096)throw new ArgumentException("Expected font declaration name exceeds4096 characters.");
        if(bindings.Count>=limits.MaxBindings)throw new InvalidDataException("Font embedding binding count exceeds configured limit.");
        if(!resources.Parts.Contains(resourcePart))throw new KeyNotFoundException("Resource part was not declared in this document/page/template scope.");
        if(nonResourceRoles.Contains(resourcePart))throw new NotSupportedException("Resource part aliases a non-resource XML or opaque payload role.");
        if(bindings.ContainsKey((resourcePart,fontId)))throw new InvalidDataException("Font declaration already bound in this editor.");
        var current=Current(resourcePart);
        var rows=Fonts(current).Where(e=>OfdId.Parse(e.RequireAttribute("ID"))==fontId).ToArray();
        if(rows.Length!=1)throw new KeyNotFoundException("Selected font declaration is absent or ambiguous.");
        var row=rows[0];
        if(row.RequireAttribute("FontName")!=expectedFontName)throw new ArgumentException("Original FontName does not equal the explicit precondition.");
        if(row.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not("ID"or"FontName"or"FamilyName"or"Charset"or"Italic"or"Bold"or"Serif"or"FixedWidth")))||
            row.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))
            throw new NotSupportedException("Selected font has unsupported attributes or mixed text.");
        foreach(var name in new[]{"Italic","Bold","Serif","FixedWidth"})if(row.Attribute(name)is{}value)_=XmlConvert.ToBoolean(value.Value);
        if(row.Elements().Any())throw new NotSupportedException("Existing FontFile, empty FontFile or unknown font child cannot be replaced.");
        if(licensedFont.Length<1||licensedFont.Length>limits.MaxFontBytes)throw new InvalidDataException("Caller font exceeds configured standalone byte bound.");
        Charge(3L*licensedFont.Length);var bytes=licensedFont.ToArray();var hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string dataPath;byte[]? newPayload=null;string kind;
        if(fontHashes.TryGetValue(hash,out var cached))
        {if(!bytes.AsSpan().SequenceEqual(cached.Bytes))throw new InvalidDataException("Font input hash collision.");dataPath=cached.Path;kind=bindings.Values.First(b=>b.SHA256==hash).OutlineKind;}
        else
        {
            if(bytes.LongLength>limits.MaxTotalFontBytes-fontBytes)throw new InvalidDataException("Embedded font aggregate unique payload exceeds configured byte bound.");
            var font=SfntFont.Load(bytes,new(MaxBytes:limits.MaxFontBytes));
            if(!font.CanEmbedOutlines)throw new NotSupportedException("OS/2 outline-embedding flags are missing, restricted or bitmap-only; caller rights are also required.");
            for(var i=0;i<BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(4));i++)
                if(Encoding.ASCII.GetString(bytes,12+16*i,4)is "fvar"or"gvar"or"avar"or"HVAR"or"MVAR"or"VVAR"or"cvar"or"CFF2"or"COLR"or"CPAL"or"SVG "or"CBDT"or"CBLC"or"sbix"or"EBDT"or"EBLC"or"EBSC")
                    throw new NotSupportedException("Variable/CFF2/color/SVG/bitmap font appearances require unsupported font handling.");
            _=font.GetOutline(0); // Also rejects variable/CFF2/color/SVG/bitmap tables; not every glyph.
            kind=font.IsCff?"CFF1":"glyf";
            var directory=PackagePath.Directory(reader.GetDocumentPath());
            var stem=(directory.Length==0?"":directory+"/")+"Res/OfdrwNet-Font-"+hash;
            var suffix=font.IsCff?".otf":".ttf";dataPath=stem+suffix;
            for(var i=1;reserved.Contains(dataPath);i++)dataPath=stem+"-"+i.ToString(System.Globalization.CultureInfo.InvariantCulture)+suffix;
            newPayload=bytes;
        }
        // All snapshots and exact prospective output sizes are checked before committing the proposal.
        Charge(CurrentBytes(resourcePart));var proposed=new XDocument(current);
        Fonts(proposed).Single(e=>OfdId.Parse(e.RequireAttribute("ID"))==fontId).Add(OfdXml.Element("FontFile","/"+dataPath));
        var encoded=SerializeProposal(proposed);long total=0;
        foreach(var part in reader.Parts)total+=part==resourcePart?encoded.LongLength:CurrentBytes(part);
        total+=payloads.Values.Sum(v=>(long)v.Length)+(newPayload?.LongLength??0);
        if(total>limits.MaxPackageBytes||reader.Parts.Count+payloads.Count+(newPayload==null?0:1)>limits.MaxParts)throw new InvalidDataException("Font embedding output package part/byte budget exceeded before commit.");
        changes[resourcePart]=new(proposed,encoded);
        if(newPayload!=null){payloads.Add(dataPath,newPayload);reserved.Add(dataPath);fontHashes.Add(hash,(dataPath,newPayload));fontBytes+=newPayload.Length;}
        bindings.Add((resourcePart,fontId),new(resourcePart,fontId,expectedFontName,dataPath,bytes.Length,hash,kind));return this;
    }
    public OfdPackageBuilder Build()
    {
        Begin();var expected=reader.Parts.Sum(CurrentBytes)+payloads.Values.Sum(p=>(long)p.Length);
        if(expected>limits.MaxPackageBytes)throw new InvalidDataException("Font embedding output exceeds configured package limit.");Charge(2*expected);
        var result=new OfdPackageBuilder();
        foreach(var p in reader.Parts)result.AddPart(p,changes.TryGetValue(p,out var data)?data.Encoded:reader.ReadPart(p));
        foreach(var p in payloads)result.AddPart(p.Key,p.Value);
        using var stream=new MemoryStream();result.Write(stream);stream.Position=0;using var fresh=OfdReader.Open(stream);
        fresh.ValidateAllLinks();_=fresh.GetNavigation();_=fresh.GetAttachments();_=fresh.GetCustomTags();_=fresh.GetAnnotationAppearances();
        var verifiedPayloads=new HashSet<string>(StringComparer.Ordinal);
        foreach(var group in bindings.Values.GroupBy(b=>b.ResourcePart,StringComparer.Ordinal))
        {
            Charge(CurrentBytes(group.Key));var xml=ResourceDocument.Parse(fresh.ReadXmlPart(group.Key));
            foreach(var item in group)
            {
                var descriptor=xml.Resources.Single(r=>r.Id==item.Id);
                var actual=PackagePath.Resolve(PackagePath.ResolveDirectory(PackagePath.Directory(item.ResourcePart),xml.BaseLocation),descriptor.DataFile!);
                if(actual!=item.DataPath||fresh.GetPartLength(actual)!=item.Bytes)throw new InvalidDataException("Completed font binding payload mismatch.");
                if(verifiedPayloads.Add(actual))
                {Charge(item.Bytes);if(Convert.ToHexString(SHA256.HashData(fresh.ReadPart(actual))).ToLowerInvariant()!=item.SHA256)throw new InvalidDataException("Completed font binding payload digest mismatch.");}
            }
        }
        return result;
    }
}
