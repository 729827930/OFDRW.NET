using System.Text;
using System.Xml;
using Ofdrw.Core;

namespace Ofdrw.Tool;

public sealed record TextMapLimits(int MaxMappings=256,int MaxMapCharacters=65536,int MaxScannedObjects=100000,int MaxScannedCharacters=4*1024*1024,int MaxReplacedCodes=4096,int MaxReplacementCharacters=1024*1024);
public sealed record TextMapResult(int MatchedCodes,int MatchedObjects,int MatchedPages,IReadOnlyList<string> UnmatchedKeys);

public sealed partial class OfdEditor
{
    private OfdEditor(OfdEditor other)
    {
        limits=other.limits;merge=other.merge;modified=other.modified;metadata=other.metadata;preserveNavigation=other.preserveNavigation;
        operations=other.operations;work=other.work;replacementFontBytes=other.replacementFontBytes;
        pages.AddRange(other.pages);attachmentDocuments.AddRange(other.attachmentDocuments);replacementFonts.UnionWith(other.replacementFonts);
    }
    /// <summary>Atomic exact, ordinal TextCode mapping in original host content.
    /// Templates/annotations are excluded, as in upstream ContentExtractor.
    /// A single batch is noncascading; empty/ASCII-blank source codes are skipped.
    /// Mixed pages or prior text edits must first be built and reopened. Unmatched
    /// code nodes retain original spacing. No substring, reflow, fallback or shaping.</summary>
    public TextMapResult ReplaceTextMap(IReadOnlyDictionary<string,string> mapping,IReadOnlyList<int>? pageNumbers=null,bool requireEveryKey=false,TextMapLimits? mapLimits=null)
    {
        ArgumentNullException.ThrowIfNull(mapping);var b=mapLimits??new();
        if(b.MaxMappings is <1 or >4096||b.MaxMapCharacters is <1 or >4*1024*1024||b.MaxScannedObjects is <1 or >1000000||b.MaxScannedCharacters is <1 or >16*1024*1024||b.MaxReplacedCodes is <1 or >16384||b.MaxReplacementCharacters is <1 or >4*1024*1024)throw new ArgumentOutOfRangeException(nameof(mapLimits));
        var map=new Dictionary<string,string>(StringComparer.Ordinal);long mapChars=0;
        foreach(var pair in mapping)
        {
            if(map.Count>=b.MaxMappings)throw new InvalidDataException("Text map entry budget exceeded.");
            if(pair.Key==null||pair.Value==null)throw new ArgumentException("Text map keys and values must not be null.");
            mapChars+=(long)pair.Key.Length+pair.Value.Length;if(mapChars>b.MaxMapCharacters)throw new InvalidDataException("Text map character budget exceeded.");
            XmlConvert.VerifyXmlChars(pair.Key);XmlConvert.VerifyXmlChars(pair.Value);
            if(!map.TryAdd(pair.Key,pair.Value))throw new ArgumentException("Duplicate ordinal text map key.");
        }
        if(pageNumbers?.Count>merge.MaxPages)throw new ArgumentException("Text map page selection budget exceeded.");
        var numbers=pageNumbers?.ToArray()??Enumerable.Range(1,pages.Count).ToArray();
        if(numbers.Length>merge.MaxPages||numbers.Distinct().Count()!=numbers.Length)throw new ArgumentException("Text map page selection must be bounded and unique.");
        foreach(var n in numbers)_=Index(n);
        if(map.Count==0||numbers.Length==0)
        {if(requireEveryKey&&map.Count!=0)throw new InvalidDataException("Required text map keys cannot match an empty selection.");return new(0,0,0,Array.AsReadOnly(map.Keys.ToArray()));}
        var stage=new OfdEditor(this);var found=new HashSet<string>(StringComparer.Ordinal);var matched=0;var changedObjects=0;var changedPages=0;long scannedObjects=0,scannedChars=0,newChars=0;
        foreach(var number in numbers)
        {
            var index=stage.Index(number);var page=stage.pages[index];var composition=stage.Composition(page);
            if(composition.Pieces.Count!=1||composition.Pieces[0].TextReplacements is{Count:>0})throw new NotSupportedException("Text mapping after mixed scenes or prior text edits requires Build/reopen first.");
            var objects=page.Reader.GetPage(page.Number,page.Document).Objects;var pageChanged=false;
            if(objects.Count>b.MaxScannedObjects-scannedObjects)throw new InvalidDataException("Text map object scan budget exceeded.");scannedObjects+=objects.Count;stage.Charge(objects.Count+1);
            for(var ordinal=0;ordinal<objects.Count;ordinal++)
            {
                var graphic=objects[ordinal];if(graphic.Name!=OfdXml.Namespace+"TextObject")continue;
                var codes=graphic.ToXml().Elements(OfdXml.Namespace+"TextCode").ToArray();
                if(codes.Length>stage.limits.MaxTextCodes)throw new InvalidDataException("Text map source TextCode budget exceeded.");
                var texts=new string[codes.Length];var selected=new HashSet<int>();
                for(var i=0;i<codes.Length;i++)
                {
                    var old=codes[i].Value;if(old.Length>b.MaxScannedCharacters-scannedChars)throw new InvalidDataException("Text map character scan budget exceeded.");scannedChars+=old.Length;stage.Charge(old.Length);
                    texts[i]=old;if(old.All(c=>c<=0x20)||!map.TryGetValue(old,out var value))continue;
                    if(matched>=b.MaxReplacedCodes||value.Length>b.MaxReplacementCharacters-newChars)throw new InvalidDataException("Text map replacement budget exceeded.");
                    matched++;newChars+=value.Length;selected.Add(i);texts[i]=value;found.Add(old);
                }
                if(selected.Count==0)continue;
                stage.ReplaceMappedObject(number,graphic,ordinal,texts,selected,objects.Count);changedObjects++;pageChanged=true;
            }
            if(pageChanged)changedPages++;
        }
        var missing=map.Keys.Where(k=>!found.Contains(k)).ToArray();
        if(requireEveryKey&&missing.Length!=0)throw new InvalidDataException("One or more required text map keys did not match a nonblank complete source TextCode.");
        pages.Clear();pages.AddRange(stage.pages);operations=stage.operations;work=stage.work;replacementFontBytes=stage.replacementFontBytes;replacementFonts.Clear();replacementFonts.UnionWith(stage.replacementFonts);
        return new(matched,changedObjects,changedPages,Array.AsReadOnly(missing));
    }
    private void ReplaceMappedObject(int number,GraphicObject graphic,int ordinal,IReadOnlyList<string> texts,IReadOnlySet<int> selected,int objectCount)
    {
        if(selected.Sum(i=>(long)texts[i].Length)>limits.MaxTextCharacters)throw new InvalidDataException("Mapped object replacement character budget exceeded.");
        var index=Index(number);var page=pages[index];var id=TextReplacement.ValidateSource(graphic,true,limits.MaxTextCodes,texts.Count);var catalog=page.Reader.GetPageResources(page.Number,page.Document);
        var font=catalog.ResolveEmbeddedFont(id).Font;var fresh=!replacementFonts.Contains(font);
        if(fresh&&(replacementFonts.Count>=limits.MaxFonts||font.DataLength>limits.MaxFontBytes-replacementFontBytes))throw new InvalidDataException("Replacement font cache limit exceeded.");
        var measured=TextReplacement.Measure(graphic,texts,font,Math.Max(0,limits.MaxOperationWork-work-objectCount-1),selected);
        var result=Composition(page).ReplaceText(ordinal,measured.Replacement);ApplyComposition(index,page,result,objectCount+1+measured.Work);
        if(fresh){replacementFonts.Add(font);replacementFontBytes+=font.DataLength;}
    }
}
