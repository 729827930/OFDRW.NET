using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;

namespace Ofdrw.Graphics;

/// <summary>Managed 4x supersampled RGB drawing slice: filled lines/quadratic/cubic paths,
/// embedded unhinted glyf/CFF text and 8-bit non-interlaced PNG images. Strokes/arcs/complex clips fail explicitly.</summary>
public static class PageRasterizer
{
    public static byte[] Render(OfdReader reader,int pageNumber,int width,int height,int documentIndex=0)
    {
        if(width<=0||height<=0||(long)width*height>1024*1024)throw new ArgumentOutOfRangeException(nameof(width),"Page preview is limited to 1M pixels.");
        return new Canvas(reader.GetPageBox(pageNumber,documentIndex),width,height).Draw(reader,pageNumber,documentIndex);
    }
    private sealed class Canvas(Box box,int width,int height)
    {
        private readonly int w=width*4,h=height*4;
        private readonly byte[] pixels=Enumerable.Repeat((byte)255,width*height*48).ToArray();
        private long work;
        private Box? applicationBox;
        private int objects, segments, outlineCommands;
        private long intersections, fontBytes, imagePixels;
        private readonly Dictionary<string,SfntFont> fonts=new(StringComparer.Ordinal);
        private readonly Dictionary<(SfntFont,ushort),GlyphOutline> outlines=[];
        private readonly Dictionary<string,PngImage> images=new(StringComparer.Ordinal);
        private void Charge(long n=1){work+=n;if(work>64*1024*1024)throw new InvalidDataException("Page drawing work limit exceeded.");}
        private Point Device(Point p){if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||Math.Abs(p.X)>1e9||Math.Abs(p.Y)>1e9)throw new InvalidDataException("Drawing coordinate limit exceeded.");return new((p.X-box.X)*w/box.Width,(p.Y-box.Y)*h/box.Height);}
        internal byte[] Draw(OfdReader reader,int page,int doc)
        {
            applicationBox=reader.GetPageArea(page,doc).ApplicationBox;var host=reader.GetPage(page,doc);
            if(host.Templates.Count>=4096)throw new InvalidDataException("Page template reference limit exceeded.");
            foreach(var path in host.Templates.Select(t=>reader.GetTemplatePath(t.Id,doc)).Append(reader.GetPagePath(page,doc)).Distinct())
            {
                var root=reader.ReadXmlPart(path).Root!;
                if(root.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||!new[]{"Area","Template","PageRes","Content"}.Contains(e.Name.LocalName)))throw new NotSupportedException("Unsupported Page child.");
                if(root.Elements(OfdXml.Namespace+"Content").Count()>1)throw new InvalidDataException("Duplicate page Content.");
                var content=root.Element(OfdXml.Namespace+"Content");
                if(content?.Elements().Any(e=>e.Name!=OfdXml.Namespace+"Layer")==true || content?.Descendants(OfdXml.Namespace+"PageBlock").Any(e=>e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&a.Name!="ID"))==true || content?.Elements().Any(e=>e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&!new[]{"ID","Type","DrawParam"}.Contains(a.Name.ToString())))==true)throw new NotSupportedException("Unsupported Content/Layer/PageBlock properties.");
            }
            var layerCount=0;
            foreach(var source in reader.GetDrawingSequence(page,doc))
            {
                if(++layerCount>4096)throw new InvalidDataException("Page layer limit exceeded.");
                foreach(var graphic in source.Layer.Objects)
                {
                    if(++objects>4096)throw new InvalidDataException("Page object limit exceeded.");
                    var style=source.ResolveStyle(graphic);if(!style.Visible)continue;
                    var xml=graphic.ToXml();var boundary=graphic.Boundary??throw new InvalidDataException("Graphic has no Boundary.");
                    var matrix=(graphic.Style.Transform??AffineMatrix.Identity).Then(new(1,0,0,1,boundary.X,boundary.Y));
                    var clip=graphic.Style.Clips?.Compile(boundary,graphic.Style.Transform);
                    if(clip?.EvaluationCost>4096)throw new InvalidDataException("Drawing clip complexity limit exceeded.");
                    var color=style.Fill with{Alpha=(byte)((style.Fill.Alpha*style.Alpha+127)/255)};
                    switch(graphic.Kind)
                    {
                        case "PathObject":
                            Check(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Stroke Fill Rule","AbbreviatedData FillColor StrokeColor Clips");
                            if(Bool(xml,"Stroke",true))throw new NotSupportedException("Page drawing strokes are unsupported.");
                            if(!Bool(xml,"Fill",false))break;
                            var rule=(string?)xml.Attribute("Rule")??"NonZero";if(rule is not("NonZero" or "Even-Odd"))throw new InvalidDataException("Unknown path fill rule.");
                            if(xml.Elements(OfdXml.Namespace+"AbbreviatedData").Count()!=1)throw new InvalidDataException("Path requires one AbbreviatedData.");
                            var commands=graphic.Path!.Commands.Select(c=>new OutlineCommand(c.Operator=="S"?'M':c.Operator[0],c.Operands));
                            Fill(Flatten(commands,p=>Device(matrix.Transform(p))),boundary,clip,color,rule=="Even-Odd");break;
                        case "TextObject":Text(source,xml,matrix,boundary,clip,color);break;
                        case "ImageObject":
                            Check(xml,"ID Boundary CTM DrawParam Alpha Visible ResourceID","Clips");
                            Image(LoadImage(source.Resources,graphic.ResourceId??throw new InvalidDataException("Image has no ResourceID.")),matrix,boundary,clip,style.Alpha);break;
                        default:throw new NotSupportedException($"Page drawing does not support {graphic.Name}.");
                    }
                }
            }
            var result=new byte[width*height*3];
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)for(var c=0;c<3;c++)
            {
                var sum=0;for(var sy=0;sy<4;sy++)for(var sx=0;sx<4;sx++)sum+=pixels[((y*4+sy)*w+x*4+sx)*3+c];
                result[(y*width+x)*3+c]=(byte)((sum+8)/16);
            }
            return result;
        }
        private static bool Bool(XElement e,string attr,bool fallback)=>e.Attribute(attr)is{}a?XmlConvert.ToBoolean(a.Value):fallback;
        private static void Check(XElement e,string attrs,string children)
        {
            var allowedAttrs=attrs.Split(' ');var allowedChildren=children.Split(' ');
            if(e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!allowedAttrs.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!allowedChildren.Contains(c.Name.LocalName)))throw new NotSupportedException($"Unsupported {e.Name.LocalName} property/child.");
        }
        private void Text(SceneLayer source,XElement xml,AffineMatrix matrix,Box boundary,PolygonClip? clip,Rgba color)
        {
            Check(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale Stroke Fill","TextCode CGTransform FillColor StrokeColor Clips");
            if(Bool(xml,"Stroke",false))throw new NotSupportedException("Text stroke is unsupported.");if(!Bool(xml,"Fill",true))return;
            var size=OfdXml.ParseNumber(xml.RequireAttribute("Size"));if(size<=0)throw new InvalidDataException("Invalid text size.");
            var horizontal=xml.Attribute("HScale")is{}hs?OfdXml.ParseNumber(hs.Value):1;if(horizontal<1e-6||horizontal>100)throw new NotSupportedException("Preview horizontal scale outside1e-6..100.");
            var id=OfdId.Parse(xml.RequireAttribute("Font"));_ = source.Resources.GetFont(id);var res=source.Resources.Get(id);
            if(res.DataPath==null)throw new NotSupportedException("Text drawing requires an embedded font; system fallback is unsupported.");
            if(!fonts.TryGetValue(res.DataPath,out var font)){if(fonts.Count>=32)throw new InvalidDataException("Page font limit exceeded.");var bytes=source.Resources.ReadFontData(id);fontBytes+=bytes.Length;if(fontBytes>64*1024*1024)throw new InvalidDataException("Page font byte limit exceeded.");font=SfntFont.Load(bytes);fonts.Add(res.DataPath,font);}
            var glyphs=new List<(Rune Rune,int Start,int Length,double X,double Y)>();int offset=0;double originX=0,originY=0;
            foreach(var code in xml.Elements(OfdXml.Namespace+"TextCode"))
            {
                Check(code,"X Y DeltaX DeltaY","");if(code.HasElements)throw new NotSupportedException("Nested TextCode content is unsupported.");
                if(code.Attribute("X")is{}cx)originX=OfdXml.ParseNumber(cx.Value);if(code.Attribute("Y")is{}cy)originY=OfdXml.ParseNumber(cy.Value);
                var runes=code.Value.EnumerateRunes().ToArray();if(glyphs.Count+runes.Length>16384)throw new InvalidDataException("Text glyph limit exceeded.");
                var dx=Deltas((string?)code.Attribute("DeltaX"),runes.Length);var dy=Deltas((string?)code.Attribute("DeltaY"),runes.Length);double x=originX,y=originY;
                for(var i=0;i<runes.Length;i++){glyphs.Add((runes[i],offset,runes[i].Utf16SequenceLength,x,y));offset+=runes[i].Utf16SequenceLength;if(i+1<runes.Length){x+=dx[i];y+=dy[i];}}
            }
            var maps=new Dictionary<int,(int Length,ushort Glyph)>();
            foreach(var cg in xml.Elements(OfdXml.Namespace+"CGTransform"))
            {
                Check(cg,"CodePosition CodeCount GlyphCount","Glyphs");var start=int.Parse(cg.RequireAttribute("CodePosition"),System.Globalization.CultureInfo.InvariantCulture);var length=(int?)cg.Attribute("CodeCount")??1;var count=(int?)cg.Attribute("GlyphCount")??1;
                if(count!=1)throw new NotSupportedException("Drawing many-glyph CGTransforms is unsupported.");
                if(start<0||length<=0||(long)start+length>offset||cg.Elements(OfdXml.Namespace+"Glyphs").Count()!=1||!ushort.TryParse(cg.RequiredText("Glyphs"),out var mapped)||mapped>=font.GlyphCount||!maps.TryAdd(start,(length,mapped)))throw new InvalidDataException("Invalid CGTransform range/glyph.");
            }
            var used=new HashSet<int>();
            for(var i=0;i<glyphs.Count;i++)
            {
                var g=glyphs[i];var gid=font.GetGlyphId(g.Rune.Value);
                if(maps.TryGetValue(g.Start,out var map))
                {
                    used.Add(g.Start);var end=g.Start+map.Length;gid=map.Glyph;
                    while(i+1<glyphs.Count&&glyphs[i+1].Start<end){if(maps.ContainsKey(glyphs[i+1].Start))throw new InvalidDataException("Overlapping CGTransforms.");i++;}
                    if(glyphs[i].Start+glyphs[i].Length!=end)throw new InvalidDataException("CGTransform splits a Unicode scalar.");
                }
                else if(gid==0)throw new NotSupportedException($"Embedded font has no glyph for U+{g.Rune.Value:X}.");
                Charge();
                if(!outlines.TryGetValue((font,gid),out var outline))
                {
                    if(outlines.Count>=4096)throw new InvalidDataException("Page unique glyph limit exceeded.");
                    outline=font.GetOutline(gid);Charge(outline.DecodingWork);outlineCommands+=outline.Commands.Count;
                    if(outlineCommands>200000)throw new InvalidDataException("Page cached outline limit exceeded.");outlines.Add((font,gid),outline);
                }
                if(outline.Commands.Count==0)continue;
                var scale=size/font.UnitsPerEm;
                Fill(Flatten(outline.Commands,p=>Device(matrix.Transform(new(g.X+p.X*scale*horizontal,g.Y-p.Y*scale)))),boundary,clip,color,false);
            }
            if(used.Count!=maps.Count)throw new InvalidDataException("CGTransform position is not a scalar boundary.");
        }
        private static double[] Deltas(string? text,int count)
        {
            var result=new List<double>();if(text!=null)
            {
                var tokens=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);if(tokens.Length>32768)throw new InvalidDataException("Text delta limit exceeded.");
                for(var i=0;i<tokens.Length;i++)
                {
                    var repeat=1;if(tokens[i]=="g"){if(i+2>=tokens.Length||!int.TryParse(tokens[++i],out repeat)||repeat<1||repeat>16384)throw new InvalidDataException("Invalid repeated text delta.");i++;}
                    var value=OfdXml.ParseNumber(tokens[i]);if(result.Count+repeat>16384)throw new InvalidDataException("Text delta expansion limit exceeded.");for(var j=0;j<repeat;j++)result.Add(value);
                }
            }
            while(result.Count<Math.Max(0,count-1))result.Add(result.Count==0?0:result[^1]);return result.ToArray();
        }
        private List<List<Point>> Flatten(IEnumerable<OutlineCommand>commands,Func<Point,Point>transform)
        {
            var contours=new List<List<Point>>();List<Point>? current=null;Point position=default,start=default;
            void Add(Point p){if(++segments>200000)throw new InvalidDataException("Flattened page segment limit exceeded.");Charge();current!.Add(p);}
            void Quad(Point a,Point b,Point c,int depth){if(depth>16)throw new InvalidDataException("Curve flattening depth exceeded.");if(Distance(b,a,c)<=0.15){Add(c);return;}var ab=Mid(a,b);var bc=Mid(b,c);var m=Mid(ab,bc);Quad(a,ab,m,depth+1);Quad(m,bc,c,depth+1);}
            void Cubic(Point a,Point b,Point c,Point d,int depth){if(depth>16)throw new InvalidDataException("Curve flattening depth exceeded.");if(Math.Max(Distance(b,a,d),Distance(c,a,d))<=0.15){Add(d);return;}var ab=Mid(a,b);var bc=Mid(b,c);var cd=Mid(c,d);var x=Mid(ab,bc);var y=Mid(bc,cd);var m=Mid(x,y);Cubic(a,ab,x,m,depth+1);Cubic(m,y,cd,d,depth+1);}
            foreach(var cmd in commands)
            {
                Charge();var v=cmd.Values;Point P(int i)=>transform(new(v[i],v[i+1]));
                if(cmd.Operator=='M'){current=[];contours.Add(current);position=start=P(0);Add(position);continue;}
                if(current==null)throw new InvalidDataException("Drawing path lacks moveto.");
                switch(cmd.Operator){case 'L':position=P(0);Add(position);break;case 'Q':var q=P(2);Quad(position,P(0),q,0);position=q;break;case 'B':var b=P(4);Cubic(position,P(0),P(2),b,0);position=b;break;case 'C':if(position!=start)Add(start);position=start;break;default:throw new NotSupportedException($"Drawing path command {cmd.Operator} is unsupported.");}
            }
            return contours;
        }
        private static Point Mid(Point a,Point b)=>new((a.X+b.X)/2,(a.Y+b.Y)/2);
        private static double Distance(Point p,Point a,Point b){var dx=b.X-a.X;var dy=b.Y-a.Y;var n=dx*dx+dy*dy;if(n==0)return Math.Sqrt((p.X-a.X)*(p.X-a.X)+(p.Y-a.Y)*(p.Y-a.Y));var t=Math.Clamp(((p.X-a.X)*dx+(p.Y-a.Y)*dy)/n,0,1);return Math.Sqrt(Math.Pow(p.X-a.X-t*dx,2)+Math.Pow(p.Y-a.Y-t*dy,2));}
        private void Fill(List<List<Point>>contours,Box boundary,PolygonClip?clip,Rgba color,bool evenOdd)
        {
            var rows=new List<(double X,int Winding)>[h];
            foreach(var contour in contours)
                for(var i=0;i<contour.Count;i++)
                {
                    var a=contour[i];var b=contour[(i+1)%contour.Count];if(a.Y==b.Y)continue;
                    var first=(int)Math.Clamp(Math.Ceiling(Math.Min(a.Y,b.Y)-0.5),0,h);var last=(int)Math.Clamp(Math.Ceiling(Math.Max(a.Y,b.Y)-0.5),0,h);Charge(last-first);intersections+=last-first;if(intersections>2000000)throw new InvalidDataException("Page scan intersection limit exceeded.");
                    for(var y=first;y<last;y++){var x=a.X+(y+0.5-a.Y)*(b.X-a.X)/(b.Y-a.Y);(rows[y]??=[]).Add((x,b.Y>a.Y?1:-1));}
                }
            for(var y=0;y<h;y++)
            {
                var row=rows[y];if(row==null)continue;Charge((long)row.Count*(1+(int)Math.Log2(row.Count+1)));row.Sort((a,b)=>a.X.CompareTo(b.X));int winding=0;double previous=0;
                foreach(var hit in row)
                {
                    if(evenOdd?winding%2!=0:winding!=0)
                    {
                        var first=(int)Math.Clamp(Math.Ceiling(previous-0.5),0,w);var last=(int)Math.Clamp(Math.Ceiling(hit.X-0.5),0,w);Charge((long)(last-first)*(1+(clip?.EvaluationCost??0)));
                        for(var x=first;x<last;x++)if(Inside(x,y,boundary,clip))Blend(x,y,color);
                    }
                    winding+=evenOdd?1:hit.Winding;previous=hit.X;
                }
            }
        }
        private bool Inside(int x,int y,Box boundary,PolygonClip?clip){var p=new Point(box.X+(x+0.5)*box.Width/w,box.Y+(y+0.5)*box.Height/h);return p.X>=boundary.X&&p.Y>=boundary.Y&&p.X<=boundary.X+boundary.Width&&p.Y<=boundary.Y+boundary.Height&&(applicationBox is not{}app||p.X>=app.X&&p.Y>=app.Y&&p.X<=app.X+app.Width&&p.Y<=app.Y+app.Height)&&(clip==null||clip.Contains(p));}
        private void Blend(int x,int y,Rgba color){var at=(y*w+x)*3;var alpha=color.Alpha;pixels[at]=(byte)((color.Red*alpha+pixels[at]*(255-alpha)+127)/255);pixels[at+1]=(byte)((color.Green*alpha+pixels[at+1]*(255-alpha)+127)/255);pixels[at+2]=(byte)((color.Blue*alpha+pixels[at+2]*(255-alpha)+127)/255);}
        private PngImage LoadImage(ResourceCatalog resources,OfdId id)
        {
            _=resources.GetMedia(id);var path=resources.Get(id).DataPath??throw new InvalidDataException("Image has no binary data.");
            if(images.TryGetValue(path,out var image))return image;
            var bytes=resources.ReadImageData(id);Charge(bytes.Length*8L);
            var format=resources.GetMedia(id).Format?.ToUpperInvariant();if(format is not(null or "PNG" or "JPEG" or "JPG"))throw new NotSupportedException("Page image format is unsupported.");
            var jpeg=bytes.AsSpan().StartsWith(new byte[]{255,216});
            if(format=="PNG"&&jpeg || format is "JPEG" or "JPG" && !jpeg)throw new InvalidDataException("Image bytes do not match declared Format.");
            if(jpeg){var decoded=Ofdrw.Imaging.JpegDecoder.Decode(bytes,new(MaxPixels:4*1024*1024,MaxWork:64*1024*1024-work));Charge(decoded.WorkUnits);image=new(decoded.Width,decoded.Height,decoded.Rgba);}else image=PngImage.Decode(bytes);
            imagePixels+=(long)image.Width*image.Height;
            if(imagePixels>8*1024*1024)throw new InvalidDataException("Page image pixel limit exceeded.");images.Add(path,image);return image;
        }
        private void Image(PngImage image,AffineMatrix matrix,Box boundary,PolygonClip?clip,byte alpha)
        {
            var determinant=matrix.A*matrix.D-matrix.B*matrix.C;if(determinant==0)return;
            var corners=new[]{new Point(0,0),new Point(1,0),new Point(1,1),new Point(0,1)}.Select(p=>Device(matrix.Transform(p))).ToArray();
            var x0=(int)Math.Clamp(Math.Floor(corners.Min(p=>p.X)),0,w);var x1=(int)Math.Clamp(Math.Ceiling(corners.Max(p=>p.X)),0,w);var y0=(int)Math.Clamp(Math.Floor(corners.Min(p=>p.Y)),0,h);var y1=(int)Math.Clamp(Math.Ceiling(corners.Max(p=>p.Y)),0,h);Charge((long)(x1-x0)*(y1-y0)*(1+(clip?.EvaluationCost??0)));
            for(var y=y0;y<y1;y++)for(var x=x0;x<x1;x++)
            {
                if(!Inside(x,y,boundary,clip))continue;var px=box.X+(x+0.5)*box.Width/w-matrix.E;var py=box.Y+(y+0.5)*box.Height/h-matrix.F;var u=(matrix.D*px-matrix.C*py)/determinant;var v=(-matrix.B*px+matrix.A*py)/determinant;if(u<0||u>=1||v<0||v>=1)continue;
                var at=((int)(v*image.Height)*image.Width+(int)(u*image.Width))*4;Blend(x,y,new(image.Rgba[at],image.Rgba[at+1],image.Rgba[at+2],(byte)((image.Rgba[at+3]*alpha+127)/255)));
            }
        }
    }
}
