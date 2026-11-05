using Ofdrw.Core;

namespace Ofdrw.Layout;

/// <summary>One item in an explicit table-cell block stream. Exactly one of Text, Spans or Image
/// is required. Style is a complete text override; null inherits the cell. After is trailing mm,
/// including the final block. No nested containers, inline images or floats. Row splitting requires SplitOversizedContent.</summary>
public sealed record FlowCellBlock(string? Text=null,IReadOnlyList<FlowSpan>? Spans=null,FlowCellImage? Image=null,TableTextStyle? Style=null,double After=0);

public sealed partial class FlowDocument
{
    private sealed record CellBlock(string? Text,ParagraphStyle Style,FlowCellImage? Image,RichSpan[]? Spans,double After);
    private CellBlock[] SnapshotContent(IReadOnlyList<FlowCellBlock> source,ParagraphStyle defaults,ref long nextText,ref int nextSpans,ref long nextBinary,ref long nextPixels,ref int nextImages,ref int nextContent)
    {
        if(source.Count is <1 or >64)throw new ArgumentException("Flow cell Content requires1..64 nonnested blocks.");
        if(source.Count>limits.MaxCellContentBlocks-nextContent)throw new InvalidDataException("Flow source cell-content block budget exceeded.");
        var copy=new CellBlock[source.Count];
        for(var i=0;i<source.Count;i++)
        {
            var item=source[i]??throw new ArgumentException("Null flow cell-content block.");
            if((item.Text!=null?1:0)+(item.Spans!=null?1:0)+(item.Image!=null?1:0)!=1)throw new ArgumentException("Flow cell-content block requires exactly one Text, Spans or Image; content is not discarded.");
            if(!double.IsFinite(item.After)||item.After is <0 or >100)throw new ArgumentException("Flow cell-content After must be finite0..100mm.");
            var style=item.Style is{}s?TableStyle(s):defaults;
            if(item.Image is{}image)
            {
                ArgumentNullException.ThrowIfNull(image.Asset);
                if(item.Style!=null||!Enum.IsDefined(image.Alignment)||!double.IsFinite(image.Width)||!double.IsFinite(image.Height)||image.Width is <=0 or >5000||image.Height is <=0 or >5000)throw new ArgumentException("Flow image block requires no text Style and valid explicit dimensions/alignment.");
                if(++nextImages>limits.MaxImages||image.Asset.Bytes.Length>limits.MaxBinaryBytes-nextBinary||(long)image.Asset.PixelWidth*image.Asset.PixelHeight>8*1024*1024-nextPixels)throw new InvalidDataException("Flow table image count/byte/pixel budget exceeded.");
                nextBinary+=image.Asset.Bytes.Length;nextPixels+=(long)image.Asset.PixelWidth*image.Asset.PixelHeight;
            }
            RichSpan[]? spans=null;string? text=null;
            if(item.Spans!=null)spans=SnapshotSpans(item.Spans,style,ref nextText,ref nextSpans);
            if(item.Text is{}value)
            {
                if(value.Length>2L*limits.MaxScalars-nextText)throw new InvalidDataException("Flow source text budget exceeded.");nextText+=value.Length;
                text=value.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n');
            }
            copy[i]=new(text,style,item.Image,spans,item.After);
        }
        nextContent+=copy.Length;return copy;
    }
    private sealed partial class Engine
    {
        private sealed record PreparedCellBlock(CellBlock Source,IReadOnlyList<Line> Lines,double Height);
        private PreparedCellBlock[] PrepareContent(CellBlock[] blocks,double room)
        {
            if(room<=0)throw new NotSupportedException("Flow cell-content has no inner column width.");
            return blocks.Select(item=>
            {
                Charge(1);
                if(item.Image is{}image)
                {
                    if(image.Width>room)throw new NotSupportedException("Flow cell-content image exceeds its inner column width; no implicit fit or clipping.");
                    return new PreparedCellBlock(item,Array.Empty<Line>(),image.Height+item.After);
                }
                var lines=item.Spans is{}spans?WrapRich(new(spans,item.Style),room,false):WrapTableText(item.Text!,item.Style,room);
                return new PreparedCellBlock(item,lines,lines.Sum(line=>line.Height)+item.After);
            }).ToArray();
        }
        private void DrawCellImage(FlowCellImage image,double x,double top,double room)
        {
            EmittedImage(image.Asset.PixelWidth,image.Asset.PixelHeight);
            if(!cellImages.TryGetValue(image.Asset,out var id)){Charge(image.Asset.Bytes.Length);id=writer.AddEncodedImage(image.Asset.Bytes,image.Asset.Format);cellImages.Add(image.Asset,id);}
            var space=room-image.Width;var dx=image.Alignment switch{FlowAlignment.Center=>space/2,FlowAlignment.Right=>space,_=>0};current.AddImage(id,new Box(x+dx,top,image.Width,image.Height));
        }
        private void DrawContent(PreparedCellBlock[] blocks,double x,double top,double room,int block,int row,int column,bool header)
        {
            for(var i=0;i<blocks.Length;i++)
            {
                Charge(1);var part=blocks[i];var yy=top;
                if(part.Source.Image is{}image)
                {
                    DrawCellImage(image,x,top,room);
                }
                else foreach(var line in part.Lines){DrawLine(line,part.Source.Style,x,yy,room,block,row,column,header,i);yy+=line.Height;}
                top+=part.Height;
            }
        }
    }
}
