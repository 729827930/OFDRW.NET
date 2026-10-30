using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Imaging;

internal static class SixtyNinthTests
{
    internal static readonly (string Name,Action Run)[] Cases=
    [ ("Original20 short-subblock interlaced GIFs preserve hand-expected pixels and original hashes",OriginalInterlaceCases) ];

    static void OriginalInterlaceCases()
    {
        var root=Path.Combine(AppContext.BaseDirectory,"Fixtures","Gif","InterlaceCases");
        using var manifest=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"manifest.json")));
        var count=0;
        foreach(var item in manifest.RootElement.GetProperty("cases").EnumerateArray())
        {
            var input=File.ReadAllBytes(Path.Combine(root,item.GetProperty("file").GetString()!));
            if(Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant()!=item.GetProperty("sha256").GetString())throw new Exception("Original GIF changed");
            var actual=GifDecoder.Decode(input);var expected=Convert.FromHexString(item.GetProperty("rgbaHex").GetString()!);
            if(actual.Width!=item.GetProperty("width").GetInt32()||actual.Height!=item.GetProperty("height").GetInt32()||!actual.Rgba.SequenceEqual(expected))throw new Exception("Original interlace pixels differ");
            // These failed reference bytes are retained, never rewritten as the
            // product's expected image. They deliberately remain unequal.
            var java=Convert.FromHexString(item.GetProperty("originalJavaRGBAHex").GetString()!);
            var different=false;
            for(var n=0;n<expected.Length;n+=4)
                different|=java[n+3]!=expected[n+3]||expected[n+3]!=0&&!java.AsSpan(n,3).SequenceEqual(expected.AsSpan(n,3));
            if(!different)throw new Exception("Original Java failure evidence unexpectedly replaced");
            count++;
        }
        if(count!=20)throw new Exception("Expected the exact original20 cases");
    }
}
