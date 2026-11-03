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
    private sealed record Paragraph(ParagraphStyle Style,IReadOnlyList<FlowSpan> Spans,bool PageBreakBefore=false,bool PageBreakAfter=false,FlowParagraphBox? Box=null,Placement? Position=null);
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
        if(args.Length>19)throw new ArgumentException("layout-rich accepts1..16 explicitly named font files.");
        using var input=File.OpenRead(args[1]);if(input.Length>1024*1024)throw new InvalidDataException("Rich JSON input exceeds1MiB.");var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Rich input grew during bounded read.");
        var text=new UTF8Encoding(false,true).GetString(raw);if(text.StartsWith('\uFEFF'))text=text[1..];
        var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,MaxDepth=32,AllowDuplicateProperties=false};options.Converters.Add(new ColorConverter());
        var data=JsonSerializer.Deserialize<Input>(text,options)??throw new JsonException("Rich document cannot be null.");
        if(data.Paragraphs==null||data.Paragraphs.Count is <1 or >10000)throw new InvalidDataException("Rich input requires1..10000 paragraphs.");
        var flow=new FlowDocument(data.Page,data.Info);
        for(var i=3;i<args.Length;i++){using var font=File.OpenRead(args[i]);flow.AddFont("Caller licensed font "+(i-2),SfntFont.ReadBoundedBytes(font));}
        flow.SetHeaderFooter(data.Header,data.Footer);
        foreach(var paragraph in data.Paragraphs)
        {
            if(paragraph==null)throw new JsonException("Null rich paragraph.");
            if(paragraph.Box!=null&&paragraph.Position!=null)throw new NotSupportedException("Rich paragraph Box and Position are exclusive; no box semantics are discarded.");
            if(paragraph.PageBreakBefore)flow.AddPageBreak();
            if(paragraph.Position is{}position)flow.AddPositionedRichParagraph(paragraph.Spans,paragraph.Style,new(position.X,position.Y,position.Width,position.Height));
            else if(paragraph.Box is{}box)flow.AddBoxedRichParagraph(paragraph.Spans,paragraph.Style,box);
            else flow.AddRichParagraph(paragraph.Spans,paragraph.Style);
            if(paragraph.PageBreakAfter)flow.AddPageBreak();
        }
        var result=flow.Build();result.Package.Write(args[2]);
        Console.WriteLine(result.PositionedParagraphs==null?JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count}):JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count,result.PositionedParagraphs}));return 0;
    }
}
