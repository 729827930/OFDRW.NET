using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;

internal static class RichCommands
{
    private sealed record Input(IReadOnlyList<Paragraph> Paragraphs,FlowPage? Page=null,DocumentInfo? Info=null,FlowPageText? Header=null,FlowPageText? Footer=null);
    private sealed record Placement(double X,double Y,double Width,double Height);
    private sealed record ImageFlow(double Width,double Height,FlowAlignment Alignment=FlowAlignment.Left,double After=2);
    private sealed record ImageInput(string File,Placement? Position=null,byte Alpha=255,ImageFlow? Flow=null);
    private sealed record Paragraph(ParagraphStyle? Style=null,IReadOnlyList<FlowSpan>? Spans=null,bool PageBreakBefore=false,bool PageBreakAfter=false,FlowParagraphBox? Box=null,Placement? Position=null,ImageInput? Image=null);
    private sealed class ColorConverter:JsonConverter<Rgba>
    {
        public override Rgba Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            if(reader.TokenType!=JsonTokenType.StartArray)throw new JsonException("Rich colors require [r,g,b] or [r,g,b,a].");
            Span<byte> channels=stackalloc byte[4];channels[3]=255;var count=0;
            while(reader.Read()&&reader.TokenType!=JsonTokenType.EndArray)
            {
                if(count==4||reader.TokenType!=JsonTokenType.Number||!reader.TryGetByte(out channels[count]))throw new JsonException("Rich color channels must be3 or4 integers0..255.");count++;
            }
            if(reader.TokenType!=JsonTokenType.EndArray||count is not(3 or 4))throw new JsonException("Rich colors require3 or4 channels.");
            return new(channels[0],channels[1],channels[2],channels[3]);
        }
        public override void Write(Utf8JsonWriter writer,Rgba value,JsonSerializerOptions options)
        {writer.WriteStartArray();writer.WriteNumberValue(value.Red);writer.WriteNumberValue(value.Green);writer.WriteNumberValue(value.Blue);writer.WriteNumberValue(value.Alpha);writer.WriteEndArray();}
    }
    internal static int Layout(string[] args)
    {
        if(args.Length>19)throw new ArgumentException("layout-rich accepts0..16 explicitly named font files; text requires its referenced font.");
        using var input=File.OpenRead(args[1]);if(input.Length>1024*1024)throw new InvalidDataException("Rich JSON input exceeds1MiB.");var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Rich input grew during bounded read.");
        var text=new UTF8Encoding(false,true).GetString(raw);if(text.StartsWith('\uFEFF'))text=text[1..];
        var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,MaxDepth=32,AllowDuplicateProperties=false};options.Converters.Add(new ColorConverter());
        var data=JsonSerializer.Deserialize<Input>(text,options)??throw new JsonException("Rich document cannot be null.");
        if(data.Paragraphs==null||data.Paragraphs.Count is <1 or >10000)throw new InvalidDataException("Rich input requires1..10000 paragraphs.");
        var flow=new FlowDocument(data.Page,data.Info);
        for(var i=3;i<args.Length;i++){using var font=File.OpenRead(args[i]);flow.AddFont("Caller licensed font "+(i-2),SfntFont.ReadBoundedBytes(font));}
        flow.SetHeaderFooter(data.Header,data.Footer);
        var images=new Dictionary<string,FlowImageAsset>(StringComparer.Ordinal);long imageBytes=0;
        foreach(var paragraph in data.Paragraphs)
        {
            if(paragraph==null)throw new JsonException("Null rich paragraph.");
            if(paragraph.Box!=null&&paragraph.Position!=null)throw new NotSupportedException("Rich paragraph Box and Position are exclusive; no box semantics are discarded.");
            if(paragraph.Image!=null&&(paragraph.Style!=null||paragraph.Spans!=null||paragraph.Box!=null||paragraph.Position!=null))throw new NotSupportedException("An image block excludes text Style/Spans/Box/Position; no content is discarded.");
            if(paragraph.Image==null&&(paragraph.Style==null||paragraph.Spans==null))throw new JsonException("Text paragraphs require both Style and Spans.");
            if(paragraph.PageBreakBefore)flow.AddPageBreak();
            if(paragraph.Image is{}image)
            {
                if((image.Position==null)==(image.Flow==null))throw new NotSupportedException("Image requires exactly one Position or Flow; placement semantics are not discarded.");
                if(image.Flow!=null&&image.Alpha!=255)throw new NotSupportedException("Flow image block has encoded pixel alpha only; separate object Alpha is not supported.");
                ArgumentException.ThrowIfNullOrWhiteSpace(image.File);var path=Path.GetFullPath(image.File);
                if(!images.TryGetValue(path,out var asset))
                {
                    if(images.Count>=256)throw new InvalidDataException("Rich image asset count exceeded256.");
                    using var source=System.IO.File.OpenRead(path);
                    if(source.Length>32*1024*1024||source.Length>64*1024*1024-imageBytes)throw new InvalidDataException("Rich image byte budget exceeded.");
                    var bytes=new byte[(int)source.Length];source.ReadExactly(bytes);if(source.ReadByte()!=-1)throw new InvalidDataException("Rich image grew during bounded read.");
                    asset=new FlowImageAsset(bytes);images.Add(path,asset);imageBytes+=bytes.Length;
                }
                if(image.Flow is{}block)flow.AddImageBlock(asset,block.Width,block.Height,block.Alignment,block.After);
                else {var frame=image.Position!;flow.AddPositionedImage(asset,new(frame.X,frame.Y,frame.Width,frame.Height),image.Alpha);}
            }
            else if(paragraph.Position is{}position)flow.AddPositionedRichParagraph(paragraph.Spans!,paragraph.Style!,new(position.X,position.Y,position.Width,position.Height));
            else if(paragraph.Box is{}box)flow.AddBoxedRichParagraph(paragraph.Spans!,paragraph.Style!,box);
            else flow.AddRichParagraph(paragraph.Spans!,paragraph.Style!);
            if(paragraph.PageBreakAfter)flow.AddPageBreak();
        }
        var result=flow.Build();result.Package.Write(args[2]);
        Console.WriteLine(result.ImageBlocks!=null?JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count,result.PositionedParagraphs,result.PositionedImages,result.ImageBlocks}):result.PositionedImages!=null?JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count,result.PositionedParagraphs,result.PositionedImages}):result.PositionedParagraphs==null?JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count}):JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count,result.PositionedParagraphs}));return 0;
    }
}
