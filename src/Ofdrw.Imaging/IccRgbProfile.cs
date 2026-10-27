using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Imaging;

/// <summary>Bounded original ICC v2/v4 RGB matrix/TRC to sRGB transform.
/// D50-adapted XYZ PCS, relative colorimetric, no black-point compensation/LUT/HDR/CMYK profiles.</summary>
public sealed class IccRgbProfile
{
    public const int MaxBytes=1024*1024;
    private readonly double[,] matrix;
    private readonly double[][] curves;
    private IccRgbProfile(double[,] matrix,double[][] curves){this.matrix=matrix;this.curves=curves;}
    public static IccRgbProfile Load(ReadOnlySpan<byte> input)
    {
        if(input.Length<132||input.Length>MaxBytes)throw new InvalidDataException("ICC profile size is outside132..1MiB.");
        var bytes=input.ToArray();
        uint U32(int at)=>BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));
        string Sig(int at)=>Encoding.ASCII.GetString(bytes,at,4);
        double Fixed(int at)=>BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(at))/65536d;
        if(U32(0)!=bytes.Length||Sig(36)!="acsp")throw new InvalidDataException("Invalid ICC header size/signature.");
        if(bytes[8]is not(2 or 4)||Sig(12)is not("mntr"or"scnr")||Sig(16)!="RGB "||Sig(20)!="XYZ ")throw new NotSupportedException("ICC supports v2/v4 RGB input/display matrix/TRC XYZ profiles only.");
        if(Math.Abs(Fixed(68)-.9642)>.001||Math.Abs(Fixed(72)-1)>.001||Math.Abs(Fixed(76)-.8249)>.001)throw new NotSupportedException("ICC PCS illuminant must be D50.");
        var count=U32(128);if(count>128||132+count*12>bytes.Length)throw new InvalidDataException("ICC tag count/table extent exceeded.");
        var tags=new Dictionary<string,(int At,int Size)>(StringComparer.Ordinal);var spans=new List<(int At,int Size)>();
        for(var i=0;i<count;i++)
        {
            var row=132+i*12;var at=U32(row+4);var size=U32(row+8);
            if(at%4!=0||at<132+count*12||size<8||at>bytes.Length||size>bytes.Length-at)throw new InvalidDataException("Invalid ICC tag extent/alignment.");
            if(!tags.TryAdd(Sig(row),((int)at,(int)size)))throw new InvalidDataException("Duplicate ICC tag signature.");
            foreach(var range in spans)if(at<range.At+range.Size&&range.At<at+size&&(at!=range.At||size!=range.Size))throw new InvalidDataException("Partially overlapping ICC tag data.");spans.Add(((int)at,(int)size));
        }
        if(tags.Keys.Any(k=>k.StartsWith("A2B",StringComparison.Ordinal)||k.StartsWith("B2A",StringComparison.Ordinal)||k.StartsWith("D2B",StringComparison.Ordinal)||k.StartsWith("B2D",StringComparison.Ordinal)||k is "cicp"or"vcgt"))throw new NotSupportedException("ICC LUT/multiprocess/HDR/calibration profiles are unsupported.");
        (int At,int Size) Tag(string name)=>tags.TryGetValue(name,out var r)?r:throw new InvalidDataException($"ICC matrix profile is missing {name}.");
        double[] Xyz(string name)
        {
            var r=Tag(name);if(r.Size!=20||Sig(r.At)!="XYZ "||U32(r.At+4)!=0)throw new InvalidDataException("Invalid ICC XYZ tag.");
            var v=new[]{Fixed(r.At+8),Fixed(r.At+12),Fixed(r.At+16)};if(v.Any(x=>Math.Abs(x)>4))throw new NotSupportedException("ICC matrix coefficient limit exceeded.");return v;
        }
        var white=Xyz("wtpt");if(Math.Abs(white[0]-.9642)>.002||Math.Abs(white[1]-1)>.002||Math.Abs(white[2]-.8249)>.002)throw new NotSupportedException("ICC matrix profile needs D50-adapted white.");
        var matrix=new double[3,3];var curves=new double[3][];var channels=new[]{"r","g","b"};
        for(var channel=0;channel<3;channel++)
        {
            var xyz=Xyz(channels[channel]+"XYZ");for(var row=0;row<3;row++)matrix[row,channel]=xyz[row];
            var r=Tag(channels[channel]+"TRC");if(U32(r.At+4)!=0)throw new InvalidDataException("Invalid ICC curve reserved field.");
            Func<double,double> eval;
            if(Sig(r.At)=="curv")
            {
                if(r.Size<12)throw new InvalidDataException("Truncated ICC curve.");var n=U32(r.At+8);if(n>4096||r.Size!=12+n*2)throw new InvalidDataException("ICC curve sample count/extent limit.");
                if(n==0)eval=x=>x;
                else if(n==1){var g=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(r.At+12))/256d;if(g is <.1 or >10)throw new NotSupportedException("ICC gamma outside0.1..10.");eval=x=>Math.Pow(x,g);}
                else
                {
                    var table=new double[n];for(var j=0;j<n;j++){table[j]=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(r.At+12+j*2))/65535d;if(j>0&&table[j]<table[j-1])throw new InvalidDataException("ICC curve samples are not monotonic.");}
                    eval=x=>{var position=x*(table.Length-1);var low=(int)position;var high=Math.Min(low+1,table.Length-1);return table[low]+(table[high]-table[low])*(position-low);};
                }
            }
            else if(Sig(r.At)=="para")
            {
                if(r.Size<12)throw new InvalidDataException("Truncated ICC parametric curve.");var kind=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(r.At+8));var n=kind switch{0=>1,1=>3,2=>4,3=>5,4=>7,_=>throw new NotSupportedException("Unknown ICC parametric curve function.")};
                if(r.Size!=12+n*4||BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(r.At+10))!=0)throw new InvalidDataException("Invalid ICC parametric curve extent/reserved.");
                var v=new double[7];for(var j=0;j<n;j++){v[j]=Fixed(r.At+12+j*4);if(Math.Abs(v[j])>16)throw new NotSupportedException("ICC curve parameter magnitude limit.");}
                if(v[0]is <.1 or >10||kind>0&&v[1]<=0)throw new InvalidDataException("Invalid ICC gamma/slope.");
                eval=x=>kind switch{0=>Math.Pow(x,v[0]),1=>x>=-v[2]/v[1]?Math.Pow(v[1]*x+v[2],v[0]):0,2=>x>=-v[2]/v[1]?Math.Pow(v[1]*x+v[2],v[0])+v[3]:v[3],3=>x>=v[4]?Math.Pow(v[1]*x+v[2],v[0]):v[3]*x,_=>x>=v[4]?Math.Pow(v[1]*x+v[2],v[0])+v[5]:v[3]*x+v[6]};
            }
            else throw new NotSupportedException("ICC matrix TRC needs curve or parametric curve tags.");
            var lut=new double[256];for(var j=0;j<256;j++){var y=eval(j/255d);if(!double.IsFinite(y)||y<-.0001||y>1.0001||j>0&&y<lut[j-1]-.0001)throw new InvalidDataException("Invalid/nonmonotonic ICC curve range.");lut[j]=Math.Clamp(y,0,1);}
            if(lut[0]>.001||lut[255]<.999)throw new NotSupportedException("ICC curve endpoints require normalized0..1.");curves[channel]=lut;
        }
        for(var row=0;row<3;row++)if(Math.Abs(matrix[row,0]+matrix[row,1]+matrix[row,2]-white[row])>.02)throw new NotSupportedException("ICC colorants do not form the supported D50-adapted matrix.");
        var det=matrix[0,0]*(matrix[1,1]*matrix[2,2]-matrix[1,2]*matrix[2,1])-matrix[0,1]*(matrix[1,0]*matrix[2,2]-matrix[1,2]*matrix[2,0])+matrix[0,2]*(matrix[1,0]*matrix[2,1]-matrix[1,1]*matrix[2,0]);if(Math.Abs(det)<1e-6)throw new InvalidDataException("Singular ICC matrix.");
        return new(matrix,curves);
    }
    public void ConvertRgba(Span<byte> rgba)
    {
        if(rgba.Length%4!=0)throw new ArgumentException("RGBA buffer length must be a multiple of4.",nameof(rgba));
        for(var i=0;i<rgba.Length;i+=4)
        {
            var r=curves[0][rgba[i]];var g=curves[1][rgba[i+1]];var b=curves[2][rgba[i+2]];
            var x=matrix[0,0]*r+matrix[0,1]*g+matrix[0,2]*b;var y=matrix[1,0]*r+matrix[1,1]*g+matrix[1,2]*b;var z=matrix[2,0]*r+matrix[2,1]*g+matrix[2,2]*b;
            rgba[i]=Encode(3.1338561*x-1.6168667*y-.4906146*z);rgba[i+1]=Encode(-.9787684*x+1.9161415*y+.0334540*z);rgba[i+2]=Encode(.0719453*x-.2289914*y+1.4052427*z);
        }
    }
    private static byte Encode(double linear){linear=Math.Clamp(linear,0,1);var srgb=linear<=.0031308?12.92*linear:1.055*Math.Pow(linear,1/2.4)-.055;return(byte)Math.Clamp((int)Math.Floor(srgb*255+.5),0,255);}
}
