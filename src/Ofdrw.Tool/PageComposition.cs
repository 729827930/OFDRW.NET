using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

internal sealed record PagePiece(OfdReader Reader,int Document,int Number,AffineMatrix Transform,IReadOnlyList<Box> Viewports,IReadOnlyDictionary<int,AffineMatrix>? ObjectTransforms=null,IReadOnlyDictionary<int,ObjectAppearance>? ObjectAppearances=null,IReadOnlyDictionary<int,TextReplacement>? TextReplacements=null,IReadOnlyList<AnnotationAppearance>? Annotations=null,IReadOnlySet<int>? RemovedObjects=null,IReadOnlyDictionary<int,ObjectImageReplacement>? ImageReplacements=null);
internal sealed record PageComposition(PageArea Area,IReadOnlyList<PagePiece> Pieces)
{
    internal static PageComposition Source(OfdReader reader,int document,int page)
    {
        var area=reader.GetPageArea(page,document);var physical=reader.GetPageBox(page,document);ValidateBox(physical);
        var clips=new List<Box>{physical};if(area.ApplicationBox is{}app){ValidateBox(app);clips.Add(app);}
        return new(area with{PhysicalBox=physical},[new(reader,document,page,AffineMatrix.Identity,clips.ToArray(),Annotations:reader.GetPageAnnotationAppearances(page,document))]);
    }
    internal bool HasDeclaredAnnotations=>Pieces.Any(p=>p.Reader.GetDocument(p.Document).Annotations!=null);
    private static void ValidateBox(Box box)
    {
        box.Validate();if(box.Width<.01||box.Height<.01||box.Width>5000||box.Height>5000||new[]{box.X,box.Y,box.X+box.Width,box.Y+box.Height}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e9))throw new NotSupportedException("Composed page geometry exceeds supported bounds.");
    }
    internal static Box Map(Box box,AffineMatrix matrix)
    {
        var points=new[]{new Point(box.X,box.Y),new Point(box.X+box.Width,box.Y),new Point(box.X,box.Y+box.Height),new Point(box.X+box.Width,box.Y+box.Height)}.Select(matrix.Transform).ToArray();
        var x=points.Min(p=>p.X);var y=points.Min(p=>p.Y);var result=new Box(x,y,points.Max(p=>p.X)-x,points.Max(p=>p.Y)-y);result.Validate();return result;
    }
    internal PageComposition Rotate(int degrees)
    {
        var b=Area.PhysicalBox!.Value;
        var matrix=degrees switch
        {
            90=>new AffineMatrix(0,1,-1,0,b.X+b.Y+b.Height,b.Y-b.X),
            180=>new(-1,0,0,-1,2*b.X+b.Width,2*b.Y+b.Height),
            270=>new(0,-1,1,0,b.X-b.Y,b.Y+b.X+b.Width),
            _=>throw new ArgumentOutOfRangeException(nameof(degrees),"Rotation requires90,180or270clockwise degrees.")
        };
        Box? MapArea(Box? box)=>box is{}v?Map(v,matrix):null;
        var area=new PageArea(MapArea(Area.PhysicalBox),MapArea(Area.ApplicationBox),MapArea(Area.ContentBox),MapArea(Area.BleedBox));ValidateBox(area.PhysicalBox!.Value);
        return new(area,Pieces.Select(p=>p with{Transform=p.Transform.Then(matrix),Viewports=p.Viewports.Select(v=>Map(v,matrix)).ToArray(),ObjectTransforms=p.ObjectTransforms?.ToDictionary(v=>v.Key,v=>v.Value.Then(matrix))}).ToArray());
    }
    internal PageComposition Fit(Box target)
    {
        ValidateBox(target);var source=Area.PhysicalBox!.Value;
        var scale=Math.Min(target.Width/source.Width,target.Height/source.Height);
        var matrix=new AffineMatrix(scale,0,0,scale,target.X+(target.Width-source.Width*scale)/2-source.X*scale,target.Y+(target.Height-source.Height*scale)/2-source.Y*scale);
        if(!double.IsFinite(scale)||scale<.001||scale>1000)throw new NotSupportedException("Page fit scale must be between 0.001 and 1000.");
        // Keep the old viewport even when the new paper adds blank margins. In
        // particular, CropPage must never reveal formerly cropped source content.
        AffineMatrix Combine(AffineMatrix original)
        {
            var transform=original.Then(matrix);
            if(new[]{transform.A,transform.B,transform.C,transform.D}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1000)||Math.Abs(transform.A*transform.D-transform.B*transform.C)<1e-12)throw new NotSupportedException("Accumulated page fit transform exceeds supported bounds.");
            return transform;
        }
        var pieces=Pieces.Select(p=>
        {
            var transform=Combine(p.Transform);
            var viewports=p.Viewports.Append(source).Distinct().ToArray();
            if(viewports.Length>128)throw new InvalidDataException("Page fit viewport count limit exceeded.");
            return p with{Transform=transform,Viewports=viewports.Select(v=>Map(v,matrix)).ToArray(),ObjectTransforms=p.ObjectTransforms?.ToDictionary(v=>v.Key,v=>Combine(v.Value))};
        }).ToArray();
        Box? Mapped(Box? b)=>b is{}v?Map(v,matrix):null;
        return new(new(target,Mapped(Area.ApplicationBox),Mapped(Area.ContentBox),Mapped(Area.BleedBox)),pieces);
    }
    internal PageComposition Overlay(PageComposition source,double dx,double dy,bool behind)
    {
        if(!double.IsFinite(dx)||!double.IsFinite(dy)||Math.Abs(dx)>1e6||Math.Abs(dy)>1e6)throw new ArgumentOutOfRangeException(nameof(dx),"Overlay translation must be finite and bounded.");
        var matrix=new AffineMatrix(1,0,0,1,dx,dy);var pieces=source.Pieces.Select(p=>p with{Transform=p.Transform.Then(matrix),Viewports=p.Viewports.Select(v=>Map(v,matrix)).ToArray(),ObjectTransforms=p.ObjectTransforms?.ToDictionary(v=>v.Key,v=>v.Value.Then(matrix))});
        return new(Area,(behind?pieces.Concat(Pieces):Pieces.Concat(pieces)).ToArray());
    }
    internal PageComposition TransformObject(int ordinal,Box originalBoundary,AffineMatrix world)
    {
        if(Pieces.Count!=1)throw new NotSupportedException("Object selection on mixed page pieces requires Build/reopen/inspect first.");
        var values=new[]{world.A,world.B,world.C,world.D};var determinant=world.A*world.D-world.B*world.C;
        if(values.Any(v=>Math.Abs(v)>1000)||Math.Abs(world.E)>1e6||Math.Abs(world.F)>1e6||!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12)throw new NotSupportedException("Object transform must be bounded and nonsingular.");
        var piece=Pieces[0];var edits=piece.ObjectTransforms?.ToDictionary(v=>v.Key,v=>v.Value)??[];var current=edits.GetValueOrDefault(ordinal,piece.Transform);var matrix=current.Then(world);var box=Map(originalBoundary,matrix);
        if(new[]{box.X,box.Y,box.Width,box.Height,box.X+box.Width,box.Y+box.Height}.Any(v=>Math.Abs(v)>1e9))throw new NotSupportedException("Transformed object extent exceeds supported bounds.");
        edits[ordinal]=matrix;return this with{Pieces=[piece with{ObjectTransforms=edits}]};
    }
    internal PageComposition SetAppearance(int ordinal,ObjectAppearance patch)
    {
        if(Pieces.Count!=1)throw new NotSupportedException("Object selection on mixed page pieces requires Build/reopen/inspect first.");
        var piece=Pieces[0];var edits=piece.ObjectAppearances?.ToDictionary(v=>v.Key,v=>v.Value)??[];
        edits[ordinal]=edits.TryGetValue(ordinal,out var current)?current.Then(patch):patch;
        return this with{Pieces=[piece with{ObjectAppearances=edits}]};
    }
    internal PageComposition ReplaceText(int ordinal,TextReplacement replacement)
    {
        if(Pieces.Count!=1)throw new NotSupportedException("Text selection on mixed page pieces requires Build/reopen/inspect first.");
        var piece=Pieces[0];var edits=piece.TextReplacements?.ToDictionary(v=>v.Key,v=>v.Value)??[];edits[ordinal]=replacement;return this with{Pieces=[piece with{TextReplacements=edits}]};
    }
    internal PageComposition ReplaceImage(int ordinal,ObjectImageReplacement image)
    {
        if(Pieces.Count!=1)throw new NotSupportedException("Image selection on mixed pieces requires Build/reopen first.");
        var piece=Pieces[0];var changes=piece.ImageReplacements?.ToDictionary(v=>v.Key,v=>v.Value)??[];changes[ordinal]=image;
        return this with{Pieces=[piece with{ImageReplacements=changes}]};
    }
    internal PageComposition RemoveObject(int ordinal)
    {
        if(Pieces.Count!=1)throw new NotSupportedException("Object selection on mixed page pieces requires Build/reopen/inspect first.");
        var piece=Pieces[0];var removed=piece.RemovedObjects?.ToHashSet()??[];
        if(!removed.Add(ordinal))throw new ArgumentException("Object is already removed from the current page snapshot.");
        var transforms=piece.ObjectTransforms?.ToDictionary(v=>v.Key,v=>v.Value);transforms?.Remove(ordinal);
        var appearances=piece.ObjectAppearances?.ToDictionary(v=>v.Key,v=>v.Value);appearances?.Remove(ordinal);
        var replacements=piece.TextReplacements?.ToDictionary(v=>v.Key,v=>v.Value);replacements?.Remove(ordinal);
        var images=piece.ImageReplacements?.ToDictionary(v=>v.Key,v=>v.Value);images?.Remove(ordinal);
        return this with{Pieces=[piece with{ImageReplacements=images,RemovedObjects=removed,ObjectTransforms=transforms,ObjectAppearances=appearances,TextReplacements=replacements}]};
    }
    internal long TextValidationWork=>Pieces.Sum(p=>p.TextReplacements?.Values.Sum(v=>(long)v.SourceHull.Count)??0);
    internal long AnnotationValidationWork=>Pieces.Sum(p=>(long)(p.Annotations?.Count??0)*(p.Viewports.Count+6));
    private static (Box Boundary,Box? Viewport,bool AppearanceVisible) MapAnnotation(AnnotationAppearance annotation,PagePiece piece)
    {
        var original=annotation;var matrix=piece.Transform;
        var scale=Math.Max(Math.Abs(matrix.A),Math.Abs(matrix.B));
        if(!double.IsFinite(scale)||scale<.001||scale>1000||!(matrix.B==0&&matrix.C==0&&Math.Abs(matrix.A)==scale&&Math.Abs(matrix.D)==scale||matrix.A==0&&matrix.D==0&&Math.Abs(matrix.B)==scale&&Math.Abs(matrix.C)==scale))throw new NotSupportedException("Annotation page transforms require bounded uniform axis-preserving scale.");
        Box Exact(Box box)
        {if(matrix==AffineMatrix.Identity)return box;var mapped=Map(box,matrix);return new(mapped.X,mapped.Y,Math.Abs(matrix.A)*box.Width+Math.Abs(matrix.C)*box.Height,Math.Abs(matrix.B)*box.Width+Math.Abs(matrix.D)*box.Height);}
        var boundary=Exact(original.Boundary);Box? clip=original.Viewport is{}v?Exact(v):null;var visible=original.AppearanceVisible;
        foreach(var viewport in piece.Viewports)
        {
            if(clip is not{}old){clip=viewport;continue;}
            var x=Math.Max(old.X,viewport.X);var y=Math.Max(old.Y,viewport.Y);var right=Math.Min(old.X+old.Width,viewport.X+viewport.Width);var bottom=Math.Min(old.Y+old.Height,viewport.Y+viewport.Height);
            if(right<=x||bottom<=y){visible=false;clip=null;break;}clip=new(x,y,right-x,bottom-y);
        }
        // Every annotation drawing is already clipped to its full Boundary by
        // the renderers. After scaling, do not add a second equivalent viewport
        // (PDF represents it as a soft mask, which can quantize glyph coverage).
        // Preserve legacy single-primitive unit-transform output. The new multi-code/multi-path
        // appearances have no legacy unit-transform contract; avoid redundant masks
        // there at every scale. All genuinely smaller clips remain mandatory.
        if((scale!=1||GroupedAnnotation.Unwrap(original)is MultiCodeTextAnnotation or PathCollectionAnnotation)&&clip is{}full&&full.X<=boundary.X&&full.Y<=boundary.Y&&full.X+full.Width>=boundary.X+boundary.Width&&full.Y+full.Height>=boundary.Y+boundary.Height)clip=null;
        return (boundary,clip,visible);
    }
    internal void ValidateAnnotations(MergeLimits limits)
    {
        var count=Pieces.Sum(p=>p.Annotations?.Count??0);if(count>limits.MaxAnnotationsPerPage||count>256)throw new InvalidDataException("Composed per-page annotation instance budget exceeded.");long characters=0;
        foreach(var piece in Pieces)foreach(var annotation in piece.Annotations??Array.Empty<AnnotationAppearance>())
        {
            characters+=annotation.Metadata.Creator.Length+(annotation.Metadata.Remark?.Length??0);if(characters>limits.MaxAnnotationCharacters)throw new InvalidDataException("Composed annotation metadata budget exceeded.");
            var mapped=MapAnnotation(annotation,piece);_=annotation.ReframePage(annotation.Id,annotation.GraphicId,mapped.Boundary,mapped.Viewport,mapped.AppearanceVisible,piece.Transform);
        }
    }
    internal void ValidateLinks()
    {
        foreach(var piece in Pieces)
        {
            var links=piece.Reader.GetPageLinks(piece.Number,piece.Document);if(links.Count==0)continue;
            if(Pieces.Count!=1&&piece.RemovedObjects==null)throw new NotSupportedException("Overlay with object links is unsupported; remove links explicitly first.");
            var originals=piece.Reader.GetPage(piece.Number,piece.Document).Objects;
            foreach(var link in links)
            {
                Box? explicitHit=null;
                var ordinal=link.IsTemplate?-1:Enumerable.Range(0,originals.Count).Single(i=>originals[i].Id==link.ObjectId);
                if(ordinal>=0&&piece.RemovedObjects?.Contains(ordinal)==true)continue;
                if(Pieces.Count!=1)throw new NotSupportedException("Overlay with remaining object links is unsupported; remove links explicitly first.");
                var world=ordinal<0?piece.Transform:piece.ObjectTransforms?.GetValueOrDefault(ordinal,piece.Transform)??piece.Transform;
                if(link.HasExplicitRegion)
                {
                    if(world.A!=1||world.B!=0||world.C!=0||world.D!=1)throw new NotSupportedException("Explicit Region source transforms support exact world translations only; nonidentity graphic CTM participation is unimplemented.");
                    var physical=link.IsTemplate?piece.Reader.GetTemplate(link.TemplateId!.Value,piece.Document):piece.Reader.GetPage(piece.Number,piece.Document);
                    var owner=physical.Links.Single(l=>l.ObjectId==link.ObjectId);var moved=Translate(owner.Boundary,world);
                    explicitHit=owner.Region!.ToPageBox(moved);
                    if(piece.Viewports.Any(v=>moved.X<v.X||moved.Y<v.Y||moved.X+moved.Width>v.X+v.Width||moved.Y+moved.Height>v.Y+v.Height))throw new NotSupportedException("Explicit Region composition requiring additional drawing Clips is unimplemented; preserve the source or remove the link explicitly.");
                }
                if(!OfdObjectLink.Rectilinear(world))throw new NotSupportedException("Object links require axis-preserving rectangle transforms; shear/arbitrary rotation would enlarge the hit region.");
                if(ordinal>=0&&piece.ObjectAppearances?.GetValueOrDefault(ordinal)?.Visible==false)throw new NotSupportedException("Remove an object link before hiding its object.");
                var boundary=explicitHit??Map(link.Boundary,world);OfdObjectLink.ValidateViewport(boundary,Area);
                foreach(var viewport in piece.Viewports)OfdObjectLink.ValidateViewport(boundary,new(viewport));
            }
        }
    }
    internal void ValidateTextFits()
    {
        static bool Contains(Box b,Point p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&p.X>=b.X&&p.Y>=b.Y&&p.X<=b.X+b.Width&&p.Y<=b.Y+b.Height;
        foreach(var piece in Pieces)if(piece.TextReplacements!=null)foreach(var(ordinal,replacement)in piece.TextReplacements)
        {
            var world=piece.ObjectTransforms?.GetValueOrDefault(ordinal,piece.Transform)??piece.Transform;
            foreach(var point in replacement.SourceHull)
            {
                var p=world.Transform(point);
                if(!Contains(Area.PhysicalBox!.Value,p)||Area.ApplicationBox is{}app&&!Contains(app,p)||piece.Viewports.Any(v=>!Contains(v,p)))throw new NotSupportedException("Replacement would be clipped by the current physical/application/source viewport; reflow is unsupported.");
            }
        }
    }
    internal static OfdPackageBuilder Build(IReadOnlyList<PageComposition> pages,DocumentInfo metadata,EditLimits edit,MergeLimits limits,IReadOnlyList<MergeSource>? attachmentDocuments=null,bool preserveNavigation=true)
    {
        if(pages.Count<1||pages.Count>limits.MaxPages)throw new InvalidDataException("Composition page count limit exceeded.");
        if(pages.Sum(p=>p.TextValidationWork+p.AnnotationValidationWork)>edit.MaxOperationWork)throw new InvalidDataException("Replacement/annotation validation work limit exceeded.");foreach(var page in pages){page.ValidateTextFits();page.ValidateAnnotations(limits);page.ValidateLinks();}
        var totalAnnotations=pages.Sum(p=>p.Pieces.Sum(s=>(long)(s.Annotations?.Count??0)));if(totalAnnotations>limits.MaxAnnotations||totalAnnotations>4096||totalAnnotations>0&&pages.Count>1000)throw new InvalidDataException("Composed annotation/document instance budget exceeded.");
        if(pages.SelectMany(p=>p.Pieces).SelectMany(p=>p.Annotations??Array.Empty<AnnotationAppearance>()).Sum(a=>(long)a.Metadata.Creator.Length+(a.Metadata.Remark?.Length??0))>limits.MaxAnnotationCharacters)throw new InvalidDataException("Composed aggregate annotation metadata budget exceeded.");
        if(pages.SelectMany(p=>p.Pieces).SelectMany(p=>p.Annotations??Array.Empty<AnnotationAppearance>()).Sum(a=>(long)a.TextCharacterCount)>128*1024)throw new InvalidDataException("Composed aggregate annotation text character budget exceeded.");
        var keys=new Dictionary<(OfdReader,int,int),int>();var imports=new List<(OfdReader Reader,int Document,int Number)>();long instances=0;
        foreach(var page in pages)foreach(var piece in page.Pieces)
        {
            if(++instances>edit.MaxComponentInstances)throw new InvalidDataException("Composition component-instance limit exceeded.");
            var key=(piece.Reader,piece.Document,piece.Number);if(keys.ContainsKey(key))continue;
            if(imports.Count>=limits.MaxPages)throw new InvalidDataException("Composition unique input page count exceeds merge limit.");keys.Add(key,imports.Count+1);imports.Add(key);
        }
        var sources=new List<MergeSource>();var selected=new List<int>();(OfdReader Reader,int Document,int Number)? previous=null;
        void Flush(){if(previous is{}v){sources.Add(new(v.Reader,v.Document,selected.ToArray()));selected.Clear();}}
        foreach(var v in imports){if(previous is{}old&&(!ReferenceEquals(old.Reader,v.Reader)||old.Document!=v.Document))Flush();selected.Add(v.Number);previous=v;}Flush();
        var imported=OfdMerger.BuildForComposition(sources,limits,attachmentDocuments);using var buffer=new MemoryStream();imported.Write(buffer);buffer.Position=0;
        // Deflate may expand incompressible bytes. Staging permits bounded codec/header
        // overhead even with small custom part counts; raw/output budgets stay unchanged.
        var archiveLimit=checked(limits.MaxTotalBytes+limits.MaxTotalBytes/16+limits.MaxParts*1024L+65536);
        using var reader=OfdReader.Open(buffer,new PackageLimits{MaxArchiveBytes=archiveLimit,MaxEntryBytes=limits.MaxPartBytes,MaxTotalUncompressedBytes=limits.MaxTotalBytes,MaxEntries=limits.MaxParts});
        var document=reader.GetDocument();var id=document.MaxUnitId;OfdId Next()=>new(checked(++id));
        var result=new OfdPackageBuilder();using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);long bytes=0;var parts=0;long nodes=0,expandedNodes=0;long objects=0,layers=0;long deferredBytes=0;var deferredParts=0;
        void Add(string name,byte[] data)
        {
            if(++parts>limits.MaxParts-deferredParts||data.LongLength>limits.MaxPartBytes||data.LongLength>limits.MaxTotalBytes-bytes-deferredBytes)throw new InvalidDataException("Composition part/byte limit exceeded.");bytes+=data.LongLength;
            var path=Encoding.UTF8.GetBytes(name);Span<byte> lengths=stackalloc byte[12];BinaryPrimitives.WriteInt32BigEndian(lengths,path.Length);BinaryPrimitives.WriteInt64BigEndian(lengths[4..],data.LongLength);hash.AppendData(lengths);hash.AppendData(path);hash.AppendData(data);result.AddPart(name,data);
        }
        void AddXml(string name,XDocument xml)
        {
            nodes+=XmlSnapshot.Measure(xml,1000000,16*1024*1024).Nodes;if(nodes>limits.MaxNodes)throw new InvalidDataException("Composition XML node limit exceeded.");
            var root=new XElement(xml.Root!);root.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration).Remove();Add(name,OfdXml.Serialize(OfdXml.Document(root)));
        }
        foreach(var name in reader.Parts.Where(n=>n.StartsWith("Doc_0/Res/",StringComparison.Ordinal)||n.StartsWith("Doc_0/Resources/",StringComparison.Ordinal)))
        {var data=reader.ReadPart(name,Math.Min(limits.MaxPartBytes,limits.MaxTotalBytes-bytes));if(name.StartsWith("Doc_0/Resources/",StringComparison.Ordinal))nodes+=XmlSnapshot.Measure(reader.ReadXmlPart(name),1000000,16*1024*1024).Nodes;if(nodes>limits.MaxNodes)throw new InvalidDataException("Composition XML node limit exceeded.");Add(name,data);}
        OfdId? rgb=null;const string rgbPath="Doc_0/Resources/EditedAppearance.xml";
        if(pages.SelectMany(p=>p.Pieces).Any(p=>p.ObjectAppearances?.Values.Any(a=>a.NeedsRgb)==true))
        {
            if(reader.GetResourcePaths().Sum(p=>ResourceDocument.Parse(reader.ReadXmlPart(p)).Resources.Count)>=limits.MaxResources)throw new InvalidDataException("Appearance RGB resource count limit exceeded.");
            rgb=Next();AddXml(rgbPath,OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",new ColorSpaceDefinition().ToXml(rgb.Value)))));
        }
        const string imagePath="Doc_0/Resources/EditedImages.xml";
        var imageIds=new Dictionary<ObjectImageReplacement,OfdId>();
        var imageValues=pages.SelectMany(p=>p.Pieces).SelectMany(p=>p.ImageReplacements?.Values??Enumerable.Empty<ObjectImageReplacement>()).Distinct().ToArray();
        if(imageValues.Length>0)
        {
            if(imageValues.Length>edit.MaxReplacementImageAttempts||reader.GetResourcePaths().Sum(p=>ResourceDocument.Parse(reader.ReadXmlPart(p)).Resources.Count)+(rgb==null?0:1)+imageValues.Length>limits.MaxResources)throw new InvalidDataException("Edited image resource count limit exceeded.");
            var binary=reader.Parts.Where(p=>p.StartsWith("Doc_0/Res/",StringComparison.Ordinal)).Sum(reader.GetPartLength);
            var media=OfdXml.Element("MultiMedias");
            foreach(var image in imageValues)
            {
                if(image.Bytes.LongLength>limits.MaxBinaryBytes-binary)throw new InvalidDataException("Edited image aggregate binary limit exceeded.");binary+=image.Bytes.LongLength;
                var next=Next();imageIds.Add(image,next);var path="Doc_0/Res/EditedImage_"+next+"."+(image.Format=="PNG"?"png":"jpg");Add(path,image.Bytes);
                media.Add(OfdXml.Element("MultiMedia",new XAttribute("ID",next),new XAttribute("Type","Image"),new XAttribute("Format",image.Format),OfdXml.Element("MediaFile","/"+path)));
            }
            AddXml(imagePath,OfdXml.Document(OfdXml.Element("Res",media)));
        }
        var anyPageBlocks=false;var anyPatterns=false;var outputPages=new List<PageReference>();var annotationIndex=new List<XElement>();
        var navigation=new NavigationCollector();var links=new ObjectLinkCollector(navigation);var linkedPages=new List<(string Path,XDocument Page,long Reservation)>();if(attachmentDocuments!=null)foreach(var source in attachmentDocuments)navigation.Register(source.Reader,source.DocumentIndex);
        foreach(var source in imports)navigation.Register(source.Reader,source.Document);
        foreach(var page in pages)
        {
            var content=OfdXml.Element("Content");var pageLinkSources=new List<(OfdId Id,OfdReader Reader,int Document,OfdDestination Destination)>();var pageAnnotations=new List<AnnotationAppearance>();var pageBlocks=0;
            foreach(var piece in page.Pieces)
            {
                var originalLinks=piece.Reader.GetPageLinks(piece.Number,piece.Document);var originalObjects=piece.Reader.GetPage(piece.Number,piece.Document).Objects;
                var number=keys[(piece.Reader,piece.Document,piece.Number)];var originalHost=piece.Reader.GetPage(piece.Number,piece.Document);var stagedHost=reader.GetPage(number);
                var templateObjectMaps=new Dictionary<int,IReadOnlyDictionary<OfdId,OfdId>>();
                var sequence=reader.GetDrawingSequence(number).Where(s=>!s.IsAnnotation).ToArray();
                var ordinals=piece.ObjectTransforms==null&&piece.ObjectAppearances==null&&piece.TextReplacements==null&&piece.ImageReplacements==null&&piece.RemovedObjects==null&&originalLinks.Count==0?null:reader.GetPage(number).Objects.Select((o,i)=>(Id:o.Id!.Value,Ordinal:i)).ToDictionary(v=>v.Id,v=>v.Ordinal);
                var notes=reader.GetPageAnnotationAppearances(number);var visibleNotes=notes.Count(a=>a.Metadata.Visible);var count=sequence.Sum(s=>(long)s.Layer.Objects.Count)+notes.Where(a=>a.Metadata.Visible).Sum(a=>(long)a.DrawingObjectCount);if(count>edit.MaxExpandedObjects-objects||sequence.Length+visibleNotes>4096-layers)throw new InvalidDataException("Composition expanded object/layer limit exceeded.");objects+=count;layers+=sequence.Length+visibleNotes;
                foreach(var source in sequence)
                {
                    // Fixed common Type preserves whole-source scene order after Reader's Type sort.
                    var layer=OfdXml.Element("Layer",new XAttribute("ID",Next()),new XAttribute("Type","Body"),source.Layer.DrawParameter is{}dp?new XAttribute("DrawParam",dp):null);
                    var grouped=source.Layer.Entries?.Any(e=>e.Block!=null)==true;
                    var transformed=grouped?new Queue<XElement?>():null;
                    foreach(var graphic in source.Layer.Objects)
                    {
                        var xml=graphic.ToXml();expandedNodes+=xml.DescendantsAndSelf().LongCount()+piece.Viewports.Count*4L+1;if(expandedNodes>limits.MaxNodes)throw new InvalidDataException("Composition expanded XML node limit exceeded.");
                        var world=piece.Transform;ResolvedObjectLink? link=null;
                        if(!source.IsTemplate&&ordinals!=null&&ordinals.TryGetValue(graphic.Id!.Value,out var ordinal))
                        {
                            if(piece.RemovedObjects?.Contains(ordinal)==true){transformed?.Enqueue(null);continue;}
                            link=originalLinks.FirstOrDefault(l=>!l.IsTemplate&&l.ObjectId==originalObjects[ordinal].Id);
                            if(piece.ObjectTransforms?.TryGetValue(ordinal,out var edited)==true)world=edited;
                            if(piece.ObjectAppearances?.TryGetValue(ordinal,out var appearance)==true)appearance.Apply(xml,rgb);
                            if(piece.ImageReplacements?.TryGetValue(ordinal,out var image)==true)xml.SetAttributeValue("ResourceID",imageIds[image]);
                            if(piece.TextReplacements?.TryGetValue(ordinal,out var replacement)==true)replacement.Apply(xml);
                        }
                        if(source.IsTemplate&&originalLinks.Any(l=>l.TemplateInstance==source.TemplateInstance))
                        {
                            if(!templateObjectMaps.TryGetValue(source.TemplateInstance,out var map))
                            {
                                var originalTemplate=piece.Reader.GetTemplate(originalHost.Templates[source.TemplateInstance].Id,piece.Document);var stagedTemplate=reader.GetTemplate(stagedHost.Templates[source.TemplateInstance].Id);
                                if(originalTemplate.Objects.Count!=stagedTemplate.Objects.Count)throw new InvalidDataException("Staged template object count differs.");
                                map=stagedTemplate.Objects.Select((o,i)=>(Id:o.Id!.Value,Original:originalTemplate.Objects[i].Id!.Value)).ToDictionary(v=>v.Id,v=>v.Original);templateObjectMaps.Add(source.TemplateInstance,map);
                            }
                            link=originalLinks.FirstOrDefault(l=>l.IsTemplate&&l.TemplateInstance==source.TemplateInstance&&l.ObjectId==map[graphic.Id!.Value]);
                        }
                        Transform(xml,piece,world,link?.HasExplicitRegion==true);var objectId=Next();xml.SetAttributeValue("ID",objectId);
                        // A cloned inline pattern owns named cell definitions just like its outer graphic.
                        foreach(var cell in xml.Descendants(OfdXml.Namespace+"CellContent").Elements(OfdXml.Namespace+"PathObject")){cell.SetAttributeValue("ID",Next());anyPatterns=true;}
                        if(link!=null)
                        {
                            OfdLinkRegion? region=null;
                            if(link.HasExplicitRegion)
                            {
                                // Translation changes Boundary, not object-local Region points. Carry the
                                // original snapshot, avoiding subtract/add cancellation or a widened envelope.
                                var physical=link.IsTemplate?piece.Reader.GetTemplate(link.TemplateId!.Value,piece.Document):originalHost;
                                region=physical.Links.Single(l=>l.ObjectId==link.ObjectId).Region!;
                            }
                            xml.Add(OfdObjectLink.Actions(new(link.Destination),region));pageLinkSources.Add((objectId,piece.Reader,piece.Document,link.Destination));
                        }if(transformed==null)layer.Add(xml);else transformed.Enqueue(xml);
                    }
                    if(transformed!=null)
                    {
                        void Emit(IEnumerable<PageBlockEntry> entries,XElement parent)
                        {
                            foreach(var entry in entries)
                                if(entry.Block is{}block)
                                {
                                    if(++pageBlocks>PageBlockTree.MaxBlocks||++expandedNodes>limits.MaxNodes)throw new InvalidDataException("Composition PageBlock/XML budget exceeded before cloning.");
                                    anyPageBlocks=true;var group=OfdXml.Element("PageBlock",new XAttribute("ID",Next()));parent.Add(group);Emit(block.Entries,group);
                                }
                                else if(transformed.Dequeue()is{}leaf)parent.Add(leaf);
                        }
                        Emit(source.Layer.Entries!,layer);
                        if(transformed.Count!=0)throw new InvalidDataException("Composition PageBlock/leaf order differs.");
                    }
                    content.Add(layer);
                }
                foreach(var annotation in notes)
                {
                    var mapped=MapAnnotation(annotation,piece);pageAnnotations.Add(annotation.ReframePageWithIds(Next(),Next(),mapped.Boundary,mapped.Viewport,mapped.AppearanceVisible,piece.Transform,Next));
                }
            }
            var path=$"Doc_0/Pages/Page_{outputPages.Count}/Content.xml";var area=page.Area;
            var root=OfdXml.Element("Page",OfdXml.Element("Area",area.PhysicalBox is{}pb?OfdXml.Element("PhysicalBox",pb):null,area.ApplicationBox is{}ab?OfdXml.Element("ApplicationBox",ab):null,area.ContentBox is{}cb?OfdXml.Element("ContentBox",cb):null,area.BleedBox is{}bb?OfdXml.Element("BleedBox",bb):null),content);
            var pageId=Next();outputPages.Add(new(pageId,path[6..]));var pageXml=OfdXml.Document(root);
            if(pageLinkSources.Count>0){foreach(var link in pageLinkSources){var graphic=pageXml.Descendants().Single(e=>(string?)e.Attribute("ID")==link.Id.ToString());links.Add(graphic,link.Reader,link.Document,link.Destination,area);}var reservation=OfdXml.Serialize(pageXml).LongLength;if(parts+deferredParts>=limits.MaxParts||reservation>limits.MaxPartBytes||reservation>limits.MaxTotalBytes-bytes-deferredBytes)throw new InvalidDataException("Deferred composed link-page part/byte budget exceeded before retention.");deferredParts++;deferredBytes+=reservation;linkedPages.Add((path,pageXml,reservation));}
            else AddXml(path,pageXml);
            foreach(var piece in page.Pieces)navigation.Target(piece.Reader,piece.Document,piece.Reader.GetDocument(piece.Document).Pages[piece.Number-1].Id,pageId,page.Area,piece.Transform);
            if(pageAnnotations.Count>0)
            {
                var annotationPath=$"Doc_0/Annots/Page_{outputPages.Count-1}/Annotations.xml";AddXml(annotationPath,OfdXml.Document(OfdXml.Element("PageAnnot",pageAnnotations.Select(a=>a.ToXml()))));
                annotationIndex.Add(OfdXml.Element("Page",new XAttribute("PageID",pageId),OfdXml.Element("FileLoc","/"+annotationPath)));
            }
        }
        string? annotations=null;if(annotationIndex.Count>0){annotations="Annots/Annotations.xml";AddXml("Doc_0/"+annotations,OfdXml.Document(OfdXml.Element("Annotations",annotationIndex)));}
        var attachmentIndex=reader.GetAttachments().Count>0?document.Attachments:null;
        if(attachmentIndex!=null)AddXml("Doc_0/"+attachmentIndex,reader.ReadXmlPart("Doc_0/"+attachmentIndex));
        links.Finish();foreach(var pending in linkedPages){deferredParts--;deferredBytes-=pending.Reservation;AddXml(pending.Path,pending.Page);}
        var nav=navigation.Build(preserveNavigation);
        AddXml("Doc_0/Document.xml",new OfdDocument(id,Box.A4,outputPages,publicResources:reader.GetResourcePaths().Select(p=>"/"+p).Concat(rgb==null?[]:["/"+rgbPath]).Concat(imageIds.Count==0?[]:["/"+imagePath]),annotations:annotations,attachments:attachmentIndex,navigation:nav){Permissions=document.Permissions,ViewPreferences=document.ViewPreferences}.ToXml());
        var info=metadata with{DocId="composed-metadata"};hash.AppendData("OFDRW.NET composed document v1"u8);hash.AppendData(OfdXml.Serialize(new OfdRoot([new(info,"Doc_0/Document.xml")]).ToXml()));
        var digest=hash.GetHashAndReset();digest[6]=(byte)((digest[6]&15)|128);digest[8]=(byte)((digest[8]&63)|128);info=metadata with{DocId=Convert.ToHexString(digest.AsSpan(0,16)).ToLowerInvariant()};
        AddXml("OFD.xml",new OfdRoot([new(info,"Doc_0/Document.xml")]).ToXml());if(annotationIndex.Count>0||attachmentIndex!=null||nav.HasContent||links.HasContent)OfdMerger.ValidateAnnotationOutput(result);if(anyPatterns||reader.GetResources().Resources.Any(r=>r.Descriptor.Kind==ResourceKind.CompositeGraphicUnit))OfdMerger.ValidateCompositeOutput(result);if(anyPageBlocks)OfdMerger.ValidateStructureOutput(result);return result;
    }
    private static Box Translate(Box box,AffineMatrix world)=>new(box.X+world.E,box.Y+world.F,box.Width,box.Height);
    private static void Transform(XElement graphic,PagePiece piece,AffineMatrix world,bool explicitRegion=false)
    {
        var before=Box.Parse(graphic.RequireAttribute("Boundary"));var after=explicitRegion?Translate(before,world):Map(before,world);var original=graphic.Attribute("CTM")is{}ctm?AffineMatrix.Parse(ctm.Value):AffineMatrix.Identity;
        var move=new AffineMatrix(1,0,0,1,before.X,before.Y).Then(world).Then(new(1,0,0,1,-after.X,-after.Y));
        graphic.SetAttributeValue("Boundary",after);graphic.SetAttributeValue("CTM",original.Then(move));
        var clips=graphic.Element(OfdXml.Namespace+"Clips");
        if(clips==null){clips=OfdXml.Element("Clips");graphic.Add(clips);}
        var trans=clips.Attribute("TransFlag")is{}flag&&XmlConvert.ToBoolean(flag.Value);clips.SetAttributeValue("TransFlag","false");
        var extra=piece.Viewports.Where(b=>after.X<b.X||after.Y<b.Y||after.X+after.Width>b.X+b.Width||after.Y+after.Height>b.Y+b.Height).ToArray();
        var quad=!(world.B==0&&world.C==0||world.A==0&&world.D==0);
        var groups=clips.Elements(OfdXml.Namespace+"Clip").ToArray();if(groups.Length+extra.Length+(quad?1:0)>128)throw new InvalidDataException("Composition clip-group limit exceeded.");
        foreach(var group in groups)
        {
            var areas=group.Elements(OfdXml.Namespace+"Area").ToArray();if(areas.Length is <1 or >128)throw new InvalidDataException("Composition clip-area count outside limits.");
            foreach(var area in areas)
            {
                var matrix=area.Attribute("CTM")is{}a?AffineMatrix.Parse(a.Value):AffineMatrix.Identity;if(trans)matrix=matrix.Then(original);area.SetAttributeValue("CTM",matrix.Then(move));
            }
        }
        foreach(var box in extra)
        {
            var x=box.X-after.X;var y=box.Y-after.Y;var path=new PathData([new("S",x,y),new("L",x+box.Width,y),new("L",x+box.Width,y+box.Height),new("L",x,y+box.Height),new("C")]);
            clips.Add(OfdXml.Element("Clip",OfdXml.Element("Area",OfdXml.Element("Path",new XAttribute("Stroke","false"),new XAttribute("Fill","true"),OfdXml.Element("AbbreviatedData",path)))));
        }
        if(quad)
        {
            var points=new[]{new Point(before.X,before.Y),new Point(before.X+before.Width,before.Y),new Point(before.X+before.Width,before.Y+before.Height),new Point(before.X,before.Y+before.Height)}.Select(world.Transform).Select(p=>new Point(p.X-after.X,p.Y-after.Y)).ToArray();
            var path=new PathData([new("S",points[0].X,points[0].Y),new("L",points[1].X,points[1].Y),new("L",points[2].X,points[2].Y),new("L",points[3].X,points[3].Y),new("C")]);
            clips.Add(OfdXml.Element("Clip",OfdXml.Element("Area",OfdXml.Element("Path",new XAttribute("Stroke","false"),new XAttribute("Fill","true"),OfdXml.Element("AbbreviatedData",path)))));
        }
        if(!clips.HasElements)clips.Remove();
    }
}
