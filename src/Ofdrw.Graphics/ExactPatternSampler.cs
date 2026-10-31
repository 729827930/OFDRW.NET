using System.Numerics;
using System.Xml.Linq;
using System.Xml;
using Ofdrw.Core;
namespace Ofdrw.Graphics;

/// <summary>Canonical declared decimal frames and rational pixel centers; no epsilon or coordinate snapping.
/// Rational/scaled operands cap at4096bits, derived grid/cross operands at8260bits.
/// Caller charges conservative retained bytes and size-dependent per-sample work.</summary>
internal sealed class ExactPatternSampler
{
    private const int MaxBits=4096;
    private readonly Frame cell;
    private readonly Frame? path;
    private readonly Frame[][] groups=[];
    internal long StorageBytes{get;private set;}
    internal long WorkPerSample{get;private set;}
    internal bool HasJointCoverage=>path!=null;
    internal int Left{get;} internal int Top{get;} internal int Right{get;} internal int Bottom{get;}
    private readonly record struct R
    {
        internal BigInteger N{get;} internal BigInteger D{get;}
        internal R(BigInteger n,BigInteger d)
        {
            if(d.IsZero)throw new NotSupportedException("Exact pattern frame is singular.");if(d.Sign<0){n=-n;d=-d;}var g=BigInteger.GreatestCommonDivisor(n,d);N=n/g;D=d/g;
            if(N.GetBitLength()>MaxBits||D.GetBitLength()>MaxBits)throw new NotSupportedException("Exact pattern rational precision budget exceeded.");
        }
        internal static R Of(double x)
        {
            var s=OfdXml.Number(x);var dot=s.IndexOf('.');return dot<0?new(BigInteger.Parse(s,System.Globalization.CultureInfo.InvariantCulture),1):new(BigInteger.Parse(s.Remove(dot,1),System.Globalization.CultureInfo.InvariantCulture),BigInteger.Pow(10,s.Length-dot-1));
        }
        public static implicit operator R(int n)=>new(n,1);
        public static R operator +(R a,R b)=>new(a.N*b.D+b.N*a.D,a.D*b.D);
        public static R operator -(R a,R b)=>new(a.N*b.D-b.N*a.D,a.D*b.D);
        public static R operator *(R a,R b)=>new(a.N*b.N,a.D*b.D);
        public static R operator /(R a,R b)=>new(a.N*b.D,a.D*b.N);
        internal int CeilClamped(int max){var q=BigInteger.DivRem(N,D,out var rem);if(rem.Sign>0)q++;return q<0?0:q>max?max:(int)q;}
    }
    private readonly record struct M(R A,R B,R C,R D,R E,R F)
    {
        internal static M Of(AffineMatrix m)=>new(R.Of(m.A),R.Of(m.B),R.Of(m.C),R.Of(m.D),R.Of(m.E),R.Of(m.F));
        internal static M Move(double x,double y)=>new(1,0,0,1,R.Of(x),R.Of(y));
        internal M Then(M n)=>new(A*n.A+B*n.C,A*n.B+B*n.D,C*n.A+D*n.C,C*n.B+D*n.D,E*n.A+F*n.C+n.E,E*n.B+F*n.D+n.F);
        internal bool Singular=>(A*D-B*C).N.IsZero;
    }
    private sealed class Frame
    {
        private readonly BigInteger ux,uy,uc,vx,vy,vc,periodX,periodY,width,height,localLimit;
        private readonly (BigInteger X,BigInteger Y)[][] contours;
        private readonly bool evenOdd,periodic;
        private readonly Action<long> charge;
        internal long StorageBytes{get;}
        internal long Work{get;}
        internal Frame(IReadOnlyList<Point[]> paths,bool rule,M m,Box page,int fullWidth,int fullHeight,Action<long> charge,TilingPattern? pattern=null,double? density=null)
        {
            this.charge=charge;var det=m.A*m.D-m.B*m.C;var dx=density is{}ppm?new R(1,8)/R.Of(ppm):R.Of(page.Width)/new R((BigInteger)fullWidth*8,1);var dy=density is{}ppmY?new R(1,8)/R.Of(ppmY):R.Of(page.Height)/new R((BigInteger)fullHeight*8,1);var x0=R.Of(page.X)+dx/new R(2,1);var y0=R.Of(page.Y)+dy/new R(2,1);
            var coefficients=new[]{m.D*dx/det,(0-m.C)*dy/det,(m.D*(x0-m.E)-m.C*(y0-m.F))/det,(0-m.B)*dx/det,m.A*dy/det,(m.A*(y0-m.F)-m.B*(x0-m.E))/det};
            var points=paths.Select(p=>p.Select(v=>(X:R.Of(v.X),Y:R.Of(v.Y))).ToArray()).ToArray();var dimensions=pattern==null?new R[]{0,0,0,0}:new[]{R.Of(pattern.Width),R.Of(pattern.Height),R.Of(pattern.XStep),R.Of(pattern.YStep)};
            var values=coefficients.Concat(dimensions).Concat(points.SelectMany(p=>p).SelectMany(p=>new[]{p.X,p.Y})).ToArray();BigInteger denominator=1;
            foreach(var r in values){denominator=denominator/BigInteger.GreatestCommonDivisor(denominator,r.D)*r.D;if(denominator.GetBitLength()>MaxBits)throw new NotSupportedException("Exact pattern common-denominator budget exceeded.");}
            BigInteger Scale(R r){var n=r.N*(denominator/r.D);if(n.GetBitLength()>MaxBits)throw new NotSupportedException("Exact pattern scaled-coordinate budget exceeded.");return n;}
            ux=Scale(coefficients[0]);uy=Scale(coefficients[1]);uc=Scale(coefficients[2]);vx=Scale(coefficients[3]);vy=Scale(coefficients[4]);vc=Scale(coefficients[5]);width=Scale(dimensions[0]);height=Scale(dimensions[1]);periodX=Scale(dimensions[2]);periodY=Scale(dimensions[3]);localLimit=denominator*1000000;contours=points.Select(p=>p.Select(v=>(Scale(v.X),Scale(v.Y))).ToArray()).ToArray();evenOdd=rule;periodic=pattern!=null;
            var retained=new[]{ux,uy,uc,vx,vy,vc,width,height,periodX,periodY}.Concat(contours.SelectMany(p=>p).SelectMany(p=>new[]{p.Item1,p.Item2})).ToArray();StorageBytes=320+contours.Length*32L+points.Sum(p=>p.Length)*32L+retained.Append(localLimit).Sum(n=>32L+((n.GetByteCount()+3L)/4)*4);var bits=retained.Max(n=>n.GetBitLength())+32;var words=(bits+63)/64;Work=checked((8+4L*points.Sum(p=>p.Length))*words*words);
        }
        internal bool Contains(int gx,int gy)
        {
            charge(Work);var x=ux*gx+uy*gy+uc;var y=vx*gx+vy*gy+vc;
            if(periodic){if(BigInteger.Abs(x)>localLimit||BigInteger.Abs(y)>localLimit)throw new NotSupportedException("Pattern local coordinate precision limit exceeded.");x%=periodX;if(x.Sign<0)x+=periodX;y%=periodY;if(y.Sign<0)y+=periodY;if(x>=width||y>=height)return false;}
            var winding=0;foreach(var points in contours)for(var i=0;i<points.Length;i++)
            {var a=points[i];var b=points[(i+1)%points.Length];var cross=(b.X-a.X)*(y-a.Y)-(x-a.X)*(b.Y-a.Y);if(a.Y<=y&&b.Y>y&&cross.Sign>0)winding++;else if(a.Y>y&&b.Y<=y&&cross.Sign<0)winding--;}
            return evenOdd?(winding&1)!=0:winding!=0;
        }
    }
    private static Point[][]? Straight(PathData data)
    {
        if(data.Commands.Count>4096||data.Commands.Any(c=>c.Operator is not("M"or"S"or"L"or"C")))return null;
        var contours=new List<Point[]>();var current=new List<Point>();var closed=false;foreach(var c in data.Commands){if(c.Operator is"M"or"S"){if(current.Count>0)contours.Add(current.ToArray());current.Clear();closed=false;}else if(closed)return null;if(c.Operator=="C")closed=true;else current.Add(new(c.Operands[0],c.Operands[1]));}if(current.Count>0)contours.Add(current.ToArray());return contours.ToArray();
    }
    internal ExactPatternSampler(TilingPattern pattern,GraphicObject graphic,Box page,Box? application,int fullWidth,int fullHeight,Action<long> charge,double? density=null)
    {
        var box=graphic.Boundary!.Value;var owner=M.Of(graphic.Style.Transform??AffineMatrix.Identity);var placement=M.Move(box.X,box.Y);var world=owner.Then(placement);
        var cellWorld=M.Of(pattern.Transform).Then(owner).Then(placement);
        var cellPoints=Straight(pattern.Polygon)!;cell=new(cellPoints,pattern.EvenOdd,cellWorld,page,fullWidth,fullHeight,charge,pattern,density);StorageBytes=cell.StorageBytes;WorkPerSample=cell.Work;charge(StorageBytes);
        var own=Straight(graphic.Path!);var definitions=new List<(Point[][] Points,bool Rule,M Matrix,int Group)>();var vertexCount=own?.Sum(p=>p.Length)??0;var set=graphic.Style.Clips;
        if(own==null||vertexCount>2048)return;
        if(set!=null)
        {
            var root=set.ToXml();var groupIndex=0;
            foreach(var group in root.Elements())
            {
                foreach(var area in group.Elements())
                {
                    var item=area.Elements().Single();if(item.Name!=OfdXml.Namespace+"Path"||area.Attribute("DrawParam")!=null||!XmlConvert.ToBoolean((string?)item.Attribute("Fill")??"false")||XmlConvert.ToBoolean((string?)item.Attribute("Stroke")??"true"))return;
                    var points=Straight(PathData.Parse(item.RequiredText("AbbreviatedData")));if(points==null)return;vertexCount+=points.Sum(p=>p.Length);if(vertexCount>2048||definitions.Count>=128)return;
                    var m=M.Of(item.Attribute("CTM")is{}p?AffineMatrix.Parse(p.Value):AffineMatrix.Identity).Then(M.Of(area.Attribute("CTM")is{}a?AffineMatrix.Parse(a.Value):AffineMatrix.Identity));if(set.TransformWithObject)m=m.Then(owner);m=m.Then(placement);if(m.Singular)return;definitions.Add((points,((string?)item.Attribute("Rule")??"NonZero")=="Even-Odd",m,groupIndex));
                }
                groupIndex++;
            }
        }
        Frame Make(Point[][] points,bool rule,M m){var f=new Frame(points,rule,m,page,fullWidth,fullHeight,charge,density:density);if(f.StorageBytes>4*1024*1024-StorageBytes)throw new InvalidDataException("Exact pattern retained geometry exceeds4MiB.");charge(f.StorageBytes);StorageBytes+=f.StorageBytes;WorkPerSample+=f.Work;return f;}
        path=Make(own,((string?)graphic.ToXml().Attribute("Rule")??"NonZero")=="Even-Odd",world);groups=definitions.GroupBy(v=>v.Group).Select(g=>g.Select(v=>Make(v.Points,v.Rule,v.Matrix)).ToArray()).ToArray();
        var sx=density is{}ppm?new R(1,8)/R.Of(ppm):R.Of(page.Width)/new R((BigInteger)fullWidth*8,1);var sy=density is{}ppmY?new R(1,8)/R.Of(ppmY):R.Of(page.Height)/new R((BigInteger)fullHeight*8,1);var half=new R(1,2);
        (int Lo,int Hi) Bound(double start,double size,double origin,R step,int max)=>(((R.Of(start)-R.Of(origin))/step-half).CeilClamped(max),((R.Of(start)+R.Of(size)-R.Of(origin))/step-half).CeilClamped(max));
        (Left,Right)=Bound(box.X,box.Width,page.X,sx,fullWidth*8);(Top,Bottom)=Bound(box.Y,box.Height,page.Y,sy,fullHeight*8);
        if(application is{}app){var (l,r)=Bound(app.X,app.Width,page.X,sx,fullWidth*8);var (t,b)=Bound(app.Y,app.Height,page.Y,sy,fullHeight*8);Left=Math.Max(Left,l);Right=Math.Min(Right,r);Top=Math.Max(Top,t);Bottom=Math.Min(Bottom,b);}
    }
    internal bool Contains(int gx,int gy)
    {
        if(path!=null){if(!path.Contains(gx,gy))return false;foreach(var group in groups){var accepted=false;foreach(var shape in group)if(shape.Contains(gx,gy)){accepted=true;break;}if(!accepted)return false;}}
        return cell.Contains(gx,gy);
    }
}
