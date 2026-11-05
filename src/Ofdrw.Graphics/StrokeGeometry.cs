using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Graphics;

/// <summary>Original bounded polygon expansion of a positive-width pen in source coordinates.
/// Primitive contours have one winding, so overlaps union before any alpha compositing.
/// Curves/circular pieces are flattened against the complete device transform.</summary>
internal static class StrokeGeometry
{
    private sealed record Line(List<Point> Points,bool Closed,bool ExplicitZeroLines=false);
    internal static List<List<Point>> Create(IEnumerable<OutlineCommand> commands,Func<Point,Point> coordinates,
        Func<Point,Point> device,double deviceScale,ResolvedGraphicStyle style,Action<long> charge,Action countPoint,bool allowZeroLineMarkers=true,bool rejectCollapsedContours=false,bool quadrantCircles=false)
    {
        if(style.LineWidth==0)throw new NotSupportedException("Native zero-width hairline strokes are unsupported.");
        if(style.LineWidth<0||style.LineWidth>1e9)throw new InvalidDataException("Native stroke width limit exceeded.");
        var cap=style.Cap.ToLowerInvariant();var join=style.Join.ToLowerInvariant();
        if(cap is not("butt" or "round" or "square")||join is not("miter" or "round" or "bevel"))throw new InvalidDataException("Unknown native stroke cap/join.");
        if(join=="miter"&&style.MiterLimit<1)throw new NotSupportedException("Native miter joins require MiterLimit >= 1.");
        if(style.DashPattern.Count>256)throw new InvalidDataException("Native dash count limit exceeded.");
        if(style.DashPattern.Any(v=>!double.IsFinite(v))||!double.IsFinite(style.DashOffset))throw new InvalidDataException("Invalid native dash pattern/phase.");
        var roundDots=cap=="round"&&style.DashPattern.Count==2&&style.DashPattern[0]==0&&style.DashPattern[1]>0;
        if(!roundDots&&style.DashPattern.Any(v=>v<=0))throw new NotSupportedException("Native zero-entry dash support requires Round cap and exactly[0,positive gap].");
        charge(style.DashPattern.Count+1);
        var pattern=style.DashPattern.ToArray();if(pattern.Length%2!=0)pattern=pattern.Concat(pattern).ToArray();
        var period=pattern.Sum();var initialPhase=0d;
        if(pattern.Length>0)
        {
            if(!double.IsFinite(period)||period<=0)throw new InvalidDataException("Native dash period is invalid.");
            initialPhase=style.DashOffset%period;if(initialPhase<0)initialPhase+=period;if(initialPhase==period)initialPhase=0;
        }
        var dottedStart=roundDots&&initialPhase!=0?period-initialPhase:0;
        if(roundDots&&(initialPhase!=0&&(dottedStart<=0||dottedStart>=period)||initialPhase==0&&style.DashOffset!=0&&Math.Abs(style.DashOffset)<period))
            throw new InvalidDataException("Round dotted phase cannot be represented distinctly.");
        var radius=style.LineWidth/2;var result=new List<List<Point>>();
        void Validate(Point p){if(Math.Abs(p.X)>1e9||Math.Abs(p.Y)>1e9)throw new InvalidDataException("Stroke source coordinate limit exceeded.");}
        void Add(List<Point> contour)
        {
            foreach(var p in contour){Validate(p);_=device(p);countPoint();}
            var origin=contour[0];var extent=contour.Max(p=>Math.Max(Math.Abs(p.X-origin.X),Math.Abs(p.Y-origin.Y)));var area=0d;
            if(extent>0)for(var i=0;i<contour.Count;i++){charge(1);var a=Minus(contour[i],origin);var b=Minus(contour[(i+1)%contour.Count],origin);area+=(a.X/extent)*(b.Y/extent)-(b.X/extent)*(a.Y/extent);}
            if(area==0&&rejectCollapsedContours)throw new NotSupportedException("SVG stroke clip primitive is collapsed or numerically unstable.");
            if(area<0)contour.Reverse();if(area!=0)result.Add(contour);
        }
        var circleCount=0;
        void Circle(Point p)
        {
            if(circleCount==0)
            {
                var pixelRadius=radius*deviceScale;
                // Frobenius norm bounds the largest singular value, including shear.
                var angle=pixelRadius<=.15?Math.PI/4:2*Math.Acos(Math.Clamp(1-.15/pixelRadius,-1,1));
                if(angle<=0||!double.IsFinite(angle))throw new InvalidDataException("Stroke circular geometry is numerically unstable.");
                circleCount=Math.Max(8,(int)Math.Min(16385,Math.Ceiling(2*Math.PI/angle)));
                // Complete quadrants keep this bounded circular approximation invariant
                // under exact quarter turns. An arbitrary count (e.g.14) rotates the
                // polygon sampling phase and changes cap/join coverage for equivalent CTMs.
                if(quadrantCircles)circleCount=(circleCount+3)/4*4;
                if(circleCount>16384)throw new InvalidDataException("Stroke circular segment limit exceeded.");
            }
            var contour=new List<Point>(circleCount);
            for(var i=0;i<circleCount;i++){charge(1);var t=2*Math.PI*i/circleCount;contour.Add(new(p.X+radius*Math.Cos(t),p.Y+radius*Math.Sin(t)));}Add(contour);
        }
        var dottedCandidates=0;
        foreach(var source in Flatten())
        {
            if(source.Points.Count<2)
            {
                // Only explicit, open L segments whose original command-space
                // points all coincide. Do not turn bare moves, collapsed curves
                // or dashed fragments into invented point markers.
                if(allowZeroLineMarkers&&source.Points.Count==1&&source.ExplicitZeroLines&&!source.Closed&&cap=="round"&&pattern.Length==0)
                {
                    var p=source.Points[0];
                    if(radius==0||p.X+radius==p.X||p.X-radius==p.X||p.Y+radius==p.Y||p.Y-radius==p.Y)throw new InvalidDataException("Zero-line marker radius cannot be represented distinctly.");
                    Circle(p);continue;
                }
                throw new NotSupportedException("Native zero-length strokes require explicit open solid Round line segments.");
            }
            if(roundDots){Dots(source);continue;}
            foreach(var line in Dash(source))
            {
                var points=line.Points;var count=points.Count;
                if(count<2)throw new NotSupportedException("Native zero-length stroke subpaths are unsupported.");
                var units=new List<Point>(count-1);var normals=new List<Point>(count-1);
                for(var i=0;i<count-1;i++)
                {
                    charge(1);var a=points[i];var b=points[i+1];var dx=b.X-a.X;var dy=b.Y-a.Y;var length=Math.Sqrt(dx*dx+dy*dy);
                    if(length==0)throw new InvalidDataException("Stroke segment did not advance.");var u=new Point(dx/length,dy/length);var n=new Point(-u.Y*radius,u.X*radius);units.Add(u);normals.Add(n);
                    Add([Plus(a,n),Plus(b,n),Minus(b,n),Minus(a,n)]);
                }
                var vertexCount=line.Closed?count-1:count;
                for(var i=line.Closed?0:1;i<(line.Closed?vertexCount:count-1);i++)
                {
                    charge(1);var prev=(i-1+units.Count)%units.Count;var next=i%units.Count;var u=units[prev];var v=units[next];var turn=Cross(u,v);var p=points[i];
                    if(join=="round"){Circle(p);continue;}
                    if(Math.Abs(turn)<1e-12)continue;
                    var side=turn>0?-1:1;var a=Plus(p,Times(normals[prev],side));var b=Plus(p,Times(normals[next],side));
                    if(join=="miter")
                    {
                        var distance=Cross(Minus(b,a),v)/turn;var tip=Plus(a,Times(u,distance));
                        var length=Math.Sqrt(Math.Pow(tip.X-p.X,2)+Math.Pow(tip.Y-p.Y,2));
                        if(length/radius<=style.MiterLimit){Add([p,a,tip,b]);continue;}
                    }
                    Add([p,a,b]);
                }
                if(!line.Closed)
                {
                    if(cap=="round"){Circle(points[0]);Circle(points[^1]);}
                    else if(cap=="square")
                    {
                        var a=points[0];var b=Minus(a,Times(units[0],radius));var n=normals[0];Add([Plus(a,n),Plus(b,n),Minus(b,n),Minus(a,n)]);
                        a=points[^1];b=Plus(a,Times(units[^1],radius));n=normals[^1];Add([Plus(a,n),Plus(b,n),Minus(b,n),Minus(a,n)]);
                    }
                }
            }
        }
        return result;

        void Dots(Line source)
        {
            var remaining=dottedStart;
            for(var i=0;i<source.Points.Count-1;i++)
            {
                charge(1);var a=source.Points[i];var b=source.Points[i+1];var dx=b.X-a.X;var dy=b.Y-a.Y;var length=Math.Sqrt(dx*dx+dy*dy);var at=0d;Point? previousCenter=null;
                if(!double.IsFinite(length)||length<=0)throw new InvalidDataException("Round dotted segment did not advance.");
                // Half-open arc intervals emit a vertex at the next segment's start,
                // but not the terminal path endpoint. Closed paths do not double
                // their initial dot. Self-intersections remain real occurrences.
                while(remaining<length-at)
                {
                    charge(1);if(++dottedCandidates>16384)throw new InvalidDataException("Round dotted stroke candidate limit16384 exceeded.");
                    var next=at+remaining;
                    if(next>=length||remaining>0&&next<=at)throw new InvalidDataException("Round dotted subdivision did not advance distinctly.");
                    var center=next==0?a:new Point(a.X+dx*(next/length),a.Y+dy*(next/length));
                    if(previousCenter==center)throw new InvalidDataException("Round dotted centers did not advance distinctly within a segment.");
                    Circle(center);previousCenter=center;at=next;remaining=period;
                }
                var tail=length-at;var reduced=remaining-tail;
                if(tail>0&&reduced>=remaining)throw new InvalidDataException("Round dotted cross-segment distance did not decrease distinctly.");
                remaining=reduced;
            }
        }
        List<Line> Flatten()
        {
            var lines=new List<Line>();List<Point>? points=null;Point position=default,start=default,rawStart=default;var closed=false;var hasLine=false;var onlyZeroLines=true;
            void Save(){if(points!=null){lines.Add(new(points,closed,hasLine&&onlyZeroLines));points=null;}}
            void Append(Point p){Validate(p);_=device(p);countPoint();if(points!.Count==0||points[^1]!=p)points.Add(p);}
            void Quad(Point a,Point b,Point c,int depth)
            {
                charge(1);if(depth>16)throw new InvalidDataException("Stroke curve depth exceeded.");if(Distance(device(b),device(a),device(c))<=.15){Append(c);return;}
                var ab=Mid(a,b);var bc=Mid(b,c);var m=Mid(ab,bc);Quad(a,ab,m,depth+1);Quad(m,bc,c,depth+1);
            }
            void Cubic(Point a,Point b,Point c,Point d,int depth)
            {
                charge(1);if(depth>16)throw new InvalidDataException("Stroke curve depth exceeded.");if(Math.Max(Distance(device(b),device(a),device(d)),Distance(device(c),device(a),device(d)))<=.15){Append(d);return;}
                var ab=Mid(a,b);var bc=Mid(b,c);var cd=Mid(c,d);var x=Mid(ab,bc);var y=Mid(bc,cd);var m=Mid(x,y);Cubic(a,ab,x,m,depth+1);Cubic(m,y,cd,d,depth+1);
            }
            foreach(var command in commands)
            {
                charge(1);var values=command.Values;Point P(int i)=>coordinates(new(values[i],values[i+1]));
                if(command.Operator=='M'){Save();points=[];closed=false;hasLine=false;onlyZeroLines=true;rawStart=new(values[0],values[1]);position=start=P(0);Append(position);continue;}
                if(points==null)throw new InvalidDataException("Stroke lacks a moveto.");
                if(closed)throw new NotSupportedException("Native drawing after close requires a new moveto.");
                switch(command.Operator)
                {
                    case 'L':hasLine=true;if(new Point(values[0],values[1])!=rawStart)onlyZeroLines=false;position=P(0);Append(position);break;
                    case 'Q':onlyZeroLines=false;var q=P(2);Quad(position,P(0),q,0);position=q;break;
                    case 'B':onlyZeroLines=false;var b=P(4);Cubic(position,P(0),P(2),b,0);position=b;break;
                    case 'C':Append(start);position=start;closed=true;break;
                    default:throw new NotSupportedException("Unknown native stroke command.");
                }
            }
            Save();return lines;
        }
        List<Line> Dash(Line source)
        {
            if(pattern.Length==0)return[source];
            var phase=initialPhase;var index=0;
            while(phase>=pattern[index]){charge(1);phase-=pattern[index];index=(index+1)%pattern.Length;}
            var remaining=pattern[index]-phase;var pieces=new List<Line>();List<Point>? current=null;
            void Save(){if(current!=null){pieces.Add(new(current,false));current=null;}}
            for(var i=0;i<source.Points.Count-1;i++)
            {
                var a=source.Points[i];var b=source.Points[i+1];var dx=b.X-a.X;var dy=b.Y-a.Y;var length=Math.Sqrt(dx*dx+dy*dy);var at=0d;
                while(at<length)
                {
                    charge(1);var take=Math.Min(remaining,length-at);var end=at+take;
                    if(end<=at)throw new InvalidDataException("Native dash subdivision did not advance.");
                    var startPoint=at==0?a:new Point(a.X+dx*(at/length),a.Y+dy*(at/length));var endPoint=end==length?b:new Point(a.X+dx*(end/length),a.Y+dy*(end/length));
                    if(index%2==0)
                    {
                        if(current==null){current=[];countPoint();current.Add(startPoint);}countPoint();if(current[^1]!=endPoint)current.Add(endPoint);
                    }
                    at=end;remaining-=take;
                    if(remaining<=0){if(index%2==0)Save();index=(index+1)%pattern.Length;remaining=pattern[index];}
                }
            }
            Save();
            if(source.Closed&&pieces.Count>0&&pieces[0].Points[0]==source.Points[0]&&pieces[^1].Points[^1]==source.Points[0])
            {
                if(pieces.Count==1)pieces[0]=pieces[0]with{Closed=true};
                else{var merged=pieces[^1].Points.Concat(pieces[0].Points.Skip(1)).ToList();pieces[0]=new(merged,false);pieces.RemoveAt(pieces.Count-1);}
            }
            return pieces;
        }
    }
    private static Point Plus(Point a,Point b)=>new(a.X+b.X,a.Y+b.Y);
    private static Point Minus(Point a,Point b)=>new(a.X-b.X,a.Y-b.Y);
    private static Point Times(Point a,double b)=>new(a.X*b,a.Y*b);
    private static Point Mid(Point a,Point b)=>new((a.X+b.X)/2,(a.Y+b.Y)/2);
    private static double Cross(Point a,Point b)=>a.X*b.Y-a.Y*b.X;
    private static double Distance(Point p,Point a,Point b)
    {
        var dx=b.X-a.X;var dy=b.Y-a.Y;var n=dx*dx+dy*dy;if(n==0)return Math.Sqrt((p.X-a.X)*(p.X-a.X)+(p.Y-a.Y)*(p.Y-a.Y));
        var t=Math.Clamp(((p.X-a.X)*dx+(p.Y-a.Y)*dy)/n,0,1);return Math.Sqrt(Math.Pow(p.X-a.X-t*dx,2)+Math.Pow(p.Y-a.Y-t*dy,2));
    }
}
