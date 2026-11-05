using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Font;
using Ofdrw.Core;
using Ofdrw.Layout;

internal static class TableCommands
{
    private sealed record ImageInput(int Resource,double Width,double Height,FlowAlignment Alignment=FlowAlignment.Left);
    private sealed record BlockInput(string? Text=null,IReadOnlyList<FlowSpan>? Spans=null,ImageInput? Image=null,TableTextStyle? Style=null,double After=0);
    private sealed record CellInput(string Text,TableTextStyle? Style=null,FlowVerticalAlignment VerticalAlignment=FlowVerticalAlignment.Center,double MinimumHeight=0,ImageInput? Image=null,IReadOnlyList<FlowSpan>? Spans=null,IReadOnlyList<BlockInput>? Content=null,int ColumnSpan=1,int RowSpan=1);
    private sealed record Input(IReadOnlyList<IReadOnlyList<CellInput>> Rows,IReadOnlyList<double> ColumnWeights,TableTextStyle Style,FlowPage? Page=null,double Padding=1.5,bool RepeatHeader=true,DocumentInfo? Info=null,FlowPageText? Header=null,FlowPageText? Footer=null,TableRowFlow RowFlow=TableRowFlow.Whole);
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
        if(args.Length is <4 or >531)throw new ArgumentException("layout-table input.json output.ofd font1 [font2 ... font16] [--image path ...]");
        var split=3;while(split<args.Length&&!args[split].StartsWith("--",StringComparison.Ordinal))split++;
        if(split-3 is <1 or >16)throw new ArgumentException("layout-table requires1..16 explicitly named fonts before image flags.");
        var imagePaths=new List<string>();for(var i=split;i<args.Length;i+=2)
        {if(args[i]!="--image"||i+1>=args.Length||args[i+1].StartsWith("--",StringComparison.Ordinal)||imagePaths.Count>=256)throw new ArgumentException("Table images require up to256 explicit --image path pairs.");imagePaths.Add(args[i+1]);}
        using var input=File.OpenRead(args[1]);if(input.Length>1024*1024)throw new InvalidDataException("Table JSON input exceeds1MiB.");
        var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Table input grew during bounded read.");
        var text=new UTF8Encoding(false,true).GetString(raw);if(text.StartsWith('\uFEFF'))text=text[1..];
        var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,MaxDepth=32,AllowDuplicateProperties=false};
        options.Converters.Add(new JsonStringEnumConverter<TableRowFlow>(JsonNamingPolicy.CamelCase,false));options.Converters.Add(new ColorConverter());options.Converters.Add(new JsonStringEnumConverter<FlowAlignment>(JsonNamingPolicy.CamelCase,false));options.Converters.Add(new JsonStringEnumConverter<FlowVerticalAlignment>(JsonNamingPolicy.CamelCase,false));
        var data=JsonSerializer.Deserialize<Input>(text,options)??throw new JsonException("Table document cannot be null.");
        if(data.Rows.Count==0||data.Rows.Count>10000||data.Rows.Any(row=>row==null||row.Count>16)||data.Rows.Sum(row=>(long)row.Count)>10000)throw new InvalidDataException("Table CLI cell count/row shape exceeds bounds.");
        var used=new HashSet<int>();var contentCount=0;
        void Use(ImageInput? image)
        {if(image==null)return;if(image.Resource<1||image.Resource>imagePaths.Count)throw new ArgumentException("Table image resource index does not name an explicit --image argument.");used.Add(image.Resource);}
        foreach(var row in data.Rows)foreach(var cell in row)
        {
            if(cell==null)throw new JsonException("Null table cell.");Use(cell.Image);
            if(cell.Content is{}content)
            {
                if(content.Count is <1 or >64||(contentCount+=content.Count)>20000)throw new InvalidDataException("Table CLI cell-content block count exceeds bounds.");
                foreach(var part in content){if(part==null)throw new JsonException("Null table content block.");Use(part.Image);}
            }
        }
        if(used.Count!=imagePaths.Count)throw new ArgumentException("Every explicit table image must be referenced by the input.");
        var flow=new FlowDocument(data.Page,data.Info);
        for(var i=3;i<split;i++){using var font=File.OpenRead(args[i]);flow.AddFont("Caller licensed font "+(i-2),SfntFont.ReadBoundedBytes(font));}
        if(data.Header!=null||data.Footer!=null)flow.SetHeaderFooter(data.Header,data.Footer);
        var assets=new List<FlowImageAsset>();long imageBytes=0,pixels=0;
        foreach(var path in imagePaths)
        {
            using var file=File.OpenRead(path);if(file.Length>32*1024*1024||file.Length>64*1024*1024-imageBytes)throw new InvalidDataException("Table image file byte budget exceeded.");
            var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);if(file.ReadByte()!=-1)throw new InvalidDataException("Table image grew during bounded read.");imageBytes+=bytes.Length;var asset=new FlowImageAsset(bytes);if((long)asset.PixelWidth*asset.PixelHeight>8*1024*1024-pixels)throw new InvalidDataException("Table CLI decoded image pixel budget exceeded.");pixels+=(long)asset.PixelWidth*asset.PixelHeight;assets.Add(asset);
        }
        FlowCellImage? Image(ImageInput? image)=>image is null?null:new(assets[image.Resource-1],image.Width,image.Height,image.Alignment);
        var rows=data.Rows.Select(row=>(IReadOnlyList<FlowTableCell>)row.Select(cell=>new FlowTableCell(cell.Text,cell.Style,cell.VerticalAlignment,cell.MinimumHeight){ColumnSpan=cell.ColumnSpan,RowSpan=cell.RowSpan,Image=Image(cell.Image),Spans=cell.Spans,Content=cell.Content?.Select(part=>new FlowCellBlock(part.Text,part.Spans,Image(part.Image),part.Style,part.After)).ToArray()}).ToArray()).ToArray();
        flow.AddStyledTable(rows,data.ColumnWeights,data.Style,data.Padding,data.RepeatHeader,data.RowFlow);
        var result=flow.Build();result.Package.Write(args[2]);
        Console.WriteLine(result.PageTexts is{}pageTexts?JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count,PageTexts=pageTexts.Count}):JsonSerializer.Serialize(new{result.PageCount,Lines=result.Lines.Count}));return 0;
    }
}
