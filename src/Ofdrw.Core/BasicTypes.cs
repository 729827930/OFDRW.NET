using System.Globalization;

namespace Ofdrw.Core;

/// <summary>ST_Box rectangle, in millimetres. Invalid geometry is rejected at construction.</summary>
public readonly record struct Box
{
    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }
    public static Box A4 => new(0, 0, 210, 297);

    public Box(double x, double y, double width, double height)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Box coordinates must be finite and dimensions positive.");
        (X, Y, Width, Height) = (x, y, width, height);
    }

    public static Box Parse(string value)
    {
        var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 4) throw new FormatException("ST_Box requires four numbers.");
        return new Box(OfdXml.ParseNumber(parts[0]), OfdXml.ParseNumber(parts[1]), OfdXml.ParseNumber(parts[2]), OfdXml.ParseNumber(parts[3]));
    }

    public void Validate() => _ = new Box(X, Y, Width, Height);

    public override string ToString() => $"{OfdXml.Number(X)} {OfdXml.Number(Y)} {OfdXml.Number(Width)} {OfdXml.Number(Height)}";
}

/// <summary>ST_ID / ST_RefID: a positive unsigned object identifier. MaxUnitID may separately be zero.</summary>
public readonly record struct OfdId
{
    public uint Value { get; }
    public OfdId(uint value)
    {
        ArgumentOutOfRangeException.ThrowIfZero(value);
        Value = value;
    }
    public static OfdId Parse(string value) => new(uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture));
    public void Validate() => ArgumentOutOfRangeException.ThrowIfZero(Value);
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
