using System.Globalization;
using System.Text.Json;
using Ofdrw.Font;
using Ofdrw.Reader;

internal static class FontCollectionCommands
{
    internal static int Run(string[] args)
    {
        if(args[0] is "inspect-fonts"or"inspect-font-aliases")
        {
            if(args.Length is<2 or>3)throw new ArgumentException(args[0]+" input.ofd [one-based-document-number]");
            var document=args.Length==3?int.Parse(args[2],NumberStyles.None,CultureInfo.InvariantCulture)-1:0;
            using var reader=OfdReader.Open(args[1]);var catalog=reader.GetResources(document);
            var resources=catalog.Resources.Where(r=>r.Descriptor.Font!=null).Take(65).ToArray();
            if(resources.Length>64)throw new InvalidDataException("Font inspection output count exceeds64.");
            if(args[0]=="inspect-font-aliases")
            {
                var aliases=resources.Select(r=>{var f=catalog.ResolveEmbeddedFont(r.Descriptor.Id);return new{id=r.Descriptor.Id.ToString(),f.Path,f.FaceIndex,collectionAliases=f.NameAliases};}).ToArray();
                var data=JsonSerializer.SerializeToUtf8Bytes(new{fonts=aliases,nameUsage=reader.EmbeddedFontNameUsage,scope="effective supported collection name1/name6 records; standalone aliases are not selectors"});
                if(data.Length>2*1024*1024)throw new InvalidDataException("Font alias inspection output exceeds2MiB.");Console.WriteLine(System.Text.Encoding.UTF8.GetString(data));return 0;
            }
            var fonts=resources.Select(r=>{var f=catalog.ResolveEmbeddedFont(r.Descriptor.Id);return new{id=r.Descriptor.Id.ToString(),f.Path,f.FaceIndex,postScriptName=f.Font.GetUnicodeName(6),family=f.Font.GetUnicodeName(1),f.Font.DataLength,f.Font.IsCff};}).ToArray();
            var output=JsonSerializer.SerializeToUtf8Bytes(new{fonts,usage=reader.EmbeddedFontUsage});
            if(output.Length>2*1024*1024)throw new InvalidDataException("Font inspection output exceeds2MiB.");
            Console.WriteLine(System.Text.Encoding.UTF8.GetString(output));return 0;
        }
        if(args[0]=="font-collection-info")
        {
            if(args.Length!=2)throw new ArgumentException("font-collection-info collection.ttc-or-otc");
            using var input=File.OpenRead(args[1]);var collection=SfntFontCollection.Load(input);
            var faces=Enumerable.Range(0,collection.Count).Select(i=>{var f=collection.GetFont(i);return new{index=i,postScriptName=f.GetUnicodeName(6),family=f.GetUnicodeName(1),f.IsCff,f.GlyphCount,f.UnitsPerEm,f.CanEmbedOutlines};}).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new{collection.Version,collection.Count,faces}));return 0;
        }
        if(args.Length!=4||!int.TryParse(args[3],NumberStyles.None,CultureInfo.InvariantCulture,out var index))throw new ArgumentException("font-extract-face collection.ttc-or-otc output.ttf-or-otf zero-based-index");
        using var source=File.OpenRead(args[1]);var c=SfntFontCollection.Load(source);var font=c.GetFont(index);
        if(!font.CanEmbedOutlines)throw new NotSupportedException("Extraction for embedding requires permitted OS/2 outline rights and caller asset rights.");var bytes=c.ExtractFace(index);
        var target=Path.GetFullPath(args[2]);if(File.Exists(target)||Directory.Exists(target))throw new IOException("Refusing to replace an existing font destination.");
        var temporary=Path.Combine(Path.GetDirectoryName(target)!,".ofdrw-font-"+Guid.NewGuid().ToString("N")+".tmp");
        try{using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write)){output.Write(bytes);}File.Move(temporary,target,false);}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
        Console.WriteLine(JsonSerializer.Serialize(new{index,font.IsCff,font.GlyphCount,bytes=bytes.Length}));return 0;
    }
}
