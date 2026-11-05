using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One plain Latin/Han line in a Watermark appearance, using an existing embedded document font.
/// X/Y are the baseline in unrotated appearance-local millimetres, not the Remark metadata.</summary>
public sealed record TextAnnotationDefinition(Box Boundary,OfdId Font,string Text,double Size,double X,double Y,Rgba Color,
    string Creator,DateOnly LastModificationDate,string? Remark=null,bool Visible=true,bool ReadOnly=true,
    Box? Viewport=null,bool AppearanceVisible=true,int Rotation=0)
{
    public AffineMatrix LocalTransform=>Matrix(Boundary,Rotation);
    public void Validate()
    {
        new RectangleAnnotation(Boundary,Color,Creator,LastModificationDate,Remark,Visible,ReadOnly,Viewport,AppearanceVisible).Validate();Font.Validate();
        if(Boundary.X+Boundary.Width<=Boundary.X||Boundary.Y+Boundary.Height<=Boundary.Y)throw new InvalidDataException("Text annotation boundary endpoints collapse.");
        if(Rotation is not(0 or 90 or 180 or 270))throw new NotSupportedException("Text annotations support quarter-turn orientations only.");
        var width=Rotation%180==0?Boundary.Width:Boundary.Height;var height=Rotation%180==0?Boundary.Height:Boundary.Width;
        if(!double.IsFinite(Size)||Size<=0||Size>1000||!double.IsFinite(X)||!double.IsFinite(Y)||X<0||Y<0||X>width||Y>height)throw new ArgumentOutOfRangeException(nameof(Size),"Text baseline/size exceeds its bounded local appearance.");
        if(string.IsNullOrWhiteSpace(Text)||Text.Length>1024)throw new ArgumentException("Text annotation requires a nonblank line of at most1024 UTF16 units.");XmlConvert.VerifyXmlChars(Text);
        var count=0;foreach(var rune in Text.EnumerateRunes())
        {
            if(++count>512)throw new InvalidDataException("Text annotation scalar limit exceeded.");var cp=rune.Value;
            if(!(cp is >=0x20 and <=0x24f or >=0x3000 and <=0x303f or >=0x3400 and <=0x9fff or >=0xff01 and <=0xff60 or >=0xffe0 and <=0xffe6 or >=0x20000 and <=0x323af)||Rune.GetUnicodeCategory(rune)is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control)throw new NotSupportedException("Text annotations support plain printable Latin/Han only; marks, BiDi, controls and shaping are unsupported.");
        }
    }
    internal static AffineMatrix Matrix(Box b,int rotation)=>rotation switch
    {0=>AffineMatrix.Identity,90=>new(0,1,-1,0,b.Width,0),180=>new(-1,0,0,-1,b.Width,b.Height),270=>new(0,-1,1,0,0,b.Height),_=>throw new NotSupportedException("Unsupported text orientation.")};
}

public sealed class TextAnnotation : AnnotationAppearance
{
    private readonly XElement xml;
    public TextAnnotationDefinition Text { get; }
    /// <summary>Explicit horizontal baseline steps, one per scalar except the last. Does not imply shaping.</summary>
    public IReadOnlyList<double> Advances { get; }
    public override OfdId Id { get; }
    public override OfdId GraphicId { get; }
    public override Box Boundary=>Text.Boundary;
    public override Box? Viewport=>Text.Viewport;
    public override bool AppearanceVisible=>Text.AppearanceVisible;
    public override string AnnotationType=>"Watermark";
    public override int TextCharacterCount=>Text.Text.Length;
    private TextAnnotation(XElement xml,TextAnnotationDefinition definition,IEnumerable<double> advances):base(new(definition.Creator,definition.LastModificationDate,definition.Remark,definition.Visible,definition.ReadOnly))
    {this.xml=new(xml);Text=definition;Advances=Array.AsReadOnly(advances.ToArray());Id=OfdId.Parse(xml.RequireAttribute("ID"));GraphicId=OfdId.Parse(xml.RequireElement("Appearance").RequireElement("TextObject").RequireAttribute("ID"));}
    private static void Steps(TextAnnotationDefinition definition,IReadOnlyList<double> advances)
    {if(advances.Count!=definition.Text.EnumerateRunes().Count()-1||advances.Any(a=>!double.IsFinite(a)||a<0||a>5000))throw new NotSupportedException("Text annotation requires exactly one bounded nonnegative DeltaX per scalar gap.");}
    public static TextAnnotation Create(OfdId id,OfdId graphicId,OfdId rgbColorSpace,TextAnnotationDefinition definition,IReadOnlyList<double> advances)
    {
        definition.Validate();id.Validate();graphicId.Validate();rgbColorSpace.Validate();Steps(definition,advances);
        if(new[]{id,graphicId,rgbColorSpace,definition.Font}.Distinct().Count()!=4)throw new InvalidDataException("Text annotation graphic/font/color identities collide.");
        var b=definition.Boundary;var graphic=OfdXml.Element("TextObject",new XAttribute("ID",graphicId),new XAttribute("Boundary",new Box(0,0,b.Width,b.Height)),new XAttribute("Font",definition.Font),new XAttribute("Size",OfdXml.Number(definition.Size)),new XAttribute("Fill",true),new XAttribute("Stroke",false),OfdXml.Element("TextCode",new XAttribute("X",OfdXml.Number(definition.X)),new XAttribute("Y",OfdXml.Number(definition.Y)),advances.Count==0?null:new XAttribute("DeltaX",string.Join(' ',advances.Select(OfdXml.Number))),definition.Text));
        new GraphicStyle(Transform:definition.Rotation==0?null:TextAnnotationDefinition.Matrix(b,definition.Rotation),Alpha:definition.Color.Alpha,Visible:definition.AppearanceVisible?null:false,Clips:PathAnnotation.ViewportClip(b,definition.Viewport),FillColor:new OfdColor([definition.Color.Red,definition.Color.Green,definition.Color.Blue],colorSpace:rgbColorSpace)).Apply(graphic);
        return new(OfdXml.Element("Annot",new XAttribute("ID",id),new XAttribute("Type","Watermark"),new XAttribute("Creator",definition.Creator),new XAttribute("LastModDate",definition.LastModificationDate.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),new XAttribute("Visible",XmlConvert.ToString(definition.Visible)),new XAttribute("ReadOnly",XmlConvert.ToString(definition.ReadOnly)),definition.Remark==null?null:OfdXml.Element("Remark",definition.Remark),OfdXml.Element("Appearance",new XAttribute("Boundary",b),graphic)),definition,advances);
    }
    public override XElement ToXml()=>new(xml);
    public override GraphicObject DrawingObject
    {get{var graphic=new XElement(xml.RequireElement("Appearance").RequireElement("TextObject"));graphic.SetAttributeValue("Boundary",Boundary);return new(graphic);}}
    public override TextAnnotation WithLastModificationDate(DateOnly date)
    {var copy=ToXml();copy.SetAttributeValue("LastModDate",date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));return new(copy,Text with{LastModificationDate=date},Advances);}
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix matrix)
    {
        var(scale,angle)=PageScaleAndRotation(matrix);id.Validate();graphicId.Validate();if(id==graphicId)throw new InvalidDataException("Annotation graphic IDs collide.");
        var definition=Text with{Boundary=boundary,Viewport=viewport,AppearanceVisible=appearanceVisible,Rotation=(Text.Rotation+angle)%360,Size=Text.Size*scale,X=Text.X*scale,Y=Text.Y*scale};definition.Validate();var advances=Advances.Select(v=>v*scale).ToArray();Steps(definition,advances);var copy=ToXml();copy.SetAttributeValue("ID",id);var app=copy.RequireElement("Appearance");app.SetAttributeValue("Boundary",boundary);var graphic=app.RequireElement("TextObject");graphic.SetAttributeValue("ID",graphicId);graphic.SetAttributeValue("Boundary",new Box(0,0,boundary.Width,boundary.Height));graphic.SetAttributeValue("CTM",TextAnnotationDefinition.Matrix(boundary,definition.Rotation));if(scale!=1){graphic.SetAttributeValue("Size",OfdXml.Number(definition.Size));var code=graphic.RequireElement("TextCode");code.SetAttributeValue("X",OfdXml.Number(definition.X));code.SetAttributeValue("Y",OfdXml.Number(definition.Y));if(advances.Length!=0)code.SetAttributeValue("DeltaX",string.Join(' ',advances.Select(OfdXml.Number)));}graphic.Element(OfdXml.Namespace+"Clips")?.Remove();if(PathAnnotation.ViewportClip(boundary,viewport)is{}clip)graphic.Add(clip.ToXml());if(!appearanceVisible||graphic.Attribute("Visible")!=null)graphic.SetAttributeValue("Visible",XmlConvert.ToString(appearanceVisible));return new TextAnnotation(copy,definition,advances);
    }
    public static TextAnnotation Parse(XElement xml,Func<OfdId,ColorSpaceDefinition> colorSpace,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        options??=new();if(xml.Name!=OfdXml.Namespace+"Annot")throw new InvalidDataException("Expected Annot.");PathAnnotation.Check(xml,"ID Type Creator LastModDate Visible Print NoZoom NoRotate ReadOnly","Remark Appearance");
        static bool Bool(XElement e,string n,bool value)=>e.Attribute(n)is{}a?XmlConvert.ToBoolean(a.Value):value;
        if(!xml.RequireAttribute("Type").Equals("Watermark",StringComparison.OrdinalIgnoreCase)||!Bool(xml,"Print",true)||Bool(xml,"NoZoom",false)||Bool(xml,"NoRotate",false))throw new NotSupportedException("Unsupported text annotation type or print/zoom/rotation flags.");
        var app=xml.RequireElement("Appearance");PathAnnotation.Check(app,"Boundary","TextObject");var graphic=app.RequireElement("TextObject");PathAnnotation.Check(graphic,"ID Boundary CTM Font Size Fill Stroke Alpha Visible","FillColor TextCode Clips");
        if(Bool(graphic,"Stroke",false)||!Bool(graphic,"Fill",true))throw new NotSupportedException("Text annotations require filled unstroked text.");
        foreach(var a in graphic.Attributes().Concat(app.Attributes()))if(a.Value.Length>4096)throw new InvalidDataException("Text annotation geometry lexical limit exceeded.");
        var b=Box.Parse(app.RequireAttribute("Boundary"));if(Box.Parse(graphic.RequireAttribute("Boundary"))!=new Box(0,0,b.Width,b.Height))throw new NotSupportedException("Text annotation child boundary must fill its zero-origin appearance.");
        var transform=graphic.Attribute("CTM")is{}ctm?AffineMatrix.Parse(ctm.Value):AffineMatrix.Identity;var rotations=new[]{0,90,180,270}.Where(r=>TextAnnotationDefinition.Matrix(b,r)==transform).ToArray();if(rotations.Length!=1)throw new NotSupportedException("Text annotation CTM requires a canonical quarter-turn.");
        Box? viewport=null;if(graphic.Element(OfdXml.Namespace+"Clips")is{}clips){if(Bool(clips,"TransFlag",false))throw new NotSupportedException("Text annotation viewport requires TransFlag=false.");viewport=PathAnnotation.ParseViewport(clips,b);}
        var code=graphic.RequireElement("TextCode");PathAnnotation.Check(code,"X Y DeltaX","",true);if(code.Value.Length>1024||code.Attributes().Any(a=>a.Value.Length>16384))throw new InvalidDataException("Text annotation TextCode lexical budget exceeded.");
        var fill=graphic.RequireElement("FillColor");PathAnnotation.Check(fill,"Value ColorSpace Alpha","");var color=OfdColor.Parse(fill);var cs=color.ColorSpace??defaultColorSpace;var space=cs is{}c?colorSpace(c):new ColorSpaceDefinition();if(space.Type!=DeviceColorSpace.RGB||space.BitsPerComponent!=8||space.Profile!=null||space.Palette.Count!=0)throw new NotSupportedException("Text annotation color requires plain RGB8.");var rgba=color.Resolve(space);var alpha=graphic.Attribute("Alpha")is{}aa?byte.Parse(aa.Value,CultureInfo.InvariantCulture):(byte)255;rgba=rgba with{Alpha=(byte)((rgba.Alpha*alpha+127)/255)};
        var remark=xml.Element(OfdXml.Namespace+"Remark");if(remark!=null)PathAnnotation.Check(remark,"","",true);
        var definition=new TextAnnotationDefinition(b,OfdId.Parse(graphic.RequireAttribute("Font")),code.Value,OfdXml.ParseNumber(graphic.RequireAttribute("Size")),OfdXml.ParseNumber(code.RequireAttribute("X")),OfdXml.ParseNumber(code.RequireAttribute("Y")),rgba,xml.RequireAttribute("Creator"),options.ParseDate(xml.RequireAttribute("LastModDate")),remark?.Value,Bool(xml,"Visible",true),Bool(xml,"ReadOnly",true),viewport,Bool(graphic,"Visible",true),rotations[0]);definition.Validate();
        var advances=((string?)code.Attribute("DeltaX"))?.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(OfdXml.ParseNumber).ToArray()??[];Steps(definition,advances);var result=new TextAnnotation(xml,definition,advances);if(result.Id==result.GraphicId||result.Id==definition.Font||result.GraphicId==definition.Font)throw new InvalidDataException("Text annotation identities collide.");return result;
    }
}
