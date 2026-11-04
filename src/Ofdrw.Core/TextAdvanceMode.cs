namespace Ofdrw.Core;

/// <summary>Missing/empty DeltaX display policy. DeclaredOffsets preserves the
/// model's zero X movement. FontMetrics explicitly selects the pinned AWT
/// renderer's preceding-glyph hmtx/one-em fallback for supported embedded SFNT.
/// It does not reshape text, rewrite declarations or change explicit deltas.</summary>
public enum TextAdvanceMode { DeclaredOffsets=0, FontMetrics=1 }
