using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

internal sealed record PdfPlacedGlyph(ushort Id,string Text,double X,double Y,double? SearchWidth=null);
internal sealed record PdfTextRun(SfntFont Font,double Size,double HorizontalScale,IReadOnlyList<PdfPlacedGlyph> Glyphs,int CharDirection=0)
{internal int ReadDirection{get;init;}};

internal sealed class PdfFonts(PdfFile file, Action<long> charge,TextAdvanceMode textAdvances=TextAdvanceMode.DeclaredOffsets)
{
    private readonly HashSet<SfntFont> fonts=[];
    private readonly Dictionary<(SfntFont,ushort),GlyphOutline> outlines=[];
    private sealed record GlyphProgram(int Id,double Width,double XMin,double YMin,double XMax,double YMax);
    private readonly Dictionary<(SfntFont,ushort),GlyphProgram> programs=[];
    private readonly Dictionary<(SfntFont,ushort,bool),(string Name,int Id)> outlineForms=[];
    private readonly Dictionary<(SfntFont,ushort,string),(FontGroup Group,int Code)> codes=[];
    private readonly List<FontGroup> groups=[];
    private readonly Dictionary<(SfntFont Font,ushort Glyph,string Text,int Direction,double Scale),(FontGroup Group,int Code)> orientedCodes=[];
    private readonly Dictionary<(SfntFont Font,ushort Glyph,int Direction,double Scale),GlyphProgram> orientedPrograms=[];
    private readonly Dictionary<(SfntFont Font,int Direction,double Scale),FontGroup> orientedGroups=[];
    private readonly Dictionary<(SfntFont Font,ushort Glyph,string Text,int Reading,int Character,double Scale),(FontGroup Group,int Code)> readingCodes=[];
    private readonly Dictionary<(SfntFont Font,ushort Glyph,int Reading,int Character,double Scale),GlyphProgram> readingPrograms=[];
    private readonly Dictionary<(SfntFont Font,int Reading,int Character,double Scale),FontGroup> readingGroups=[];
    private const int MaxFontGroups=256;
    private long fontBytes;
    private int outlineCommands,glyphInstances;
    internal IReadOnlyList<(string Name,int Id)> Resources=>groups.Select(g=>(g.Name,g.Id)).ToArray();
    internal IEnumerable<(string Name,int Id)> OutlineResources=>outlineForms.Values;
    internal IEnumerable<string> Notices()
    {
        foreach(var font in fonts)
        {
            var text=new StringBuilder();foreach(var id in new ushort[]{0,1,6,13,14})if(font.GetUnicodeName(id)is{}value)text.Append($"name{id}: {value}").Append('\n');
            var declaration=font.GetUnicodeName(13)??"";
            if(declaration.Contains("SIL Open Font License",StringComparison.OrdinalIgnoreCase) && declaration.Replace(" ","").Replace("\r","").Replace("\n","").Replace("\t","").Contains("Version1.1",StringComparison.OrdinalIgnoreCase))
            {
                using var stream=typeof(PdfFonts).Assembly.GetManifestResourceStream("Ofdrw.Converter.Licenses.OFL-1.1.txt")??throw new InvalidOperationException("Missing bundled OFL notice.");
                using var reader=new StreamReader(stream,Encoding.UTF8);text.Append(reader.ReadToEnd()).Append('\n');
            }
            yield return text.ToString();
        }
    }
    private sealed class FontGroup(SfntFont font,string name,int id,int direction=0)
    {
        internal readonly SfntFont Font=font;
        internal readonly int Direction=direction;
        internal readonly string Name=name;
        internal readonly int Id=id;
        internal readonly List<(int Proc,string Text,double Width)> Chars=[];
        internal double XMin,YMin,XMax,YMax;
    }
    internal PdfTextRun Layout(ResourceCatalog resources,XElement xml)
    {
        var id=OfdId.Parse(xml.RequireAttribute("Font"));var font=resources.ResolveEmbeddedFont(id).Font;
        if(!fonts.Contains(font))
        {
            if(fonts.Count>=32)throw new InvalidDataException("PDF font count limit exceeded.");
            if(font.DataLength>64*1024*1024-fontBytes)throw new InvalidDataException("PDF font byte limit exceeded.");fontBytes+=font.DataLength;
            if(!font.CanEmbedOutlines || (font.EmbeddingFlags!.Value&0x0100)!=0)throw new NotSupportedException("PDF outline subsets require permitted OS/2 outline embedding and subsetting flags; caller must hold font rights.");
            fonts.Add(font);
        }
        var size=OfdXml.ParseNumber(xml.RequireAttribute("Size"));if(size<=0)throw new InvalidDataException("Invalid PDF text size.");
        var horizontal=xml.Attribute("HScale")is{}hs?OfdXml.ParseNumber(hs.Value):1;if(horizontal<1e-6||horizontal>100)throw new NotSupportedException("PDF horizontal scale outside1e-6..100.");
        var direction=TextOrientation.Parse((string?)xml.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"));
        var all=new StringBuilder();var scalars=new List<(Rune Rune,int Start,int Length,double X,double Y,int CodeStart,bool AutomaticX)>();double originX=0,originY=0;
        foreach(var code in xml.Elements(OfdXml.Namespace+"TextCode"))
        {
            PdfExporter.Check(code,"X Y DeltaX DeltaY","");
            if(code.Attribute("X")is{}cx)originX=OfdXml.ParseNumber(cx.Value);if(code.Attribute("Y")is{}cy)originY=OfdXml.ParseNumber(cy.Value);
            if(code.Value.Length>32768-all.Length)throw new InvalidDataException("PDF TextCode UTF16 length limit exceeded.");
            var runes=code.Value.EnumerateRunes().ToArray();if(scalars.Count+runes.Length>16384)throw new InvalidDataException("PDF text glyph limit exceeded.");
            var dx=Deltas((string?)code.Attribute("DeltaX"),runes.Length);var dy=Deltas((string?)code.Attribute("DeltaY"),runes.Length);double x=originX,y=originY;
            var codeStart=scalars.Count;var automaticX=textAdvances==TextAdvanceMode.FontMetrics&&string.IsNullOrWhiteSpace((string?)code.Attribute("DeltaX"));
            foreach(var(i,rune)in runes.Select((r,i)=>(i,r))){var offset=all.Length;all.Append(rune.ToString());scalars.Add((rune,offset,rune.Utf16SequenceLength,x,y,codeStart,automaticX));if(i+1<runes.Length){x+=dx[i];y+=dy[i];}}
        }
        var maps=TextGlyphMappings.Read(xml,font.GlyphCount,charge);
        var used=new HashSet<int>();var glyphs=new List<PdfPlacedGlyph>();var text=all.ToString();var previousCode=-1;var outputOrdinal=0;var automaticPosition=0d;ushort previousGlyph=0;
        for(var i=0;i<scalars.Count;i++)
        {
            var scalar=scalars[i];var gid=font.GetGlyphId(scalar.Rune.Value);var length=scalar.Length;
            if(maps.TryGetValue(scalar.Start,out var map))
            {
                used.Add(scalar.Start);gid=map.Glyph;length=map.Length;var end=scalar.Start+length;
                while(i+1<scalars.Count&&scalars[i+1].Start<end){if(maps.ContainsKey(scalars[i+1].Start))throw new InvalidDataException("Overlapping PDF CGTransforms.");i++;}
                if(scalars[i].Start+scalars[i].Length!=end)throw new InvalidDataException("PDF CGTransform splits a Unicode scalar.");
                if(map.Expansion is{}expansion)
                {
                    if(direction!=0||TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"))!=0)throw new NotSupportedException("Expanded scalar requires horizontal directions.");
                    map.ExpansionAdvance(id=>font.GetGlyphMetrics(id).AdvanceWidth*(size/font.UnitsPerEm)*horizontal,charge);var width=expansion.Sum(id=>(double)font.GetGlyphMetrics(id).AdvanceWidth);
                    for(var k=0;k<expansion.Count;k++){charge(1);if(++glyphInstances>100000)throw new InvalidDataException("PDF document glyph-instance limit exceeded.");var offset=map.ExpansionOffsets![k];var px=scalar.X+offset.X;var py=scalar.Y+offset.Y;if(!double.IsFinite(px)||!double.IsFinite(py)||Math.Abs(px)>1e9||Math.Abs(py)>1e9)throw new InvalidDataException("Expanded glyph coordinate exceeds budget.");glyphs.Add(new(expansion[k],k==0?text.Substring(scalar.Start,length):"",px,py,k==0?width:null));}continue;
                }
            }
            else if(gid==0)throw new NotSupportedException($"PDF embedded font has no glyph for U+{scalar.Rune.Value:X}.");
            if(scalar.CodeStart!=previousCode){previousCode=scalar.CodeStart;outputOrdinal=0;automaticPosition=scalar.X;}
            if(scalar.AutomaticX&&outputOrdinal>0)
            {
                charge(1);var advance=font.GetGlyphMetrics(previousGlyph).AdvanceWidth;var step=advance==0?size:advance/(double)font.UnitsPerEm*size;var next=automaticPosition+step;
                if(!double.IsFinite(next)||Math.Abs(next)>1e9||step<=0||next<=automaticPosition)throw new InvalidDataException("PDF automatic text X advance did not remain bounded and distinct.");automaticPosition=next;
            }
            // Deltas address the output glyph sequence, not consumed source units.
            // Keep source start/length for ToUnicode; only coordinates use this prefix.
            var position=scalars[scalar.CodeStart+outputOrdinal++];
            if(++glyphInstances>100000)throw new InvalidDataException("PDF document glyph-instance limit exceeded.");
            glyphs.Add(new(gid,text.Substring(scalar.Start,length),scalar.AutomaticX?automaticPosition:position.X,position.Y));previousGlyph=gid;
        }
        if(used.Count!=maps.Count)throw new InvalidDataException("PDF CGTransform position is not a scalar boundary.");return new(font,size,horizontal,glyphs.AsReadOnly(),direction){ReadDirection=TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"))};
    }
    internal GlyphOutline Outline(SfntFont font,ushort id)
    {
        if(outlines.TryGetValue((font,id),out var outline))return outline;
        if(outlines.Count>=4096)throw new InvalidDataException("PDF unique glyph limit exceeded.");outline=font.GetOutline(id);charge(outline.DecodingWork);outlineCommands+=outline.Commands.Count;
        if(outlineCommands>500000)throw new InvalidDataException("PDF cached outline limit exceeded.");outlines.Add((font,id),outline);return outline;
    }
    private GlyphProgram Program(SfntFont font,ushort id)
    {
        if(!programs.TryGetValue((font,id),out var program))
        {
            var outline=Outline(font,id);var builder=new StringBuilder();var width=font.GetGlyphMetrics(id).AdvanceWidth;
            var values=outline.Commands.SelectMany(c=>c.Values.Select((v,i)=>(Value:v,X:i%2==0))).ToArray();charge(values.Length);
            var xmin=values.Where(v=>v.X).Select(v=>v.Value).DefaultIfEmpty(0).Min();var xmax=values.Where(v=>v.X).Select(v=>v.Value).DefaultIfEmpty(0).Max();
            var ymin=values.Where(v=>!v.X).Select(v=>v.Value).DefaultIfEmpty(0).Min();var ymax=values.Where(v=>!v.X).Select(v=>v.Value).DefaultIfEmpty(0).Max();
            builder.AppendLine($"{PdfFile.Number(width)} 0 d0");
            if(outline.Commands.Count>0){PdfExporter.AppendPath(builder,new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray()))));builder.AppendLine("f");}
            charge(builder.Length);program=new(file.Stream("",builder.ToString()),width,xmin,ymin,xmax,ymax);programs.Add((font,id),program);
        }
        return program;
    }
    private readonly Dictionary<(SfntFont,ushort,string,double),(FontGroup Group,int Code)> clusterCodes=[];
    private (string Font,int Code) RegisterCluster(SfntFont font,PdfPlacedGlyph glyph,double width)
    {
        var key=(font,glyph.Id,glyph.Text,width);if(clusterCodes.TryGetValue(key,out var old))return(old.Group.Name,old.Code);
        if(!double.IsFinite(width)||width<=0||width>1e9||glyph.Text.Length is<1 or>256)throw new NotSupportedException("Invalid expanded scalar search metrics.");
        if(codes.Count+orientedCodes.Count+readingCodes.Count+clusterCodes.Count>=8192)throw new InvalidDataException("PDF encoded glyph limit exceeded.");
        var group=groups.LastOrDefault(g=>ReferenceEquals(g.Font,font)&&g.Direction==0&&g.Chars.Count<255);if(group==null){if(groups.Count>=MaxFontGroups)throw new InvalidDataException("PDF font-group limit exceeded.");group=new(font,"F"+(groups.Count+1),file.Reserve());groups.Add(group);}
        var body=$"{PdfFile.Number(width)} 0 d0\n";charge(body.Length);var id=file.Stream("",body);group.Chars.Add((id,glyph.Text,width));var code=group.Chars.Count;clusterCodes.Add(key,(group,code));return(group.Name,code);
    }
    internal (string Font,int Code) Register(SfntFont font,PdfPlacedGlyph glyph)
    {
        if(glyph.SearchWidth is{}width)return RegisterCluster(font,glyph,width);
        if(codes.TryGetValue((font,glyph.Id,glyph.Text),out var existing))return(existing.Group.Name,existing.Code);
        if(glyph.Text.Length>256)throw new NotSupportedException("PDF Unicode clusters longer than256 UTF16 code units are unsupported.");
        if(codes.Count+orientedCodes.Count+readingCodes.Count+clusterCodes.Count>=8192)throw new InvalidDataException("PDF encoded glyph limit exceeded.");
        var group=groups.LastOrDefault(g=>ReferenceEquals(g.Font,font)&&g.Direction==0&&g.Chars.Count<255);
        if(group==null){if(groups.Count>=MaxFontGroups)throw new InvalidDataException("PDF font-group limit exceeded.");group=new(font,"F"+(groups.Count+1),file.Reserve());groups.Add(group);}
        var program=Program(font,glyph.Id);
        group.Chars.Add((program.Id,glyph.Text,program.Width));group.XMin=Math.Min(group.XMin,program.XMin);group.XMax=Math.Max(group.XMax,program.XMax);group.YMin=Math.Min(group.YMin,program.YMin);group.YMax=Math.Max(group.YMax,program.YMax);
        var code=group.Chars.Count;codes.Add((font,glyph.Id,glyph.Text),(group,code));return(group.Name,code);
    }
    internal (string Font,int Code) RegisterOriented(SfntFont font,PdfPlacedGlyph glyph,int direction,double horizontal)
    {
        if(direction==0)return Register(font,glyph);
        TextOrientation.Validate(direction);
        if(horizontal<1e-6||horizontal>100||!double.IsFinite(horizontal))throw new NotSupportedException("PDF oriented font scale outside1e-6..100.");
        var key=(font,glyph.Id,glyph.Text,direction,horizontal);
        if(orientedCodes.TryGetValue(key,out var old))return(old.Group.Name,old.Code);
        _=Register(font,glyph); // Shared bounded original outline, width and Unicode validation.
        if(codes.Count+orientedCodes.Count+readingCodes.Count+clusterCodes.Count>=8192)throw new InvalidDataException("PDF encoded glyph limit exceeded.");
        var groupKey=(font,direction,horizontal);
        if(!orientedGroups.TryGetValue(groupKey,out var group)||group.Chars.Count==255)
        {
            if(groups.Count>=MaxFontGroups)throw new InvalidDataException("PDF oriented font-group limit exceeded.");
            charge(1);group=new(font,"F"+(groups.Count+1),file.Reserve(),direction);groups.Add(group);orientedGroups[groupKey]=group;
        }
        var programKey=(font,glyph.Id,direction,horizontal);
        if(!orientedPrograms.TryGetValue(programKey,out var program))
        {
            var outline=Outline(font,glyph.Id);var source=programs[(font,glyph.Id)];
            // CharDirection is glyph orientation, not reading direction. Keep the logical
            // text matrix and width horizontal, rotating the Type3 glyph program/bounds.
            // PDF Tz applies after the font program: inverse-X scale preserves OFD's
            // HScale-before-rotation order without moving declared text origins.
            var ink=TextOrientation.GlyphMatrix(direction,1,horizontal,new(0,0));
            var matrix=new AffineMatrix(ink.A/horizontal,-ink.B,ink.C/horizontal,-ink.D,0,0);
            var pointCount=outline.Commands.Sum(c=>c.Values.Count/2);charge(pointCount*2L+outline.Commands.Count*8L);
            var points=new List<Point>(pointCount);foreach(var command in outline.Commands)for(var i=0;i<command.Values.Count;i+=2)points.Add(matrix.Transform(new(command.Values[i],command.Values[i+1])));
            var xmin=points.Select(p=>p.X).DefaultIfEmpty(0).Min();var xmax=points.Select(p=>p.X).DefaultIfEmpty(0).Max();var ymin=points.Select(p=>p.Y).DefaultIfEmpty(0).Min();var ymax=points.Select(p=>p.Y).DefaultIfEmpty(0).Max();
            var body=new StringBuilder();body.AppendLine($"{PdfFile.Number(source.Width)} 0 d0");
            if(outline.Commands.Count>0){PdfExporter.AppendPath(body,new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray()))),matrix);body.AppendLine("f");}
            charge(body.Length);program=new(file.Stream("",body.ToString()),source.Width,xmin,ymin,xmax,ymax);orientedPrograms.Add(programKey,program);
        }
        group.Chars.Add((program.Id,glyph.Text,program.Width));group.XMin=Math.Min(group.XMin,program.XMin);group.XMax=Math.Max(group.XMax,program.XMax);group.YMin=Math.Min(group.YMin,program.YMin);group.YMax=Math.Max(group.YMax,program.YMax);
        var code=group.Chars.Count;orientedCodes.Add(key,(group,code));return(group.Name,code);
    }
    // Use a reading frame only when every actual source baseline agrees with it.
    // Irregular/diagonal coordinates and a horizontal run merely labelled90 retain
    // the old exact placement/text behavior; metadata never moves a source origin.
    internal static int ReadingFrame(PdfTextRun run)
    {
        var direction=run.ReadDirection;if(direction==0||run.Glyphs.Count<2)return 0;
        var first=run.Glyphs[0];var last=first;var progress=false;
        foreach(var glyph in run.Glyphs.Skip(1))
        {
            var aligned=direction==180?glyph.Y==first.Y:glyph.X==first.X;
            var step=direction==90?glyph.Y-last.Y:direction==270?last.Y-glyph.Y:last.X-glyph.X;
            if(!aligned||step<0)return 0;if(step>0)progress=true;last=glyph;
        }
        return progress?direction:0;
    }
    internal (string Font,int Code) RegisterReading(SfntFont font,PdfPlacedGlyph glyph,int reading,int character,double horizontal)
    {
        TextOrientation.Validate(reading);TextOrientation.Validate(character);
        if(reading==0||!double.IsFinite(horizontal)||horizontal<1e-6||horizontal>100)throw new InvalidDataException("Invalid PDF reading font frame.");
        var key=(font,glyph.Id,glyph.Text,reading,character,horizontal);if(readingCodes.TryGetValue(key,out var old))return(old.Group.Name,old.Code);
        _=Register(font,glyph);
        if(codes.Count+orientedCodes.Count+readingCodes.Count+clusterCodes.Count>=8192)throw new InvalidDataException("PDF encoded glyph limit exceeded.");
        var groupKey=(font,reading,character,horizontal);
        if(!readingGroups.TryGetValue(groupKey,out var group)||group.Chars.Count==255)
        {if(groups.Count>=MaxFontGroups)throw new InvalidDataException("PDF font-group limit exceeded.");group=new(font,"F"+(groups.Count+1),file.Reserve(),1000+reading);groups.Add(group);readingGroups[groupKey]=group;}
        var programKey=(font,glyph.Id,reading,character,horizontal);
        if(!readingPrograms.TryGetValue(programKey,out var program))
        {
            var outline=Outline(font,glyph.Id);var original=programs[(font,glyph.Id)];
            // Quarter-turn reading frames include the font-Y inversion, are orthogonal
            // involutions, and are their own inverse. B * (B * V) = V: keep original
            // visible glyph ink/bounds at its original baseline. Tz stays100; HScale
            // belongs to glyph X before CharDirection, not to vertical reading advance.
            var inverseFrame=TextOrientation.GlyphMatrix(reading,1,1,new(0,0));
            var matrix=TextOrientation.GlyphMatrix(character,1,horizontal,new(0,0)).Then(inverseFrame);
            var points=new List<Point>();var pointCount=outline.Commands.Sum(c=>c.Values.Count/2);charge(pointCount*2L+outline.Commands.Count*8L);
            foreach(var command in outline.Commands)for(var i=0;i<command.Values.Count;i+=2)points.Add(matrix.Transform(new(command.Values[i],command.Values[i+1])));
            var xmin=points.Select(p=>p.X).DefaultIfEmpty(0).Min();var xmax=points.Select(p=>p.X).DefaultIfEmpty(0).Max();var ymin=points.Select(p=>p.Y).DefaultIfEmpty(0).Min();var ymax=points.Select(p=>p.Y).DefaultIfEmpty(0).Max();
            var body=new StringBuilder();body.AppendLine($"{PdfFile.Number(original.Width)} 0 d0");
            if(outline.Commands.Count>0){PdfExporter.AppendPath(body,new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray()))),matrix);body.AppendLine("f");}
            charge(body.Length);program=new(file.Stream("",body.ToString()),original.Width,xmin,ymin,xmax,ymax);readingPrograms.Add(programKey,program);
        }
        group.Chars.Add((program.Id,glyph.Text,program.Width));group.XMin=Math.Min(group.XMin,program.XMin);group.XMax=Math.Max(group.XMax,program.XMax);group.YMin=Math.Min(group.YMin,program.YMin);group.YMax=Math.Max(group.YMax,program.YMax);
        var code=group.Chars.Count;readingCodes.Add(key,(group,code));return(group.Name,code);
    }
    internal string? OutlineForm(SfntFont font,PdfPlacedGlyph glyph,bool opaque)
    {
        // Register first: shared metrics/Unicode font and conservative per-glyph bounds.
        if(glyph.SearchWidth==null&&glyph.Text.Length>0)_=Register(font,glyph);else _=Program(font,glyph.Id);var outline=Outline(font,glyph.Id);if(outline.Commands.Count==0)return null;
        if(outlineForms.TryGetValue((font,glyph.Id,opaque),out var old))return old.Name;
        if(outlineForms.Count>=4096)throw new InvalidDataException("PDF visible glyph form-variant limit4096 exceeded.");
        var p=programs[(font,glyph.Id)];var body=new StringBuilder();
        PdfExporter.AppendPath(body,new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray()))));body.AppendLine("f");charge(outline.Commands.Count*8L+body.Length);
        // Keep one compound fill per glyph and all original clips/coordinates. An
        // isolated opaque glyph avoids mask-dependent Form edge sampling in Cairo.
        // Nonopaque paints retain their old path: an extra group changes backend
        // RGB quantization. This is not run/group opacity or a whole-text surface.
        var group=opaque?" /Group << /S /Transparency /CS /DeviceRGB /I true /K false >>":"";
        var dictionary=$"/Type /XObject /Subtype /Form /FormType 1 /BBox [{PdfFile.Number(p.XMin)} {PdfFile.Number(p.YMin)} {PdfFile.Number(p.XMax)} {PdfFile.Number(p.YMax)}] /Resources << >>{group}";
        charge(dictionary.Length);
        var name="Glyph"+(outlineForms.Count+1);var id=file.Stream(dictionary,body.ToString());
        outlineForms.Add((font,glyph.Id,opaque),(name,id));return name;
    }
    internal void Finish()
    {
        foreach(var g in groups)
        {
            var cmap=new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /OfdrwUnicode def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n");
            for(var start=0;start<g.Chars.Count;start+=100)
            {
                var amount=Math.Min(100,g.Chars.Count-start);cmap.AppendLine($"{amount} beginbfchar");
                for(var i=start;i<start+amount;i++)cmap.AppendLine($"<{i+1:X2}> {PdfFile.Unicode(g.Chars[i].Text,false)}");cmap.AppendLine("endbfchar");
            }
            cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");var unicode=file.Stream("",cmap.ToString());
            var charProcs=string.Join(' ',g.Chars.Select((c,i)=>$"/g{i+1} {c.Proc} 0 R"));var differences=string.Join(' ',Enumerable.Range(1,g.Chars.Count).Select(i=>"/g"+i));var widths=string.Join(' ',g.Chars.Select(c=>PdfFile.Number(c.Width)));
            var matrix=PdfFile.Number(1d/g.Font.UnitsPerEm);
            file.Set(g.Id,$"<< /Type /Font /Subtype /Type3 /Name /{g.Name} /FontBBox [{PdfFile.Number(g.XMin)} {PdfFile.Number(g.YMin)} {PdfFile.Number(g.XMax)} {PdfFile.Number(g.YMax)}] /FontMatrix [{matrix} 0 0 {matrix} 0 0] /CharProcs << {charProcs} >> /Encoding << /Type /Encoding /Differences [1 {differences}] >> /FirstChar 1 /LastChar {g.Chars.Count} /Widths [{widths}] /Resources << >> /ToUnicode {unicode} 0 R >>");
        }
    }
    private static double[] Deltas(string? text,int count)
    {
        var values=new List<double>();if(text!=null)
        {
            var tokens=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);if(tokens.Length>32768)throw new InvalidDataException("PDF text delta limit exceeded.");
            for(var i=0;i<tokens.Length;i++)
            {
                var repeat=1;if(tokens[i]=="g"){if(i+2>=tokens.Length||!int.TryParse(tokens[++i],out repeat)||repeat<1||repeat>16384)throw new InvalidDataException("Invalid PDF repeated text delta.");i++;}
                var v=OfdXml.ParseNumber(tokens[i]);if(values.Count+repeat>16384)throw new InvalidDataException("PDF text delta expansion limit exceeded.");for(var j=0;j<repeat;j++)values.Add(v);
            }
        }
        while(values.Count<Math.Max(0,count-1))values.Add(values.Count==0?0:values[^1]);return values.ToArray();
    }
}
