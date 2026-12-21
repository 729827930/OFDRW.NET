using Ofdrw.Core;
using Ofdrw.Writer;

namespace Ofdrw.Layout;

public sealed record VectorCanvasLimits(int MaxOperations=65536,int MaxPathCommands=4096,int MaxPaints=1024,int MaxSavedStates=32,int MaxStoredPaintCommands=65536,long MaxWork=1024*1024)
{
    public int MaxStoredDashValues {get;init;}=65536;
}
public sealed record VectorCanvasUsage(int Operations,long Work,int SavedStates,int CurrentCommands,int PaintedPaths,int StoredPaintCommands)
{
    public int StoredDashValues {get;init;}
}
public enum CanvasLineCap { Butt,Round,Square }
public enum CanvasLineJoin { Miter,Round,Bevel }
/// <summary>Horizontal LTR advance alignment. Start/End alias Left/Right; not ink bounds or BiDi.</summary>
public enum CanvasTextAlignment { Start,End,Center,Left,Right }
public sealed record CanvasPathPaint(PathData Path,Box Boundary,bool Stroke,bool Fill,RgbColor StrokeColor,RgbColor FillColor,GraphicStyle Style,bool EvenOdd);

/// <summary>Bounded pinned-Java-style imperative vector context in local millimetres.
/// Save includes the current path. Paint applies the current CTM to the whole path;
/// Fill/Stroke retain it. This is not HTML Canvas path semantics or the full Java API.
/// Every paint has the fixed viewport Boundary; content/stroke outside it is clipped.
/// Clip captures a filled NonZero M/L/Q/B/C path in canvas coordinates and replaces the
/// previous clip. PNG images and explicit-font cardinal-direction text have separate bounded APIs;
/// no automatic font fallback, complex shaping, arc clips, gradients, patterns or hairlines.</summary>
public sealed partial class VectorCanvas
{
    private sealed class State
    {
        internal List<PathCommand>? Path;
        internal bool Closed;
        internal AffineMatrix Transform=AffineMatrix.Identity;
        internal RgbColor Fill=new(0,0,0),Stroke=new(0,0,0);
        internal OfdColor? FillPaint;
        internal double Width=.353;
        internal byte Alpha=255;
        internal CanvasLineCap Cap=CanvasLineCap.Butt;
        internal CanvasLineJoin Join=CanvasLineJoin.Miter;
        internal CanvasTextAlignment TextAlignment=CanvasTextAlignment.Start;
        internal int ReadDirection,CharDirection;
        internal double LetterSpacing;
        internal double MiterLimit=3.528,DashOffset;
        internal IReadOnlyList<double> Dash=Array.Empty<double>();
        internal PathData? ClipPath;
        internal ClipSet? Clip;
        // Both clip values are immutable; path under construction needs a copy.
        internal State Copy()=>new(){Path=Path==null?null:new(Path),Closed=Closed,Transform=Transform,Fill=Fill,FillPaint=FillPaint,Stroke=Stroke,Width=Width,Alpha=Alpha,ClipPath=ClipPath,Clip=Clip,
            Cap=Cap,Join=Join,TextAlignment=TextAlignment,ReadDirection=ReadDirection,CharDirection=CharDirection,LetterSpacing=LetterSpacing,MiterLimit=MiterLimit,DashOffset=DashOffset,Dash=Dash.Count==0?Array.Empty<double>():Array.AsReadOnly(Dash.ToArray())};
    }
    private readonly Box viewport;
    private readonly VectorCanvasLimits limits;
    private State state=new();
    private readonly Stack<State> saved=[];
    private readonly List<CanvasPathPaint> paints=[];
    private readonly List<PathData?> paintClips=[];
    private int operations,storedCommands,storedDashValues;
    private long work;
    public VectorCanvasUsage Usage=>new(operations,work,saved.Count,state.Path?.Count??0,paints.Count,storedCommands){StoredDashValues=storedDashValues};
    public VectorCanvas(Box viewport,VectorCanvasLimits? limits=null)
    {
        viewport.Validate();this.viewport=viewport;this.limits=limits??new();var l=this.limits;
        if(Math.Abs(viewport.X)>1e6||Math.Abs(viewport.Y)>1e6||viewport.Width>5000||viewport.Height>5000)throw new ArgumentOutOfRangeException(nameof(viewport));
        if(l.MaxOperations is<1 or>65536||l.MaxPathCommands is<1 or>4096||l.MaxPaints is<1 or>1024||l.MaxSavedStates is<1 or>32||l.MaxStoredPaintCommands is<1 or>65536||l.MaxWork is<1 or>1024*1024||l.MaxStoredDashValues is<1 or>65536)throw new ArgumentOutOfRangeException(nameof(limits));
    }
    private void Begin(){if(operations>=limits.MaxOperations)throw new InvalidDataException("Canvas operation bound exceeded.");operations++;Charge(1);}
    private void Charge(long n){if(n<0||n>limits.MaxWork-work)throw new InvalidDataException("Canvas cumulative snapshot/input work bound exceeded.");work+=n;}
    private static void Coordinate(double n){if(!double.IsFinite(n)||Math.Abs(n)>1e6)throw new ArgumentOutOfRangeException(nameof(n),"Canvas coordinates must be finite within1e6mm.");}
    private void Room(int n){if(n>limits.MaxPathCommands-(state.Path?.Count??0))throw new InvalidDataException("Canvas current path command bound exceeded.");}
    private void Add(string op,params double[] values)
    {
        Room(1);Charge(1+values.Length);foreach(var n in values)Coordinate(n);
        if(op!="M"&&(state.Path==null||state.Path.Count==0||state.Closed))throw new NotSupportedException("MoveTo is required before a line/curve and after ClosePath.");
        var command=new PathCommand(op,values);state.Path??=[];state.Path.Add(command);state.Closed=false;
    }
    public VectorCanvas BeginPath(){Begin();state.Path=[];state.Closed=false;return this;}
    public VectorCanvas MoveTo(double x,double y){Begin();Add("M",x,y);return this;}
    public VectorCanvas LineTo(double x,double y){Begin();Coordinate(x);Coordinate(y);if(state.Path!=null)Add("L",x,y);return this;}
    public VectorCanvas QuadraticTo(double cx,double cy,double x,double y){Begin();Add("Q",cx,cy,x,y);return this;}
    public VectorCanvas CubicTo(double ax,double ay,double bx,double by,double x,double y){Begin();Add("B",ax,ay,bx,by,x,y);return this;}
    public VectorCanvas ClosePath()
    {
        Begin();if(state.Path==null||state.Path.Count==0||state.Closed)return this;
        Room(1);Charge(1);state.Path.Add(new("C"));state.Closed=true;return this;
    }
    private PathCommand[] Rectangle(double x,double y,double width,double height)
    {
        foreach(var n in new[]{x,y,width,height,x+width,y+height})Coordinate(n);
        if(width<=0||height<=0)throw new ArgumentOutOfRangeException(nameof(width),"Canvas rectangles require positive dimensions.");
        Charge(13);return[new("M",x,y),new("L",x+width,y),new("L",x+width,y+height),new("L",x,y+height),new("C")];
    }
    public VectorCanvas Rect(double x,double y,double width,double height)
    {Begin();Room(5);var commands=Rectangle(x,y,width,height);state.Path??=[];state.Path.AddRange(commands);state.Closed=true;return this;}
    public VectorCanvas SetFillColor(RgbColor value){Begin();ArgumentNullException.ThrowIfNull(value);state.Fill=value;state.FillPaint=null;return this;}
    /// <summary>Sets a linear axial gradient fill paint (2..16 opaque RGB stops).</summary>
    public VectorCanvas SetLinearGradientFill(Point start,Point end,IReadOnlyList<(double Position,RgbColor Color)> stops,int extend=0)
    {
        Begin();ArgumentNullException.ThrowIfNull(stops);
        var shading=AxialShading.CreateWithStops(start,end,stops.Select(s=>new GradientStop(s.Position,new OfdColor([s.Color.Red,s.Color.Green,s.Color.Blue]))),extend);
        state.FillPaint=OfdColor.FromAxial(shading,state.Alpha);
        return this;
    }
    /// <summary>Sets a concentric radial gradient fill paint (2..16 opaque RGB stops).</summary>
    public VectorCanvas SetRadialGradientFill(Point center,double startRadius,double endRadius,IReadOnlyList<(double Position,RgbColor Color)> stops,int extend=0)
    {
        Begin();ArgumentNullException.ThrowIfNull(stops);
        var shading=RadialShading.CreateWithStops(center,startRadius,endRadius,stops.Select(s=>new GradientStop(s.Position,new OfdColor([s.Color.Red,s.Color.Green,s.Color.Blue]))),extend);
        state.FillPaint=OfdColor.FromRadial(shading,state.Alpha);
        return this;
    }
    /// <summary>Appends a circular arc approximated with cubic Bézier segments (radians, clockwise in canvas space).</summary>
    public VectorCanvas Arc(double cx,double cy,double radius,double startAngle,double endAngle,bool anticlockwise=false)
    {
        Begin();Coordinate(cx);Coordinate(cy);
        if(!double.IsFinite(radius)||radius<=0||radius>1e6)throw new ArgumentOutOfRangeException(nameof(radius));
        if(!double.IsFinite(startAngle)||!double.IsFinite(endAngle))throw new ArgumentOutOfRangeException(nameof(startAngle));
        var sweep=endAngle-startAngle;
        if(anticlockwise){while(sweep>0)sweep-=2*Math.PI;if(sweep<-2*Math.PI)sweep=-2*Math.PI;}
        else{while(sweep<0)sweep+=2*Math.PI;if(sweep>2*Math.PI)sweep=2*Math.PI;}
        if(Math.Abs(sweep)<1e-12)return this;
        var segs=Math.Max(1,(int)Math.Ceiling(Math.Abs(sweep)/(Math.PI/2.0)));
        var step=sweep/segs;
        var sx=cx+radius*Math.Cos(startAngle);var sy=cy+radius*Math.Sin(startAngle);
        if(state.Path==null||state.Path.Count==0||state.Closed)Add("M",sx,sy);
        else Add("L",sx,sy);
        var k=4.0/3.0*Math.Tan(step/4.0);
        for(var i=0;i<segs;i++)
        {
            var a0=startAngle+i*step;var a1=a0+step;
            double c0=Math.Cos(a0),s0=Math.Sin(a0),c1=Math.Cos(a1),s1=Math.Sin(a1);
            double p0x=cx+radius*c0,p0y=cy+radius*s0,p3x=cx+radius*c1,p3y=cy+radius*s1;
            Add("B",p0x-k*radius*s0,p0y+k*radius*c0,p3x+k*radius*s1,p3y-k*radius*c1,p3x,p3y);
        }
        return this;
    }
    public VectorCanvas SetStrokeColor(RgbColor value){Begin();ArgumentNullException.ThrowIfNull(value);state.Stroke=value;return this;}
    public VectorCanvas SetLineWidth(double value)
    {Begin();if(!double.IsFinite(value)||value<=0||value>1000)throw new ArgumentOutOfRangeException(nameof(value),"Canvas strokes require positive finite width up to1000mm; no hairlines.");state.Width=value;return this;}
    public VectorCanvas SetLineCap(CanvasLineCap value)
    {Begin();if(!Enum.IsDefined(value))throw new ArgumentOutOfRangeException(nameof(value));state.Cap=value;return this;}
    public VectorCanvas SetLineJoin(CanvasLineJoin value)
    {Begin();if(!Enum.IsDefined(value))throw new ArgumentOutOfRangeException(nameof(value));state.Join=value;return this;}
    public VectorCanvas SetMiterLimit(double value)
    {Begin();if(!double.IsFinite(value)||value<1||value>1000)throw new ArgumentOutOfRangeException(nameof(value),"Canvas miter limit must be finite1..1000.");state.MiterLimit=value;return this;}
    /// <summary>Source-space millimetres:2..256 finite entries .001..1e6.
    /// Odd counts stay literal on wire; backends repeat them. Empty with offset0
    /// explicitly resets a solid pen, without inheriting a target Layer dash.</summary>
    public VectorCanvas SetLineDash(IReadOnlyList<double> pattern,double offset=0)
    {
        Begin();ArgumentNullException.ThrowIfNull(pattern);
        var count=pattern.Count;if(count<0||count>256)throw new InvalidDataException("Canvas dash array exceeds256 entries.");
        if(!double.IsFinite(offset)||Math.Abs(offset)>1e6||count==1||count==0&&offset!=0)throw new ArgumentOutOfRangeException(nameof(offset),"Canvas dash needs2..256 entries or empty+offset0; finite offset within1e6mm.");
        Charge(count);var copy=new double[count];
        for(var i=0;i<copy.Length;i++)
        {var n=pattern[i];if(!double.IsFinite(n)||n<.001||n>1e6)throw new ArgumentOutOfRangeException(nameof(pattern),"Canvas dash entries must be finite .001..1e6mm; zero-length dotted dashes refuse.");copy[i]=n;}
        state.Dash=Array.AsReadOnly(copy);state.DashOffset=offset;return this;
    }
    /// <summary>Finite0..1; pinned Java's floor(255*alpha) wire quantization. Out-of-range input refuses instead of clamping.</summary>
    public VectorCanvas SetGlobalAlpha(double value)
    {Begin();if(!double.IsFinite(value)||value<0||value>1)throw new ArgumentOutOfRangeException(nameof(value));state.Alpha=(byte)(255*value);return this;}
    private static void CheckMatrix(AffineMatrix m)
    {
        if(new[]{m.A,m.B,m.C,m.D}.Any(n=>Math.Abs(n)>10000)||Math.Abs(m.E)>1e6||Math.Abs(m.F)>1e6||Math.Abs(m.A*m.D-m.B*m.C)<1e-12)throw new NotSupportedException("Canvas transform must be bounded and nonsingular.");
    }
    private void Compose(AffineMatrix m){CheckMatrix(m);var next=m.Then(state.Transform);CheckMatrix(next);state.Transform=next;}
    /// <summary>New local transform acts before current transform, matching pinned ST_Array row multiplication.</summary>
    public VectorCanvas Transform(AffineMatrix value){Begin();Compose(value);return this;}
    public VectorCanvas SetTransform(AffineMatrix value){Begin();CheckMatrix(value);state.Transform=value;return this;}
    public VectorCanvas Translate(double x,double y){Begin();Coordinate(x);Coordinate(y);Compose(new(1,0,0,1,x,y));return this;}
    public VectorCanvas Scale(double x,double y){Begin();Compose(new(x,0,0,y,0,0));return this;}
    /// <summary>Retains the original integer API; delegates to the bounded degree overload.</summary>
    public VectorCanvas Rotate(int degrees)=>Rotate((double)degrees);
    /// <summary>Clockwise degrees in the downward canvas coordinate system, finite -360..360.
    /// Rotation acts before the existing CTM. Cardinal angles retain exact integer matrices;
    /// other angles use managed double trigonometry, without a Java bit-parity guarantee.</summary>
    public VectorCanvas Rotate(double degrees)
    {
        Begin();if(!double.IsFinite(degrees)||Math.Abs(degrees)>360)throw new ArgumentOutOfRangeException(nameof(degrees),"Canvas rotation requires finite -360..360 degrees.");
        var angle=degrees%360;
        var m=angle switch{0=>AffineMatrix.Identity,90 or -270=>new(0,1,-1,0,0,0),180 or -180=>new(-1,0,0,-1,0,0),270 or -90=>new(0,-1,1,0,0,0),_=>Rotation()};
        Compose(m);return this;
        AffineMatrix Rotation()
        {
            var radians=angle*Math.PI/180;
            if(radians==0)throw new NotSupportedException("Canvas angle is too small to retain a nonzero radian value.");
            var cos=Math.Cos(radians);var sin=Math.Sin(radians);return new(cos,sin,-sin,cos,0,0);
        }
    }
    public VectorCanvas Save()
    {Begin();if(saved.Count>=limits.MaxSavedStates)throw new InvalidDataException("Canvas saved-state stack bound exceeded.");Charge((state.Path?.Count??0)+(state.ClipPath?.Commands.Count??0)+state.Dash.Count);saved.Push(state.Copy());return this;}
    public VectorCanvas Restore(){Begin();if(saved.Count!=0)state=saved.Pop();return this;}
    /// <summary>Capture the current M/L/Q/B/C filled path under the current transform.
    /// NonZero fill; each contour needs three noncollinear endpoint/control witnesses (implicit closure).
    /// Replaces, rather than intersects, the previous clip, as in pinned DrawContext.
    /// Every curve control point is transformed with existing binary64 arithmetic; no flattening is stored.
    /// A null path does nothing; empty/collinear/underspecified paths refuse atomically.
    /// Lightweight ClipSet.Compile remains a polygon-only evaluator.</summary>
    public VectorCanvas Clip()
    {
        Begin();if(state.Path==null)return this;
        Charge(2L*state.Path.Count+1);var commands=new List<PathCommand>();var vertices=0;
        Point? first=null,second=null;var noncollinear=false;
        void EndContour()
        {
            if(vertices<3||!noncollinear)throw new NotSupportedException("Canvas clip contours need three distinct noncollinear endpoint/control witnesses.");
            vertices=0;first=null;second=null;noncollinear=false;
        }
        foreach(var command in state.Path)
        {
            Charge(1+command.Operands.Count);
            if(command.Operator=="M") {if(vertices!=0)EndContour();}
            else if(command.Operator=="C") {EndContour();commands.Add(new("C"));continue;}
            else if(command.Operator is not("L" or "Q" or "B"))throw new NotSupportedException("Canvas clip supports M/L/Q/B/C paths only.");
            var values=new double[command.Operands.Count];
            for(var i=0;i<values.Length;i+=2)
            {
                var p=state.Transform.Transform(new(command.Operands[i],command.Operands[i+1]));Coordinate(p.X);Coordinate(p.Y);
                if(first is not{}a)first=p;
                else if(second is not{}b){if(p!=a)second=p;}
                else if((b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X)!=0)noncollinear=true;
                values[i]=p.X;values[i+1]=p.Y;vertices++;
            }
            commands.Add(new(command.Operator,values));
        }
        if(vertices!=0)EndContour();
        if(commands.Count==0)throw new NotSupportedException("Canvas clip cannot be empty.");
        var path=new PathData(commands);long characters=512;ReservePathSpelling(path,ref characters);Charge(8*characters);
        // OFD1.2 explicitly keeps this captured path independent of later leaf CTM.
        // The leaf's existing fixed viewport Boundary still clips the whole result.
        var clip=ClipSet.Polygon(path,transformWithObject:false);
        state.ClipPath=path;state.Clip=clip;return this;
    }
    private void Paint(IReadOnlyList<PathCommand>? path,bool stroke,bool evenOdd=false)
    {
        if(path==null||path.Count==0)return;
        var count=path.Count+(state.ClipPath?.Commands.Count??0);
        if(path.Count>limits.MaxPathCommands||drawingOrder.Count>=limits.MaxPaints||count>limits.MaxStoredPaintCommands-storedCommands||state.Dash.Count>limits.MaxStoredDashValues-storedDashValues)throw new InvalidDataException("Canvas paint/path/dash storage bound exceeded.");
        Charge(2L*count+state.Dash.Count);
        foreach(var c in path)
            for(var i=0;i+1<c.Operands.Count;i+=2)
            {Charge(1);var point=state.Transform.Transform(new(c.Operands[i],c.Operands[i+1]));Coordinate(point.X);Coordinate(point.Y);}
        var data=new PathData(path);var style=new GraphicStyle(Transform:state.Transform,LineWidth:stroke?state.Width:0,Alpha:state.Alpha,Clips:state.Clip,FillColor:(!stroke?state.FillPaint:null))
            {Cap=state.Cap.ToString(),Join=state.Join.ToString(),DashPattern=state.Dash.Count==0?Array.Empty<double>():Array.AsReadOnly(state.Dash.ToArray()),DashOffset=state.DashOffset,MiterLimit=state.MiterLimit};
        drawingOrder.Add((PaintKind.Path,paints.Count));paints.Add(new(data,viewport,stroke,!stroke,state.Stroke,state.Fill,style,evenOdd));paintClips.Add(state.ClipPath);storedCommands+=count;storedDashValues+=state.Dash.Count;
    }
    public VectorCanvas Fill(bool evenOdd=false){Begin();Paint(state.Path,false,evenOdd);return this;}
    public VectorCanvas Stroke(){Begin();Paint(state.Path,true);return this;}
    public VectorCanvas FillRect(double x,double y,double width,double height){Begin();Paint(Rectangle(x,y,width,height),false);return this;}
    public VectorCanvas StrokeRect(double x,double y,double width,double height){Begin();Paint(Rectangle(x,y,width,height),true);return this;}
    private IReadOnlyList<CanvasPathPaint> Snapshot(){Charge(paints.Count);return Array.AsReadOnly(paints.ToArray());}
    public IReadOnlyList<CanvasPathPaint> Build(){Begin();if(imagePaints.Count!=0||textPaints.Count!=0)throw new NotSupportedException("Path-only Build cannot represent image/text paints; use BuildDrawing or DrawTo.");return Snapshot();}
    private void ReserveNumberSpelling(double value,ref long characters)
    {Charge(1);var length=OfdXml.Number(value).Length;Charge(length);characters+=length+1;}
    private void ReservePathSpelling(PathData path,ref long characters)
    {
        Charge(path.Commands.Count);
        foreach(var command in path.Commands)
        {characters+=command.Operator.Length+1;foreach(var n in command.Operands)ReserveNumberSpelling(n,ref characters);}
    }
    private void ReserveWriterAppend(IReadOnlyList<CanvasPathPaint> items)
    {
        // Fixed generated ASCII XML only: reserve labels/IDs/colours plus every
        // actual numeric spelling before AddPath creates a whole path string.
        // The factor covers writer leaf/block snapshots and copies; it is a
        // conservative admission bound, not a measurement of all future writer IO.
        for(var i=0;i<items.Count;i++)
        {
            var p=items[i];
            long characters=1024;Charge(1+p.Path.Commands.Count);
            var matrix=p.Style.Transform!.Value;
            foreach(var n in new[]{p.Boundary.X,p.Boundary.Y,p.Boundary.Width,p.Boundary.Height,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F,p.Style.LineWidth!.Value})ReserveNumberSpelling(n,ref characters);
            ReserveNumberSpelling(p.Style.MiterLimit!.Value,ref characters);ReserveNumberSpelling(p.Style.DashOffset!.Value,ref characters);
            foreach(var n in p.Style.DashPattern!)ReserveNumberSpelling(n,ref characters);
            ReservePathSpelling(p.Path,ref characters);
            if(paintClips[i]is{}clip){characters+=512;ReservePathSpelling(clip,ref characters);}
            Charge(8*characters);
        }
    }
    /// <summary>Append one detached ordered block after every canvas paint was validated.
    /// Existing writer allocator may consume ID gaps on failure; no partial block is attached.</summary>
    public VectorCanvas DrawTo(FixedPageBuilder page)
    {
        Begin();ArgumentNullException.ThrowIfNull(page);if(imagePaints.Count!=0||textPaints.Count!=0)return DrawMixedTo(content=>page.AddBlock(content));var items=Snapshot();
        ReserveWriterAppend(items);
        if(items.Count>0)page.AddBlock(block=>{foreach(var p in items)block.AddPath(p.Path,p.Boundary,p.Stroke,p.Fill,p.StrokeColor,p.FillColor,p.Style,p.EvenOdd);});return this;
    }
}
