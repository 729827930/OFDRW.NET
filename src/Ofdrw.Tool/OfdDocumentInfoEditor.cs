using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public enum DocumentInfoTextField { Title, Author, Subject, Abstract, Creator, CreatorVersion }
public sealed record DocumentInfoEditLimits(int MaxOperations=256,int MaxCharacters=32768,
    int MaxRootBytes=1024*1024,long MaxPackageBytes=64L*1024*1024,long MaxInputWork=128L*1024*1024,int MaxParts=10000);

/// <summary>Explicit raw DocInfo patches in one unsigned unrestricted document.
/// DocID, dates and all other package parts remain unchanged. No page reconstruction,
/// font decoding, redaction, automatic timestamp or signature preservation is attempted.</summary>
public sealed class OfdDocumentInfoEditor
{
    private static readonly string[] Order=["DocID","Title","Author","Subject","Abstract","CreationDate","ModDate","DocUsage","Keywords","Creator","CreatorVersion","CustomDatas"];
    private readonly OfdReader reader;
    private readonly DocumentInfoEditLimits limits;
    private XDocument xml;
    private byte[] encoded;
    private DocumentInfo info;
    private long work;
    private int operations;
    public DocumentInfo Info=>info;
    public OfdDocumentInfoEditor(OfdReader reader,DocumentInfoEditLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;this.limits=limits??new();var l=this.limits;
        if(l.MaxOperations is<1 or>256||l.MaxCharacters is<1 or>32768||l.MaxRootBytes is<1 or>1024*1024||l.MaxPackageBytes is<1 or>64L*1024*1024||l.MaxInputWork is<1 or>128L*1024*1024||l.MaxParts is<1 or>10000)throw new ArgumentOutOfRangeException(nameof(limits));
        var total=reader.Parts.Sum(reader.GetPartLength);
        if(total>l.MaxPackageBytes||reader.Parts.Count>l.MaxParts)throw new InvalidDataException("Document-info source package bound exceeded.");
        Charge(total);_=new OfdNavigationEditor(reader);
        if(reader.GetPageCount()>1000||reader.GetDocument().Templates.Count>1024)throw new InvalidDataException("Document-info page/template bound exceeded.");
        var rootLength=reader.GetPartLength("OFD.xml");if(rootLength>l.MaxRootBytes)throw new InvalidDataException("Document-info root XML byte bound exceeded.");
        Charge(rootLength);encoded=reader.ReadPart("OFD.xml",l.MaxRootBytes);using(var stream=new MemoryStream(encoded,false))xml=OfdXml.Load(stream,l.MaxRootBytes,64);
        var root=OfdXml.RequireRoot(xml,"OFD");Shape(root,["Version","DocType"],["DocBody"]);
        var body=root.Elements().Single();Shape(body,[],["DocInfo","DocRoot"]);Shape(body.RequireElement("DocRoot"),[],[]);
        var metadata=body.RequireElement("DocInfo");Shape(metadata,[],Order);
        foreach(var name in Order)if(metadata.Elements(OfdXml.Namespace+name).Skip(1).Any())throw new InvalidDataException("Duplicate DocInfo field: "+name);
        foreach(var child in metadata.Elements())
            if(child.Name.LocalName is not("Keywords"or"CustomDatas"))Shape(child,[],[]);
        info=reader.Root.Documents[0].Info;DocumentMetadata.ValidateForEdit(info,l.MaxCharacters);
        void NoAlias(string path){if(path=="OFD.xml")throw new NotSupportedException("Document-info editing refuses aliases of rewritten OFD.xml.");}
        NoAlias(reader.GetDocumentPath());
        foreach(var n in Enumerable.Range(1,reader.GetPageCount()))NoAlias(reader.GetPagePath(n));
        foreach(var t in reader.GetDocument().Templates)NoAlias(reader.GetTemplatePath(t.Id));
        foreach(var a in reader.GetAttachments())if(a.PartPath is{}p)NoAlias(p);
        foreach(var t in reader.GetCustomTags()){NoAlias(t.PartPath);if(t.SchemaPartPath is{}p)NoAlias(p);}
        XDocument Read(string path)
        {
            Charge(reader.GetPartLength(path));using var stream=new MemoryStream(reader.ReadPart(path),false);return OfdXml.Load(stream);
        }
        var resources=ResourcePartInspector.Inspect(reader,Read);
        foreach(var p in resources.Parts.Concat(resources.Payloads))NoAlias(p);
        if(reader.GetDocument().Annotations is{}ann)
        {
            var path=PackagePath.Resolve(PackagePath.Directory(reader.GetDocumentPath()),ann.Trim());NoAlias(path);
            var index=OfdXml.RequireRoot(Read(path),"Annotations");Shape(index,[],["Page"]);
            foreach(var page in index.Elements())
            {Shape(page,["PageID"],["FileLoc"]);var loc=page.Elements().Single();Shape(loc,[],[]);NoAlias(PackagePath.Resolve(PackagePath.Directory(path),loc.Value.Trim()));}
        }
    }
    private static void Shape(XElement e,string[] attributes,string[] children)
    {
        if(e.Name.Namespace!=OfdXml.Namespace||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attributes.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!children.Contains(c.Name.LocalName)))throw new NotSupportedException("Unsupported raw metadata structure: "+e.Name.LocalName);
        if(children.Length>0&&e.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new InvalidDataException("Mixed text in metadata container.");
    }
    private void Begin(){if(operations>=limits.MaxOperations)throw new InvalidDataException("Document-info operation bound exceeded.");operations++;}
    private void Charge(long n){if(n<0||n>limits.MaxInputWork-work)throw new InvalidDataException("Document-info input-work bound exceeded.");work+=n;}
    private sealed class Counter(Action<long> charge,long bound):Stream
    {
        private long size;
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>true;
        public override long Length=>size;public override long Position{get=>size;set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int n)=>throw new NotSupportedException();
        public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
        public override void Write(byte[] b,int o,int n)=>Write(b.AsSpan(o,n));
        public override void Write(ReadOnlySpan<byte> b){if(b.Length>bound-size)throw new InvalidDataException("Document-info serialized root byte bound exceeded.");charge(b.Length);size+=b.Length;}
    }
    private void Commit(IReadOnlyDictionary<string,XElement?> replacements)
    {
        Charge(encoded.LongLength);var proposed=new XDocument(xml);var metadata=proposed.Root!.Elements().Single().RequireElement("DocInfo");
        foreach(var(name,replacement)in replacements.OrderBy(p=>Array.IndexOf(Order,p.Key)))
        {
            var old=metadata.Element(OfdXml.Namespace+name);
            if(old!=null){if(replacement==null)old.Remove();else old.ReplaceWith(replacement);}
            else if(replacement!=null)
            {var rank=Array.IndexOf(Order,name);var anchor=metadata.Elements().FirstOrDefault(e=>Array.IndexOf(Order,e.Name.LocalName)>rank);if(anchor==null)metadata.Add(replacement);else anchor.AddBeforeSelf(replacement);}
        }
        using var counter=new Counter(Charge,limits.MaxRootBytes);
        using(var writer=XmlWriter.Create(counter,new XmlWriterSettings{Encoding=new UTF8Encoding(false,true),Indent=false,NewLineHandling=NewLineHandling.Entitize,CloseOutput=false}))proposed.Save(writer);
        Charge(counter.Length);var data=OfdXml.Serialize(proposed);if(data.LongLength!=counter.Length)throw new InvalidDataException("Unstable metadata serialized size.");
        Charge(data.Length);var snapshot=OfdRoot.Parse(proposed).Documents[0].Info;DocumentMetadata.ValidateForEdit(snapshot,limits.MaxCharacters);
        if(reader.Parts.Sum(reader.GetPartLength)-reader.GetPartLength("OFD.xml")+data.LongLength>limits.MaxPackageBytes)throw new InvalidDataException("Document-info completed package byte bound exceeded.");
        xml=proposed;encoded=data;info=snapshot;
    }
    /// <summary>Null removes the optional element; empty string creates an empty element.</summary>
    public OfdDocumentInfoEditor SetText(DocumentInfoTextField field,string? value)
        =>Patch(new Dictionary<DocumentInfoTextField,string?>{{field,value}});
    /// <summary>Null removes Keywords; empty list keeps an empty container. Exact order/duplicates/whitespace remain.</summary>
    public OfdDocumentInfoEditor SetKeywords(IReadOnlyList<string>? values)
        =>Patch(new Dictionary<DocumentInfoTextField,string?>(),true,values);
    /// <summary>One atomic field-set proposal. Omitted scalar keys remain unchanged;
    /// replaceKeywords=false leaves Keywords unchanged, true with null removes it.
    /// Final aggregate limits are checked once, independent of dictionary order.</summary>
    public OfdDocumentInfoEditor Patch(IReadOnlyDictionary<DocumentInfoTextField,string?> fields,bool replaceKeywords=false,IReadOnlyList<string>? keywords=null)
    {
        Begin();ArgumentNullException.ThrowIfNull(fields);
        if(!replaceKeywords&&keywords!=null)throw new ArgumentException("Keyword values require explicit replaceKeywords.");
        if(fields.Count>6||fields.Count<0||fields.Count==0&&!replaceKeywords)throw new ArgumentException("A metadata patch needs1..6scalar fields or an explicit keyword replacement.");
        var replacements=new Dictionary<string,XElement?>(StringComparer.Ordinal);var n=0;
        foreach(var(field,value)in fields)
        {
            if(++n>6||!Enum.IsDefined(field)||!replacements.TryAdd(field.ToString(),null))throw new ArgumentOutOfRangeException(nameof(fields));
            if(value!=null)
            {Charge(value.Length);if(value.Length>(field==DocumentInfoTextField.Abstract?16384:4096))throw new InvalidDataException("Metadata scalar character bound exceeded.");XmlConvert.VerifyXmlChars(value);replacements[field.ToString()]=OfdXml.Element(field.ToString(),value);}
        }
        if(n!=fields.Count)throw new ArgumentException("Metadata scalar dictionary count changed.");
        if(replaceKeywords)replacements.Add("Keywords",KeywordElement(keywords));
        Commit(replacements);return this;
    }
    private XElement? KeywordElement(IReadOnlyList<string>? values)
    {
        XElement? replacement=null;
        if(values!=null)
        {
            var count=values.Count;if(count is<0 or>128)throw new InvalidDataException("Metadata keyword count bound exceeded.");Charge(count*32L);var copy=new string[count];long chars=0;
            for(var i=0;i<count;i++){var s=values[i]??throw new ArgumentException("Null Keyword.");Charge(s.Length);chars+=s.Length;if(s.Length>4096||chars>limits.MaxCharacters)throw new InvalidDataException("Metadata keyword character bound exceeded.");XmlConvert.VerifyXmlChars(s);copy[i]=s;}
            replacement=OfdXml.Element("Keywords",copy.Select(s=>OfdXml.Element("Keyword",s)));
        }
        return replacement;
    }
    public OfdPackageBuilder Build()
    {
        Begin();var total=reader.Parts.Sum(reader.GetPartLength)-reader.GetPartLength("OFD.xml")+encoded.LongLength;Charge(2*total);
        var result=new OfdPackageBuilder();foreach(var p in reader.Parts)result.AddPart(p,p=="OFD.xml"?encoded:reader.ReadPart(p));
        using var bytes=new MemoryStream();result.Write(bytes);bytes.Position=0;using var fresh=OfdReader.Open(bytes);
        if(fresh.Root.Documents[0].Info.DocId!=reader.Root.Documents[0].Info.DocId)throw new InvalidDataException("Document identity changed.");
        _=fresh.GetNavigation();_=fresh.GetAttachments();_=fresh.GetCustomTags();fresh.ValidateAllLinks();return result;
    }
}
