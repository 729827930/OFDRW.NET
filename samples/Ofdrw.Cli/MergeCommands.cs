using System.Globalization;
using System.Text.Json;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class MergeCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length<3)throw new ArgumentException("merge-ofd output.ofd input1.ofd ... [--metadata-source source[:document]]");
        var end=args.Length;int? sourceIndex=null;var document=0;
        if(args.Length>=5&&args[^2]=="--metadata-source")
        {
            var parts=args[^1].Split(':');if(parts.Length is<1 or>2)throw new ArgumentException("metadata-source requires one-based source[:document].");
            sourceIndex=int.Parse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture)-1;
            document=parts.Length==2?int.Parse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture)-1:0;end-=2;
            if(sourceIndex<0||sourceIndex>=end-2||document<0)throw new ArgumentOutOfRangeException(nameof(args));
        }
        var names=args[2..end];if(names.Length is<1 or>16||names.Any(n=>n.StartsWith("--",StringComparison.Ordinal)))throw new ArgumentException("CLI merge requires1..16explicit files and only a final metadata-source option.");
        long bytes=0;foreach(var name in names){var length=new FileInfo(name).Length;if(length>128*1024*1024-bytes)throw new InvalidDataException("CLI merge total compressed input exceeds128MiB.");bytes+=length;}
        var readers=new List<OfdReader>();
        try
        {
            long copied=0;
            foreach(var name in names)
            {using var input=File.OpenRead(name);var remaining=128*1024*1024-copied;if(remaining<=0)throw new InvalidDataException("CLI merge compressed-input budget exhausted.");readers.Add(OfdReader.Open(input,new PackageLimits{MaxArchiveBytes=Math.Min(100*1024*1024,remaining)}));copied+=input.Position;}
            var sources=readers.SelectMany(r=>Enumerable.Range(0,r.Root.Documents.Count).Select(i=>new MergeSource(r,i)));
            if(sourceIndex is{}selected)
            {
                if(document>=readers[selected].Root.Documents.Count)throw new ArgumentOutOfRangeException(nameof(args));
                OfdMerger.BuildWithMetadata(sources,readers[selected].Root.Documents[document].Info).Write(args[1]);
            }
            else OfdMerger.Write(sources,args[1]);
            Console.WriteLine($"Merged {names.Length} input(s) into {Path.GetFullPath(args[1])}");return 0;
        }
        finally{foreach(var reader in readers)reader.Dispose();}
    }
}
