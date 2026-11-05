using Ofdrw.Core;

internal static class ImageSourceArguments
{
    internal static ImageSourceMode Parse(string value)=>value switch
    {
        "primary"=>ImageSourceMode.Primary,
        "substitution"=>ImageSourceMode.PreferSubstitution,
        _=>throw new ArgumentException("Image source must be primary or substitution.")
    };
}
