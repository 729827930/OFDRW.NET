using System.Runtime.ExceptionServices;
using System.Xml.Linq;

namespace Ofdrw.Packaging;

public sealed partial class OfdPackage
{
    private const int DirectoryEntryLimit=10000, DirectoryNodeLimit=16384, DirectoryPathLimit=4096,
        DirectoryComponentLimit=32, DirectoryInputCharacters=1024*1024, DirectoryWorkCharacters=4*1024*1024;
    private Dictionary<string,DirectoryNode>? directoryIndex;
    private ExceptionDispatchInfo? directoryIndexFailure;
    private sealed class DirectoryNode
    {
        internal bool Explicit;
        internal readonly List<string> BuildFiles=[],BuildDirectories=[];
        internal IReadOnlyList<string> Files=Array.Empty<string>(),Directories=Array.Empty<string>();
        internal void Freeze()
        {Files=Array.AsReadOnly(BuildFiles.Order(StringComparer.Ordinal).ToArray());Directories=Array.AsReadOnly(BuildDirectories.Order(StringComparer.Ordinal).ToArray());BuildFiles.Clear();BuildDirectories.Clear();}
    }

    /// <summary>Gets a bounded, immutable ZIP-directory view. Missing directories are not
    /// created. Explicit directory records and ancestors inferred from file paths both exist.
    /// Building the index reads metadata only; it is not payload, XML or OFD verification.</summary>
    public DirectoryView GetDirectory(string location="")
    {
        EnsureOpen();var path=DirectoryLocation("",location);
        if(!GetDirectoryIndex().ContainsKey(path))throw new DirectoryNotFoundException("Package directory not found: "+path);
        return new(this,path);
    }

    /// <summary>Borrowed read-only subtree, not a filesystem path or mutable virtual container.
    /// Names and locations are immutable metadata. Data/list operations require a live owner;
    /// already returned name snapshots remain usable after owner disposal. No ownership transfer.</summary>
    public sealed class DirectoryView
    {
        private readonly OfdPackage owner;
        public string Location {get;}
        public string Name {get;}
        public string AbsoluteLocation {get;}
        internal DirectoryView(OfdPackage owner,string location)
        {this.owner=owner;Location=location;Name=location[(location.LastIndexOf('/')+1)..];AbsoluteLocation="/"+location;}
        public bool IsExplicit {get{owner.EnsureOpen();return owner.GetDirectoryIndex()[Location].Explicit;}}
        public IReadOnlyList<string> Files {get{owner.EnsureOpen();return owner.GetDirectoryIndex()[Location].Files;}}
        public IReadOnlyList<string> Directories {get{owner.EnsureOpen();return owner.GetDirectoryIndex()[Location].Directories;}}
        public DirectoryView GetDirectory(string location="")
        {owner.EnsureOpen();return owner.GetDirectory(DirectoryLocation(Location,location));}
        public bool ContainsDirectory(string location)
        {owner.EnsureOpen();return owner.GetDirectoryIndex().ContainsKey(DirectoryLocation(Location,location));}
        public bool ContainsFile(string location)
        {owner.EnsureOpen();return owner.entries.ContainsKey(FileLocation(location));}
        public byte[] ReadPart(string location)=>owner.ReadPart(FileLocation(location));
        public byte[] ReadPart(string location,long maxBytes)=>owner.ReadPart(FileLocation(location),maxBytes);
        public XDocument ReadXml(string location)=>owner.ReadXml(FileLocation(location));
        public PackagePartIntegrity CopyPartTo(string location,Stream target,long? maxBytes=null)=>owner.CopyPartTo(FileLocation(location),target,maxBytes);
        public PackagePartIntegrity CopyPartTo(string location,string targetPath,long? maxBytes=null)=>owner.CopyPartTo(FileLocation(location),targetPath,maxBytes);
        private string FileLocation(string location)
        {
            owner.EnsureOpen();var path=DirectoryLocation(Location,location);
            if(path.Length==0||path==Location)throw new ArgumentException("A file below this package directory is required.",nameof(location));
            return path;
        }
    }

    private static string DirectoryLocation(string basis,string location)
    {
        ArgumentNullException.ThrowIfNull(location);
        if(location.Length>DirectoryPathLimit)throw new InvalidDataException("Package directory reference length budget exceeded.");
        var path=PackagePath.ResolveDirectory(basis,location);
        if(path.Length>DirectoryPathLimit)throw new InvalidDataException("Resolved package directory path budget exceeded.");
        if(basis.Length!=0&&path!=basis&&!path.StartsWith(basis+"/",StringComparison.Ordinal))
            throw new InvalidDataException("Package directory reference leaves the selected subtree.");
        return path;
    }

    private Dictionary<string,DirectoryNode> GetDirectoryIndex()
    {
        EnsureOpen();directoryIndexFailure?.Throw();if(directoryIndex is not null)return directoryIndex;
        try
        {
            if(archive.Entries.Count>DirectoryEntryLimit)throw new InvalidDataException("Package directory entry budget exceeded.");
            long inputCharacters=0;
            foreach(var entry in archive.Entries)
            {
                var name=entry.FullName;
                if(name.Length>DirectoryPathLimit||name.Length>DirectoryInputCharacters-inputCharacters)throw new InvalidDataException("Package directory input-name budget exceeded.");
                inputCharacters+=name.Length;var end=name.EndsWith('/')?name.Length-1:name.Length;var components=1;
                for(var i=0;i<end;i++)if(name[i]=='/')components++;
                if(components>DirectoryComponentLimit)throw new InvalidDataException("Package directory path-component budget exceeded.");
            }
            var nodes=new Dictionary<string,DirectoryNode>(StringComparer.Ordinal){[""]=new()};long work=0;
            foreach(var entry in archive.Entries)
            {
                var isDirectory=entry.FullName.EndsWith('/');var name=isDirectory?entry.FullName[..^1]:entry.FullName;var parent=nodes[""];var start=0;
                for(var i=0;i<=name.Length;i++)
                {
                    if(i<name.Length&&name[i]!='/')continue;
                    if(i==name.Length&&!isDirectory)break;
                    if(i>DirectoryWorkCharacters-work)throw new InvalidDataException("Package directory prefix-work budget exceeded.");work+=i;
                    var prefix=name[..i];if(entries.ContainsKey(prefix))throw new InvalidDataException("Package file/directory path collision: "+prefix);
                    if(!nodes.TryGetValue(prefix,out var node))
                    {
                        if(nodes.Count>=DirectoryNodeLimit)throw new InvalidDataException("Package directory node budget exceeded.");
                        node=new();nodes.Add(prefix,node);parent.BuildDirectories.Add(name[start..i]);
                    }
                    parent=node;start=i+1;
                }
                if(isDirectory)parent.Explicit=true;
                else
                {
                    if(nodes.ContainsKey(name))throw new InvalidDataException("Package file/directory path collision: "+name);
                    parent.BuildFiles.Add(name[start..]);
                }
            }
            foreach(var node in nodes.Values)node.Freeze();directoryIndex=nodes;return nodes;
        }
        catch(InvalidDataException e){directoryIndexFailure=ExceptionDispatchInfo.Capture(e);throw;}
    }
}
