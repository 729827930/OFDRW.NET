using System.Globalization;
using System.Text.Json;
using Ofdrw.Font;

internal static class FontCollectionCommands
{
    internal static int Run(string[] args)
    {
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
