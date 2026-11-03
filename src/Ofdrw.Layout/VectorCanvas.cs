using Ofdrw.Core;
using Ofdrw.Writer;

namespace Ofdrw.Layout;

public sealed record VectorCanvasLimits(int MaxOperations=65536,int MaxPathCommands=4096,int MaxPaints=1024,int MaxSavedStates=32,int MaxStoredPaintCommands=65536,long MaxWork=1024*1024);
public sealed record VectorCanvasUsage(int Operations,long Work,int SavedStates,int CurrentCommands,int PaintedPaths,int StoredPaintCommands);
public sealed record CanvasPathPaint(PathData Path,Box Boundary,bool Stroke,bool Fill,RgbColor StrokeColor,RgbColor FillColor,GraphicStyle Style,bool EvenOdd);

/// <summary>Bounded pinned-Java-style imperative vector context in local millimetres.
/// Save includes the current path. Paint applies the current CTM to the whole path;
/// Fill/Stroke retain it. This is not HTML Canvas path semantics or the full Java API.
/// Every paint has the fixed viewport Boundary; content/stroke outside it is clipped.
/// No fonts, images, custom clips, gradients, patterns, hairlines or automatic resources.</summary>
public sealed class VectorCanvas
{
    private sealed class State
    {
        internal List<PathCommand>? Path;
        internal bool Closed;
        internal AffineMatrix Transform=AffineMatrix.Identity;
        internal RgbColor Fill=new(0,0,0),Stroke=new(0,0,0);
        internal double Width=.353;
        internal byte Alpha=255;
        internal State Copy()=>new(){Path=Path==null?null:new(Path),Closed=Closed,Transform=Transform,Fill=Fill,Stroke=Stroke,Width=Width,Alpha=Alpha};
    }
    private readonly Box viewport;
    private readonly VectorCanvasLimits limits;
    private State state=new();
    private readonly Stack<State> saved=[];
    private readonly List<CanvasPathPaint> paints=[];
    private int operations,storedCommands;
    private long work;
    public VectorCanvasUsage Usage=>new(operations,work,saved.Count,state.Path?.Count??0,paints.Count,storedCommands);
    public VectorCanvas(Box viewport,VectorCanvasLimits? limits=null)
    {
        viewport.Validate();this.viewport=viewport;this.limits=limits??new();var l=this.limits;
        if(Math.Abs(viewport.X)>1e6||Math.Abs(viewport.Y)>1e6||viewport.Width>5000||viewport.Height>5000)throw new ArgumentOutOfRangeException(nameof(viewport));
        if(l.MaxOperations is<1 or>65536||l.MaxPathCommands is<1 or>4096||l.MaxPaints is<1 or>1024||l.MaxSavedStates is<1 or>32||l.MaxStoredPaintCommands is<1 or>65536||l.MaxWork is<1 or>1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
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
    public VectorCanvas SetFillColor(RgbColor value){Begin();ArgumentNullException.ThrowIfNull(value);state.Fill=value;return this;}
    public VectorCanvas SetStrokeColor(RgbColor value){Begin();ArgumentNullException.ThrowIfNull(value);state.Stroke=value;return this;}
    public VectorCanvas SetLineWidth(double value)
    {Begin();if(!double.IsFinite(value)||value<=0||value>1000)throw new ArgumentOutOfRangeException(nameof(value),"Canvas strokes require positive finite width up to1000mm; no hairlines.");state.Width=value;return this;}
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
    public VectorCanvas Rotate(int degrees)
    {
        Begin();var m=degrees switch{0=>AffineMatrix.Identity,90=>new(0,1,-1,0,0,0),180=>new(-1,0,0,-1,0,0),270=>new(0,-1,1,0,0,0),_=>throw new NotSupportedException("Canvas Rotate accepts only0/90/180/270 degrees.")};Compose(m);return this;
    }
    public VectorCanvas Save()
    {Begin();if(saved.Count>=limits.MaxSavedStates)throw new InvalidDataException("Canvas saved-state stack bound exceeded.");Charge(state.Path?.Count??0);saved.Push(state.Copy());return this;}
    public VectorCanvas Restore(){Begin();if(saved.Count!=0)state=saved.Pop();return this;}
    private void Paint(IReadOnlyList<PathCommand>? path,bool stroke,bool evenOdd=false)
    {
        if(path==null||path.Count==0)return;
        if(path.Count>limits.MaxPathCommands||paints.Count>=limits.MaxPaints||path.Count>limits.MaxStoredPaintCommands-storedCommands)throw new InvalidDataException("Canvas paint/path storage bound exceeded.");
        Charge(2L*path.Count);
        foreach(var c in path)
            for(var i=0;i+1<c.Operands.Count;i+=2)
            {Charge(1);var point=state.Transform.Transform(new(c.Operands[i],c.Operands[i+1]));Coordinate(point.X);Coordinate(point.Y);}
        var data=new PathData(path);var style=new GraphicStyle(Transform:state.Transform,LineWidth:stroke?state.Width:0,Alpha:state.Alpha)
            {Cap="Butt",Join="Miter",DashPattern=Array.Empty<double>(),DashOffset=0,MiterLimit=3.528};
        paints.Add(new(data,viewport,stroke,!stroke,state.Stroke,state.Fill,style,evenOdd));storedCommands+=path.Count;
    }
    public VectorCanvas Fill(bool evenOdd=false){Begin();Paint(state.Path,false,evenOdd);return this;}
    public VectorCanvas Stroke(){Begin();Paint(state.Path,true);return this;}
    public VectorCanvas FillRect(double x,double y,double width,double height){Begin();Paint(Rectangle(x,y,width,height),false);return this;}
    public VectorCanvas StrokeRect(double x,double y,double width,double height){Begin();Paint(Rectangle(x,y,width,height),true);return this;}
    private IReadOnlyList<CanvasPathPaint> Snapshot(){Charge(paints.Count);return Array.AsReadOnly(paints.ToArray());}
    public IReadOnlyList<CanvasPathPaint> Build(){Begin();return Snapshot();}
    private void ReserveWriterAppend(IReadOnlyList<CanvasPathPaint> items)
    {
        // Fixed generated ASCII XML only: reserve labels/IDs/colours plus every
        // actual numeric spelling before AddPath creates a whole path string.
        // The factor covers writer leaf/block snapshots and copies; it is a
        // conservative admission bound, not a measurement of all future writer IO.
        foreach(var p in items)
        {
            long characters=1024;Charge(1+p.Path.Commands.Count);
            void Number(double value){Charge(1);var length=OfdXml.Number(value).Length;Charge(length);characters+=length+1;}
            var matrix=p.Style.Transform!.Value;
            foreach(var n in new[]{p.Boundary.X,p.Boundary.Y,p.Boundary.Width,p.Boundary.Height,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F,p.Style.LineWidth!.Value})Number(n);
            foreach(var command in p.Path.Commands)
            {characters+=command.Operator.Length+1;foreach(var n in command.Operands)Number(n);}
            Charge(8*characters);
        }
    }
    /// <summary>Append one detached ordered block after every canvas paint was validated.
    /// Existing writer allocator may consume ID gaps on failure; no partial block is attached.</summary>
    public VectorCanvas DrawTo(FixedPageBuilder page)
    {
        Begin();ArgumentNullException.ThrowIfNull(page);var items=Snapshot();
        ReserveWriterAppend(items);
        if(items.Count>0)page.AddBlock(block=>{foreach(var p in items)block.AddPath(p.Path,p.Boundary,p.Stroke,p.Fill,p.StrokeColor,p.FillColor,p.Style,p.EvenOdd);});return this;
    }
}
