using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Font;
using Ofdrw.Core;
using Ofdrw.Layout;

internal static class TableCommands
{
    private sealed record Input(IReadOnlyList<IReadOnlyList<FlowTableCell>> Rows,IReadOnlyList<double> ColumnWeights,TableTextStyle Style,FlowPage? Page=null,double Padding=1.5,bool RepeatHeader=true,DocumentInfo? Info=null);
    private sealed class ColorConverter:JsonConverter<Rgba>
    {
        public override Rgba Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            if(reader.TokenType!=JsonTokenType.StartArray)throw new JsonException("Table colors require [r,g,b] or [r,g,b,a].");
            Span<byte> channels=stackalloc byte[4];channels[3]=255;var count=0;
            while(reader.Read()&&reader.TokenType!=JsonTokenType.EndArray)
            {
                if(count==4||reader.TokenType!=JsonTokenType.Number||!reader.TryGetByte(out channels[count]))throw new JsonException("Table color channels must be3 or4 integers0..255.");count++;
            }
            if(reader.TokenType!=JsonTokenType.EndArray||count is not(3 or 4))throw new JsonException("Table colors require3 or4 channels.");
            return new(channels[0],channels[1],channels[2],channels[3]);
        }
        public override void Write(Utf8JsonWriter writer,Rgba value,JsonSerializerOptions options)=>throw new NotSupportedException();
    }
    internal static int Layout(string[] args)
    {
        if(args.Length is <4 or >19)throw new ArgumentException("layout-table input.json output.ofd font1 [font2 ... font16]");
        using var input=File.OpenRead(args[1]);if(input.Length>1024*1024)throw new InvalidDataException("Table JSON input exceeds1MiB.");
        var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Table input grew during bounded read.");
        var text=new UTF8Encoding(false,true).GetString(raw);if(text.StartsWith('\uFEFF'))text=text[1..];
        var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,MaxDepth=32,AllowDuplicateProperties=false};
        options.Converters.Add(new ColorConverter());options.Converters.Add(new JsonStringEnumConverter<FlowAlignment>(JsonNamingPolicy.CamelCase,false));options.Converters.Add(new JsonStringEnumConverter<FlowVerticalAlignment>(JsonNamingPolicy.CamelCase,false));
        var data=JsonSerializer.Deserialize<Input>(text,options)??throw new JsonException("Table document cannot be null.");
        var flow=new FlowDocument(data.Page,data.Info);
        for(var i=3;i<args.Length;i++){using var font=File.OpenRead(args[i]);flow.AddFont("Caller licensed font "+(i-2),SfntFont.ReadBoundedBytes(font));}
        flow.AddStyledTable(data.Rows,data.ColumnWeights,data.Style,data.Padding,data.RepeatHeader);
        var result=flow.Build();result.Package.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count}));return 0;
    }
}
