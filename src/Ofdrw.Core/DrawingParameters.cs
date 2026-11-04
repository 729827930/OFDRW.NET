using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Selected drawing fields. Null means absent/inherit; an empty dash array
/// explicitly clears a parent pattern. Colors replace the complete color field.</summary>
public sealed record DrawingParameterDefinition(double? LineWidth=null,OfdColor? StrokeColor=null,OfdColor? FillColor=null,
    OfdId? Relative=null,string? Cap=null,string? Join=null,IReadOnlyList<double>? DashPattern=null,double? DashOffset=null,double? MiterLimit=null)
{
    public static IReadOnlyList<double> ParseDashPattern(string text)
    {
        var values=new List<double>();var remaining=text.AsSpan();
        while(!(remaining=remaining.TrimStart()).IsEmpty)
        {
            if(values.Count==256)throw new InvalidDataException("Dash pattern exceeds256values.");
            var length=0;while(length<remaining.Length&&!char.IsWhiteSpace(remaining[length]))length++;
            values.Add(OfdXml.ParseNumber(remaining[..length].ToString()));remaining=remaining[length..];
        }
        ValidateDash(values);return values.AsReadOnly();
    }
    private static void ValidateDash(IReadOnlyList<double> values)
    {if(values.Count>256||values.Any(v=>!double.IsFinite(v)||v<0)||values.Count>0&&values.All(v=>v==0))throw new InvalidDataException("Invalid dash pattern.");}
    public void Validate()
    {
        Relative?.Validate();
        foreach(var value in new[]{LineWidth,MiterLimit})if(value is{}v&&(!double.IsFinite(v)||v<0))throw new InvalidDataException("Negative/nonfinite line width or miter limit.");
        if(DashOffset is{}offset&&!double.IsFinite(offset))throw new InvalidDataException("Nonfinite dash offset.");
        if(Cap!=null&&!new[]{"Butt","Round","Square"}.Contains(Cap,StringComparer.OrdinalIgnoreCase)||Join!=null&&!new[]{"Miter","Round","Bevel"}.Contains(Join,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("Unknown line cap/join.");
        if(DashPattern!=null)ValidateDash(DashPattern);
        if(StrokeColor is{IsBasic:false})throw new NotSupportedException("Drawing parameters require a basic solid stroke color.");
        if(FillColor is{IsBasic:false}fill)
        {
            if(fill.HasRadialShading)_=fill.ReadRadial();
            else if(fill.HasAxialShading)_=fill.ReadAxial();
            else throw new NotSupportedException("Drawing parameter non-solid fill supports bounded Direct axial/radial shading only.");
        }
    }
    public static DrawingParameterDefinition Parse(XElement xml)
    {
        _=CompositeGraphicUnit.Measure(xml);OfdNavigation.Check(xml,"DrawParam","ID Relative LineWidth Join Cap DashOffset DashPattern MiterLimit","FillColor StrokeColor");
        _=OfdId.Parse(xml.RequireAttribute("ID"));OfdNavigation.Unique(xml,"FillColor");OfdNavigation.Unique(xml,"StrokeColor");
        foreach(var color in xml.Elements())
        {if(color.Name==OfdXml.Namespace+"FillColor"&&color.HasElements){if(color.Element(OfdXml.Namespace+"RadialShd")!=null)_=RadialShading.ParseColor(color);else _=AxialShading.ParseColor(color);}else OfdNavigation.Check(color,color.Name.LocalName,"Value Index ColorSpace Alpha","");}
        double? Number(string name)=>xml.Attribute(name)is{}a?OfdXml.ParseNumber(a.Value):null;
        var result=new DrawingParameterDefinition(Number("LineWidth"),xml.Element(OfdXml.Namespace+"StrokeColor")is{}s?OfdColor.Parse(s):null,
            xml.Element(OfdXml.Namespace+"FillColor")is{}f?OfdColor.Parse(f):null,xml.Attribute("Relative")is{}r?OfdId.Parse(r.Value):null,
            (string?)xml.Attribute("Cap"),(string?)xml.Attribute("Join"),xml.Attribute("DashPattern")is{}d?ParseDashPattern(d.Value):null,Number("DashOffset"),Number("MiterLimit"));result.Validate();return result;
    }
    public XElement ToXml(OfdId id)
    {
        id.Validate();Validate();
        var result=OfdXml.Element("DrawParam",new XAttribute("ID",id),Relative is{}r?new XAttribute("Relative",r):null,
            LineWidth is{}w?new XAttribute("LineWidth",OfdXml.Number(w)):null,Cap==null?null:new XAttribute("Cap",Cap),Join==null?null:new XAttribute("Join",Join),
            DashPattern==null?null:new XAttribute("DashPattern",string.Join(' ',DashPattern.Select(OfdXml.Number))),DashOffset is{}o?new XAttribute("DashOffset",OfdXml.Number(o)):null,
            MiterLimit is{}m?new XAttribute("MiterLimit",OfdXml.Number(m)):null,StrokeColor?.ToXml("StrokeColor"),FillColor?.ToXml("FillColor"));_=CompositeGraphicUnit.Measure(result);return result;
    }
}
