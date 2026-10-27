namespace Ofdrw.Core;

public readonly record struct Point
{
    public double X { get; }
    public double Y { get; }
    public Point(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentOutOfRangeException(nameof(x));
        (X, Y) = (x, y);
    }
    public static Point Parse(string text)
    {
        var values = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(OfdXml.ParseNumber).ToArray();
        if (values.Length != 2) throw new FormatException("ST_Pos requires two numbers.");
        return new(values[0], values[1]);
    }
    public override string ToString() => $"{OfdXml.Number(X)} {OfdXml.Number(Y)}";
}

/// <summary>OFD [a b c d e f], with column-vector mapping x'=a*x+c*y+e, y'=b*x+d*y+f.</summary>
public readonly record struct AffineMatrix
{
    public double A { get; }
    public double B { get; }
    public double C { get; }
    public double D { get; }
    public double E { get; }
    public double F { get; }
    public static AffineMatrix Identity => new(1, 0, 0, 1, 0, 0);
    public AffineMatrix(double a, double b, double c, double d, double e, double f)
    {
        foreach (var value in new[] { a, b, c, d, e, f })
            if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(a), "Matrix values must be finite.");
        (A, B, C, D, E, F) = (a, b, c, d, e, f);
    }
    public Point Transform(Point point) => new(A * point.X + C * point.Y + E, B * point.X + D * point.Y + F);
    /// <summary>Apply this matrix first, then the supplied matrix.</summary>
    public AffineMatrix Then(AffineMatrix next) => new(
        next.A * A + next.C * B, next.B * A + next.D * B,
        next.A * C + next.C * D, next.B * C + next.D * D,
        next.A * E + next.C * F + next.E, next.B * E + next.D * F + next.F);
    public static AffineMatrix Parse(string text)
    {
        var values = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(OfdXml.ParseNumber).ToArray();
        if (values.Length != 6) throw new FormatException("CTM requires six numbers.");
        return new(values[0], values[1], values[2], values[3], values[4], values[5]);
    }
    public override string ToString() => string.Join(' ', new[] { A, B, C, D, E, F }.Select(OfdXml.Number));
}

public sealed record PageArea(Box? PhysicalBox = null, Box? ApplicationBox = null, Box? ContentBox = null, Box? BleedBox = null)
{
    public Box? EffectiveBox => PhysicalBox ?? ApplicationBox ?? ContentBox;
    internal void Validate()
    {
        PhysicalBox?.Validate(); ApplicationBox?.Validate(); ContentBox?.Validate(); BleedBox?.Validate();
    }
    internal System.Xml.Linq.XElement ToElement(string name)
    {
        Validate();
        return OfdXml.Element(name,
            PhysicalBox is null ? null : OfdXml.Element("PhysicalBox", PhysicalBox),
            ApplicationBox is null ? null : OfdXml.Element("ApplicationBox", ApplicationBox),
            ContentBox is null ? null : OfdXml.Element("ContentBox", ContentBox),
            BleedBox is null ? null : OfdXml.Element("BleedBox", BleedBox));
    }
    internal static PageArea? Parse(System.Xml.Linq.XElement? element)
    {
        if (element is null) return null;
        Box? Read(string name) => element.Element(OfdXml.Namespace + name) is { } e ? Box.Parse(e.Value) : null;
        return new(Read("PhysicalBox"), Read("ApplicationBox"), Read("ContentBox"), Read("BleedBox"));
    }
}

public enum LayerType { Background = 1, Body = 3, Foreground = 5 }
public sealed record TemplateDefinition(OfdId Id, string BaseLocation, LayerType Order = LayerType.Background, string? Name = null);
public sealed record TemplateReference(OfdId Id, LayerType? Order = null);
