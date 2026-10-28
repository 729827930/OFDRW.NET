using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Tool;

/// <summary>Explicit overrides for an original host graphic. Null keeps the current
/// field, including inheritance. Colors are RGB8 with independent color alpha;
/// Alpha is object alpha. Paint-enabled flags are unchanged. LineWidth is in
/// source object coordinates and scales with its CTM, not a fixed world pen.</summary>
public sealed record ObjectAppearance(Rgba? FillColor=null,Rgba? StrokeColor=null,
    double? LineWidth=null,byte? Alpha=null,bool? Visible=null)
{
    internal bool NeedsRgb=>FillColor!=null||StrokeColor!=null;
    internal void Validate(string kind)
    {
        if(FillColor==null&&StrokeColor==null&&LineWidth==null&&Alpha==null&&Visible==null)throw new ArgumentException("Appearance requires an explicit field.");
        if(kind=="ImageObject"&&NeedsRgb||kind!="PathObject"&&(StrokeColor!=null||LineWidth!=null))throw new NotSupportedException("This object kind does not support the requested appearance fields.");
        if(LineWidth is{}width&&(!double.IsFinite(width)||width<.01||width>1000))throw new NotSupportedException("Edited path LineWidth must be0.01..1000in source object coordinates.");
    }
    internal ObjectAppearance Then(ObjectAppearance next)=>new(next.FillColor??FillColor,next.StrokeColor??StrokeColor,next.LineWidth??LineWidth,next.Alpha??Alpha,next.Visible??Visible);
    internal void Apply(XElement graphic,OfdId? rgb)
    {
        void Color(string name,Rgba? value)
        {
            if(value is not{}color)return;
            var element=new OfdColor([color.Red,color.Green,color.Blue],colorSpace:rgb??throw new InvalidOperationException("Missing explicit RGB edit resource."),alpha:color.Alpha).ToXml(name);
            if(graphic.Element(OfdXml.Namespace+name)is{}old)old.ReplaceWith(element);else graphic.Add(element);
        }
        Color("FillColor",FillColor);Color("StrokeColor",StrokeColor);
        if(LineWidth is{}width)graphic.SetAttributeValue("LineWidth",OfdXml.Number(width));
        if(Alpha is{}alpha)graphic.SetAttributeValue("Alpha",alpha);
        if(Visible is{}visible)graphic.SetAttributeValue("Visible",XmlConvert.ToString(visible));
    }
}
