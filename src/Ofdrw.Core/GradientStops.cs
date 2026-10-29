using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One explicit normalized color knot. Stops are interpolated in unprofiled RGB8.</summary>
public sealed record GradientStop(double Position, OfdColor Color);
public sealed record ResolvedGradientStop(double Position, Rgba Color);

/// <summary>Finite, immutable piecewise-linear Direct color ramp. No alpha interpolation.</summary>
public sealed class ResolvedColorRamp
{
    public IReadOnlyList<ResolvedGradientStop> Stops {get;}
    public ResolvedColorRamp(IEnumerable<ResolvedGradientStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);var items=stops.Take(GradientStops.MaxStops+1).ToArray();
        GradientStops.ValidatePositions(items.Select(s=>s is null?double.NaN:s.Position).ToArray());
        if(items.Any(s=>s.Color.Alpha!=255))throw new NotSupportedException("Gradient knots require opaque colors.");
        Stops=Array.AsReadOnly(items);
    }
    internal void Sample(double t,out double red,out double green,out double blue)
    {
        // At most four comparisons for the selected16-knot bound. No sample allocation.
        var lo=0;var hi=Stops.Count-1;
        while(hi-lo>1){var mid=(lo+hi)/2;if(t<Stops[mid].Position)hi=mid;else lo=mid;}
        var a=Stops[lo];var b=Stops[hi];var f=(t-a.Position)/(b.Position-a.Position);
        red=a.Color.Red+(b.Color.Red-a.Color.Red)*f;green=a.Color.Green+(b.Color.Green-a.Color.Green)*f;blue=a.Color.Blue+(b.Color.Blue-a.Color.Blue)*f;
    }
}

internal static class GradientStops
{
    internal const int MaxStops=16;
    internal static void ValidatePositions(IReadOnlyList<double> positions)
    {
        if(positions.Count is <2 or >MaxStops)throw new NotSupportedException("Direct paint supports2..16color knots.");
        if(positions[0]!=0||positions[^1]!=1)throw new NotSupportedException("Direct paint knots must start at0 and end at1.");
        for(var i=0;i<positions.Count;i++)
            if(!double.IsFinite(positions[i])||positions[i]<0||positions[i]>1||i>0&&positions[i]-positions[i-1]<1e-6)throw new NotSupportedException("Gradient positions require strictly increasing bounded intervals of at least1e-6.");
    }
    internal static IReadOnlyList<GradientStop> Snapshot(IEnumerable<GradientStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);var items=stops.Take(MaxStops+1).ToArray();
        ValidatePositions(items.Select(s=>s is null?double.NaN:s.Position).ToArray());
        foreach(var stop in items)
        {
            var color=stop.Color;ArgumentNullException.ThrowIfNull(color);
            if(!color.IsBasic||color.Values is not{Count:3}||color.Index!=null||color.Alpha!=255||color.Values.Any(v=>v is <0 or >255))throw new NotSupportedException("Gradient knots require opaque direct RGB8 triples.");
        }
        return Array.AsReadOnly(items);
    }
    internal static IReadOnlyList<GradientStop> Parse(XElement paint,XElement outer)
    {
        var segments=paint.Elements().Take(MaxStops+1).ToArray();
        if(segments.Length is <2 or >MaxStops)throw new NotSupportedException("Direct paint supports2..16color knots.");
        // Preserve the previously enforced two-stop budget; multi-stop XML has a separate finite bound.
        var cost=CompositeGraphicUnit.Measure(outer);var two=segments.Length==2;
        if(cost.Nodes>(two?32:72)||cost.Characters>(two?8192:16384))throw new InvalidDataException("Gradient paint XML limit exceeded.");
        var values=new GradientStop[segments.Length];
        for(var i=0;i<segments.Length;i++)
        {
            var segment=segments[i];OfdNavigation.Check(segment,"Segment","Position","Color");
            if(segment.Elements().Count()!=1)throw new InvalidDataException("A gradient Segment requires one Color.");
            var position=segment.Attribute("Position")is{}p?OfdXml.ParseNumber(p.Value):two?i:throw new NotSupportedException("Every multi-stop Position must be explicit.");
            var value=segment.Elements().Single();OfdNavigation.Check(value,"Color","Value ColorSpace Alpha","");values[i]=new(position,OfdColor.Parse(value));
        }
        return Snapshot(values);
    }
    internal static IEnumerable<XElement> Xml(IReadOnlyList<GradientStop> stops)=>stops.Select(s=>OfdXml.Element("Segment",new XAttribute("Position",OfdXml.Number(s.Position)),s.Color.ToXml("Color")));
}
