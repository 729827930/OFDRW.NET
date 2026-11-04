using Ofdrw.Core;
internal static class TextAdvanceArguments
{
    internal static TextAdvanceMode Parse(string value)=>value switch
    {"declared"=>TextAdvanceMode.DeclaredOffsets,"font"=>TextAdvanceMode.FontMetrics,_=>throw new ArgumentException("Missing DeltaX mode must be declared or font.")};
}
