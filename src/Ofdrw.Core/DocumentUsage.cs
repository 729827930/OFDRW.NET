using System.Text.Json.Serialization;

namespace Ofdrw.Core;

/// <summary>OFD document classification. EMagzine retains the upstream spelling.</summary>
public enum DocumentUsage { Normal, EBook, ENewsPaper, EMagzine }

public static class DocumentUsages
{
    /// <summary>Matches pinned Java DocUsage.getInstance: Java trim, case-insensitive names,
    /// and Normal for null/empty/unknown values. This declares a category, not permissions.</summary>
    public static DocumentUsage GetInstance(string? value) => TryParse(value,out var usage)?usage:DocumentUsage.Normal;

    /// <summary>Recognizes the four upstream names. Unlike GetInstance, reports unknown values.</summary>
    public static bool TryParse(string? value,out DocumentUsage usage)
    {
        usage=DocumentUsage.Normal;if(value is null)return false;
        var span=value.AsSpan();var first=0;var end=span.Length;
        // String.trim() removes UTF16 code units <=0x20, not all Unicode whitespace.
        while(first<end&&span[first]<=0x20)first++;
        while(end>first&&span[end-1]<=0x20)end--;
        span=span[first..end];
        foreach(var candidate in Enum.GetValues<DocumentUsage>())
        {
            var name=candidate.ToString();if(span.Length!=name.Length)continue;var same=true;
            for(var i=0;i<name.Length;i++)if(Fold(span[i])!=Fold(name[i])){same=false;break;}
            if(same){usage=candidate;return true;}
        }
        return false;
    }
    // Exhaustively checked against the tested JDK's single-BMP-character
    // equalsIgnoreCase classes for every ASCII letter used by the four names.
    private static char Fold(char c) => c switch
    {
        >= 'a' and <= 'z'=>(char)(c-32),
        '\u212a'=>'K', '\u017f'=>'S', '\u0130' or '\u0131'=>'I', _=>c
    };
}

public sealed partial record DocumentInfo
{
    /// <summary>Exact optional XML text. Unknown values are retained, while EffectiveDocUsage
    /// follows the upstream Normal fallback. Null preserves an absent element.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? DocUsage {get;init;}
    [JsonIgnore] public DocumentUsage EffectiveDocUsage=>DocumentUsages.GetInstance(DocUsage);
    /// <summary>Typed upstream setter semantics: null writes an explicit Normal declaration.
    /// This returns a record copy; assigning the raw property null instead preserves absence.</summary>
    public DocumentInfo WithDocUsage(DocumentUsage? usage)
    {
        if(usage is{}value&&!Enum.IsDefined(value))throw new ArgumentOutOfRangeException(nameof(usage));
        return this with{DocUsage=(usage??DocumentUsage.Normal).ToString()};
    }
}
