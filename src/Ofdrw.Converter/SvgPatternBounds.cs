using System.Numerics;
using Ofdrw.Core;

namespace Ofdrw.Converter;

public static partial class SvgPageExporter
{
    private sealed partial class Export
    {
        // Exact values of the emitted binary64 matrix operands, not a rounded
        // precomposition. Arithmetic has its own operand/work bounds.
        private sealed class PatternFrame
        {
            private readonly Action<long> charge;
            private readonly record struct Q(BigInteger N,BigInteger D);
            private readonly Q a,b,c,d,e,f,det;
            private static long Bits(BigInteger v)=>Math.Max(1,BigInteger.Abs(v).GetBitLength());
            private void ProductCost(BigInteger x,BigInteger y)
            {
                var bx=Bits(x);var by=Bits(y);if(bx+by>8192)throw new InvalidDataException("SVG exact pattern operand exceeds8192bits.");
                charge(1+((bx+31)/32)*((by+31)/32));
            }
            private Q Make(BigInteger n,BigInteger denominator)
            {
                if(denominator.IsZero)throw new NotSupportedException("SVG pattern matrix is singular.");
                if(denominator.Sign<0){n=-n;denominator=-denominator;}
                var words=(Math.Max(Bits(n),Bits(denominator))+31)/32;if(words>256)throw new InvalidDataException("SVG exact pattern operand exceeds8192bits.");
                charge(1+8*words*words);if(n.IsZero)return new(BigInteger.Zero,BigInteger.One);
                var gcd=BigInteger.GreatestCommonDivisor(BigInteger.Abs(n),denominator);return new(n/gcd,denominator/gcd);
            }
            private Q Number(double value)
            {
                _=N(value);var bits=(ulong)BitConverter.DoubleToInt64Bits(value);var exponent=(int)((bits>>52)&2047);var mantissa=bits&0xfffffffffffffUL;var power=exponent==0?-1074:exponent-1023-52;var numerator=new BigInteger(exponent==0?mantissa:mantissa|0x10000000000000UL);if((bits>>63)!=0)numerator=-numerator;
                return power>=0?Make(numerator<<power,BigInteger.One):Make(numerator,BigInteger.One<<-power);
            }
            private Q Add(Q x,Q y){ProductCost(x.N,y.D);ProductCost(y.N,x.D);ProductCost(x.D,y.D);return Make(x.N*y.D+y.N*x.D,x.D*y.D);}
            private Q Neg(Q x)=>new(-x.N,x.D);
            private Q Sub(Q x,Q y)=>Add(x,Neg(y));
            private Q Mul(Q x,Q y){ProductCost(x.N,y.N);ProductCost(x.D,y.D);return Make(x.N*y.N,x.D*y.D);}
            private Q Div(Q x,Q y){ProductCost(x.N,y.D);ProductCost(x.D,y.N);return Make(x.N*y.D,x.D*y.N);}
            private int Compare(Q x,Q y){ProductCost(x.N,y.D);ProductCost(y.N,x.D);return(x.N*y.D).CompareTo(y.N*x.D);}
            private static Q Abs(Q x)=>new(BigInteger.Abs(x.N),x.D);
            private BigInteger Floor(Q x){charge(1+((Bits(x.N)+31)/32)*((Bits(x.D)+31)/32));var n=BigInteger.DivRem(x.N,x.D,out var rem);return rem.Sign<0?n-1:n;}
            private BigInteger Ceil(Q x)=>-Floor(Neg(x));
            internal PatternFrame(AffineMatrix lattice,AffineMatrix owner,Action<long> charge)
            {
                this.charge=charge;var p=new[]{lattice.A,lattice.B,lattice.C,lattice.D,lattice.E,lattice.F}.Select(Number).ToArray();var m=new[]{owner.A,owner.B,owner.C,owner.D,owner.E,owner.F}.Select(Number).ToArray();
                a=Add(Mul(m[0],p[0]),Mul(m[2],p[1]));b=Add(Mul(m[1],p[0]),Mul(m[3],p[1]));c=Add(Mul(m[0],p[2]),Mul(m[2],p[3]));d=Add(Mul(m[1],p[2]),Mul(m[3],p[3]));e=Add(Add(Mul(m[0],p[4]),Mul(m[2],p[5])),m[4]);f=Add(Add(Mul(m[1],p[4]),Mul(m[3],p[5])),m[5]);det=Sub(Mul(a,d),Mul(b,c));
                var magnitude=new[]{Abs(a),Abs(b),Abs(c),Abs(d)}.Aggregate((x,y)=>Compare(x,y)>=0?x:y);var threshold=Make(BigInteger.One,new BigInteger(1000000000000));
                if(Compare(Abs(det),threshold)<0)throw new NotSupportedException("SVG pattern matrix is singular or unstable.");
                if(Compare(Abs(det),Mul(Mul(magnitude,magnitude),threshold))<0)throw new NotSupportedException("SVG pattern combined matrix is ill-conditioned.");
            }
            internal (int Left,int Top,int Right,int Bottom) Enclose(Box boundary,double xstep,double ystep)
            {
                var x=Number(boundary.X);var y=Number(boundary.Y);var right=Add(x,Number(boundary.Width));var bottom=Add(y,Number(boundary.Height));var xs=Number(xstep);var ys=Number(ystep);var limit=Make(1000000,BigInteger.One);var positions=new List<(Q X,Q Y)>();
                foreach(var point in new[]{(x,y),(right,y),(x,bottom),(right,bottom)})
                {
                    var dx=Sub(point.Item1,e);var dy=Sub(point.Item2,f);var px=Div(Sub(Mul(d,dx),Mul(c,dy)),det);var py=Div(Sub(Mul(a,dy),Mul(b,dx)),det);
                    if(Compare(Abs(px),limit)>0||Compare(Abs(py),limit)>0)throw new NotSupportedException("SVG pattern local coordinates exceed1000000.");positions.Add((Div(px,xs),Div(py,ys)));
                }
                var left=positions.Min(v=>Floor(v.X))-1;var top=positions.Min(v=>Floor(v.Y))-1;var highX=positions.Max(v=>Ceil(v.X))+1;var highY=positions.Max(v=>Ceil(v.Y))+1;
                return(checked((int)left),checked((int)top),checked((int)highX),checked((int)highY));
            }
            internal void CheckWorld(Point point)
            {
                var x=Number(point.X);var y=Number(point.Y);var wx=Add(Add(Mul(a,x),Mul(c,y)),e);var wy=Add(Add(Mul(b,x),Mul(d,y)),f);var limit=Make(1000000000,BigInteger.One);
                if(Compare(Abs(wx),limit)>0||Compare(Abs(wy),limit)>0)throw new NotSupportedException("SVG pattern transformed coordinate exceeds1000000000.");
            }
        }
    }
}
