using Ofdrw.Core;

namespace Ofdrw.Layout;

/// <summary>One painted row fragment. Row is the original zero-based logical row;
/// Header means a repeated-header row including its first occurrence. No hidden/recoverable table tree.</summary>
public sealed record FlowTableFragment(int Page,int Block,int Row,bool Header,bool ContinuedFromPrevious,bool ContinuesNext,Box Boundary);

public sealed partial class FlowDocument
{
    private sealed partial class Engine
    {
        private readonly List<FlowTableFragment> tableFragments=[];
        // Trailing block spacing stays with its final line/image. No spacing-only fragments.
        private sealed record CellUnit(Line? Line,FlowCellImage? Image,ParagraphStyle Style,double Height,int? ContentIndex);
        private List<CellUnit> PrepareSplitCell(TableCell cell,double room)
        {
            if(room<=0)throw new NotSupportedException("Split table cell has no inner width.");
            var units=new List<CellUnit>();
            void Image(FlowCellImage image,ParagraphStyle style,double after,int? index)
            {
                Charge(1);
                if(image.Width>room)throw new NotSupportedException("Split table image exceeds inner width; no implicit fit or clipping.");
                units.Add(new(null,image,style,image.Height+after,index));
            }
            void Text(string text,RichSpan[]? spans,ParagraphStyle style,double after,int? index)
            {
                var lines=spans is{}rich?WrapRich(new(rich,style),room,false):WrapTableText(text,style,room);
                for(var i=0;i<lines.Count;i++){Charge(1);units.Add(new(lines[i],null,style,lines[i].Height+(i==lines.Count-1?after:0),index));}
            }
            if(cell.Content is{}content)
            {
                for(var i=0;i<content.Length;i++)
                {
                    var part=content[i];
                    if(part.Image is{}image)Image(image,part.Style,part.After,i);
                    else Text(part.Text!,part.Spans,part.Style,part.After,i);
                }
            }
            else if(cell.Image is{}image)Image(image,cell.Style,0,null);
            else Text(cell.Text,cell.Spans,cell.Style,0,null);
            return units;
        }
        private void DrawSplitTextTable(Table table,int block)
        {
            var sum=table.Weights.Sum();var widths=table.Weights.Select(v=>width*(v/sum)).ToArray();
            var cellWidths=table.Rows.Select((row,r)=>row.Select((cell,c)=>
            {var w=0d;for(var k=0;k<cell.ColumnSpan;k++){Charge(1);w+=widths[table.Starts[r][c]+k];}return w;}).ToArray()).ToArray();
            var lines=table.Rows.Select((row,r)=>row.Select((cell,c)=>PrepareSplitCell(cell,cellWidths[r][c]-2*table.Padding)).ToArray()).ToArray();
            var prefix=lines.Select(row=>row.Select(cell=>
            {var sums=new double[cell.Count+1];for(var i=0;i<cell.Count;i++){Charge(1);sums[i+1]=sums[i]+cell[i].Height;}return sums;}).ToArray()).ToArray();
            var heights=prefix.Select((row,r)=>Math.Max(row.Max(c=>c[^1])+2*table.Padding,table.Rows[r].Max(c=>c.MinimumHeight))).ToArray();
            var rowMins=table.Rows.Select(r=>r.Max(c=>c.MinimumHeight)).ToArray();
            var header=heights.Take(table.HeaderRows).Sum();var room=height-header;
            if(!double.IsFinite(header)||header>height+1e-9)throw new NotSupportedException("Repeated table header exceeds a fresh page.");
            var first=table.HeaderRows;
            for(var row=first;row<lines.Length;row++)
            {
                if(rowMins[row]>room+1e-9&&prefix[row].Max(c=>c[^1])+2*table.Padding<rowMins[row])
                    throw new NotSupportedException("Split table cell MinimumHeight exceeds available page height.");
                if(table.Rows[row].Any(c=>c.RowSpan>1))continue;
                foreach(var cell in lines[row])foreach(var line in cell)
                {Charge(1);if(line.Height+2*table.Padding>room+1e-9)throw new NotSupportedException("A complete cell line/image with trailing block spacing plus padding/header cannot fit a fresh page.");}
            }
            // Group connected RowSpan > 1 body rows while keeping single-row groups splittable.
            var count=table.Rows.Length;
            var ends=Enumerable.Range(0,count).Select(r=>r+1).ToArray();
            for(var r=first;r<count;r++)foreach(var cell in table.Rows[r])ends[r]=Math.Max(ends[r],r+cell.RowSpan);
            var bodyGroups=new List<(int Start,int End)>();
            for(var r=first;r<count;)
            {
                var end=ends[r];for(var rr=r;rr<end;rr++){Charge(1);end=Math.Max(end,ends[rr]);}
                bodyGroups.Add((r,end));r=end;
            }
            var hasBodySpans=bodyGroups.Any(g=>g.End-g.Start>1||table.Rows[g.Start].Any(c=>c.RowSpan>1));
            double[]? xs=null;double[]? spanHeights=null;Dictionary<int,SpanCellLayout[]>? spanByRow=null;
            var groupHeights=new Dictionary<int,double>();
            if(hasBodySpans)
            {
                xs=new double[widths.Length+1];xs[0]=owner.page.Left;
                for(var c=0;c<widths.Length;c++)xs[c+1]=xs[c]+widths[c];
                spanHeights=Enumerable.Repeat(Math.Max(.2,2*table.Padding),count).ToArray();
                var spanCells=new List<SpanCellLayout>();
                foreach(var (gStart,gEnd) in bodyGroups)
                {
                    if(gEnd-gStart==1&&table.Rows[gStart].All(c=>c.RowSpan==1))continue;
                    for(var rr=gStart;rr<gEnd;rr++)for(var j=0;j<table.Rows[rr].Length;j++)
                    {
                        var cell=table.Rows[rr][j];var c=table.Starts[rr][j];var w=cellWidths[rr][j];
                        var cellLines=new List<Line>();PreparedCellBlock[]? parts=null;double contentH;
                        if(cell.Content is{}content){parts=PrepareContent(content,w-2*table.Padding);contentH=parts.Sum(p=>p.Height);}
                        else if(cell.Image is{}img){if(img.Width>w-2*table.Padding)throw new NotSupportedException("Flow cell image exceeds its inner column width; no implicit fit or clipping.");contentH=img.Height;}
                        else{cellLines=cell.Spans is{}sp?WrapRich(new(sp,cell.Style),w-2*table.Padding,false):WrapTableText(cell.Text,cell.Style,w-2*table.Padding);contentH=cellLines.Sum(l=>l.Height);}
                        var req=Math.Max(contentH+2*table.Padding,cell.MinimumHeight);
                        if(cell.RowSpan==1)spanHeights[rr]=Math.Max(spanHeights[rr],req);
                        spanCells.Add(new(rr,c,cell,w,cellLines,parts,req));
                    }
                    foreach(var item in spanCells.Where(x=>x.Row>=gStart&&x.Row<gEnd&&x.Cell.RowSpan>1))
                    {
                        var sumH=0d;for(var k=0;k<item.Cell.RowSpan;k++)sumH+=spanHeights[item.Row+k];
                        spanHeights[item.Row+item.Cell.RowSpan-1]+=Math.Max(0,item.Required-sumH);
                    }
                    var gH=0d;for(var rr=gStart;rr<gEnd;rr++)gH+=spanHeights[rr];
                    if(!double.IsFinite(gH)||gH>room+1e-9)throw new NotSupportedException("Split table connected RowSpan body group exceeds available page height.");
                    groupHeights[gStart]=gH;
                }
                spanByRow=spanCells.GroupBy(item=>item.Row).ToDictionary(g=>g.Key,g=>g.ToArray());
            }
            double Minimum(int row,int[] at)
            {var h=0d;for(var c=0;c<at.Length;c++){Charge(1);if(at[c]<lines[row][c].Count)h=Math.Max(h,lines[row][c][at[c]].Height);}return h+2*table.Padding;}
            void Paint(int row,int[] at,int[] end,double h,bool continuation,bool more)
            {
                if(tableFragments.Count>=owner.limits.MaxLines)throw new InvalidDataException("Table fragment limit exceeded.");
                var top=y;var isHeader=row<table.HeaderRows;
                // Charge generated grid commands before allocating any fragment paths.
                Charge(16L*(at.Length+3+(isHeader?1:0)));
                if(isHeader)Rect(owner.page.Left,top,width,h,new(235,240,248));
                var border=Math.Min(.2,Math.Min(h,width)/4);Rect(owner.page.Left,top,width,border,new(50,50,50));Rect(owner.page.Left,top+h-border,width,border,new(50,50,50));
                var x=owner.page.Left;
                for(var c=0;c<=at.Length;c++){Rect(Math.Min(x,owner.page.Left+width-border),top,border,h,new(50,50,50));if(c<at.Length)x+=cellWidths[row][c];}
                x=owner.page.Left;
                for(var c=0;c<at.Length;c++)
                {
                    Charge(1);var cell=table.Rows[row][c];var consumed=prefix[row][c][end[c]]-prefix[row][c][at[c]];var spare=Math.Max(0,h-2*table.Padding-consumed);var offset=cell.VerticalAlignment switch{FlowVerticalAlignment.Center=>spare/2,FlowVerticalAlignment.Bottom=>spare,_=>0};var yy=top+table.Padding+offset;
                    for(var n=at[c];n<end[c];n++){var unit=lines[row][c][n];var inner=cellWidths[row][c]-2*table.Padding;if(unit.Image is{}image)DrawCellImage(image,x+table.Padding,yy,inner);else DrawLine(unit.Line!,unit.Style,x+table.Padding,yy,inner,block,row,table.Starts[row][c],isHeader,unit.ContentIndex);yy+=unit.Height;}x+=cellWidths[row][c];
                }
                tableFragments.Add(new(pages,block,row,isHeader,continuation,more,new(owner.page.Left,top,width,h)));y+=h;
            }
            void Header()
            {for(var h=0;h<table.HeaderRows;h++)Paint(h,new int[lines[h].Length],lines[h].Select(c=>c.Count).ToArray(),heights[h],false,false);}
            var required=first<lines.Length?(groupHeights.TryGetValue(first,out var firstGh)?firstGh:(heights[first]<=room+1e-9?heights[first]:Minimum(first,new int[lines[first].Length]))):0;
            Ensure(header+required);Header();
            foreach(var (gStart,gEnd) in bodyGroups)
            {
                if(groupHeights.TryGetValue(gStart,out var gH))
                {
                    if(y+gH>bottom+1e-9){NewPage();Header();}
                    var rowTop=y;
                    for(var rr=gStart;rr<gEnd;rr++){tableFragments.Add(new(pages,block,rr,false,false,false,new(owner.page.Left,rowTop,width,spanHeights![rr])));rowTop+=spanHeights[rr];}
                    PaintSpanningGroup(table,block,gStart,gEnd,spanHeights!,xs!,spanByRow!,gH);
                    continue;
                }
                var row=gStart;
                var at=new int[lines[row].Length];var continuation=false;
                // Rows that fit on a fresh page remain whole, even if the current page is short.
                if(heights[row]<=room+1e-9)
                {
                    if(y+heights[row]>bottom+1e-9){NewPage();Header();}
                    Paint(row,at,lines[row].Select(c=>c.Count).ToArray(),heights[row],false,false);continue;
                }
                var emittedRowH=0d;
                while(true)
                {
                    Charge(1);var minimum=Minimum(row,at);
                    if(y+minimum>bottom+1e-9){NewPage();Header();}
                    var available=bottom-y-2*table.Padding;var end=new int[at.Length];var used=0d;var more=false;var progress=false;
                    for(var c=0;c<at.Length;c++)
                    {
                        var lo=at[c];var hi=lines[row][c].Count;
                        while(lo<hi){Charge(1);var mid=lo+(hi-lo+1)/2;if(prefix[row][c][mid]-prefix[row][c][at[c]]<=available+1e-9)lo=mid;else hi=mid-1;}
                        end[c]=lo;used=Math.Max(used,prefix[row][c][lo]-prefix[row][c][at[c]]);more|=lo<lines[row][c].Count;progress|=lo>at[c];
                    }
                    if(!progress)throw new NotSupportedException("Table fragment cannot consume a complete line/image; content is not discarded.");
                    var fragH=used+2*table.Padding;
                    if(!more&&emittedRowH+fragH<rowMins[row])
                    {
                        var desiredH=Math.Max(fragH,rowMins[row]-emittedRowH);
                        if(y+desiredH>bottom+1e-9)
                        {
                            // Wait to pad the final fragment on the fresh page so MinimumHeight never overflows past bottom.
                            NewPage();Header();
                            if(y+desiredH>bottom+1e-9)
                                throw new NotSupportedException("Split table row MinimumHeight remainder cannot fit on a fresh page.");
                        }
                        fragH=desiredH;
                    }
                    Paint(row,at,end,fragH,continuation,more);emittedRowH+=fragH;if(!more)break;
                    at=end;continuation=true;NewPage();Header();
                }
            }
        }
    }
}
