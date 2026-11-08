using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Packaging;

public sealed partial class OfdPackageBuilder
{
    private readonly SortedSet<string> explicitDirectories = new(StringComparer.Ordinal);
    private const int DraftPartBytes=16*1024*1024,DraftTotalBytes=64*1024*1024;
    private sealed class DraftNode
    {
        internal readonly SortedSet<string> Files=new(StringComparer.Ordinal),Directories=new(StringComparer.Ordinal);
    }

    /// <summary>Borrowed mutable address in a bounded package draft, not an extracted directory.
    /// Lookup does not create directories. Existing AddPart calls are revalidated on every access.</summary>
    public MutableDirectory GetMutableDirectory(string location="")
    {
        var path=DraftLocation("",location);var index=DraftIndex();
        if(!index.ContainsKey(path))throw new DirectoryNotFoundException("Draft directory not found: "+path);
        return new(this,path);
    }
    public sealed partial class MutableDirectory
    {
        private readonly OfdPackageBuilder owner;
        public string Location {get;}
        public string AbsoluteLocation=>"/"+Location;
        public string Name=>Location[(Location.LastIndexOf('/')+1)..];
        internal MutableDirectory(OfdPackageBuilder owner,string location){this.owner=owner;Location=location;}
        private DraftNode Current()
        {var nodes=owner.DraftIndex();return nodes.TryGetValue(Location,out var node)?node:throw new DirectoryNotFoundException("Draft directory no longer exists: "+Location);}
        public IReadOnlyList<string> Files=>Array.AsReadOnly(Current().Files.ToArray());
        public IReadOnlyList<string> Directories=>Array.AsReadOnly(Current().Directories.ToArray());
        public MutableDirectory GetDirectory(string location="")
        {_=Current();return owner.GetMutableDirectory(DraftLocation(Location,location));}
        /// <summary>Creates/marks one direct child as an explicit ZIP directory, including an empty child.</summary>
        public MutableDirectory CreateDirectory(string name)
        {owner.EnsureDraftMutable();_=Current();var path=Child(name);_=owner.DraftIndex(newDirectory:path);owner.explicitDirectories.Add(path);return new(owner,path);}
        /// <summary>Copies and replaces one direct child file. Failed validation leaves the draft unchanged.</summary>
        public MutableDirectory PutPart(string name,ReadOnlySpan<byte> content)
        {owner.EnsureDraftMutable();_=Current();var path=Child(name);_=owner.DraftIndex(path,content.Length);owner.parts[path]=content.ToArray();return this;}
        /// <summary>Commits a bounded XML snapshot immediately; caller mutations are not cached or auto-flushed.</summary>
        public MutableDirectory PutXml(string name,XDocument document)
        {
            owner.EnsureDraftMutable();_=Current();var path=Child(name);ArgumentNullException.ThrowIfNull(document);
            var data=SerializeDraftXml(document);
            _=owner.DraftIndex(path,data.Length);owner.parts[path]=data;return this;
        }
        public byte[] ReadPart(string name)
        {_=Current();var path=Child(name);return owner.parts.TryGetValue(path,out var bytes)?bytes.ToArray():throw new FileNotFoundException("Draft part not found.",path);}
        public XDocument ReadXml(string name)
        {using var stream=new MemoryStream(ReadPart(name),false);return OfdXml.Load(stream,4*1024*1024,256);}
        /// <summary>Deletes a direct file only. Explicit directories persist; unneeded inferred ancestors disappear.</summary>
        public bool RemovePart(string name)
        {owner.EnsureDraftMutable();_=Current();var path=Child(name);_=owner.DraftIndex(path,remove:true);return owner.parts.Remove(path);}
        private string Child(string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            if(name.Contains('/')||name is "."or".."||name.Length>4096)throw new InvalidDataException("A direct child name is required.");
            _=PackagePath.ValidateEntryName(name);return Location.Length==0?name:Location+"/"+name;
        }
    }
    private static byte[] SerializeDraftXml(XDocument document,long maxBytes=DraftPartBytes)
    {
        ArgumentNullException.ThrowIfNull(document);
        var nodes=0;long characters=0;
        using(var reader=document.CreateReader())while(reader.Read())
        {
            if(reader.NodeType==XmlNodeType.DocumentType)throw new XmlException("Draft XML DTD is forbidden.");
            if(reader.Depth>256||reader.AttributeCount>100000-nodes-1)throw new InvalidDataException("Draft XML node/depth budget exceeded.");
            nodes+=1+reader.AttributeCount;if(nodes>100000)throw new InvalidDataException("Draft XML node budget exceeded.");
            Charge(reader.Name);Charge(reader.Value);
            if(reader.MoveToFirstAttribute()){do{Charge(reader.Name);Charge(reader.Value);}while(reader.MoveToNextAttribute());reader.MoveToElement();}
        }
        void Charge(string value){if(value.Length>4*1024*1024-characters)throw new InvalidDataException("Draft XML character budget exceeded.");characters+=value.Length;}
        using var bytes=new MemoryStream();using var bounded=new DraftOutput(bytes,maxBytes);
        using(var writer=XmlWriter.Create(bounded,new XmlWriterSettings{Encoding=new UTF8Encoding(false,true),Indent=false,NewLineHandling=NewLineHandling.Entitize,CloseOutput=false}))document.Save(writer);
        var data=bytes.ToArray();using(var input=new MemoryStream(data,false))_=OfdXml.Load(input,4*1024*1024,256);
        return data;
    }
    private static string DraftLocation(string basis,string location)
    {
        ArgumentNullException.ThrowIfNull(location);if(location.Length>4096)throw new InvalidDataException("Draft reference length exceeded.");
        var path=PackagePath.ResolveDirectory(basis,location);
        if(path.Length>4096||(basis.Length!=0&&path!=basis&&!path.StartsWith(basis+"/",StringComparison.Ordinal)))throw new InvalidDataException("Draft reference leaves subtree or exceeds length.");
        return path;
    }
    private Dictionary<string,DraftNode> DraftIndex(string? change=null,long length=0,bool remove=false,string? newDirectory=null)
    {
        // Preflight lengths/cardinality before constructing the candidate metadata tree or copying input bytes.
        var count=parts.Count-(change!=null&&parts.ContainsKey(change)?1:0)+(change!=null&&!remove?1:0);
        if(count>10000-explicitDirectories.Count-(newDirectory!=null&&!explicitDirectories.Contains(newDirectory)?1:0))throw new InvalidDataException("Draft entry count exceeds10000.");
        var files=parts.Where(p=>p.Key!=change).Select(p=>(Name:p.Key,Length:(long)p.Value.Length)).ToList();
        if(change!=null&&!remove)files.Add((change,length));
        var dirs=explicitDirectories.Concat(newDirectory is null?[]:new[]{newDirectory}).Distinct(StringComparer.Ordinal).ToArray();
        if(files.Count+dirs.Length>10000)throw new InvalidDataException("Draft entry count exceeds10000.");
        long bytes=0,characters=0;
        foreach(var row in files)
        {if(row.Length<0||row.Length>DraftPartBytes||row.Length>DraftTotalBytes-bytes)throw new InvalidDataException("Draft part/aggregate byte budget exceeded.");bytes+=row.Length;}
        foreach(var name in files.Select(f=>f.Name).Concat(dirs))
        {
            if(name.Length>4096||name.Length>1024*1024-characters)throw new InvalidDataException("Draft name budget exceeded.");characters+=name.Length;
            for(var i=0;i<name.Length;i++)if(char.IsSurrogate(name[i]))
            {if(!char.IsHighSurrogate(name[i])||i+1==name.Length||!char.IsLowSurrogate(name[++i]))throw new InvalidDataException("Draft names require valid UTF-16 scalar sequences.");}
            if(name.Count(c=>c=='/')>=32)throw new InvalidDataException("Draft path-component budget exceeded.");
            _=PackagePath.ValidateEntryName(name);
        }
        var names=files.Select(f=>f.Name).ToHashSet(StringComparer.Ordinal);var index=new Dictionary<string,DraftNode>(StringComparer.Ordinal){[""]=new()};long work=0;
        foreach(var row in files.Select(f=>(f.Name,Directory:false)).Concat(dirs.Select(d=>(Name:d,Directory:true))))
        {
            var parent=index[""];var start=0;
            for(var i=0;i<=row.Name.Length;i++)
            {
                if(i<row.Name.Length&&row.Name[i]!='/')continue;
                if(i==row.Name.Length&&!row.Directory){parent.Files.Add(row.Name[start..]);break;}
                if(i>4*1024*1024-work)throw new InvalidDataException("Draft prefix-work budget exceeded.");work+=i;var prefix=row.Name[..i];
                if(names.Contains(prefix))throw new InvalidDataException("Draft file/directory collision: "+prefix);
                if(!index.TryGetValue(prefix,out var node))
                {if(index.Count==16384)throw new InvalidDataException("Draft directory-node budget exceeded.");node=new();index.Add(prefix,node);parent.Directories.Add(row.Name[start..i]);}
                parent=node;start=i+1;
            }
        }
        return index;
    }
    /// <summary>Writes the entire bounded draft, including explicit empty directories. Does not clear mutable state.
    /// The archive is completed in memory and its central-directory metadata is made host independent before any
    /// bytes reach the caller. A stream I/O error can leave partial bytes. No OFD graph validation, signature
    /// preservation or durability claim.</summary>
    public void Flush(Stream output,bool leaveOpen=true)
    {
        ArgumentNullException.ThrowIfNull(output);_=DraftIndex();
        try{
            using var buffer=new MemoryStream();using(var archive=new ZipArchive(buffer,ZipArchiveMode.Create,true))
            foreach(var name in parts.Keys.Concat(explicitDirectories.Select(d=>d+"/")).Order(StringComparer.Ordinal))
            {var entry=archive.CreateEntry(name,CompressionLevel.Optimal);entry.LastWriteTime=new(1980,1,1,0,0,0,TimeSpan.Zero);if(parts.TryGetValue(name,out var bytes)){using var target=entry.Open();target.Write(bytes);}}
            output.Write(PortableZip.Normalize(buffer.ToArray()));
        }finally{if(!leaveOpen)output.Dispose();}
    }
    /// <summary>Completes a same-parent temporary file before the requested move. Requires a trusted parent directory.</summary>
    public void Flush(string path,bool overwrite=false)
    {
        _=DraftIndex();var destination=Path.GetFullPath(path);var parent=Path.GetDirectoryName(destination)!;
        var temporary=Path.Combine(parent,$".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        var created=false;
        try{using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){created=true;Flush(stream);stream.Flush(true);}File.Move(temporary,destination,overwrite);}
        finally{if(created&&File.Exists(temporary))File.Delete(temporary);}
    }
    private sealed class DraftOutput(Stream target,long limit):Stream
    {
        private long written;
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> buffer){if(buffer.Length>limit-written)throw new InvalidDataException("Draft XML serialization byte budget exceeded.");target.Write(buffer);written+=buffer.Length;}
        public override void Flush()=>target.Flush();
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>true;
        public override long Length=>written;public override long Position{get=>written;set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
    }
}
