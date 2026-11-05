using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Converter;

public static partial class SvgPageExporter
{
    private sealed partial class Export
    {
        private long patternCells;
        private sealed record PatternPlan(ResolvedTilingPattern Paint,PatternFrame Frame,int Left,int Top,int Right,int Bottom,long Cells);
        private PatternPlan PlanPattern(ResolvedTilingPattern paint,AffineMatrix matrix,Box boundary)
        {
            var p=paint.Definition;var frame=new PatternFrame(p.Transform,matrix,Charge);
            // Exact inverse/cell floor bounds use the emitted operands. Extra
            // cells cover edge ownership and bounded local coordinate rounding;
            // fixed padding is not used to repair a rounded inverse.
            var(left,top,right,bottom)=frame.Enclose(boundary,p.XStep,p.YStep);
            var cells=checked(((long)right-left+1)*((long)bottom-top+1));
            if(cells>1000000-patternCells)throw new InvalidDataException("SVG aggregate conservative pattern-cell budget exceeds1000000.");
            if(cells*p.Polygon.Commands.Count>500000-commands)throw new InvalidDataException("SVG expanded pattern command budget exceeded before allocation.");
            patternCells+=cells;Charge(cells);return new(paint,frame,left,top,right,bottom,cells);
        }
        private XElement PatternFill(PatternPlan plan,string owner,string rule,double opacity)
        {
            // The owner's CubicPath was charged after PlanPattern. Recheck the
            // combined live counter before reserving or allocating the cell ink.
            var expanded=checked(plan.Cells*plan.Paint.Definition.Polygon.Commands.Count);
            if(expanded>500000-commands)throw new InvalidDataException("SVG expanded pattern command budget exceeded before allocation.");
            commands+=checked((int)expanded);
            var p=plan.Paint.Definition;var vertices=p.Polygon.Commands.Take(p.Polygon.Commands.Count-1).ToArray();var data=new StringBuilder();
            for(var row=plan.Top;row<=plan.Bottom;row++)for(var column=plan.Left;column<=plan.Right;column++)
            {
                var x=column*p.XStep;var y=row*p.YStep;var first=true;
                foreach(var v in vertices)
                {
                    Charge(8);var point=new Point(x+v.Operands[0],y+v.Operands[1]);plan.Frame.CheckWorld(point);
                    data.Append(first?"M ":" L ").Append(N(point.X)).Append(' ').Append(N(point.Y));first=false;
                    if(data.Length>4*1024*1024)throw new InvalidDataException("SVG expanded pattern path exceeds4MiB.");
                }
                data.Append(" Z ");if(data.Length>4*1024*1024)throw new InvalidDataException("SVG expanded pattern path exceeds4MiB.");
            }
            Charge(data.Length);var id=Id();defs.Add(E("clipPath",A("id",id),A("clipPathUnits","userSpaceOnUse"),E("path",A("d",owner),A("clip-rule",rule))));
            // One compound fill applies opacity once. The owner clip lives in
            // object coordinates; lattice CTM belongs only to its child ink.
            return E("g",A("clip-path","url(#"+id+")"),E("path",A("d",data.ToString()),A("transform",Matrix(p.Transform)),A("fill",Color(plan.Paint.Ink)),A("fill-rule",p.EvenOdd?"evenodd":"nonzero"),A("fill-opacity",N(opacity)),A("stroke","none")));
        }
    }
}
