using System.Text;

namespace Ofdrw.Font;

public sealed record FontNameReadLimits(int MaxRecords=4096,int MaxCharacters=65536,int MaxLanguageTags=256,
    int MaxStringCharacters=4096,int MaxTagCharacters=128);
public sealed record FontNameRecord(ushort PlatformId,ushort EncodingId,ushort LanguageId,ushort NameId,string Text,string? LanguageTag);

public sealed partial class SfntFont
{
    /// <summary>All requested Unicode name records in source order, without locale preference,
    /// trimming, normalization or legacy-codepage guessing. Supports name formats0/1;
    /// platform0 encodings0..6 and Windows encodings0/1/10 use strict UTF16BE.
    /// Optional aggregate charging occurs before record visits/string allocation, including failures.
    /// Identical duplicate keys are retained; conflicting Unicode keys reject.</summary>
    public IReadOnlyList<FontNameRecord> GetUnicodeNames(ushort nameId,FontNameReadLimits? limits=null,Action<int,int,long>? aggregateCharge=null)
    {
        var l=limits??new();
        if(l.MaxRecords is<0 or>4096||l.MaxCharacters is<0 or>1048576||l.MaxLanguageTags is<0 or>256||l.MaxStringCharacters is<1 or>4096||l.MaxTagCharacters is<1 or>128)throw new ArgumentOutOfRangeException(nameof(limits));
        if(!tables.TryGetValue("name",out var table))return Array.Empty<FontNameRecord>();
        if(table.Length<6)throw new InvalidDataException("Truncated font name header.");
        var format=U16(table.Offset);var count=U16(table.Offset+2);var storage=U16(table.Offset+4);
        if(format>1)throw new NotSupportedException("Only font name table formats0/1 are supported.");
        if(count>l.MaxRecords)throw new InvalidDataException("Font Unicode name record budget exceeded.");
        Range(6,count*12,table.Length);var directory=6+count*12;
        var tags=0;
        if(format==1){Range(directory,2,table.Length);tags=U16(table.Offset+directory);if(tags>l.MaxLanguageTags)throw new InvalidDataException("Font name language-tag budget exceeded.");Range(directory+2,tags*4,table.Length);directory+=2+tags*4;}
        if(storage<directory)throw new InvalidDataException("Font name string storage overlaps metadata.");Range(storage,0,table.Length);
        // Reserve the complete scan and tag-reference array before allocating metadata.
        // Failed decoding still consumes the already admitted visits/work.
        aggregateCharge?.Invoke(count+tags,0,6L+12L*count+5L*tags);
        int characters=0;var strict=new UnicodeEncoding(true,false,true);
        string Decode(int offset,int bytes,int maximum)
        {
            if(bytes%2!=0||bytes/2>maximum)throw new InvalidDataException("Invalid font Unicode name string length.");
            Range(storage+offset,bytes,table.Length);var chars=bytes/2;
            if(chars>l.MaxCharacters-characters)throw new InvalidDataException("Font Unicode name character budget exceeded.");
            aggregateCharge?.Invoke(0,chars,bytes+1L);characters+=chars;
            try{return strict.GetString(this.bytes,table.Offset+storage+offset,bytes);}
            catch(DecoderFallbackException e){throw new InvalidDataException("Malformed font Unicode name string.",e);}
        }
        var languageTags=new string[tags];
        for(var i=0;i<tags;i++)
        {
            var at=table.Offset+6+count*12+2+i*4;var tag=Decode(U16(at+2),U16(at),l.MaxTagCharacters);
            if(tag.Length==0||tag[0]=='-'||tag[^1]=='-'||tag.Contains("--",StringComparison.Ordinal)||tag.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-'))throw new InvalidDataException("Invalid font language-tag syntax.");languageTags[i]=tag;
        }
        var result=new List<FontNameRecord>();var keys=new Dictionary<(ushort,ushort,ushort),string>();
        for(var i=0;i<count;i++)
        {
            var at=table.Offset+6+i*12;var platform=U16(at);var encoding=U16(at+2);var language=U16(at+4);var id=U16(at+6);var length=U16(at+8);var offset=U16(at+10);
            Range(storage+offset,length,table.Length);
            if(id!=nameId||!(platform==0&&encoding<=6||platform==3&&encoding is 0 or 1 or 10))continue;
            if(language>=0x8000&&(format!=1||language-0x8000>=tags))throw new InvalidDataException("Font name references a missing language tag.");
            var text=Decode(offset,length,l.MaxStringCharacters);var key=(platform,encoding,language);
            if(keys.TryGetValue(key,out var old)&&old!=text)throw new InvalidDataException("Conflicting duplicate font Unicode name key.");keys[key]=text;
            result.Add(new(platform,encoding,language,id,text,language>=0x8000?languageTags[language-0x8000]:null));
        }
        return result.AsReadOnly();
    }
}
