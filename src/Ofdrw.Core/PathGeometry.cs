namespace Ofdrw.Core;

/// <summary>Original endpoint-arc conversion from W3C SVG geometry. Preserves lines/cubics; converts quadratics/arcs to cubics.</summary>
public static class PathGeometry
{
    public static PathData ToCubics(PathData path)
    {
        var result=new List<PathCommand>();Point current=default,start=default;
        void Add(PathCommand command)
        {
            if(result.Count>=65536)throw new InvalidDataException("Converted path command limit exceeded.");
            if(command.Operands.Any(v=>Math.Abs(v)>1e9))throw new InvalidDataException("Path geometry coordinate limit exceeded.");result.Add(command);
        }
        foreach(var command in path.Commands)
        {
            var v=command.Operands;
            switch(command.Operator)
            {
                case "S":case "M":current=start=new(v[0],v[1]);Add(new("M",current.X,current.Y));break;
                case "L":current=new(v[0],v[1]);Add(command);break;
                case "B":current=new(v[4],v[5]);Add(command);break;
                case "Q":
                    var end=new Point(v[2],v[3]);Add(new("B",current.X+(v[0]-current.X)*2/3,current.Y+(v[1]-current.Y)*2/3,end.X+(v[0]-end.X)*2/3,end.Y+(v[1]-end.Y)*2/3,end.X,end.Y));current=end;break;
                case "A":
                    var target=new Point(v[5],v[6]);
                    foreach(var arc in Arc(current,target,v[0],v[1],v[2],v[3]==1,v[4]==1))Add(arc);
                    current=target;break;
                case "C":Add(command);current=start;break;
                default:throw new NotSupportedException("Unknown path operator.");
            }
        }
        return new(result);
    }
    private static IEnumerable<PathCommand> Arc(Point from,Point to,double rx,double ry,double degrees,bool large,bool sweep)
    {
        if(from==to)yield break;
        if(rx==0||ry==0){yield return new("L",to.X,to.Y);yield break;}
        if(new[]{from.X,from.Y,to.X,to.Y,rx,ry}.Any(v=>Math.Abs(v)>1e9))throw new InvalidDataException("Arc coordinate/radius limit exceeded.");
        var angle=(degrees%360)*Math.PI/180;var cos=Math.Cos(angle);var sin=Math.Sin(angle);var dx=(from.X-to.X)/2;var dy=(from.Y-to.Y)/2;
        var xp=cos*dx+sin*dy;var yp=-sin*dx+cos*dy;
        var scale=xp*xp/(rx*rx)+yp*yp/(ry*ry);
        if(!double.IsFinite(scale))throw new InvalidDataException("Arc radii are numerically unstable.");
        if(scale>1){var s=Math.Sqrt(scale);rx*=s;ry*=s;}
        var denominator=rx*rx*yp*yp+ry*ry*xp*xp;
        if(denominator==0||!double.IsFinite(denominator))throw new InvalidDataException("Arc center is numerically unstable.");
        var factor=Math.Sqrt(Math.Max(0,(rx*rx*ry*ry-rx*rx*yp*yp-ry*ry*xp*xp)/denominator))*(large==sweep?-1:1);
        var cxp=factor*rx*yp/ry;var cyp=-factor*ry*xp/rx;var cx=cos*cxp-sin*cyp+(from.X+to.X)/2;var cy=sin*cxp+cos*cyp+(from.Y+to.Y)/2;
        var ux=(xp-cxp)/rx;var uy=(yp-cyp)/ry;var vx=(-xp-cxp)/rx;var vy=(-yp-cyp)/ry;
        var start=Math.Atan2(uy,ux);var delta=Math.Atan2(ux*vy-uy*vx,ux*vx+uy*vy);
        if(sweep&&delta<0)delta+=2*Math.PI;if(!sweep&&delta>0)delta-=2*Math.PI;
        // Each cubic spans at most45 degrees: relative radial error under ~5e-6 for a circle.
        var count=Math.Max(1,(int)Math.Ceiling(Math.Abs(delta)/(Math.PI/4)));var step=delta/count;
        Point Position(double t)=>new(cx+rx*Math.Cos(t)*cos-ry*Math.Sin(t)*sin,cy+rx*Math.Cos(t)*sin+ry*Math.Sin(t)*cos);
        Point Derivative(double t)=>new(-rx*Math.Sin(t)*cos-ry*Math.Cos(t)*sin,-rx*Math.Sin(t)*sin+ry*Math.Cos(t)*cos);
        for(var i=0;i<count;i++)
        {
            var a=start+i*step;var b=a+step;var k=4d/3*Math.Tan(step/4);var p=Position(a);var q=Position(b);var dp=Derivative(a);var dq=Derivative(b);var finish=i+1==count?to:q;
            yield return new("B",p.X+k*dp.X,p.Y+k*dp.Y,q.X-k*dq.X,q.Y-k*dq.Y,finish.X,finish.Y);
        }
    }
}
