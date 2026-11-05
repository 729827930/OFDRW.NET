using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml;
using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Layout;

/// <summary>Immutable caller-selected standalone SFNT. No paths, collection selection,
/// font discovery or fallback. Metrics/cmap and embedding flags are checked, not every
/// outline or caller license. Construction costs precede any canvas usage counters.</summary>
public sealed class CanvasFontAsset
{
    public string Name {get;}
    public int ByteLength=>Bytes.Length;
    internal readonly byte[] Bytes;
    internal readonly SfntFont Metrics;
    public CanvasFontAsset(string name,ReadOnlySpan<byte> encoded)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if(name.Length>128)throw new ArgumentException("Canvas font name exceeds128UTF16 units.",nameof(name));
        XmlConvert.VerifyXmlChars(name);
        if(encoded.Length>16*1024*1024)throw new InvalidDataException("Canvas font asset exceeds16MiB.");
        Bytes=encoded.ToArray();Metrics=SfntFont.Load(Bytes,new(MaxBytes:16*1024*1024));
        if(!Metrics.CanEmbedOutlines)throw new NotSupportedException("Canvas font needs permitted embedding flags and caller asset rights.");
        Name=name;
    }
    public byte[] GetFontBytes()=>(byte[])Bytes.Clone();
}
public sealed record CanvasTextLimits(int MaxAttempts=128,int MaxScalars=4096,int MaxInputUtf16=8192,
    int MaxFonts=8,int MaxStoredFontBytes=16*1024*1024,long MaxWork=32*1024*1024);
public sealed record CanvasTextUsage(int Attempts,int PaintedTexts,int InputUtf16,int Scalars,int Fonts,long StoredFontBytes,long Work);
public sealed class CanvasTextPaint
{
    public string Value {get;}
    public CanvasFontAsset Font {get;}
    public double Size {get;}
    public Point Origin {get;}
    /// <summary>Positive extent along the reading axis, including inter-character spacing; not visible ink bounds.</summary>
    public double Advance {get;}
    public int ReadDirection {get;}
    public int CharDirection {get;}
    public Box Boundary {get;}
    public GraphicStyle Style {get;}
    public IReadOnlyList<double> DeltaX {get;}
    public IReadOnlyList<double> DeltaY {get;}
    internal readonly PathData? ClipPath;
    internal CanvasTextPaint(string value,CanvasFontAsset font,double size,Point origin,double advance,
        Box boundary,GraphicStyle style,double[] dx,double[] dy,int readDirection,int charDirection,PathData? clip)
    {
        Value=value;Font=font;Size=size;Origin=origin;Advance=advance;Boundary=boundary;Style=style;
        DeltaX=Array.AsReadOnly(dx);DeltaY=Array.AsReadOnly(dy);ReadDirection=readDirection;CharDirection=charDirection;ClipPath=clip;
    }
}

public sealed partial class VectorCanvas
{
    private readonly CanvasTextLimits textLimits=new();
    private readonly List<CanvasTextPaint> textPaints=[];
    private readonly HashSet<CanvasFontAsset> textFonts=[];
    private int textAttempts,textInput,textScalars;
    private long textFontBytes,textWork;
    public CanvasTextUsage TextUsage=>new(textAttempts,textPaints.Count,textInput,textScalars,textFonts.Count,textFontBytes,textWork);
    public CanvasTextAlignment TextAlignment=>state.TextAlignment;
    /// <summary>Anchor extent along the reading axis: Start/Left0, Center-half extent, End/Right-full extent,
    /// with sign reversed for reading180/270. Captured by Save/Restore; applied locally before CTM.</summary>
    public VectorCanvas SetTextAlign(CanvasTextAlignment value)
    {Begin();if(!Enum.IsDefined(value))throw new ArgumentOutOfRangeException(nameof(value));state.TextAlignment=value;return this;}
    public int TextReadDirection=>state.ReadDirection;
    public int TextCharDirection=>state.CharDirection;
    public double TextLetterSpacing=>state.LetterSpacing;
    /// <summary>Reading and glyph directions in clockwise quarter turns; no BiDi or vertical substitutions.</summary>
    public VectorCanvas SetTextDirection(int readDirection,int charDirection=0)
    {
        Begin();
        if(readDirection is not(0 or 90 or 180 or 270))throw new ArgumentOutOfRangeException(nameof(readDirection));
        if(charDirection is not(0 or 90 or 180 or 270))throw new ArgumentOutOfRangeException(nameof(charDirection));
        state.ReadDirection=readDirection;state.CharDirection=charDirection;return this;
    }
    /// <summary>Millimetres between scalars. Like upstream FontSetting, finite negative values clamp to zero.</summary>
    public VectorCanvas SetTextLetterSpacing(double value)
    {Begin();Coordinate(value);state.LetterSpacing=Math.Max(0,value);return this;}
    /// <summary>Explicit fourth argument preserves the old three-argument image-limit constructor,
    /// including its null-call source compatibility.</summary>
    public VectorCanvas(Box viewport,VectorCanvasLimits? limits,CanvasImageLimits imageLimits,CanvasTextLimits textLimits):this(viewport,limits,imageLimits)
    {
        ArgumentNullException.ThrowIfNull(textLimits);
        if(textLimits.MaxAttempts is<1 or>128||textLimits.MaxScalars is<1 or>4096||textLimits.MaxInputUtf16 is<1 or>8192||
            textLimits.MaxFonts is<1 or>8||textLimits.MaxStoredFontBytes is<1 or>16*1024*1024||textLimits.MaxWork is<1 or>32*1024*1024)throw new ArgumentOutOfRangeException(nameof(textLimits));
        this.textLimits=textLimits;
    }
    private void TextCharge(long count)
    {if(count<0||count>textLimits.MaxWork-textWork)throw new InvalidDataException("Canvas text work budget exceeded.");textWork+=count;}
    /// <summary>Unshaped printable Latin/Han at an explicit baseline and current advance alignment.
    /// Font advances are measured, with no kerning, ligatures, wrapping, maximum-width scaling,
    /// vertical glyph substitutions or synthesized face. Capture current Fill/Alpha/CTM/Clip; leave path
    /// construction unchanged. All Java-trim-empty text is a charged no-op.</summary>
    public VectorCanvas FillText(string text,CanvasFontAsset font,double size,double x,double y)
    {
        Begin();ArgumentNullException.ThrowIfNull(text);ArgumentNullException.ThrowIfNull(font);
        Coordinate(x);Coordinate(y);if(!double.IsFinite(size)||size is<.1 or>100)throw new ArgumentOutOfRangeException(nameof(size));
        if(text.Length>4096)throw new InvalidDataException("One canvas text exceeds4096UTF16 units.");
        if(textAttempts>=textLimits.MaxAttempts)throw new InvalidDataException("Canvas text attempt budget exceeded.");textAttempts++;
        if(text.Length>textLimits.MaxInputUtf16-textInput)throw new InvalidDataException("Canvas text input budget exceeded.");
        TextCharge(text.Length);textInput+=text.Length;
        if(text.All(c=>c<=0x20))return this;
        var clips=state.ClipPath?.Commands.Count??0;
        if(drawingOrder.Count>=limits.MaxPaints||clips>limits.MaxStoredPaintCommands-storedCommands)throw new InvalidDataException("Canvas mixed paint/clip storage bound exceeded.");
        var newFont=!textFonts.Contains(font);
        if(newFont&&(textFonts.Count>=textLimits.MaxFonts||font.ByteLength>textLimits.MaxStoredFontBytes-textFontBytes))throw new InvalidDataException("Canvas distinct font storage budget exceeded.");
        var remaining=text.AsSpan();var advances=new List<double>();var width=0d;var pen=x;
        var directed=state.ReadDirection!=0||state.CharDirection!=0||state.LetterSpacing!=0;
        var shifted=state.TextAlignment is CanvasTextAlignment.Center or CanvasTextAlignment.End or CanvasTextAlignment.Right;
        while(!remaining.IsEmpty)
        {
            TextCharge(8);
            if(Rune.DecodeFromUtf16(remaining,out var rune,out var consumed)!=OperationStatus.Done)throw new ArgumentException("Canvas text contains invalid UTF16.",nameof(text));
            remaining=remaining[consumed..];var cp=rune.Value;var category=Rune.GetUnicodeCategory(rune);
            if(!(cp is>=0x20 and<=0x24f or>=0x3000 and<=0x303f or>=0x3400 and<=0x9fff or>=0xff01 and<=0xff60 or>=0xffe0 and<=0xffe6 or>=0x20000 and<=0x323af)||
                category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control)
                throw new NotSupportedException("Canvas text supports plain printable Latin/Han; shaping, marks and BiDi are unsupported.");
            if(textScalars>=textLimits.MaxScalars)throw new InvalidDataException("Canvas text scalar budget exceeded.");textScalars++;
            var glyph=font.Metrics.GetGlyphId(cp);if(glyph==0)throw new NotSupportedException($"Canvas font has no glyph for U+{cp:X}.");
            var advance=font.Metrics.GetGlyphMetrics(glyph).AdvanceWidth/(double)font.Metrics.UnitsPerEm*size;
            if(!shifted&&!directed){Coordinate(pen);var transformed=state.Transform.Transform(new(pen,y));Coordinate(transformed.X);Coordinate(transformed.Y);}
            width+=advance;pen+=advance;Coordinate(width);if(!shifted&&!directed)Coordinate(pen);advances.Add(advance);
        }
        var originX=x;
        if(shifted&&!directed)
        {
            // Width includes the final glyph advance. Never shift a world-space point or
            // estimate alignment from a glyph/ink bounding box. Precharge this extra pass.
            TextCharge(advances.Count+1L);
            originX=x-(state.TextAlignment==CanvasTextAlignment.Center?width/2:width);
            Coordinate(originX);pen=originX;
            foreach(var advance in advances)
            {var transformed=state.Transform.Transform(new(pen,y));Coordinate(transformed.X);Coordinate(transformed.Y);pen+=advance;Coordinate(pen);}
        }
        var originY=y;var dx=advances.Take(advances.Count-1).ToArray();var dy=new double[dx.Length];
        if(directed)
        {
            TextCharge(2L*advances.Count+1);
            var read=state.ReadDirection;var character=state.CharDirection;
            var vertical=read is 90 or 270;var negative=read is 180 or 270;
            var widths=(read%180)==(character%180);
            var following=widths&&read!=character;
            var offsets=new double[dx.Length];
            for(var i=0;i<offsets.Length;i++)offsets[i]=(negative?-1:1)*((widths?advances[i+(following?1:0)]:size)+state.LetterSpacing);
            width=offsets.Sum(Math.Abs)+(widths?advances[following?0:advances.Count-1]:size);
            // Fixed upstream TextMeasureTool first-character baseline correction.
            var first=advances[0];var ox=0d;var oy=0d;
            switch((read,character))
            {
                case (0,180):ox=first;oy=-size;break;
                case (0,90):oy=-size;break;case (0,270):ox=size;break;
                case (180,0):ox=-first;break;case (180,180):oy=-size;break;
                case (180,90):ox=-size;oy=-size;break;
                case (90,0):oy=size;break;case (90,180):ox=size;break;
                case (90,270):ox=size;oy=first;break;
                case (270,180):ox=size;oy=-size;break;
                case (270,90):oy=-first;break;case (270,270):ox=size;break;
            }
            var shift=state.TextAlignment is CanvasTextAlignment.End or CanvasTextAlignment.Right?-width:
                state.TextAlignment==CanvasTextAlignment.Center?-width/2:0;
            if(negative)shift=-shift;
            originX=x+ox+(vertical?0:shift);originY=y+oy+(vertical?shift:0);
            dx=vertical?new double[offsets.Length]:offsets;dy=vertical?offsets:new double[offsets.Length];
            var px=originX;var py=originY;Coordinate(width);
            for(var i=0;i<advances.Count;i++)
            {
                Coordinate(px);Coordinate(py);var q=state.Transform.Transform(new(px,py));Coordinate(q.X);Coordinate(q.Y);
                if(i<dx.Length){px+=dx[i];py+=dy[i];}
            }
        }
        Charge(2L*clips+1);TextCharge(advances.Count);
        var style=new GraphicStyle(Transform:state.Transform,LineWidth:0,Alpha:state.Alpha,Clips:state.Clip,
            FillColor:new OfdColor([state.Fill.Red,state.Fill.Green,state.Fill.Blue],alpha:state.Fill.Alpha));
        var paint=new CanvasTextPaint(text,font,size,new(originX,originY),width,viewport,style,dx,dy,state.ReadDirection,state.CharDirection,state.ClipPath);
        drawingOrder.Add((PaintKind.Text,textPaints.Count));textPaints.Add(paint);storedCommands+=clips;
        if(newFont){textFonts.Add(font);textFontBytes+=font.ByteLength;}return this;
    }
    private void ReserveTextWriterAppend()
    {
        var fonts=new HashSet<CanvasFontAsset>();
        foreach(var text in textPaints)
        {
            long characters=1536+text.Value.Length*6L;var m=text.Style.Transform!.Value;
            foreach(var n in new[]{viewport.X,viewport.Y,viewport.Width,viewport.Height,m.A,m.B,m.C,m.D,m.E,m.F,text.Size,text.Origin.X,text.Origin.Y})ReserveNumberSpelling(n,ref characters);
            foreach(var n in text.DeltaX)ReserveNumberSpelling(n,ref characters);
            foreach(var n in text.DeltaY)ReserveNumberSpelling(n,ref characters);
            if(text.ClipPath is{}clip){characters+=512;ReservePathSpelling(clip,ref characters);}
            Charge(8*characters);TextCharge(text.Value.Length+text.DeltaX.Count);
            // Writer parses one owned copy and stores a second binary copy.
            if(fonts.Add(text.Font))TextCharge(2L*text.Font.ByteLength+text.Font.Name.Length*6L);
        }
    }
}
