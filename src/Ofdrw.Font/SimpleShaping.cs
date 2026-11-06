using System.Globalization;
using System.Text;

namespace Ofdrw.Font;

public sealed record ShapedGlyph(ushort GlyphId, int Utf16Start, int Utf16Length, double Advance, double OffsetX, double OffsetY);
public sealed record ShapedCluster(int Utf16Start,int Utf16Length,int GlyphStart,int GlyphCount,double Advance);
public sealed record ShapedRun(IReadOnlyList<ShapedGlyph> Glyphs, double Advance)
{
    /// <summary>Ordered nonoverlapping source clusters; several glyphs may share one complete source range.</summary>
    public IReadOnlyList<ShapedCluster> Clusters {get;}=Group(Glyphs);
    private static IReadOnlyList<ShapedCluster> Group(IReadOnlyList<ShapedGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);var result=new List<ShapedCluster>();var previous=0;
        for(var i=0;i<glyphs.Count;)
        {
            var first=glyphs[i];if(first.Utf16Start<previous||first.Utf16Length<1||first.Utf16Start>int.MaxValue-first.Utf16Length)throw new InvalidDataException("Invalid ordered source cluster.");
            var end=i+1;var advance=first.Advance;
            while(end<glyphs.Count&&glyphs[end].Utf16Start==first.Utf16Start&&glyphs[end].Utf16Length==first.Utf16Length){advance+=glyphs[end].Advance;end++;}
            result.Add(new(first.Utf16Start,first.Utf16Length,i,end-i,advance));previous=first.Utf16Start+first.Utf16Length;i=end;
        }
        return result.AsReadOnly();
    }
}

public sealed partial class SfntFont
{
    /// <summary>Explicit horizontal Latin/Han subset: Unicode cmap including declared variation sequences, GSUB ccmp then liga and GPOS kern single/pair positioning,
    /// or TrueType version-zero horizontal format-zero kern when GPOS is absent.
    /// No Unicode normalization, locl, marks, BiDi, contextual shaping or font fallback. Clusters use UTF-16 indices.</summary>
    public ShapedRun ShapeSimpleHorizontal(string text, double size, string script = "latn")
        =>ShapeSimpleHorizontal(text,size,script,1000000,out _);

    /// <summary>Same shaping semantics with a caller-bounded OpenType/legacy-kern lookup allowance
    /// (0..1000000). Reports successful lookup work; input decoding, glyph outlines and output
    /// allocation require separate caller budgets. The default overload retains its original limit.</summary>
    public ShapedRun ShapeSimpleHorizontal(string text,double size,string script,int maxLayoutWork,out int layoutWork)
    {
        layoutWork=0;
        if(maxLayoutWork is <0 or >1000000)throw new ArgumentOutOfRangeException(nameof(maxLayoutWork));
        ArgumentNullException.ThrowIfNull(text);
        if (!double.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (text.Length > 16384) throw new InvalidDataException("Shaping text limit exceeded.");
        if (script is not ("latn" or "hani")) throw new NotSupportedException("Simple shaping supports latn/hani only.");
        var glyphs = new List<ShapedGlyph>(); var position = 0;
        while (position < text.Length)
        {
            if (Rune.DecodeFromUtf16(text.AsSpan(position), out var rune, out var consumed) != System.Buffers.OperationStatus.Done)
                throw new ArgumentException("Invalid UTF-16 shaping text.", nameof(text));
            var cp = rune.Value;
            if (!(cp is >= 0x20 and <= 0x24f or >= 0x3000 and <= 0x303f or >= 0x3400 and <= 0x9fff or >= 0xff01 and <= 0xff60 or >= 0xffe0 and <= 0xffe6 or >= 0x20000 and <= 0x323af) ||
                Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control)
                throw new NotSupportedException("Simple shaping does not support this script, combining mark or format character.");
            ushort id;
            if (position + consumed < text.Length && Rune.DecodeFromUtf16(text.AsSpan(position + consumed), out var next, out var nextLength) == System.Buffers.OperationStatus.Done && IsVariationSelector(next.Value))
            {
                id = GetGlyphId(cp, next.Value); consumed += nextLength;
                if (id == 0) throw new NotSupportedException($"Font does not declare variation sequence U+{cp:X} U+{next.Value:X}.");
            }
            else id = GetGlyphId(cp);
            if (id == 0) throw new NotSupportedException($"Font has no glyph for U+{cp:X}.");
            glyphs.Add(new(id, position, consumed, 0, 0, 0)); position += consumed;
        }
        var initialBudget=1000000-maxLayoutWork;var budget = initialBudget;
        var expanded=false;
        if (tables.TryGetValue("GSUB", out var gsub))
            foreach(var feature in new[]{"ccmp","liga"})
            foreach (var lookup in FeatureLookups(gsub, script, feature, ref budget))
            {
                for(var i=0;i<glyphs.Count;)i+=ApplySubstitution(gsub,lookup,glyphs,i,ref budget,ref expanded);
                if(expanded)NormalizeSourceClusters(glyphs,ref budget);
            }
        for (var i = 0; i < glyphs.Count; i++) glyphs[i] = glyphs[i] with { Advance = GetGlyphMetrics(glyphs[i].GlyphId).AdvanceWidth };
        if (tables.TryGetValue("GPOS", out var gpos))
        {
            foreach (var lookup in FeatureLookups(gpos, script, "kern", ref budget))
                for (var i = 0; i < glyphs.Count; i++) if (ApplyPositioning(gpos, lookup, glyphs, i, ref budget)) i++;
        }
        else if (tables.TryGetValue("kern", out var kern))
            ApplyLegacyKerning(kern, glyphs, ref budget);
        var scale = size / UnitsPerEm;
        var result = glyphs.Select(g => g with { Advance = g.Advance * scale, OffsetX = g.OffsetX * scale, OffsetY = g.OffsetY * scale }).ToArray();
        var total = result.Sum(g => g.Advance);
        if (!double.IsFinite(total) || result.Any(g => !double.IsFinite(g.Advance) || !double.IsFinite(g.OffsetX) || !double.IsFinite(g.OffsetY))) throw new ArgumentOutOfRangeException(nameof(size));
        layoutWork=budget-initialBudget;return new(Array.AsReadOnly(result), total);
    }
    private int At((int Offset, int Length) table, int relative, int length)
    { Range(relative, length, table.Length); return checked(table.Offset + relative); }
    private int Word((int Offset, int Length) table, int relative) => U16(At(table, relative, 2));
    private uint Long((int Offset, int Length) table, int relative) => U32(At(table, relative, 4));
    private string Tag((int Offset, int Length) table, int relative) => Encoding.ASCII.GetString(bytes, At(table, relative, 4), 4);
    private IReadOnlyList<int> FeatureLookups((int Offset, int Length) t, string script, string feature, ref int budget)
    {
        if (Long(t, 0) != 0x10000 && Long(t, 0) != 0x10001) throw new InvalidDataException("Invalid OpenType layout version.");
        if (Long(t,0)==0x10001 && Long(t,10)!=0) throw new NotSupportedException("OpenType feature variations are unsupported.");
        var scripts=Word(t,4); var features=Word(t,6); var lookups=Word(t,8);
        var n=Word(t,scripts); budget+=n; if(budget>1000000)throw new InvalidDataException("Shaping feature work limit exceeded."); At(t,scripts+2,n*6); var chosen=-1; var fallback=-1;
        for(var i=0;i<n;i++) { var r=scripts+2+i*6; var tag=Tag(t,r); if(tag==script)chosen=scripts+Word(t,r+4); if(tag=="DFLT")fallback=scripts+Word(t,r+4); }
        var s=chosen>=0?chosen:fallback; if(s<0)return [];
        var langOffset=Word(t,s); if(langOffset==0)return []; var lang=s+langOffset;
        if(Word(t,lang)!=0)throw new InvalidDataException("Reserved LangSys lookupOrder is nonzero.");
        var required=Word(t,lang+2); var count=Word(t,lang+4); At(t,lang+6,count*2);
        var featureCount=Word(t,features); At(t,features+2,featureCount*6); var lookupCount=Word(t,lookups); At(t,lookups+2,lookupCount*2);
        var indices=Enumerable.Range(0,count).Select(i=>Word(t,lang+6+i*2)).ToList(); if(required!=65535)indices.Insert(0,required);
        budget+=count+featureCount+lookupCount; if(budget>1000000)throw new InvalidDataException("Shaping feature work limit exceeded.");
        var result=new SortedSet<int>();
        foreach(var fi in indices)
        {
            if(++budget>1000000)throw new InvalidDataException("Shaping feature work limit exceeded.");
            if(fi>=featureCount)throw new InvalidDataException("Feature index out of range."); var r=features+2+fi*6;
            if(Tag(t,r)!=feature)continue;
            var f=features+Word(t,r+4); if(Word(t,f)!=0)throw new NotSupportedException("Layout feature parameters are unsupported."); var amount=Word(t,f+2); budget+=amount; if(budget>1000000)throw new InvalidDataException("Shaping feature work limit exceeded."); At(t,f+4,amount*2);
            for(var j=0;j<amount;j++) { var li=Word(t,f+4+j*2); if(li>=lookupCount)throw new InvalidDataException("Lookup index out of range."); result.Add(li); }
        }
        return result.Select(i=>lookups+Word(t,lookups+2+i*2)).ToArray();
    }
    private int Coverage((int Offset, int Length) t, int at, ushort glyph, ref int budget, int? requiredCount=null)
    {
        var format=Word(t,at); var count=Word(t,at+2); budget+=count; if(budget>1000000)throw new InvalidDataException("Shaping coverage work limit exceeded.");
        if(format==1)
        {
            if(requiredCount is{}required&&count!=required)throw new InvalidDataException("Single positioning coverage/value count mismatch.");
            At(t,at+4,count*2); var previous=-1; var found=-1;
            for(var i=0;i<count;i++) { var g=Word(t,at+4+i*2); if(g<=previous || g>=GlyphCount)throw new InvalidDataException("Invalid coverage glyphs."); if(g==glyph)found=i; previous=g; } return found;
        }
        if(format==2)
        {
            At(t,at+4,count*6); var previous=-1; var expected=0; var found=-1;
            for(var i=0;i<count;i++) { var r=at+4+i*6; var first=Word(t,r); var last=Word(t,r+2); var index=Word(t,r+4); if(first<=previous || last<first || last>=GlyphCount || index!=expected)throw new InvalidDataException("Invalid coverage ranges."); if(glyph>=first && glyph<=last)found=index+glyph-first; previous=last; expected+=last-first+1; }
            if(requiredCount is{}required&&expected!=required)throw new InvalidDataException("Single positioning coverage/value count mismatch.");
            return found;
        }
        throw new NotSupportedException("Unsupported OpenType coverage format.");
    }
    private IEnumerable<(int Type,int Subtable)> Subtables((int Offset,int Length)t,int lookup,int extension)
    {
        var type=Word(t,lookup); if(Word(t,lookup+2)!=0)throw new NotSupportedException("Simple shaping does not support lookup flags."); var count=Word(t,lookup+4); At(t,lookup+6,count*2);
        for(var i=0;i<count;i++)
        {
            var sub=lookup+Word(t,lookup+6+i*2); var actual=type;
            if(type==extension) { if(Word(t,sub)!=1)throw new InvalidDataException("Invalid extension lookup."); actual=Word(t,sub+2); var offset=Long(t,sub+4); if(offset>int.MaxValue || actual==extension)throw new InvalidDataException("Invalid extension offset/type."); sub=checked(sub+(int)offset); At(t,sub,2); }
            yield return(actual,sub);
        }
    }
    private static void NormalizeSourceClusters(List<ShapedGlyph> g,ref int budget)
    {
        budget+=2*g.Count;if(budget>1000000)throw new InvalidDataException("Shaping cluster work limit exceeded.");
        for(var i=0;i<g.Count;)
        {
            var end=g[i].Utf16Start+g[i].Utf16Length;var j=i+1;
            while(j<g.Count&&g[j].Utf16Start<end){end=Math.Max(end,g[j].Utf16Start+g[j].Utf16Length);j++;}
            for(var k=i;k<j;k++)if(g[k].Utf16Start!=g[i].Utf16Start||g[k].Utf16Length!=end-g[i].Utf16Start)g[k]=g[k]with{Utf16Start=g[i].Utf16Start,Utf16Length=end-g[i].Utf16Start};
            i=j;
        }
    }
    private int ApplySubstitution((int Offset,int Length)t,int lookup,List<ShapedGlyph>g,int index,ref int budget,ref bool expanded)
    {
        foreach(var(type,sub)in Subtables(t,lookup,7))
        {
            if(++budget>1000000)throw new InvalidDataException("Shaping work limit exceeded.");
            if(type is not(1 or 2 or 4))throw new NotSupportedException($"Simple ccmp/liga requires single/multiple/ligature GSUB; encountered type {type}.");
            var format=Word(t,sub); var coverage=Coverage(t,sub+Word(t,sub+2),g[index].GlyphId,ref budget); if(coverage<0)continue;
            if(type==1)
            {
                int id;
                if(format==1)id=unchecked((ushort)(g[index].GlyphId+I16(At(t,sub+4,2))));
                else if(format==2) { var count=Word(t,sub+4); if(coverage>=count)throw new InvalidDataException("Single substitution coverage exceeds count."); At(t,sub+6,count*2); id=Word(t,sub+6+coverage*2); }
                else throw new NotSupportedException("Unsupported single substitution format.");
                if(id>=GlyphCount)throw new InvalidDataException("Substitution glyph exceeds maxp."); g[index]=g[index] with {GlyphId=(ushort)id}; return 1;
            }
            if(type==2)
            {
                if(format!=1)throw new NotSupportedException("Unsupported multiple substitution format.");
                var sequences=Word(t,sub+4);if(coverage>=sequences)throw new InvalidDataException("Multiple substitution coverage exceeds sequence count.");At(t,sub+6,sequences*2);var sequence=sub+Word(t,sub+6+coverage*2);var count=Word(t,sequence);
                if(count is <1 or >256)throw new NotSupportedException("Multiple substitution requires1..256 glyphs; deletion is unsupported.");
                if(g.Count+count-1>16384)throw new InvalidDataException("Shaping output glyph limit exceeds16384.");
                budget+=2*count+g.Count-index;if(budget>1000000)throw new InvalidDataException("Shaping expansion/shift work limit exceeded.");At(t,sequence+2,count*2);
                var replacements=new ShapedGlyph[count];for(var k=0;k<count;k++){var id=Word(t,sequence+2+k*2);if(id>=GlyphCount)throw new InvalidDataException("Substitution glyph exceeds maxp.");replacements[k]=g[index]with{GlyphId=(ushort)id};}
                g[index]=replacements[0];if(count>1)g.InsertRange(index+1,replacements[1..]);expanded=true;return count;
            }
            if(type!=4 || format!=1)throw new NotSupportedException($"Simple ccmp/liga requires single/multiple/ligature GSUB; encountered type {type}.");
            var sets=Word(t,sub+4); if(coverage>=sets)throw new InvalidDataException("Ligature coverage exceeds set count."); At(t,sub+6,sets*2); var set=sub+Word(t,sub+6+coverage*2); var count2=Word(t,set); At(t,set+2,count2*2);
            for(var j=0;j<count2;j++)
            {
                if(++budget>1000000)throw new InvalidDataException("Shaping ligature work limit exceeded.");
                var lig=set+Word(t,set+2+j*2); var id=Word(t,lig); var amount=Word(t,lig+2);
                if(id>=GlyphCount || amount<2 || amount>256)throw new InvalidDataException("Invalid ligature glyph/component count."); At(t,lig+4,(amount-1)*2);
                if(index+amount>g.Count)continue; var matches=true;
                for(var k=1;k<amount;k++) { if(++budget>1000000)throw new InvalidDataException("Shaping work limit exceeded."); if(g[index+k].GlyphId!=Word(t,lig+2+k*2))matches=false; }
                if(!matches)continue;
                if(expanded){budget+=g.Count-index+amount;if(budget>1000000)throw new InvalidDataException("Shaping recomposition/shift work limit exceeded.");}
                g[index]=g[index] with {GlyphId=(ushort)id,Utf16Length=g.Skip(index).Take(amount).Max(a=>a.Utf16Start+a.Utf16Length)-g[index].Utf16Start}; g.RemoveRange(index+1,amount-1); return 1;
            }
        }
            return 1;
    }
    private int Class((int Offset,int Length)t,int at,ushort glyph,ref int budget)
    {
        var format=Word(t,at);
        if(format==1) { var first=Word(t,at+2); var count=Word(t,at+4); At(t,at+6,count*2); return glyph>=first && glyph-first<count?Word(t,at+6+(glyph-first)*2):0; }
        if(format==2) { var count=Word(t,at+2); budget+=count; if(budget>1000000)throw new InvalidDataException("Shaping class work limit exceeded."); At(t,at+4,count*6); var previous=-1; var result=0; for(var i=0;i<count;i++){var r=at+4+i*6;var start=Word(t,r);var end=Word(t,r+2);if(start<=previous||end<start)throw new InvalidDataException("Invalid class ranges.");if(glyph>=start&&glyph<=end)result=Word(t,r+4);previous=end;}return result; }
        throw new NotSupportedException("Unsupported OpenType class format.");
    }
    private int ValueSize(int format)
    { if((format&~15)!=0)throw new NotSupportedException("Device/variation positioning is unsupported.");return System.Numerics.BitOperations.PopCount((uint)format)*2; }
    private void Value((int Offset,int Length)t,int at,int format,List<ShapedGlyph>g,int index)
    {
        var v=g[index]; for(var bit=1;bit<=8;bit*=2)if((format&bit)!=0){var n=I16(At(t,at,2));at+=2;v=bit switch{1=>v with{OffsetX=v.OffsetX+n},2=>v with{OffsetY=v.OffsetY+n},4=>v with{Advance=v.Advance+n},_=>throw new NotSupportedException("Vertical advance adjustments are unsupported.")};}g[index]=v;
    }
    private bool ApplyPositioning((int Offset,int Length)t,int lookup,List<ShapedGlyph>g,int index,ref int budget)
    {
        foreach(var(type,sub)in Subtables(t,lookup,9))
        {
            if(++budget>1000000)throw new InvalidDataException("Shaping work limit exceeded.");
            if(type is not(1 or 2))throw new NotSupportedException("Simple kern requires single/pair GPOS.");
            if(type==2&&index+1>=g.Count)return false;
            var format=Word(t,sub);
            if(type==1)
            {
                if(format is not(1 or 2))throw new NotSupportedException("Unsupported single GPOS format.");
                var valueFormat=Word(t,sub+4);var size=ValueSize(valueFormat);
                var count=format==2?Word(t,sub+6):1;
                var values=sub+(format==2?8:6);At(t,values,count*size);
                var covered=Coverage(t,sub+Word(t,sub+2),g[index].GlyphId,ref budget,format==2?count:null);
                if(covered<0)continue;
                Value(t,values+(format==2?covered*size:0),valueFormat,g,index);
                // A matching zero-format record also consumes this glyph in this
                // lookup. Never apply a second overlapping single subtable.
                return false;
            }
            var coverage=Coverage(t,sub+Word(t,sub+2),g[index].GlyphId,ref budget); if(coverage<0)continue;
            var f1=Word(t,sub+4);var f2=Word(t,sub+6);var size1=ValueSize(f1);var size2=ValueSize(f2); int value=-1;
            if(format==1)
            {
                var sets=Word(t,sub+8);if(coverage>=sets)throw new InvalidDataException("Pair coverage exceeds set count.");At(t,sub+10,sets*2);var set=sub+Word(t,sub+10+coverage*2);var count=Word(t,set);At(t,set+2,count*(2+size1+size2));var previous=-1;
                for(var i=0;i<count;i++){if(++budget>1000000)throw new InvalidDataException("Shaping work limit exceeded.");var r=set+2+i*(2+size1+size2);var second=Word(t,r);if(second<=previous||second>=GlyphCount)throw new InvalidDataException("Invalid pair glyph records.");if(second==g[index+1].GlyphId)value=r+2;previous=second;}
            }
            else if(format==2)
            {
                var c1=Class(t,sub+Word(t,sub+8),g[index].GlyphId,ref budget);var c2=Class(t,sub+Word(t,sub+10),g[index+1].GlyphId,ref budget);var n1=Word(t,sub+12);var n2=Word(t,sub+14);
                if(c1>=n1||c2>=n2)throw new InvalidDataException("Pair class index out of range.");var length=(long)n1*n2*(size1+size2);if(length>int.MaxValue)throw new InvalidDataException("Pair class matrix exceeds limit.");At(t,sub+16,(int)length);value=sub+16+(c1*n2+c2)*(size1+size2);
            }
            else throw new NotSupportedException("Unsupported pair GPOS format.");
            if(value<0)continue; Value(t,value,f1,g,index);Value(t,value+size1,f2,g,index+1);return f2!=0;
        }
        return false;
    }
}
