using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Font;

namespace Ofdrw.Tool;

public sealed record EditLimits(int MaxOperations=10000,int MaxOperationWork=1000000,int MaxMetadataCharacters=32768,MergeLimits? Merge=null,int MaxComponentInstances=10000,int MaxExpandedObjects=100000,int MaxTextCharacters=4096,int MaxFontBytes=64*1024*1024,int MaxFonts=32,int MaxTextCodes=256)
{
    public int MaxReplacementImageBytes {get;init;}=8*1024*1024;
    public int MaxReplacementImagePixels {get;init;}=4*1024*1024;
    public int MaxReplacementImageAttempts {get;init;}=16;
    public long MaxReplacementImageBytesTotal {get;init;}=32L*1024*1024;
}
/// <summary>Supported page editing into a new single-document package. Pages are1-based;
/// readers remain caller-owned. Cropping is a viewport change, never redaction.
/// Declared signatures and unported document semantics reject instead of being silently lost.</summary>
public sealed partial class OfdEditor
{
    private sealed record Page(OfdReader Reader,int Document,int Number,Box? Crop=null,PageComposition? Composition=null);
    private readonly List<Page> pages=[];
    private readonly List<MergeSource> attachmentDocuments=[];
    private readonly EditLimits limits;
    private readonly MergeLimits merge;
    private readonly DateOnly modified;
    private DocumentInfo metadata;
    private bool preserveNavigation=true;
    private int operations,work;
    private readonly HashSet<SfntFont> replacementFonts=[];
    private int replacementFontBytes;
    public int PageCount=>pages.Count;
    public DocumentInfo Metadata=>metadata;
    public OfdEditor(OfdReader source,int documentIndex=0,DateOnly? modificationDate=null,EditLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(source);this.limits=limits??new();merge=this.limits.Merge??new();
        if(this.limits.MaxOperations<=0||this.limits.MaxOperationWork<=0||this.limits.MaxMetadataCharacters<=0||this.limits.MaxComponentInstances<=0||this.limits.MaxExpandedObjects<=0||merge.MaxPages<=0)throw new ArgumentOutOfRangeException(nameof(limits));
        if(this.limits.MaxTextCharacters is <1 or >16384||this.limits.MaxFonts is <1 or >128||this.limits.MaxFontBytes is <1 or >256*1024*1024||this.limits.MaxTextCodes is <1 or >1024)throw new ArgumentOutOfRangeException(nameof(limits));
        ValidateImageLimits(this.limits);
        Signed(source);source.RequireUnrestrictedPermissions(documentIndex,"Page editing");var count=source.GetPageCount(documentIndex);if(count<1||count>merge.MaxPages)throw new InvalidDataException("Editor initial page count outside limits.");
        modified=modificationDate??DateOnly.FromDateTime(DateTime.UtcNow);metadata=source.Root.Documents[documentIndex].Info with{ModificationDate=modified,OriginalModificationDate=null};ValidateMetadata(metadata);
        CheckAttachmentDocument(source,documentIndex);RegisterAttachmentDocument(source,documentIndex);
        for(var i=1;i<=count;i++)pages.Add(new(source,documentIndex,i));
    }
    private static void Signed(OfdReader source)
    {source.RequireNoEntryManifestForEditing();if(source.Root.Documents.Any(d=>d.Signatures!=null))throw new NotSupportedException("Page editing refuses declared signed OFD; no signature validity is preserved.");}
    private bool HasAttachmentDocument(OfdReader reader,int document)=>attachmentDocuments.Any(s=>ReferenceEquals(s.Reader,reader)&&s.DocumentIndex==document);
    private static bool HasDocumentData(OfdReader reader,int document)=>reader.GetDocument(document).Attachments!=null||reader.GetNavigation(document).HasContent;
    private void CheckAttachmentDocument(OfdReader reader,int document)
    {if(HasDocumentData(reader,document)&&!HasAttachmentDocument(reader,document)&&attachmentDocuments.Count>=merge.MaxSources)throw new InvalidDataException("Editor document data registry limit exceeded.");}
    private void RegisterAttachmentDocument(OfdReader reader,int document)
    {if(HasDocumentData(reader,document)&&!HasAttachmentDocument(reader,document))attachmentDocuments.Add(new(reader,document,[]));}
    /// <summary>Explicitly remove all source bookmarks/outlines from the output, including future inserted sources. Not redaction.</summary>
    public OfdEditor ClearNavigation(){Charge(1);preserveNavigation=false;return this;}
    private void Charge(int n)
    {if(operations>=limits.MaxOperations||n>limits.MaxOperationWork-work)throw new InvalidDataException("Editor operation/work limit exceeded.");operations++;work+=n;}
    private void ApplyComposition(int index,Page page,PageComposition value,int baseWork)
    {
        var cost=baseWork+value.TextValidationWork+value.AnnotationValidationWork;if(operations>=limits.MaxOperations||cost>limits.MaxOperationWork-work)throw new InvalidDataException("Editor operation/replacement/annotation work limit exceeded.");value.ValidateAnnotations(merge);value.ValidateTextFits();value.ValidateLinks();Charge((int)cost);pages[index]=page with{Composition=value,Crop=null};
    }
    private int Index(int page)
    {if(page<1||page>pages.Count)throw new ArgumentOutOfRangeException(nameof(page),"Editor pages start at one.");return page-1;}
    private int Before(int page)
    {if(page<1||page>pages.Count+1)throw new ArgumentOutOfRangeException(nameof(page),"Insert position is1..PageCount+1.");return page-1;}
    private void ValidateMetadata(DocumentInfo info)
    {
        DocumentMetadata.ValidateForEdit(info,limits.MaxMetadataCharacters);
    }
    /// <summary>Replace the supported metadata snapshot. DocID is regenerated at Build;
    /// ModDate is the editor's fixed UTC-date policy (or explicit constructor date).</summary>
    public OfdEditor SetMetadata(DocumentInfo info)
    {ArgumentNullException.ThrowIfNull(info);ValidateMetadata(info);Charge(1);metadata=info with{ModificationDate=modified,OriginalModificationDate=null};return this;}
    /// <summary>Remove a batch against the current page snapshot. Invalid, duplicate and delete-all selections reject atomically.</summary>
    public OfdEditor RemovePages(IReadOnlyList<int> numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);if(numbers.Count==0||numbers.Count>=pages.Count)throw new ArgumentException("Remove requires a nonempty selection leaving at least one page.");
        var indices=new HashSet<int>();foreach(var number in numbers)if(!indices.Add(Index(number)))throw new ArgumentException("Duplicate page in remove batch.");Charge(pages.Count);
        for(var i=pages.Count-1;i>=0;i--)if(indices.Contains(i))pages.RemoveAt(i);return this;
    }
    /// <summary>Move to a final1-based position after removal; no shifting interpretation of the target.</summary>
    public OfdEditor MovePage(int number,int to)
    {var from=Index(number);var target=Index(to);Charge(pages.Count);var page=pages[from];pages.RemoveAt(from);pages.Insert(target,page);return this;}
    public OfdEditor Reorder(IReadOnlyList<int> order)
    {
        ArgumentNullException.ThrowIfNull(order);if(order.Count!=pages.Count)throw new ArgumentException("Reorder must be a full page permutation.");var seen=new HashSet<int>();var next=new List<Page>(order.Count);
        foreach(var number in order){var index=Index(number);if(!seen.Add(index))throw new ArgumentException("Reorder has duplicate pages.");next.Add(pages[index]);}Charge(pages.Count);pages.Clear();pages.AddRange(next);return this;
    }
    public OfdEditor DuplicatePage(int number,int before)
    {var page=pages[Index(number)];var index=Before(before);if(pages.Count>=merge.MaxPages)throw new InvalidDataException("Editor page count limit exceeded.");Charge(pages.Count);pages.Insert(index,page with{});return this;}
    /// <summary>Insert original source pages before a current output position. Null selects all source pages;
    /// selection order/repeats are explicit and source IDs/resources are safely rebound at Build.</summary>
    public OfdEditor InsertPages(int before,OfdReader source,int documentIndex=0,IReadOnlyList<int>? numbers=null)
    {
        var index=Before(before);ArgumentNullException.ThrowIfNull(source);Signed(source);source.RequireUnrestrictedPermissions(documentIndex,"Page editing");CheckAttachmentDocument(source,documentIndex);var count=source.GetPageCount(documentIndex);
        if(numbers==null&&count>merge.MaxPages-pages.Count)throw new InvalidDataException("Editor inserted page count outside limits.");
        var selection=numbers??Enumerable.Range(1,count).ToArray();if(selection.Count<1||selection.Count>merge.MaxPages-pages.Count)throw new InvalidDataException("Editor inserted page count outside limits.");
        var next=new List<Page>(selection.Count);foreach(var n in selection){if(n<1||n>count)throw new ArgumentOutOfRangeException(nameof(numbers));next.Add(new(source,documentIndex,n));}Charge(pages.Count+selection.Count);pages.InsertRange(index,next);RegisterAttachmentDocument(source,documentIndex);return this;
    }
    public OfdEditor CropPage(int number,Box crop)
    {
        var index=Index(number);var page=pages[index];var area=page.Composition?.Area??page.Reader.GetPageArea(page.Number,page.Document);var physical=page.Composition?.Area.PhysicalBox??page.Crop??page.Reader.GetPageBox(page.Number,page.Document);
        ValidateCrop(physical,crop);var cropped=Cropped(area,crop);if(page.Composition is{}composition)ApplyComposition(index,page,composition with{Area=cropped},1);else{Charge(1);pages[index]=page with{Crop=crop};}return this;
    }
    private PageComposition Composition(Page page)
    {
        if(page.Composition is{}value)return value;var result=PageComposition.Source(page.Reader,page.Document,page.Number);return page.Crop is{}crop?result with{Area=Cropped(result.Area,crop)}:result;
    }
    /// <summary>Rotate all content/templates, clip geometry and area boxes clockwise
    /// by90/180/270degrees around the current physical top-left;90/270swap width/height.</summary>
    public OfdEditor RotatePage(int number,int clockwiseDegrees)
    {
        var index=Index(number);var value=Composition(pages[index]).Rotate(clockwiseDegrees);ApplyComposition(index,pages[index],value,value.Pieces.Sum(p=>1+(p.ObjectTransforms?.Count??0)+(p.ObjectAppearances?.Count??0)));return this;
    }
    /// <summary>Fit the current physical page uniformly and centrally to a new paper
    /// box in millimetres. Source viewports remain clips, never redaction. Optional
    /// area boxes and navigation coordinates transform; numeric zoom is retained.
    /// Supported annotation appearances scale with content; exact path/pen limits and
    /// explicit link-region transform restrictions still apply.</summary>
    public OfdEditor FitPage(int number,Box target)
    {
        var index=Index(number);var value=Composition(pages[index]).Fit(target);
        ApplyComposition(index,pages[index],value,value.Pieces.Sum(p=>1+p.Viewports.Count+(p.ObjectTransforms?.Count??0)+(p.ObjectAppearances?.Count??0)));return this;
    }
    /// <summary>Stack an original source page as one complete template/content scene.
    /// Host Physical/Application canvas and print hints remain; source viewports clip its
    /// own objects. Original world coordinates plus dx/dy are used without fit/scale.
    /// Existing host document navigation is retained. The overlay source must have no
    /// document bookmarks/outlines unless navigation was explicitly cleared.</summary>
    public OfdEditor OverlayPage(int number,OfdReader source,int sourcePage,int documentIndex=0,double dx=0,double dy=0,bool behind=false,bool annotationLayers=false)
    {
        var index=Index(number);ArgumentNullException.ThrowIfNull(source);Signed(source);source.RequireUnrestrictedPermissions(documentIndex,"Page editing");CheckAttachmentDocument(source,documentIndex);
        // A navigation-free donor cannot contribute competing bookmark names/targets.
        // Existing host destinations still bind to their own source-page piece, whose
        // transform and final viewport are validated by the normal navigation collector.
        if(preserveNavigation&&source.GetNavigation(documentIndex).HasContent)throw new NotSupportedException("Overlay source document navigation is unsupported; use a navigation-free source or explicitly ClearNavigation.");
        var current=Composition(pages[index]);var addition=PageComposition.Source(source,documentIndex,sourcePage);
        if((current.HasDeclaredAnnotations||addition.HasDeclaredAnnotations)&&!annotationLayers)throw new NotSupportedException("Overlay with declared annotations requires annotationLayers consent: body pieces stack first, then their separate annotation pieces above all body content.");
        if(current.Pieces.Count>=limits.MaxComponentInstances)throw new InvalidDataException("Composition component-instance limit exceeded.");var result=current.Overlay(addition,dx,dy,behind);ApplyComposition(index,pages[index],result,result.Pieces.Count);RegisterAttachmentDocument(source,documentIndex);return this;
    }
    /// <summary>Transform one original direct host object in current page-world mm.
    /// IDs select input objects, not templates. Mixed pages must be built/reopened
    /// before selection; content, hard Boundary and existing clips transform together.</summary>
    public OfdEditor TransformObject(int number,OfdId objectId,AffineMatrix worldTransform)
    {
        var selected=SelectObject(number,objectId,allowComposite:true);var result=Composition(selected.Page).TransformObject(selected.Ordinal,selected.Object.Boundary??throw new InvalidDataException("Selected object lacks Boundary."),worldTransform);ApplyComposition(selected.Index,selected.Page,result,selected.Count+1);return this;
    }
    /// <summary>Remove one supported original host graphic from the current page snapshot,
    /// including a leaf in a supported PageBlock. Templates and annotations are not selected.
    /// Source resource/graph validation still precedes output; resource and attachment bytes
    /// may remain. This changes drawing content and is never a redaction guarantee.</summary>
    public OfdEditor RemoveObject(int number,OfdId objectId)
    {
        var selected=SelectObject(number,objectId,allowComposite:true);var result=Composition(selected.Page).RemoveObject(selected.Ordinal);ApplyComposition(selected.Index,selected.Page,result,selected.Count+1);return this;
    }
    /// <summary>Replace a single plain Latin/Han TextCode using its embedded cmap/hmtx.
    /// Retains baseline/font/style; remeasures advances without shaping, fallback,
    /// reflow or shrink. Conservative ink/advance overflow rejects atomically.</summary>
    public OfdEditor ReplaceText(int number,OfdId objectId,string text)
    {
        ArgumentNullException.ThrowIfNull(text);return ReplaceTextCore(number,objectId,[text],false);
    }
    /// <summary>Atomically replace all TextCode contents in source order. Count must
    /// match. Optional X/Y retain previous-anchor inheritance, including empty codes;
    /// all spacing is remeasured. No run insertion, paragraph reflow or shaping.</summary>
    public OfdEditor ReplaceTextCodes(int number,OfdId objectId,IReadOnlyList<string> texts)=>ReplaceTextCore(number,objectId,texts,true);
    private OfdEditor ReplaceTextCore(int number,OfdId objectId,IReadOnlyList<string> texts,bool multiple)
    {
        ArgumentNullException.ThrowIfNull(texts);var count=texts.Count;if(count<1||count>limits.MaxTextCodes)throw new InvalidDataException("Replacement TextCode count limit exceeded.");var snapshot=new string[count];long characters=0;
        for(var i=0;i<count;i++){snapshot[i]=texts[i]??throw new ArgumentException("Replacement TextCode content must not be null.");characters+=snapshot[i].Length;if(characters>limits.MaxTextCharacters)throw new InvalidDataException("Combined replacement text character limit exceeded.");}
        var selected=SelectObject(number,objectId);var composition=Composition(selected.Page);
        if(composition.Pieces.Count!=1)throw new NotSupportedException("Text selection on mixed pieces requires Build/reopen/inspect first.");var id=TextReplacement.ValidateSource(selected.Object,multiple,limits.MaxTextCodes,count);var catalog=selected.Page.Reader.GetPageResources(selected.Page.Number,selected.Page.Document);
        if(operations>=limits.MaxOperations)throw new InvalidDataException("Editor operation limit exceeded.");var font=catalog.ResolveEmbeddedFont(id).Font;var fresh=!replacementFonts.Contains(font);var length=0;
        if(fresh)
        {
            if(replacementFonts.Count>=limits.MaxFonts||font.DataLength>limits.MaxFontBytes-replacementFontBytes)throw new InvalidDataException("Replacement font cache limit exceeded.");length=font.DataLength;
        }
        var measured=TextReplacement.Measure(selected.Object,snapshot,font!,Math.Max(0,limits.MaxOperationWork-work-selected.Count-1));var result=composition.ReplaceText(selected.Ordinal,measured.Replacement);ApplyComposition(selected.Index,selected.Page,result,selected.Count+1+measured.Work);
        if(fresh){replacementFonts.Add(font);replacementFontBytes+=length;}return this;
    }
    /// <summary>Override selected source graphic appearance without changing shared
    /// DrawParams, paint flags or content. Hidden data is retained, not redacted.</summary>
    public OfdEditor SetObjectAppearance(int number,OfdId objectId,ObjectAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);var selected=SelectObject(number,objectId);appearance.Validate(selected.Object.Kind);
        var result=Composition(selected.Page).SetAppearance(selected.Ordinal,appearance);ApplyComposition(selected.Index,selected.Page,result,selected.Count+1);return this;
    }
    private (int Index,Page Page,int Ordinal,GraphicObject Object,int Count) SelectObject(int number,OfdId objectId,bool allowComposite=false)
    {
        var index=Index(number);objectId.Validate();var page=pages[index];var objects=page.Reader.GetPage(page.Number,page.Document).Objects;
        var matches=objects.Select((o,i)=>(Object:o,Ordinal:i)).Where(v=>v.Object.Id==objectId).Take(2).ToArray();if(matches.Length!=1)throw new ArgumentException("Object ID must identify exactly one original direct host object; inspect a materialized page for templates/mixed pieces.");
        var selected=matches[0];if(selected.Object.Name.Namespace!=OfdXml.Namespace||!(selected.Object.Name.LocalName is "PathObject"or"TextObject"or"ImageObject"||allowComposite&&selected.Object.Kind=="CompositeObject"))throw new NotSupportedException("This object kind is not supported by affine editing.");
        if(page.Composition is{Pieces.Count:1}composition&&composition.Pieces[0].RemovedObjects?.Contains(selected.Ordinal)==true)throw new ArgumentException("Object is already removed from the current page snapshot.");
        return(index,page,selected.Ordinal,selected.Object,objects.Count);
    }
    private static void ValidateCrop(Box physical,Box crop)
    {
        crop.Validate();if(new[]{physical.X,physical.Y,physical.X+physical.Width,physical.Y+physical.Height,crop.X,crop.Y,crop.X+crop.Width,crop.Y+crop.Height}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e9))throw new NotSupportedException("Editor crop coordinates exceed supported bounds.");
        if(crop.Width<.01||crop.Height<.01||crop.Width>5000||crop.Height>5000||crop.X<physical.X||crop.Y<physical.Y||crop.X+crop.Width>physical.X+physical.Width||crop.Y+crop.Height>physical.Y+physical.Height)throw new ArgumentException("Crop must be a positive supported rectangle contained in the current physical page.");
    }
    private static PageArea Cropped(PageArea area,Box crop)
    {
        Box? Clip(Box? box)
        {
            if(box is not{}b)return null;var x=Math.Max(crop.X,b.X);var y=Math.Max(crop.Y,b.Y);var right=Math.Min(crop.X+crop.Width,b.X+b.Width);var bottom=Math.Min(crop.Y+crop.Height,b.Y+b.Height);
            if(!double.IsFinite(right)||!double.IsFinite(bottom)||right<=x||bottom<=y)throw new NotSupportedException("Crop would make a resolved page-area box empty; this editor does not discard or relax it.");return new(x,y,right-x,bottom-y);
        }
        return new(crop,Clip(area.ApplicationBox),Clip(area.ContentBox),Clip(area.BleedBox));
    }
    internal static void ApplyCrop(XDocument page,Box crop)
    {
        var root=page.Root!;var old=root.RequireElement("Area");Box? Read(string name)=>old.Element(OfdXml.Namespace+name)is{}e?Box.Parse(e.Value):null;
        var area=new PageArea(Read("PhysicalBox"),Read("ApplicationBox"),Read("ContentBox"),Read("BleedBox"));ValidateCrop(area.EffectiveBox??throw new InvalidDataException("Edited page lacks an effective area."),crop);var result=Cropped(area,crop);
        old.ReplaceWith(OfdXml.Element("Area",OfdXml.Element("PhysicalBox",crop),result.ApplicationBox is{}a?OfdXml.Element("ApplicationBox",a):null,result.ContentBox is{}c?OfdXml.Element("ContentBox",c):null,result.BleedBox is{}b?OfdXml.Element("BleedBox",b):null));
    }
    public OfdPackageBuilder Build()
    {
        if(pages.Any(p=>p.Composition!=null))return PageComposition.Build(pages.Select(Composition).ToArray(),metadata,limits,merge,attachmentDocuments,preserveNavigation);
        // Adjacent selections share a source slice; interleaving remains ordered and
        // is still bounded by the unchanged merge source/group/resource budgets.
        var sources=new List<MergeSource>();var numbers=new List<int>();Page? previous=null;
        void Flush(){if(previous!=null){sources.Add(new(previous.Reader,previous.Document,numbers.ToArray()));numbers.Clear();}}
        foreach(var page in pages){if(previous!=null&&(!ReferenceEquals(previous.Reader,page.Reader)||previous.Document!=page.Document))Flush();numbers.Add(page.Number);previous=page;}Flush();
        return OfdMerger.BuildEdited(sources,pages.Select(p=>p.Crop).ToArray(),metadata,merge,attachmentDocuments,preserveNavigation);
    }
    public void Write(string path)=>Build().Write(path);
    public void Write(Stream output,bool leaveOpen=true)=>Build().Write(output,leaveOpen);
}
