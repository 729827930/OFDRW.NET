using System.Numerics;
using Ofdrw.Core;

namespace Ofdrw.Converter;

public static partial class SvgPageExporter
{
    private sealed partial class Export
    {
        // Intersect the control-hull rectangle with the endpoint half planes.
        // Classification/intersections use exact binary64 input values; only the
        // final vertices round once to binary64 for SVG serialization.
        private sealed class AxialHalfPlanes(Action<long> charge)
        {
            private readonly record struct Q(BigInteger N,BigInteger D);
            private readonly record struct P(Q X,Q Y);
            private static long Bits(BigInteger n)=>Math.Max(1,BigInteger.Abs(n).GetBitLength());
            private void Cost(BigInteger a,BigInteger b)
            {
                var x=Bits(a);var y=Bits(b);
                if(x+y>8192)throw new NotSupportedException("SVG diagonal axial arithmetic exceeds8192bits.");
                charge(1+((x+31)/32)*((y+31)/32));
            }
            private Q Make(BigInteger n,BigInteger d)
            {
                if(d.IsZero)throw new InvalidDataException("Invalid axial intersection divisor.");
                var words=(Math.Max(Bits(n),Bits(d))+31)/32;
                if(words>256)throw new NotSupportedException("SVG diagonal axial arithmetic exceeds8192bits.");
                charge(1+8*words*words);
                if(n.IsZero)return new(0,1);
                if(d.Sign<0){n=-n;d=-d;}
                var gcd=BigInteger.GreatestCommonDivisor(BigInteger.Abs(n),d);return new(n/gcd,d/gcd);
            }
            private Q Number(double value)
            {
                _=N(value);var bits=(ulong)BitConverter.DoubleToInt64Bits(value);var exponent=(int)((bits>>52)&2047);var mantissa=bits&0xfffffffffffffUL;
                var power=exponent==0?-1074:exponent-1023-52;var n=new BigInteger(exponent==0?mantissa:mantissa|0x10000000000000UL);if((bits>>63)!=0)n=-n;
                return power>=0?Make(n<<power,1):Make(n,BigInteger.One<<-power);
            }
            private Q Add(Q a,Q b){Cost(a.N,b.D);Cost(b.N,a.D);Cost(a.D,b.D);return Make(a.N*b.D+b.N*a.D,a.D*b.D);}
            private Q Sub(Q a,Q b)=>Add(a,new(-b.N,b.D));
            private Q Mul(Q a,Q b){Cost(a.N,b.N);Cost(a.D,b.D);return Make(a.N*b.N,a.D*b.D);}
            private Q Div(Q a,Q b){Cost(a.N,b.D);Cost(a.D,b.N);return Make(a.N*b.D,a.D*b.N);}
            private Q Dot(P p,P origin,P direction)=>Add(Mul(Sub(p.X,origin.X),direction.X),Mul(Sub(p.Y,origin.Y),direction.Y));
            private List<P> Plane(List<P> input,P origin,P direction,bool after)
            {
                var output=new List<P>(8);if(input.Count==0)return output;
                var previous=input[^1];var pv=Dot(previous,origin,direction);var pin=after?pv.N.Sign>=0:pv.N.Sign<=0;
                foreach(var current in input)
                {
                    charge(1);var cv=Dot(current,origin,direction);var cin=after?cv.N.Sign>=0:cv.N.Sign<=0;
                    if(pin!=cin)
                    {
                        var t=Div(pv,Sub(pv,cv));
                        output.Add(new(Add(previous.X,Mul(t,Sub(current.X,previous.X))),Add(previous.Y,Mul(t,Sub(current.Y,previous.Y)))));
                    }
                    if(cin)output.Add(current);
                    if(output.Count>8)throw new InvalidDataException("SVG axial clip vertex budget exceeded.");
                    previous=current;pv=cv;pin=cin;
                }
                return output;
            }
            private double Rounded(Q value)
            {
                if(value.N.IsZero)return 0;
                var n=BigInteger.Abs(value.N);var d=value.D;var exponent=checked((int)(Bits(n)-Bits(d)));
                if(exponent>=0?n<(d<<exponent):(n<<-exponent)<d)exponent--;
                // Round the exact quotient to nearest, ties to even, including
                // the subnormal quantum. Avoid infinity/infinity conversions.
                var power=Math.Max(exponent-52,-1074);var shift=Math.Abs(power);
                if(Math.Max(Bits(n),Bits(d))+shift>8192)throw new NotSupportedException("SVG axial output precision budget exceeded.");
                charge(1+((Math.Max(Bits(n),Bits(d))+shift+31)/32)*((Bits(d)+shift+31)/32));
                if(power<0)n<<=-power;else d<<=power;
                var q=BigInteger.DivRem(n,d,out var remainder);var compare=(remainder*2).CompareTo(d);
                if(compare>0||compare==0&&!q.IsEven)q++;
                var result=Math.ScaleB((double)q,power);return value.N.Sign<0?-result:result;
            }
            internal IReadOnlyList<Point> Clip(double left,double top,double right,double bottom,ResolvedAxialShading paint)
            {
                var l=Number(left);var t=Number(top);var r=Number(right);var b=Number(bottom);
                var start=new P(Number(paint.Start.X),Number(paint.Start.Y));var end=new P(Number(paint.End.X),Number(paint.End.Y));
                var direction=new P(Sub(end.X,start.X),Sub(end.Y,start.Y));var points=new List<P>{new(l,t),new(r,t),new(r,b),new(l,b)};
                if((paint.Extend&1)==0)points=Plane(points,start,direction,true);
                if((paint.Extend&2)==0)points=Plane(points,end,direction,false);
                return points.Select(p=>new Point(Rounded(p.X),Rounded(p.Y))).ToArray();
            }
        }
    }
}
