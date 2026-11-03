namespace Ofdrw.Graphics;

/// <summary>Exact-boundary ownership for native PathObject pen contours only.
/// Neither choice is a normative OFD/Java pixel-equivalence guarantee.</summary>
public enum StrokeBoundaryRule
{
    /// <summary>Existing device-axis half-open rule, retained by all old APIs.</summary>
    DeviceSpace,
    /// <summary>Opt-in source-axis ownership follows CTM. Quarter-turn editing
    /// retains the source pen boundary, but baking CTM into path coordinates can
    /// change exact-boundary pixels. Text, fill and clip rules do not change.</summary>
    SourceSpace
}
