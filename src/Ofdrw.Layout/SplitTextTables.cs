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
        private void DrawSplitTextTable(Table table,int block)
        {
            var sum=table.Weights.Sum();var widths=table.Weights.Select(v=>width*(v/sum)).ToArray();
            var cellWidths=table.Rows.Select((row,r)=>row.Select((cell,c)=>
            {var w=0d;for(var k=0;k<cell.ColumnSpan;k++){Charge(1);w+=widths[table.Starts[r][c]+k];}return w;}).ToArray()).ToArray();
            var lines=table.Rows.Select((row,r)=>row.Select((cell,c)=>cell.Spans is{}spans?WrapRich(new(spans,cell.Style),cellWidths[r][c]-2*table.Padding,false):Wrap(cell.Text,cell.Style,cellWidths[r][c]-2*table.Padding,false)).ToArray()).ToArray();
            var prefix=lines.Select(row=>row.Select(cell=>
            {var sums=new double[cell.Count+1];for(var i=0;i<cell.Count;i++){Charge(1);sums[i+1]=sums[i]+cell[i].Height;}return sums;}).ToArray()).ToArray();
            var heights=prefix.Select(row=>row.Max(c=>c[^1])+2*table.Padding).ToArray();var header=table.RepeatHeader?heights[0]:0;var room=height-header;
            if(!double.IsFinite(header)||header>height+1e-9)throw new NotSupportedException("Repeated table header exceeds a fresh page.");
            var first=table.RepeatHeader?1:0;
            for(var row=first;row<lines.Length;row++)foreach(var cell in lines[row])foreach(var line in cell)
            {Charge(1);if(line.Height+2*table.Padding>room+1e-9)throw new NotSupportedException("A complete cell line plus padding/header cannot fit a fresh page.");}
            double Minimum(int row,int[] at)
            {var h=0d;for(var c=0;c<at.Length;c++){Charge(1);if(at[c]<lines[row][c].Count)h=Math.Max(h,lines[row][c][at[c]].Height);}return h+2*table.Padding;}
            void Paint(int row,int[] at,int[] end,double h,bool continuation,bool more)
            {
                if(tableFragments.Count>=owner.limits.MaxLines)throw new InvalidDataException("Table fragment limit exceeded.");
                var top=y;var isHeader=table.RepeatHeader&&row==0;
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
                    for(var n=at[c];n<end[c];n++){var line=lines[row][c][n];DrawLine(line,cell.Style,x+table.Padding,yy,cellWidths[row][c]-2*table.Padding,block,row,table.Starts[row][c],isHeader);yy+=line.Height;}x+=cellWidths[row][c];
                }
                tableFragments.Add(new(pages,block,row,isHeader,continuation,more,new(owner.page.Left,top,width,h)));y+=h;
            }
            void Header()
            {if(table.RepeatHeader)Paint(0,new int[lines[0].Length],lines[0].Select(c=>c.Count).ToArray(),header,false,false);}
            var required=first<lines.Length?(heights[first]<=room+1e-9?heights[first]:Minimum(first,new int[lines[first].Length])):0;
            Ensure(header+required);Header();
            for(var row=first;row<lines.Length;row++)
            {
                var at=new int[lines[row].Length];var continuation=false;
                // Rows that fit on a fresh page remain whole, even if the current page is short.
                if(heights[row]<=room+1e-9)
                {
                    if(y+heights[row]>bottom+1e-9){NewPage();Header();}
                    Paint(row,at,lines[row].Select(c=>c.Count).ToArray(),heights[row],false,false);continue;
                }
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
                    if(!progress)throw new NotSupportedException("Text table fragment cannot consume a complete line; content is not discarded.");
                    Paint(row,at,end,used+2*table.Padding,continuation,more);if(!more)break;
                    at=end;continuation=true;NewPage();Header();
                }
            }
        }
    }
}
