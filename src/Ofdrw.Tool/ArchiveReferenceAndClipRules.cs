using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

public static partial class OfdArchivePreflight
{
    private delegate void ArchiveIssueSink(ArchiveIssueSeverity severity,string description,string? location=null,string? actual=null,string? expected=null);

    private static void ExternalReferences(Context c,XElement body,ArchiveIssueSink issue)
    {
        // Inspect a declaration BEFORE normalizing it: //host and C: must not become package paths.
        string? Reference(string basis,string raw,string owner,bool directory=false)
        {
            c.Reference();raw=JavaTrim(raw);
            if(raw.Length>1024||(!directory&&raw.Length==0))throw new InvalidDataException("Archive reference length outside supported bounds.");
            var colon=raw.IndexOf(':');
            var scheme=colon>0&&char.IsAsciiLetter(raw[0])&&raw.AsSpan(1,colon-1).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.".AsSpan())<0;
            if(scheme||raw.StartsWith("//",StringComparison.Ordinal)||raw.Contains('\\'))
            {issue(ArchiveIssueSeverity.Error,"External URI, drive or UNC-style declaration; target is never accessed.",owner,raw,"package-local reference");return null;}
            try{return directory?PackagePath.ResolveDirectory(basis,raw):PackagePath.Resolve(basis,raw);}
            catch(InvalidDataException){issue(ArchiveIssueSeverity.Error,"Unsafe package reference; target is never accessed.",owner,raw,"bounded package-local reference");return null;}
        }
        var docReference=c.One(body,"DocRoot")??throw new InvalidDataException("Missing default DocRoot.");
        var docPart=Reference("",c.Location(docReference),"OFD.xml");if(docPart is null)return;
        var doc=c.Xml(docPart,"Document");var docBase=PackagePath.Directory(docPart);
        foreach(var name in new[]{"Annotations","Attachments","CustomTags","Extensions"})
            if(c.One(doc,name)is{} pointer)Reference(docBase,c.Location(pointer),docPart);
        var seenResources=new HashSet<string>(StringComparer.Ordinal);
        void Resources(string owner,string basis,XElement reference)
        {
            var part=Reference(basis,c.Location(reference),owner);if(part is null||!seenResources.Add(part))return;
            var res=c.Xml(part,"Res");var rootBase=PackagePath.Directory(part);
            if(res.Attribute("BaseLoc")is{} baseLoc){var resolved=Reference(rootBase,baseLoc.Value,part,true);if(resolved is null)return;rootBase=resolved;}
            foreach(var font in c.Items(res,"Fonts","Font"))if(c.One(font,"FontFile")is{} file)Reference(rootBase,c.Location(file),part);
            foreach(var media in c.Items(res,"MultiMedias","MultiMedia"))if(c.One(media,"MediaFile")is{} file)Reference(rootBase,c.Location(file),part);
            foreach(var color in c.Items(res,"ColorSpaces","ColorSpace"))if(color.Attribute("Profile")is{} profile&&JavaTrim(profile.Value).Length>0)Reference(rootBase,profile.Value,part);
        }
        var common=c.One(doc,"CommonData");
        if(common is not null)
        {
            foreach(var reference in common.Elements().Where(e=>e.Name==OfdXml.Namespace+"PublicRes"||e.Name==OfdXml.Namespace+"DocumentRes"))Resources(docPart,docBase,reference);
            foreach(var template in common.Elements(OfdXml.Namespace+"TemplatePage"))
                Reference(docBase,(string?)template.Attribute("BaseLoc")??throw new InvalidDataException("Missing template BaseLoc."),docPart);
        }
        var pages=c.One(doc,"Pages");if(pages is null)return;
        var ids=new HashSet<OfdId>();var seenPages=new HashSet<string>(StringComparer.Ordinal);
        foreach(var page in pages.Elements())
        {
            c.Reference();if(page.Name!=OfdXml.Namespace+"Page"||!ids.Add(Context.PositiveId((string?)page.Attribute("ID"))))throw new InvalidDataException("Invalid/duplicate declared page identity.");
            var part=Reference(docBase,(string?)page.Attribute("BaseLoc")??throw new InvalidDataException("Missing page BaseLoc."),docPart);
            if(part is null||!seenPages.Add(part))continue;
            var physical=c.Xml(part,"Page");foreach(var reference in physical.Elements(OfdXml.Namespace+"PageRes"))Resources(part,PackagePath.Directory(part),reference);
        }
    }

    private static void ClipAreas(Context c,ArchiveIssueSink issue)
    {
        static void Attributes(XElement element,params string[] allowed)
        {if(element.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!allowed.Contains(a.Name.LocalName,StringComparer.Ordinal))))throw new NotSupportedException("Clip-area diagnostic encountered unsupported attributes.");}
        static void Translation(XElement element)
        {
            if(element.Attribute("CTM")is not{} raw)return;var m=LocalCTM(raw.Value);
            if(m[0]!=1||m[1]!=0||m[2]!=0||m[3]!=1)throw new NotSupportedException("Clip-area diagnostic supports local translation CTMs only.");
        }
        foreach(var page in c.GraphicsPages())foreach(var item in page.Items)
        {
            var clips=c.One(item.Element,"Clips");if(clips is null)continue;
            Attributes(clips,"TransFlag");if(clips.Attribute("TransFlag")is{} flag){try{XmlConvert.ToBoolean(flag.Value);}catch(FormatException e){throw new InvalidDataException("Malformed Clips TransFlag.",e);}}
            if(!clips.HasElements)throw new InvalidDataException("Empty Clips declaration.");
            foreach(var clip in clips.Elements())
            {
                c.Reference();if(clip.Name!=OfdXml.Namespace+"Clip")throw new NotSupportedException("Unknown Clips child.");Attributes(clip);
                if(!clip.HasElements)throw new InvalidDataException("Empty Clip declaration.");
                foreach(var area in clip.Elements())
                {
                    c.Reference();if(area.Name!=OfdXml.Namespace+"Area")throw new NotSupportedException("Unknown Clip child.");Attributes(area,"CTM");Translation(area);
                    var children=area.Elements().ToArray();if(children.Length!=1||children[0].Name!=OfdXml.Namespace+"Path")throw new NotSupportedException("Clip-area diagnostic requires one filled rectangular Path, not Text or mixed shapes.");
                    var path=children[0];Attributes(path,"CTM","Stroke","Fill","Rule");Translation(path);
                    if(!string.Equals((string?)path.Attribute("Stroke"),"false",StringComparison.Ordinal)||!string.Equals((string?)path.Attribute("Fill"),"true",StringComparison.Ordinal))throw new NotSupportedException("Clip-area diagnostic requires explicit Stroke=false Fill=true.");
                    if(path.Attribute("Rule")is{} rule&&rule.Value is not("NonZero" or "Even-Odd"))throw new NotSupportedException("Unsupported clip winding rule.");
                    var data=c.One(path,"AbbreviatedData");if(data is null||path.Elements().Count()!=1||data.HasElements)throw new NotSupportedException("Clip Path must have only plain AbbreviatedData.");Attributes(data);
                    var raw=data.Value;if(raw.Length>1024||raw.Any(ch=>ch>127))throw new NotSupportedException("Clip rectangle data exceeds bounded ASCII subset.");
                    IReadOnlyList<PathCommand> commands;try{commands=PathData.Parse(raw).Commands;}catch(FormatException e){throw new InvalidDataException("Malformed rectangular clip data.",e);}
                    if(commands.Count is not(5 or 6)||commands[0].Operator is not("M" or "S")||commands[^1].Operator!="C"||commands.Skip(1).SkipLast(1).Any(x=>x.Operator!="L"))throw new NotSupportedException("Clip-area diagnostic requires one closed rectangle contour.");
                    var p=commands.Take(4).Select(x=>x.Operands).ToArray();
                    if(commands.Count==6&&(commands[4].Operands[0]!=p[0][0]||commands[4].Operands[1]!=p[0][1]))throw new NotSupportedException("Extra clip edge must return exactly to the starting corner.");
                    var horizontal=p[0][1]==p[1][1]&&p[1][0]==p[2][0]&&p[2][1]==p[3][1]&&p[3][0]==p[0][0];
                    var vertical=p[0][0]==p[1][0]&&p[1][1]==p[2][1]&&p[2][0]==p[3][0]&&p[3][1]==p[0][1];
                    if(!horizontal&&!vertical)throw new NotSupportedException("Clip-area diagnostic does not approximate nonrectangular shapes.");
                    if(p[0][0]==p[2][0]||p[0][1]==p[2][1])issue(ArchiveIssueSeverity.Warn,"One local rectangular Area has zero width/height; union/intersection and effective visibility are NOT evaluated or modified.",page.Part,(string?)item.Element.Attribute("ID"),"nondegenerate individual rectangle");
                }
            }
        }
    }
}
