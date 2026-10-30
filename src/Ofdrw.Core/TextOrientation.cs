namespace Ofdrw.Core;

/// <summary>OFD CharDirection rotates each glyph clockwise around its declared baseline.
/// GlyphMatrix never rotates TextCode positions/deltas. ReadDirection is independent
/// explicit-position metadata; neither helper performs vertical shaping or automatic advance.</summary>
public static class TextOrientation
{
    public static int Parse(string? value)=>value switch
    {
        null or "0"=>0,"90"=>90,"180"=>180,"270"=>270,
        _ when value.All(c=>c<=0x20)=>0,
        _=>throw new NotSupportedException("CharDirection requires0/90/180/270; other text directions are unsupported.")
    };
    public static int ParseReading(string? value)=>value switch
    {
        null or "0"=>0,"90"=>90,"180"=>180,"270"=>270,
        _ when value.All(c=>c<=0x20)=>0,
        _=>throw new NotSupportedException("ReadDirection requires0/90/180/270; explicit X/Y and DeltaX/Y are never rotated or negated.")
    };
    public static void Validate(int direction)
    {if(direction is not(0 or 90 or 180 or 270))throw new ArgumentOutOfRangeException(nameof(direction));}
    public static AffineMatrix GlyphMatrix(int direction,double scale,double horizontalScale,Point baseline)
    {
        Validate(direction);
        if(!double.IsFinite(scale)||scale<=0||!double.IsFinite(horizontalScale)||horizontalScale<=0)throw new ArgumentOutOfRangeException(nameof(scale));
        var x=scale*horizontalScale;
        return direction switch
        {
            0=>new(x,0,0,-scale,baseline.X,baseline.Y),
            90=>new(0,x,scale,0,baseline.X,baseline.Y),
            180=>new(-x,0,0,scale,baseline.X,baseline.Y),
            _=>new(0,-x,-scale,0,baseline.X,baseline.Y)
        };
    }
}
