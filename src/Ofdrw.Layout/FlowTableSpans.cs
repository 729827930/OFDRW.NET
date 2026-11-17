using Ofdrw.Core;
using Ofdrw.Writer;

namespace Ofdrw.Layout;

public sealed partial class FlowDocument
{
    private sealed partial class Engine
    {
        // Explicit .NET geometry adapter. No recoverable table tree is encoded in fixed OFD.
        private void DrawSpanningTable(Table table,int block)
        {
            var count=table.Rows.Length;var sum=table.Weights.Sum();
            var widths=table.Weights.Select(v=>width*(v/sum)).ToArray();
            var xs=new double[widths.Length+1];xs[0]=owner.page.Left;
            for(var c=0;c<widths.Length;c++){Charge(1);xs[c+1]=xs[c]+widths[c];}
            var cells=new List<SpanCellLayout>();
            // A completely covered row has a deterministic finite floor, even with zero padding.
            var heights=Enumerable.Repeat(Math.Max(.2,2*table.Padding),count).ToArray();
            for(var r=0;r<count;r++)for(var j=0;j<table.Rows[r].Length;j++)
            {
                var cell=table.Rows[r][j];var c=table.Starts[r][j];var w=widths[c];Charge(cell.ColumnSpan+cell.RowSpan);
                for(var k=1;k<cell.ColumnSpan;k++)w+=widths[c+k];
                var lines=new List<Line>();PreparedCellBlock[]? parts=null;double contentHeight;
                if(cell.Content is{}content){parts=PrepareContent(content,w-2*table.Padding);contentHeight=parts.Sum(part=>part.Height);}
                else if(cell.Image is{}image)
                {
                    if(image.Width>w-2*table.Padding)throw new NotSupportedException("Flow cell image exceeds its inner column width; no implicit fit or clipping.");
                    contentHeight=image.Height;
                }
                else{lines=cell.Spans is{}spans?WrapRich(new(spans,cell.Style),w-2*table.Padding,false):WrapTableText(cell.Text,cell.Style,w-2*table.Padding);contentHeight=lines.Sum(line=>line.Height);}
                var required=Math.Max(contentHeight+2*table.Padding,cell.MinimumHeight);
                if(!double.IsFinite(required)||required>height+1e-9)throw new NotSupportedException("Flow spanning cell cannot fit a fresh page; content is not discarded.");
                if(cell.RowSpan==1)heights[r]=Math.Max(heights[r],required);
                cells.Add(new(r,c,cell,w,lines,parts,required));
            }
            // Start from independent single-row minima. Meet each spanning constraint by adding
            // only its deficit to the final covered row; later growth cannot invalidate a minimum.
            foreach(var item in cells)
            {
                if(item.Cell.RowSpan==1)continue;var h=0d;
                for(var rr=item.Row;rr<item.Row+item.Cell.RowSpan;rr++){Charge(1);h+=heights[rr];}
                heights[item.Row+item.Cell.RowSpan-1]+=Math.Max(0,item.Required-h);
            }
            var ends=Enumerable.Range(0,count).Select(r=>r+1).ToArray();
            foreach(var item in cells)ends[item.Row]=Math.Max(ends[item.Row],item.Row+item.Cell.RowSpan);
            var groups=new List<(int Start,int End,double Height)>();
            for(var r=0;r<count;)
            {
                var end=ends[r];var h=0d;for(var rr=r;rr<end;rr++){Charge(1);end=Math.Max(end,ends[rr]);h+=heights[rr];}
                groups.Add((r,end,h));r=end;
            }
            var header=heights.Take(table.HeaderRows).Sum();
            if(header>height+1e-9)throw new NotSupportedException("Repeated header band exceeds a fresh page.");
            // Header-band RowSpan merges header rows into one group, so the repeated band is the first groups whose start is still a header row.
            var headerGroups=0;while(headerGroups<groups.Count&&groups[headerGroups].Start<table.HeaderRows){Charge(1);headerGroups++;}
            if(table.HeaderRows>0&&headerGroups==0)throw new InvalidDataException("Repeated header band has no row group.");
            foreach(var group in groups)
                if(!double.IsFinite(group.Height)||group.Height+(table.RepeatHeader&&group.Start>=table.HeaderRows?header:0)>height+1e-9)
                    throw new NotSupportedException("Flow table header plus connected spanning rows exceeds a fresh page; no row splitting or clipping.");
            var requiredFirst=header+(headerGroups<groups.Count?groups[headerGroups].Height:0);Ensure(requiredFirst);
            // Index each origin once: scanning all cells per group would amplify a long table.
            var byRow=cells.GroupBy(item=>item.Row).ToDictionary(g=>g.Key,g=>g.ToArray());
            void Header(){for(var h=0;h<headerGroups;h++)PaintSpanningGroup(table,block,groups[h].Start,groups[h].End,heights,xs,byRow,groups[h].Height);}
            Header();
            for(var g=headerGroups;g<groups.Count;g++)
            {
                if(y+groups[g].Height>bottom+1e-9){NewPage();Header();}
                PaintSpanningGroup(table,block,groups[g].Start,groups[g].End,heights,xs,byRow,groups[g].Height);
            }
        }
        private sealed record SpanCellLayout(int Row,int Column,TableCell Cell,double Width,List<Line> Lines,PreparedCellBlock[]? Parts,double Required);
        private void PaintSpanningGroup(Table table,int block,int start,int end,double[] heights,double[] xs,Dictionary<int,SpanCellLayout[]> byRow,double groupHeight)
        {
            var tops=new double[end-start+1];tops[0]=y;
            for(var rr=start;rr<end;rr++){Charge(1);tops[rr-start+1]=tops[rr-start]+heights[rr];}
            if(start<table.HeaderRows)Rect(owner.page.Left,y,width,groupHeight,new(235,240,248));
            // Every origin paints only its perimeter; no horizontal rule crosses a spanning cell.
            for(var rr=start;rr<end;rr++)if(byRow.TryGetValue(rr,out var row))foreach(var item in row)
            {
                Charge(4);var top=tops[rr-start];var h=0d;
                for(var k=0;k<item.Cell.RowSpan;k++){Charge(1);h+=heights[rr+k];}
                var x=xs[item.Column];var border=Math.Min(.2,Math.Min(h,item.Width)/4);
                Rect(x,top,item.Width,border,new(50,50,50));Rect(x,top+h-border,item.Width,border,new(50,50,50));
                Rect(x,top,border,h,new(50,50,50));Rect(x+item.Width-border,top,border,h,new(50,50,50));
            }
            for(var rr=start;rr<end;rr++)if(byRow.TryGetValue(rr,out var row))foreach(var item in row)
            {
                Charge(item.Lines.Count+item.Cell.RowSpan);var h=0d;for(var k=0;k<item.Cell.RowSpan;k++)h+=heights[rr+k];
                var cell=item.Cell;var contentHeight=item.Parts?.Sum(part=>part.Height)??cell.Image?.Height??item.Lines.Sum(line=>line.Height);
                var free=Math.Max(0,h-2*table.Padding-contentHeight);var offset=cell.VerticalAlignment switch{FlowVerticalAlignment.Center=>free/2,FlowVerticalAlignment.Bottom=>free,_=>0};
                var x=xs[item.Column]+table.Padding;var yy=tops[rr-start]+table.Padding+offset;var inner=item.Width-2*table.Padding;
                if(item.Parts is{}parts)DrawContent(parts,x,yy,inner,block,rr,item.Column,rr<table.HeaderRows);
                else if(cell.Image is{}image)
                {
                    EmittedImage(image.Asset.PixelWidth,image.Asset.PixelHeight);
                    if(!cellImages.TryGetValue(image.Asset,out var id)){Charge(image.Asset.Bytes.Length);id=writer.AddEncodedImage(image.Asset.Bytes,image.Asset.Format);cellImages.Add(image.Asset,id);}
                    var space=inner-image.Width;var dx=image.Alignment switch{FlowAlignment.Center=>space/2,FlowAlignment.Right=>space,_=>0};current.AddImage(id,new Box(x+dx,yy,image.Width,image.Height));
                }
                else foreach(var line in item.Lines){DrawLine(line,cell.Style,x,yy,inner,block,rr,item.Column,rr<table.HeaderRows);yy+=line.Height;}
            }
            y+=groupHeight;
        }
    }
}
