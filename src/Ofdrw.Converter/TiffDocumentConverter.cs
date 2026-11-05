using System.Security.Cryptography;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Writer;

namespace Ofdrw.Converter;

public static partial class ImageConverter
{
    private static ImageConversionResult BuildExpandedTiffs(IReadOnlyList<ImagePageInput> inputs,ImageConversionOptions options,DocumentInfo? info)
    {
        var limits=options.Limits??new();long inputBytes=0,expandedBytes=0,work=0,transcoded=0,tiffPixels=0;
        var expanded=new List<ImagePageInput>();var sources=new List<(int Input,int? Page,string? Hash)>();
        void Charge(long n){if(n<0||n>limits.MaxDecodeWork-work)throw new InvalidDataException("TIFF document conversion work budget exceeded.");work+=n;}
        void Add(byte[] bytes,ImagePageInput source,int input,int? page,string? hash)
        {
            if(expanded.Count>=limits.MaxImages)throw new InvalidDataException("Image expanded page count exceeded.");
            if(bytes.Length>limits.MaxInputBytes-expandedBytes)throw new InvalidDataException("Expanded image input byte budget exceeded.");expandedBytes+=bytes.Length;
            expanded.Add(new(bytes,source.Width,source.Height));sources.Add((input,page,hash));
        }
        for(var index=0;index<inputs.Count;index++)
        {
            var input=inputs[index]??throw new ArgumentException("Null image input.");
            if(input.Bytes.Length is <1 or >16*1024*1024||input.Bytes.Length>limits.MaxInputBytes-inputBytes)throw new InvalidDataException("Image aggregate input bytes exceeded before copy.");inputBytes+=input.Bytes.Length;
            if(input.Width.HasValue!=input.Height.HasValue||input.Width is{}width&&(!double.IsFinite(width)||!double.IsFinite(input.Height!.Value)||width<=0||input.Height<=0||width>options.PageWidth||input.Height>options.PageHeight))throw new ArgumentException("Invalid explicit image extent.");
            var owned=input.Bytes.ToArray();
            if(EncodedImageFormat.Detect(owned)!="TIFF"){Add(owned,input,index,null,null);continue;}
            var slots=limits.MaxImages-expanded.Count;if(slots<1)throw new InvalidDataException("Image expanded page budget exhausted.");
            Charge(owned.Length*8L);if(tiffPixels>=limits.MaxPixels||work>=limits.MaxDecodeWork)throw new InvalidDataException("TIFF document conversion budget exhausted before decode.");
            var decoded=TiffDecoder.DecodeDocument(owned,new(new(MaxBytes:16*1024*1024,MaxWork:limits.MaxDecodeWork-work),slots,limits.MaxPixels-tiffPixels,limits.MaxDecodeWork-work));Charge(decoded.WorkUnits);tiffPixels+=decoded.Pixels;
            var hash=Convert.ToHexString(SHA256.HashData(owned));
            foreach(var page in decoded.Pages)
            {
                var image=page.Image;Charge((long)image.Width*image.Height*40+image.Height*16L+4096);
                var png=PngEncoder.EncodeRgba(image.Width,image.Height,image.Rgba);
                if(png.Length>16*1024*1024||png.Length>limits.MaxTranscodedBytes-transcoded)throw new InvalidDataException("TIFF document PNG byte budget exceeded.");transcoded+=png.Length;
                Add(png,input,index,page.Index,hash);
            }
        }
        if(work>=limits.MaxDecodeWork)throw new InvalidDataException("TIFF conversion leaves no downstream work allowance.");
        // Reuse the existing bounded placement/writer admission. The second PNG decode
        // is intentional and charged, not hidden or deducted from the first pass.
        var result=Build(expanded,options with{ExpandTiffPages=false,Limits=limits with{MaxDecodeWork=limits.MaxDecodeWork-work,MaxTranscodedBytes=(int)Math.Max(1,limits.MaxTranscodedBytes-transcoded)}},info);
        if(result.TranscodedBytes>limits.MaxTranscodedBytes-transcoded)throw new InvalidDataException("TIFF conversion aggregate transcode budget exceeded.");
        var trace=result.Pages.Select((p,i)=>p with{SourceInputIndex=sources[i].Input,TiffPageNumber=sources[i].Page,InputFormat=sources[i].Page.HasValue?"TIFF":p.InputFormat,InputEncodedSHA256=sources[i].Hash??p.InputEncodedSHA256}).ToArray();
        return new(result.Package,Array.AsReadOnly(trace),inputBytes,result.InputPixels,work+result.DecodeWork){TranscodedBytes=transcoded+result.TranscodedBytes};
    }
}
