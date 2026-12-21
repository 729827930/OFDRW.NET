using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

/// <summary>Bounded offline static preview. Zero-based order and repeats are retained;
/// null/empty means all pages of DocumentIndex. Text remains outlined SVG, without
/// an HTML selection layer, navigation, attachments, scripts or external resources.</summary>
public sealed record HtmlExportOptions(int DocumentIndex=0,IReadOnlyList<int>? PageIndexes=null,int WidthPixels=1000,bool FlattenAnnotations=false,int MaxOutputBytes=32*1024*1024,int MaxTotalPixels=16*1024*1024)
{
    /// <summary>Explicitly tolerate and drop passive Document Extensions from the static preview; absent consent refuses.</summary>
    public bool OmitDocumentExtensions {get;init;}
    /// <summary>Opt-in visual StampAnnot/SESeal picture composition on signed OFDs without signature verification.</summary>
    public bool FlattenSignatures {get;init;}
    /// <summary>Opt-in support for exporting <c>OFD-A</c> and <c>OFD-H</c> (GB/T 48666-2026) documents alongside <c>OFD</c>.</summary>
    public bool AllowExtendedDocTypes {get;init;}
    /// <summary>Explicitly omit document <c>CustomTags</c> from static HTML preview.</summary>
    public bool OmitCustomTags {get;init;}
    /// <summary>Explicitly omit document <c>Attachments</c> from static HTML preview.</summary>
    public bool OmitAttachments {get;init;}
}

/// <summary>Static HTML adaptation of upstream HTMLExporter, with isolated SVG images.
/// Existing SVG support/refusals apply. Does not own the reader or caller stream.</summary>
public static class HtmlExporter
{
    public static byte[] Build(OfdReader reader,HtmlExportOptions? options=null)
    {
        ArgumentNullException.ThrowIfNull(reader);var o=options??new();var count=o.PageIndexes?.Count??0;
        if(count is<0 or>32||o.DocumentIndex<0||o.WidthPixels is<64 or>4096||o.MaxOutputBytes is<1 or>32*1024*1024||o.MaxTotalPixels is<1 or>16*1024*1024)throw new ArgumentException("Invalid bounded HTML preview options.");
        var selection=new int[count];for(var i=0;i<count;i++)selection[i]=o.PageIndexes![i];
        var pages=reader.GetPageCount(o.DocumentIndex);if(pages==0)throw new InvalidDataException("HTML preview requires at least one source page.");
        if(selection.Length==0){if(pages>32)throw new InvalidDataException("HTML occurrence limit32 exceeded.");selection=Enumerable.Range(0,pages).ToArray();}
        if(selection.Any(n=>n<0||n>=pages))throw new ArgumentOutOfRangeException(nameof(options),"HTML page index outside selected document.");
        var plan=new List<(int Page,double Density,int Height)>();long pixels=0;
        foreach(var n in selection)
        {
            var box=reader.GetPageBox(n+1,o.DocumentIndex);var density=o.WidthPixels/box.Width;var height=Math.Floor(box.Height*density+.5);
            if(!double.IsFinite(density)||density is<.001 or>1000||!double.IsFinite(height)||height is<1 or>32768)throw new NotSupportedException("HTML preview viewport or density is outside the supported SVG range.");
            pixels+=(long)o.WidthPixels*(int)height;if(pixels>o.MaxTotalPixels)throw new InvalidDataException("HTML aggregate viewport pixel budget exceeded before rendering.");plan.Add((n,density,(int)height));
        }
        var title=reader.Root.Documents[o.DocumentIndex].Info.Title??"OFD preview";if(title.Length>4096)throw new InvalidDataException("HTML title length limit4096 exceeded.");
        var text=new StringBuilder();var encoded=0;long work=0;
        void Charge(long n){if(n<0||n>128L*1024*1024-work)throw new InvalidDataException("HTML aggregate SVG work budget exceeded.");work+=n;}
        void Add(string value){var bytes=Encoding.UTF8.GetByteCount(value);if(bytes>o.MaxOutputBytes-encoded)throw new InvalidDataException("HTML output byte budget exceeded.");encoded+=bytes;text.Append(value);}
        Add("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; object-src 'none'; frame-src 'none'\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>");
        Add(HtmlEncoder.Default.Encode(title));Add("</title><style>body{margin:0;background:#e6e8eb}main{display:flex;flex-direction:column;align-items:center;gap:10px;padding:10px}figure{margin:0;background:white;max-width:100%}img{display:block;max-width:100%;height:auto}figcaption{font:12px sans-serif;padding:4px}</style></head><body><main aria-label=\"Static OFD preview\">\n");
        foreach(var item in plan)
        {
            var number=(item.Page+1).ToString(CultureInfo.InvariantCulture);var width=o.WidthPixels.ToString(CultureInfo.InvariantCulture);var height=item.Height.ToString(CultureInfo.InvariantCulture);
            var prefix="<figure data-page=\""+number+"\"><img width=\""+width+"\" height=\""+height+"\" alt=\"OFD page "+number+" (static outlined text)\" src=\"data:image/svg+xml;base64,";var suffix="\"><figcaption>Page "+number+" · static preview</figcaption></figure>\n";
            // Base64 costs four bytes per three SVG bytes. Reserve exact markup and
            // footer bytes, so an output budget equal to the final length succeeds.
            var remaining=o.MaxOutputBytes-encoded-Encoding.UTF8.GetByteCount(prefix+suffix+"</main></body></html>\n");if(remaining<4)throw new InvalidDataException("HTML output byte budget exceeded before SVG generation.");
            var svg=SvgPageExporter.BuildWithinBudget(reader,item.Page+1,new(o.DocumentIndex,item.Density,o.FlattenAnnotations,Math.Min(16*1024*1024,remaining/4*3)){OmitDocumentExtensions=o.OmitDocumentExtensions,FlattenSignatures=o.FlattenSignatures,AllowExtendedDocTypes=o.AllowExtendedDocTypes,OmitCustomTags=o.OmitCustomTags,OmitAttachments=o.OmitAttachments},Charge);
            Add(prefix);Add(Convert.ToBase64String(svg));Add(suffix);
        }
        Add("</main></body></html>\n");return Encoding.UTF8.GetBytes(text.ToString());
    }
    /// <summary>Validate/build all pages before writing. I/O errors during final write may
    /// leave partial bytes; the caller stream stays open.</summary>
    public static void Write(OfdReader reader,Stream target,HtmlExportOptions? options=null)
    {ArgumentNullException.ThrowIfNull(target);var bytes=Build(reader,options);target.Write(bytes);}
    /// <summary>Atomic no-overwrite output in an existing directory.</summary>
    public static void Write(OfdReader reader,string path,HtmlExportOptions? options=null)
    {
        var destination=Path.GetFullPath(path);if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("HTML target already exists.");
        var bytes=Build(reader,options);var temporary=Path.Combine(Path.GetDirectoryName(destination)!,".ofdrw-html-"+Guid.NewGuid().ToString("N")+".tmp");
        try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes);File.Move(temporary,destination,false);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
