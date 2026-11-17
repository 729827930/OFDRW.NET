using System.Globalization;
using Ofdrw.Converter;
using Ofdrw.Reader;
using Ofdrw.Core;

internal static class SvgExportCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length<5)throw new ArgumentException("export-svg input.ofd page pixels-per-mm new.svg [--document N] [--flatten-annotations] [--omit-navigation] [--omit-object-links] [--omit-attachments] [--omit-document-extensions]");
        if(!int.TryParse(args[2],NumberStyles.None,CultureInfo.InvariantCulture,out var page)||page<1||!double.TryParse(args[3],NumberStyles.Float,CultureInfo.InvariantCulture,out var density)||!double.IsFinite(density)||density is<.001 or>1000)throw new ArgumentException("SVG requires a positive one-based page and finite density0.001..1000 pixels/mm.");
        var document=0;var flatten=false;var flattenSignatures=false;var omitNavigation=false;var omitObjectLinks=false;var omitAttachments=false;var omitDocumentExtensions=false;var textAdvances=TextAdvanceMode.DeclaredOffsets;var imageSources=ImageSourceMode.RejectSubstitution;var seen=new HashSet<string>(StringComparer.Ordinal);
        for(var i=5;i<args.Length;)
        {
            var flag=args[i++];if(!seen.Add(flag))throw new ArgumentException("Duplicate SVG option.");
            if(flag=="--flatten-annotations"){flatten=true;continue;}
            if(flag=="--flatten-signatures"){flattenSignatures=true;continue;}
            if(flag=="--omit-navigation"){omitNavigation=true;continue;}
            if(flag=="--omit-object-links"){omitObjectLinks=true;continue;}
            if(flag=="--omit-attachments"){omitAttachments=true;continue;}
            if(flag=="--omit-document-extensions"){omitDocumentExtensions=true;continue;}
            if(flag=="--image-source"){if(i>=args.Length)throw new ArgumentException("Missing image source value.");imageSources=ImageSourceArguments.Parse(args[i++]);continue;}
            if(flag=="--missing-deltax"){if(i>=args.Length)throw new ArgumentException("Missing DeltaX mode value.");textAdvances=TextAdvanceArguments.Parse(args[i++]);continue;}
            if(flag!="--document"||i>=args.Length||!int.TryParse(args[i++],NumberStyles.None,CultureInfo.InvariantCulture,out var number)||number<1)throw new ArgumentException("Unknown/incomplete SVG option; document is one-based.");document=number-1;
        }
        using var reader=OfdReader.Open(args[1]);SvgPageExporter.Write(reader,page,args[4],new(document,density,flatten){TextAdvances=textAdvances,ImageSources=imageSources,OmitNavigation=omitNavigation,OmitObjectLinks=omitObjectLinks,OmitAttachments=omitAttachments,OmitDocumentExtensions=omitDocumentExtensions,FlattenSignatures=flattenSignatures});Console.WriteLine("Exported static SVG page with outline glyphs; NOT_VERIFIED, no selectable SVG text or document navigation.");return 0;
    }
}
