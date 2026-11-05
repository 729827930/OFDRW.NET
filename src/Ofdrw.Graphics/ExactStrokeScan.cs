using System.Numerics;
using System.Globalization;
using Ofdrw.Core;

namespace Ofdrw.Graphics;

/// <summary>Exact affine/device placement and scan intersections of the existing
/// binary64 source pen contours. Does not change pen expansion, curve flattening,
/// the8x sample lattice or winding union. Exact boundary ownership follows the
/// source-space half-open rule through the declared transform only when opted
/// in; the default device-space policy and its work accounting are retained.</summary>
internal sealed class ExactStrokeScan
{
    private const int MaxBits=4096,MaxDerivedBits=8260;
    internal const long ScratchReserve=32768;
    private readonly Action<long> charge;
    private readonly Edge[] edges;
    private readonly Hit[] hits;
    private readonly List<int> active;
    private readonly int fullWidth,fullHeight;
    private readonly bool sourceOwned;
    internal long StorageBytes {get;}
    private readonly record struct R
    {
        internal readonly BigInteger N,D;
        internal int Bits=>Math.Max(ExactStrokeScan.Bits(N),ExactStrokeScan.Bits(D));
        internal R(BigInteger n,BigInteger d)
        {
            if(d.IsZero)throw new NotSupportedException("Exact stroke frame is singular.");
            if(ExactStrokeScan.Bits(n)>MaxDerivedBits||ExactStrokeScan.Bits(d)>MaxDerivedBits)throw new InvalidDataException("Exact stroke arithmetic bound exceeded.");
            if(d.Sign<0){n=-n;d=-d;}var g=BigInteger.GreatestCommonDivisor(n,d);N=n/g;D=d/g;
            if(ExactStrokeScan.Bits(N)>MaxBits||ExactStrokeScan.Bits(D)>MaxBits)throw new InvalidDataException("Exact stroke precision bound exceeded.");
        }
        internal static R Binary(double value)
        {
            if(!double.IsFinite(value))throw new InvalidDataException("Nonfinite stroke coordinate.");
            var bits=BitConverter.DoubleToUInt64Bits(value);var exponent=(int)((bits>>52)&2047);var mantissa=bits&0xfffffffffffffUL;
            var power=exponent==0?-1074:exponent-1075;if(exponent!=0)mantissa|=1UL<<52;
            var n=new BigInteger(mantissa);if((bits>>63)!=0)n=-n;
            return power<0?new(n,BigInteger.One<<-power):new(n<<power,BigInteger.One);
        }
        public static implicit operator R(int v)=>new(v,1);
        public static R operator +(R a,R b)=>new(a.N*b.D+b.N*a.D,a.D*b.D);
        public static R operator -(R a,R b)=>new(a.N*b.D-b.N*a.D,a.D*b.D);
        public static R operator *(R a,R b)=>new(a.N*b.N,a.D*b.D);
        public static R operator /(R a,R b)=>new(a.N*b.D,a.D*b.N);
    }
    private sealed record Edge(int First,int Last,int Winding,BigInteger Slope,BigInteger Intercept,BigInteger Denominator,int Words,bool After);
    private readonly record struct Hit(BigInteger N,BigInteger D,int Winding,int NWords,int DWords,bool After);
    private static int Bits(BigInteger n)=>(int)BigInteger.Abs(n).GetBitLength();
    private static long Bytes(BigInteger n)=>32+((n.GetByteCount()+7L)/8)*8;
    private static int Words(int bits)=>Math.Max(1,(bits+63)/64);
    private void Arithmetic(int bits,long factor=16){var words=Words(bits);charge(checked(factor*words*words));}
    private R Declared(double value)
    {
        var s=OfdXml.Number(value);charge(s.Length+1);Arithmetic(s.Length*4+1);
        var dot=s.IndexOf('.');return dot<0?new(BigInteger.Parse(s,CultureInfo.InvariantCulture),1):new(BigInteger.Parse(s.Remove(dot,1),CultureInfo.InvariantCulture),BigInteger.Pow(10,s.Length-dot-1));
    }
    private static int Ceil(BigInteger n,BigInteger d,int maximum,bool after=false)
    {var q=BigInteger.DivRem(n,d,out var rem);if(rem.Sign>0||rem.IsZero&&after)q++;return q<0?0:q>maximum?maximum:(int)q;}
    private int Compare(Hit a,Hit b)
    {
        charge(4L*(a.NWords*b.DWords+b.NWords*a.DWords+a.NWords+a.DWords+b.NWords+b.DWords+1));
        var order=(a.N*b.D).CompareTo(b.N*a.D);
        if(order!=0||!sourceOwned)return order;charge(1);return a.After.CompareTo(b.After);
    }
    private void Sort(int count)
    {
        void Swap(int a,int b){charge(3);(hits[a],hits[b])=(hits[b],hits[a]);}
        void Sift(int root,int n)
        {
            for(var child=root*2+1;child<n;child=root*2+1)
            {
                charge(1);if(child+1<n&&Compare(hits[child],hits[child+1])<0)child++;
                if(Compare(hits[root],hits[child])>=0)return;Swap(root,child);root=child;
            }
        }
        for(var root=count/2-1;root>=0;root--){charge(1);Sift(root,count);}
        for(var last=count-1;last>0;last--){Swap(0,last);Sift(0,last);}
    }
    private int Index(Hit value)
    {
        charge(4L*(value.NWords*value.DWords+value.NWords+value.DWords+1));
        return Ceil(2*value.N-value.D,2*value.D,fullWidth,value.After);
    }

    internal ExactStrokeScan(List<List<Point>> contours,AffineMatrix transform,Box boundary,Box page,int width,int height,double? density,Action<long> charge,long availableBytes,bool sourceOwned)
    {
        this.charge=charge;this.sourceOwned=sourceOwned;fullWidth=checked(width*8);fullHeight=checked(height*8);
        var count=contours.Sum(c=>(long)c.Count);var temporary=128+contours.Count*32L+count*64;
        void Room(long n){if(n>availableBytes-ScratchReserve)throw new InvalidDataException("Exact stroke retained/temporary geometry exceeds shared4MiB.");}
        Room(temporary);charge(count+contours.Count);
        var a=Declared(transform.A);var b=Declared(transform.B);var c=Declared(transform.C);var d=Declared(transform.D);
        var e=Declared(transform.E);var f=Declared(transform.F);var bx=Declared(boundary.X);var by=Declared(boundary.Y);var px=Declared(page.X);var py=Declared(page.Y);
        Arithmetic(new[]{a.Bits,b.Bits,c.Bits,d.Bits,e.Bits,f.Bits,bx.Bits,by.Bits,px.Bits,py.Bits}.Max()*2+32,64);
        var sx=density is{}ppm?Declared(ppm)*8:(R)fullWidth/Declared(page.Width);var sy=density is{}ppmY?Declared(ppmY)*8:(R)fullHeight/Declared(page.Height);
        var ax=a*sx;var cx=c*sx;var ex=(e+bx-px)*sx;var ay=b*sy;var cy=d*sy;var ey=(f+by-py)*sy;
        (BigInteger X,BigInteger Y) Direction(R x,R y)
        {
            Arithmetic(Math.Max(x.Bits,y.Bits)*2+2,32);
            var xx=x.N*y.D;var yy=y.N*x.D;var g=BigInteger.GreatestCommonDivisor(xx,yy);
            if(!g.IsZero){xx/=g;yy/=g;}
            if(Math.Max(Bits(xx),Bits(yy))>MaxBits)throw new InvalidDataException("Exact stroke boundary direction precision bound exceeded.");
            temporary+=128+Bytes(xx)+Bytes(yy);Room(temporary);return(xx,yy);
        }
        // These are exact directions, not numerical offsets to sample points.
        // Source +X owns ties first, then +Y. Identity therefore retains the
        // existing rule; transforming the object also transforms ownership.
        var primary=sourceOwned?Direction(ax,ay):default;var secondary=sourceOwned?Direction(cx,cy):default;
        var afterRow=primary.Y.Sign<0||primary.Y.IsZero&&secondary.Y.Sign<0;
        bool After(BigInteger dx,BigInteger dy)
        {
            int Side((BigInteger X,BigInteger Y) direction)
            {
                Arithmetic(Math.Max(Bits(dx)+Bits(direction.Y),Bits(dy)+Bits(direction.X))+2,16);
                return(dx*direction.Y-dy*direction.X).Sign;
            }
            var side=Side(primary);return(side==0?Side(secondary):side)>0;
        }
        var coefficientBits=new[]{ax.Bits,cx.Bits,ex.Bits,ay.Bits,cy.Bits,ey.Bits}.Max();
        // Discover the common denominator without retaining every rational point.
        // Then materialize one contour at a time. Both passes charge arithmetic;
        // the shared4MiB admission still includes source geometry and live edges.
        (R X,R Y) Map(Point point)
        {
            Arithmetic(1100,2);var x=R.Binary(point.X);var y=R.Binary(point.Y);
            Arithmetic(coefficientBits+Math.Max(x.Bits,y.Bits)+32,96);
            var xx=ax*x+cx*y+ex;var yy=ay*x+cy*y+ey;
            if(BigInteger.Abs(xx.N)>xx.D*1000000000000L||BigInteger.Abs(yy.N)>yy.D*1000000000000L)throw new InvalidDataException("Exact stroke device coordinate limit exceeded.");
            return(xx,yy);
        }
        var denominator=BigInteger.One;var baseTemporary=temporary;
        foreach(var contour in contours)foreach(var point in contour)
        {
            var (xx,yy)=Map(point);Room(baseTemporary+Bytes(xx.N)+Bytes(xx.D)+Bytes(yy.N)+Bytes(yy.D));
            foreach(var value in new[]{xx.D,yy.D})
            {Arithmetic(Math.Max(Bits(denominator),Bits(value))*2+1);denominator=denominator/BigInteger.GreatestCommonDivisor(denominator,value)*value;if(Bits(denominator)>MaxBits)throw new InvalidDataException("Exact stroke common denominator bound exceeded.");}
        }
        var list=new List<Edge>();long retained=128+Bytes(denominator);var largestBits=1;
        BigInteger Scaled(R n)
        {
            Arithmetic(n.Bits+Bits(denominator)+1);var result=n.N*(denominator/n.D);
            if(Bits(result)>MaxBits)throw new InvalidDataException("Exact stroke scaled coordinate bound exceeded.");return result;
        }
        var row=new(R X,R Y)[contours.Select(c=>c.Count).DefaultIfEmpty(0).Max()];
        foreach(var contour in contours)
        {
            charge(row.Length);Array.Clear(row);temporary=baseTemporary;
            for(var i=0;i<contour.Count;i++)
            {
                var (xx,yy)=Map(contour[i]);temporary+=Bytes(xx.N)+Bytes(xx.D)+Bytes(yy.N)+Bytes(yy.D);
                Room(temporary+retained+list.Count*(160L+2*((largestBits+63L)/64)*8));row[i]=(xx,yy);
            }
            for(var i=0;i<contour.Count;i++)
            {
                var p=row[i];var q=row[(i+1)%contour.Count];var x1=Scaled(p.X);var y1=Scaled(p.Y);var x2=Scaled(q.X);var y2=Scaled(q.Y);if(y1==y2)continue;
                var winding=y2>y1?1:-1;if(winding<0){(x1,x2)=(x2,x1);(y1,y2)=(y2,y1);}
                var bits=new[]{x1,y1,x2,y2,denominator}.Max(Bits);Arithmetic(bits*2+8,64);
                var first=Ceil(2*y1-denominator,2*denominator,fullHeight,afterRow);var last=Ceil(2*y2-denominator,2*denominator,fullHeight,afterRow);if(last<=first)continue;
                var dx=x2-x1;var dy=y2-y1;var slope=2*denominator*dx;var intercept=2*x1*dy+(denominator-2*y1)*dx;var den=2*denominator*dy;
                var gcd=BigInteger.GreatestCommonDivisor(BigInteger.GreatestCommonDivisor(slope,intercept),den);slope/=gcd;intercept/=gcd;den/=gcd;
                var edgeBits=new[]{slope,intercept,den}.Max(Bits);if(edgeBits>MaxBits)throw new InvalidDataException("Exact stroke edge precision bound exceeded.");
                retained+=128+Bytes(slope)+Bytes(intercept)+Bytes(den);largestBits=Math.Max(largestBits,edgeBits+32);
                // Account for retained edges, the source rational construction,
                // the reusable row-hit buffer and active-edge indexes together.
                Room(temporary+retained+(list.Count+1L)*(160+2*((largestBits+63L)/64)*8));
                list.Add(new(first,last,winding,slope,intercept,den,Words(edgeBits+32),sourceOwned&&After(dx,dy)));
            }
        }
        charge(list.Count*(1L+(int)Math.Log2(list.Count+1)));list.Sort((x,y)=>x.First.CompareTo(y.First));edges=list.ToArray();
        StorageBytes=retained+edges.Length*(160L+2*((largestBits+63L)/64)*8);Room(StorageBytes);charge(StorageBytes);
        hits=new Hit[edges.Length];active=new List<int>(edges.Length);
    }

    internal void Scan(int left,int top,int width,int height,Action<int,int,int> paint,Action<long> intersections)
    {
        if(edges.Length==0)return;active.Clear();var first=Math.Max(top,edges[0].First);var end=Math.Min(top+height,edges.Max(e=>e.Last));if(end<=first)return;
        charge(edges.Length+end-first);var next=0;
        for(var y=first;y<end;y++)
        {
            var kept=0;for(var i=0;i<active.Count;i++){charge(2);var index=active[i];if(edges[index].Last>y)active[kept++]=index;}
            if(kept<active.Count)active.RemoveRange(kept,active.Count-kept);
            while(next<edges.Length&&edges[next].First<=y){charge(1);if(edges[next].Last>y)active.Add(next);next++;}
            intersections(active.Count);var n=0;
            foreach(var index in active)
            {
                var edge=edges[index];charge(4L*(Words(Bits(edge.Slope))+Words(Bits(edge.Intercept))+1));var numerator=edge.Slope*y+edge.Intercept;
                if(Bits(numerator)>MaxBits+32)throw new InvalidDataException("Exact stroke row precision bound exceeded.");
                hits[n++]=new(numerator,edge.Denominator,edge.Winding,Words(Bits(numerator)),Words(Bits(edge.Denominator)),edge.After);
            }
            // In-place heapsort bills each actual cross comparison before doing
            // it, rather than reserving a worst-case general multiplication for
            // every potential comparison on the common two-hit scan rows.
            Sort(n);
            var winding=0;var previous=default(Hit);
            for(var i=0;i<n;i++)
            {
                var hit=hits[i];charge(1);
                if(winding!=0)
                {
                    var a=Index(previous);var b=Index(hit);
                    a=Math.Clamp(a-left,0,width);b=Math.Clamp(b-left,0,width);if(b>a)paint(y-top,a,b);
                }
                winding+=hit.Winding;previous=hit;
            }
        }
    }
}
