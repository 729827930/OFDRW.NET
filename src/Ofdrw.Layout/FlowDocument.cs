using System.Buffers;
using System.Globalization;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Writer;

namespace Ofdrw.Layout;

public enum FlowAlignment { Left, Center, Right, Justify }
public enum TableRowFlow { Whole, SplitOversizedText, SplitOversizedContent }
public enum FlowVerticalAlignment { Top, Center, Bottom }
public sealed record FlowPage(double Width=210,double Height=297,double Left=20,double Top=20,double Right=20,double Bottom=20);
/// <summary>Sizes/indent/spacing are millimetres except LineSpacing: a minimum font-size multiplier.
/// Deliberately unshaped horizontal Latin/Han; no fallback/justification/hyphenation/BiDi.</summary>
public sealed record ParagraphStyle(int Font,double Size=4.5,double LineSpacing=1.2,double FirstLineIndent=0,double Before=0,double After=2,FlowAlignment Alignment=FlowAlignment.Left,bool KeepTogether=false,int OrphanLines=1,int WidowLines=1,Rgba? Color=null)
{
    internal string? TableShapingScript {get;init;}
    /// <summary>Nonnegative left indentation in millimetres applied to every line of the paragraph.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double LeftIndent {get;init;}
    /// <summary>Nonnegative right indentation in millimetres subtracted from available line width.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double RightIndent {get;init;}
}
[method: System.Text.Json.Serialization.JsonConstructor]
public sealed record TableTextStyle(int Font,double Size=4.5,double LineSpacing=1.2,FlowAlignment Alignment=FlowAlignment.Left,Rgba? Color=null)
{
    /// <summary>Explicit simple horizontal latn/hani shaping for plain table text or Content text.
    /// Null preserves unshaped layout. Rich spans with this style reject; no implicit fallback.</summary>
    public string? ShapingScript {get;init;}
    // Retain the original four-argument constructor/deconstruction for existing consumers.
    public TableTextStyle(int Font,double Size,double LineSpacing,FlowAlignment Alignment):this(Font,Size,LineSpacing,Alignment,null){}
    public void Deconstruct(out int Font,out double Size,out double LineSpacing,out FlowAlignment Alignment)
    {Font=this.Font;Size=this.Size;LineSpacing=this.LineSpacing;Alignment=this.Alignment;}
}
/// <summary>Plain unshaped cell text. Null Style inherits the table default; MinimumHeight is the
/// whole cell's minimum height in mm, including table padding. Rows grow to fit measured content.
/// Center is the pinned Cell default; the legacy string-table API retains Top.</summary>
public sealed record FlowTableCell(string Text,TableTextStyle? Style=null,FlowVerticalAlignment VerticalAlignment=FlowVerticalAlignment.Center,double MinimumHeight=0)
{
    /// <summary>Horizontal logical columns occupied by this cell,1..16. Each row must cover
    /// every table column exactly once. No placeholder cells.</summary>
    public int ColumnSpan {get;init;}=1;
    /// <summary>Consecutive logical rows occupied,1..16. Covered cells are omitted in subsequent
    /// rows. Connected spanning rows stay together on one page; a repeated header cell may span only within its header band.</summary>
    public int RowSpan {get;init;}=1;
    /// <summary>Image-only cell: Text must be empty; horizontal placement belongs to Image.
    /// The existing constructor/deconstruction remains unchanged.</summary>
    public FlowCellImage? Image {get;init;}
    /// <summary>Unshaped text spans form one wrapped paragraph. Text must be empty and Image null.
    /// Null span fields inherit the resolved cell Style. The list is snapshotted when added.</summary>
    public IReadOnlyList<FlowSpan>? Spans {get;init;}
    /// <summary>Exclusive ordered block stream: Text must be empty, Image/Spans null.
    /// Text paragraphs and explicit images stack vertically; no inline flow or nesting.</summary>
    public IReadOnlyList<FlowCellBlock>? Content {get;init;}
}
public sealed record FlowLimits(int MaxBlocks=10000,int MaxScalars=100000,int MaxPages=1000,int MaxLines=20000,int MaxOutputGlyphs=100000,int MaxCells=10000,int MaxGlyphs=4096,int MaxOutlineCommands=500000,long MaxWork=16000000,long MaxBinaryBytes=64*1024*1024,int MaxImages=256,int MaxSpans=10000,int MaxTextObjects=20000)
{
    public int MaxDecorations {get;init;}=20000;
    public int MaxCellContentBlocks {get;init;}=20000;
}
public sealed record FlowLine(int Page,int Block,int Row,int Column,bool Header,string Text,int SourceStart,int SourceLength,bool HardBreak,double X,double Y,double Width,double Height,double Baseline)
{
    /// <summary>Zero-based block in an explicit cell Content stream. SourceStart is local to that block.
    /// Null for the existing paragraph/plain/rich cell modes.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ContentIndex {get;init;}
}
public sealed record FlowResult(OfdPackageBuilder Package,int PageCount,IReadOnlyList<FlowLine> Lines)
{
    /// <summary>Optional separate margin text trace. Existing body Lines/constructor/deconstruction remain unchanged.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowPageTextLine>? PageTexts {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowTableFragment>? TableFragments {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowBoxTrace>? Boxes {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowPositionedTrace>? PositionedParagraphs {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowPositionedImageTrace>? PositionedImages {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowImageBlockTrace>? ImageBlocks {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowFloatTrace>? Floats {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowAnchorTrace>? Anchors {get;init;}
}

/// <summary>Single-column automatic block flow, measured paragraphs, aspect-fit images and unsplit table rows.
/// Builds a new document; unsupported/overflow input fails before output. Not the complete Java layout API.</summary>
public sealed partial class FlowDocument
{
    private abstract record Block;
    private sealed record PageBreak:Block;
    private sealed record Paragraph(string Text,ParagraphStyle Style):Block;
    private sealed record Image(byte[] Bytes,string Format,int PixelsX,int PixelsY,double? Width,double After):Block;
    private sealed record TableCell(string Text,ParagraphStyle Style,FlowVerticalAlignment VerticalAlignment,double MinimumHeight,FlowCellImage? Image=null,RichSpan[]? Spans=null,CellBlock[]? Content=null,int ColumnSpan=1,int RowSpan=1);
    private sealed record Table(TableCell[][] Rows,double[] Weights,double Padding,int HeaderRows,int[][] Starts,TableRowFlow RowFlow=TableRowFlow.Whole):Block
    {public bool RepeatHeader=>HeaderRows>0;}
    private sealed record FontData(byte[] Bytes,SfntFont Metrics,string Name);
    private readonly List<FontData> fonts=[];
    private readonly List<Block> blocks=[];
    private readonly FlowPage page;
    private readonly FlowLimits limits;
    private readonly DocumentInfo info;
    private long binaryBytes,imagePixels;
    private long textUnits;
    private int cells,imageCount,cellContentBlocks;
    public FlowDocument(FlowPage? page=null,DocumentInfo? info=null,FlowLimits? limits=null)
    {
        this.page=page??new();this.info=info??new(Guid.NewGuid().ToString("N"),Creator:"OFDRW.NET automatic flow");this.limits=limits??new();
        var p=this.page;if(new[]{p.Width,p.Height,p.Left,p.Right,p.Top,p.Bottom}.Any(v=>!double.IsFinite(v))||p.Width is <1 or >5000||p.Height is <1 or >5000||p.Left<0||p.Right<0||p.Top<0||p.Bottom<0||p.Width-p.Left-p.Right<=0||p.Height-p.Top-p.Bottom<=0)throw new ArgumentException("Invalid flow page/body geometry.",nameof(page));
        if(this.limits.MaxBlocks<=0||this.limits.MaxScalars<=0||this.limits.MaxPages<=0||this.limits.MaxLines<=0||this.limits.MaxOutputGlyphs<=0||this.limits.MaxCells<=0||this.limits.MaxGlyphs<=0||this.limits.MaxOutlineCommands<=0||this.limits.MaxWork<=0||this.limits.MaxBinaryBytes<=0||this.limits.MaxImages<=0||this.limits.MaxSpans<=0||this.limits.MaxTextObjects<=0||this.limits.MaxDecorations<=0||this.limits.MaxCellContentBlocks<=0)throw new ArgumentOutOfRangeException(nameof(limits));
    }
    public int AddFont(string name,ReadOnlySpan<byte> bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);if(fonts.Count>=16||bytes.Length>limits.MaxBinaryBytes-binaryBytes)throw new InvalidDataException("Flow font/binary budget exceeded.");
        var font=SfntFont.Load(bytes);if(!font.CanEmbedOutlines)throw new NotSupportedException("Flow needs a permitted embedded outline font and caller asset rights.");
        fonts.Add(new(bytes.ToArray(),font,name));binaryBytes+=bytes.Length;return fonts.Count;
    }
    private void Style(ParagraphStyle s)
    {
        ArgumentNullException.ThrowIfNull(s);if(s.Font<1||s.Font>fonts.Count)throw new ArgumentException("Unknown flow font.");
        if(!Enum.IsDefined(s.Alignment)||new[]{s.Size,s.LineSpacing,s.FirstLineIndent,s.LeftIndent,s.RightIndent,s.Before,s.After}.Any(v=>!double.IsFinite(v))||s.Size is <.1 or >100||s.LineSpacing<1||s.LineSpacing>10||s.FirstLineIndent<0||s.LeftIndent<0||s.RightIndent<0||s.Before<0||s.After<0||s.OrphanLines is <1 or >1000||s.WidowLines is <1 or >1000)throw new ArgumentException("Invalid flow paragraph style.");
    }
    private void Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);if(text.Length>2L*limits.MaxScalars-textUnits)throw new InvalidDataException("Flow source text budget exceeded.");textUnits+=text.Length;
    }
    private void Add(Block block){if(blocks.Count>=limits.MaxBlocks)throw new InvalidDataException("Flow block limit exceeded.");blocks.Add(block);}
    /// <summary>Consume the current page's remaining body area, like the pinned PageAreaFiller.
    /// The next block starts a fresh page. Leading/consecutive commands retain blank pages;
    /// a trailing command does not eagerly create an extra page. Counts toward MaxBlocks.</summary>
    public FlowDocument AddPageBreak(){Add(new PageBreak());return this;}
    public FlowDocument AddParagraph(string text,ParagraphStyle style)
    {Style(style);if(blocks.Count>=limits.MaxBlocks)throw new InvalidDataException("Flow block limit exceeded.");Text(text);Add(new Paragraph(text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n'),style));return this;}
    public FlowDocument AddImage(ReadOnlySpan<byte> encoded,double? width=null,double after=2)
    {
        if(imageCount>=limits.MaxImages||blocks.Count>=limits.MaxBlocks)throw new InvalidDataException("Flow image/block count limit exceeded.");
        if(width is{}w&&(!double.IsFinite(w)||w<=0)||!double.IsFinite(after)||after<0)throw new ArgumentException("Invalid flow image geometry.");
        if(encoded.Length>32*1024*1024||encoded.Length>limits.MaxBinaryBytes-binaryBytes)throw new InvalidDataException("Flow image byte budget exceeded.");
        int x,y;string format;
        if(encoded.StartsWith(new byte[]{255,216})){var decoded=Ofdrw.Imaging.JpegDecoder.Decode(encoded,new(MaxPixels:4*1024*1024));x=decoded.Width;y=decoded.Height;format="JPEG";}
        else if(encoded.StartsWith("BM"u8)){var decoded=Ofdrw.Imaging.BmpDecoder.Decode(encoded);x=decoded.Width;y=decoded.Height;format="BMP";}
        else if(encoded.StartsWith("GIF87a"u8)||encoded.StartsWith("GIF89a"u8)){var decoded=Ofdrw.Imaging.GifDecoder.Decode(encoded);x=decoded.Width;y=decoded.Height;format="GIF";}
        else if(encoded.StartsWith("II"u8)||encoded.StartsWith("MM"u8)){var decoded=Ofdrw.Imaging.TiffDecoder.Decode(encoded);x=decoded.Width;y=decoded.Height;format="TIFF";}
        else{var decoded=PngImage.Decode(encoded);x=decoded.Width;y=decoded.Height;format="PNG";}
        if((long)x*y>8*1024*1024-imagePixels)throw new InvalidDataException("Flow decoded-image pixel budget exceeded.");
        Add(new Image(encoded.ToArray(),format,x,y,width,after));binaryBytes+=encoded.Length;imagePixels+=(long)x*y;imageCount++;return this;
    }
    public FlowDocument AddTable(IReadOnlyList<IReadOnlyList<string>> rows,IReadOnlyList<double> columnWeights,TableTextStyle style,double padding=1.5,bool repeatHeader=true)
        =>AddTableCore(rows,columnWeights,style,padding,repeatHeader,(text,defaults)=>(new(text,defaults,FlowVerticalAlignment.Top,0),null,null));
    /// <summary>Explicit0..16 leading header rows repeated together on each table page. Header cells may RowSpan only within the header band.</summary>
    public FlowDocument AddTableWithHeaders(IReadOnlyList<IReadOnlyList<string>> rows,IReadOnlyList<double> columnWeights,TableTextStyle style,int headerRows,double padding=1.5)
        =>AddTableCore(rows,columnWeights,style,padding,headerRows>0,(text,defaults)=>(new(text,defaults,FlowVerticalAlignment.Top,0),null,null),headerRows:headerRows);
    /// <summary>Same leading header band with styled/content cells and explicit whole/split row policy.</summary>
    public FlowDocument AddStyledTableWithHeaders(IReadOnlyList<IReadOnlyList<FlowTableCell>> rows,IReadOnlyList<double> columnWeights,TableTextStyle style,int headerRows,double padding=1.5,TableRowFlow rowFlow=TableRowFlow.Whole)
        =>AddStyledTableCore(rows,columnWeights,style,padding,headerRows>0,rowFlow,headerRows);
    /// <summary>Automatically wrapped plain cells with independent explicit styles and vertical
    /// placement of measured line boxes. Unsplittable rows and repeated headers use existing budgets.
    /// Explicit Content may stack paragraphs/images; ColumnSpan combines adjacent logical columns.
    /// RowSpan connects unsplit row groups; header-band vertical merges stay inside the repeated header. No inline image/text mixture, synthesized weight, row clipping or fixed-height truncation.</summary>
    public FlowDocument AddStyledTable(IReadOnlyList<IReadOnlyList<FlowTableCell>> rows,IReadOnlyList<double> columnWeights,TableTextStyle style,double padding=1.5,bool repeatHeader=true)
        =>AddStyledTableCore(rows,columnWeights,style,padding,repeatHeader,TableRowFlow.Whole);
    /// <summary>Opt-in oversized row splitting: text mode accepts plain/rich cells; content mode also
    /// accepts block streams and atomic images. Connected body RowSpan groups migrate whole and nonzero MinimumHeight is honored; header RowSpan merges are refused in split mode. Each fragment repeats padding/grid and applies
    /// cell alignment locally; short rows stay whole. Not the pinned Java Div splitting behavior.</summary>
    public FlowDocument AddStyledTable(IReadOnlyList<IReadOnlyList<FlowTableCell>> rows,IReadOnlyList<double> columnWeights,TableTextStyle style,double padding,bool repeatHeader,TableRowFlow rowFlow)
        =>AddStyledTableCore(rows,columnWeights,style,padding,repeatHeader,rowFlow);
    private FlowDocument AddStyledTableCore(IReadOnlyList<IReadOnlyList<FlowTableCell>> rows,IReadOnlyList<double> columnWeights,TableTextStyle style,double padding,bool repeatHeader,TableRowFlow rowFlow,int? headerRows=null)
        =>AddTableCore(rows,columnWeights,style,padding,repeatHeader,(cell,defaults)=>
        {
            ArgumentNullException.ThrowIfNull(cell);
            if(cell.ColumnSpan is <1 or >16||cell.RowSpan is <1 or >16)throw new ArgumentException("Flow ColumnSpan and RowSpan must be1..16.");
            if(!Enum.IsDefined(cell.VerticalAlignment)||!double.IsFinite(cell.MinimumHeight)||cell.MinimumHeight is <0 or >5000)throw new ArgumentException("Invalid flow cell vertical alignment/minimum height.");
            if(cell.Content!=null&&(cell.Text!=""||cell.Image!=null||cell.Spans!=null))throw new ArgumentException("Block-content cells require empty Text and no Image/Spans; content is not discarded.");
            if(cell.Spans!=null&&(cell.Text!=""||cell.Image!=null))throw new ArgumentException("Rich cells require empty plain Text and no Image; content is not discarded.");
            if(cell.Image is{}image)
            {
                ArgumentNullException.ThrowIfNull(image.Asset);
                if(cell.Text!=""||cell.Style!=null||!Enum.IsDefined(image.Alignment)||!double.IsFinite(image.Width)||!double.IsFinite(image.Height)||image.Width is <=0 or >5000||image.Height is <=0 or >5000)throw new ArgumentException("Image cells require empty text, no text style, valid alignment and positive finite dimensions up to5000mm.");
            }
            return(new(cell.Text,cell.Style is{}s?TableStyle(s):defaults,cell.VerticalAlignment,cell.MinimumHeight,cell.Image,ColumnSpan:cell.ColumnSpan,RowSpan:cell.RowSpan),cell.Spans,cell.Content);
        },rowFlow,headerRows);
    private ParagraphStyle TableStyle(TableTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if(style.ShapingScript is not(null or "latn" or "hani"))throw new NotSupportedException("Table shaping supports explicit latn/hani only.");
        var paragraph=new ParagraphStyle(style.Font,style.Size,style.LineSpacing,After:0,Alignment:style.Alignment,Color:style.Color){TableShapingScript=style.ShapingScript};Style(paragraph);return paragraph;
    }
    private FlowDocument AddTableCore<T>(IReadOnlyList<IReadOnlyList<T>> rows,IReadOnlyList<double> columnWeights,TableTextStyle style,double padding,bool repeatHeader,Func<T,ParagraphStyle,(TableCell Cell,IReadOnlyList<FlowSpan>? Spans,IReadOnlyList<FlowCellBlock>? Content)> resolve,TableRowFlow rowFlow=TableRowFlow.Whole,int? headerRows=null)
    {
        if(!Enum.IsDefined(rowFlow))throw new ArgumentException("Invalid table row-flow mode.");
        var paragraph=TableStyle(style);ArgumentNullException.ThrowIfNull(rows);ArgumentNullException.ThrowIfNull(columnWeights);
        var headers=headerRows??(repeatHeader?1:0);if(headers<0||headers>16||headers>rows.Count)throw new ArgumentOutOfRangeException(nameof(headerRows));
        if(blocks.Count>=limits.MaxBlocks)throw new InvalidDataException("Flow block limit exceeded.");
        if(columnWeights.Count is <1 or >16||rows.Count==0||!double.IsFinite(padding)||padding<0||columnWeights.Any(v=>!double.IsFinite(v)||v<=0)||!double.IsFinite(columnWeights.Sum()))throw new ArgumentException("Invalid flow table geometry.");
        if(rows.Count>(limits.MaxCells-cells)/columnWeights.Count)throw new InvalidDataException("Flow cell budget exceeded.");
        var occupied=new bool[rows.Count,columnWeights.Count];var starts=new int[rows.Count][];
        var copied=new TableCell[rows.Count][];var nextText=textUnits;var nextSpans=spanCount;var nextBinary=binaryBytes;var nextPixels=imagePixels;var nextImages=imageCount;var nextContent=cellContentBlocks;
        for(var i=0;i<rows.Count;i++)
        {
            var row=rows[i];if(row==null||row.Count>columnWeights.Count)throw new ArgumentException("Table row must cover each logical column exactly once.");copied[i]=new TableCell[row.Count];starts[i]=new int[row.Count];var covered=0;
            for(var j=0;j<row.Count;j++)
            {
                var(cell,spans,content)=resolve(row[j],paragraph);var text=cell.Text;ArgumentNullException.ThrowIfNull(text);
                if(rowFlow==TableRowFlow.SplitOversizedText&&(cell.Image!=null||content!=null))throw new NotSupportedException("Split text tables refuse images and Content streams.");
                if(rowFlow!=TableRowFlow.Whole&&i<headers&&cell.RowSpan!=1)throw new NotSupportedException("Split tables refuse header RowSpan.");
                while(covered<columnWeights.Count&&occupied[i,covered])covered++;
                if(cell.ColumnSpan<1||cell.ColumnSpan>columnWeights.Count-covered||cell.RowSpan<1||cell.RowSpan>rows.Count-i)throw new ArgumentException("Table spans exceed their logical grid.");
                if(i<headers&&i+cell.RowSpan>headers)throw new NotSupportedException("A repeated table header cell RowSpan must stay within the leading header band; crossing into body rows is unsupported.");
                starts[i][j]=covered;
                for(var rr=i;rr<i+cell.RowSpan;rr++)for(var cc=covered;cc<covered+cell.ColumnSpan;cc++)
                {if(occupied[rr,cc])throw new ArgumentException("Table span overlaps another cell.");occupied[rr,cc]=true;}
                covered+=cell.ColumnSpan;
                if(spans!=null)cell=cell with{Spans=SnapshotSpans(spans,cell.Style,ref nextText,ref nextSpans)};
                if(content!=null)cell=cell with{Content=SnapshotContent(content,cell.Style,ref nextText,ref nextSpans,ref nextBinary,ref nextPixels,ref nextImages,ref nextContent)};
                if(cell.Image is{}image)
                {
                    if(++nextImages>limits.MaxImages||image.Asset.Bytes.Length>limits.MaxBinaryBytes-nextBinary||(long)image.Asset.PixelWidth*image.Asset.PixelHeight>8*1024*1024-nextPixels)throw new InvalidDataException("Flow table image count/byte/pixel budget exceeded.");
                    nextBinary+=image.Asset.Bytes.Length;nextPixels+=(long)image.Asset.PixelWidth*image.Asset.PixelHeight;
                }
                if(text.Length>2L*limits.MaxScalars-nextText)throw new InvalidDataException("Flow source text budget exceeded.");nextText+=text.Length;
                copied[i][j]=cell with{Text=text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n')};
            }
            for(var cc=0;cc<columnWeights.Count;cc++)if(!occupied[i,cc])throw new ArgumentException("Table row spans leave uncovered logical columns.");
        }
        Add(new Table(copied,columnWeights.ToArray(),padding,headers,starts,rowFlow));textUnits=nextText;spanCount=nextSpans;cells+=rows.Count*columnWeights.Count;binaryBytes=nextBinary;imagePixels=nextPixels;imageCount=nextImages;cellContentBlocks=nextContent;return this;
    }
    public FlowResult Build()=>new Engine(this).Build();
    public void Write(string path)=>Build().Package.Write(path);
    public void Write(Stream target,bool leaveOpen=true)=>Build().Package.Write(target,leaveOpen);

    private sealed record Glyph(int Cp,int Start,int Length,double Advance,double MinX,double MaxX,double Up,double Down)
    {internal ushort? VariationGlyph {get;init;}}
    private sealed record Line(string Text,int Start,int Length,bool HardBreak,double Width,double Shift,double Height,double Baseline,int Glyphs,IReadOnlyList<RichRun>? Runs=null)
    {internal VariationLine? Variation {get;init;}internal ShapedLine? Shaped {get;init;}}
    private sealed partial class Engine
    {
        private readonly FlowDocument owner;
        private readonly FixedDocumentBuilder writer;
        private readonly OfdId[] fontIds;
        private readonly Dictionary<(int Font,ushort Gid),(double MinX,double MaxX,double Up,double Down)> bounds=[];
        private readonly List<FlowLine> result=[];
        private readonly double width,height,bottom;
        private FixedPageBuilder current=null!;
        private double y;
        private bool pageBreakPending;
        private int pages,scalars,outputGlyphs,commands,preparedLines;
        private int textObjects,emittedLines;
        private int decorations;
        private int outputImages;
        private long outputImagePixels;
        private readonly Dictionary<FlowImageAsset,OfdId> cellImages=new(ReferenceEqualityComparer.Instance);
        private long work;
        internal Engine(FlowDocument owner)
        {
            this.owner=owner;var p=owner.page;width=p.Width-p.Left-p.Right;height=p.Height-p.Top-p.Bottom;bottom=p.Height-p.Bottom;
            writer=new(owner.info,new Box(0,0,p.Width,p.Height));fontIds=owner.fonts.Select(f=>writer.AddEmbeddedFont(f.Name,f.Bytes)).ToArray();
        }
        private void Charge(long n){if(n<0||n>owner.limits.MaxWork-work)throw new InvalidDataException("Flow layout work budget exceeded.");work+=n;}
        private void NewPage()
        {
            if(++pages>owner.limits.MaxPages)throw new InvalidDataException("Flow page count limit exceeded.");var p=owner.page;current=writer.AddPage().SetArea(new(new Box(0,0,p.Width,p.Height),new Box(0,0,p.Width,p.Height),new Box(p.Left,p.Top,width,height)));y=p.Top;pageBreakPending=false;
            ResetPageFlowState();
            if(owner.pageTextUsesTotal)AdmitDeferredPageText();else{DrawPageText(owner.pageHeader,true);DrawPageText(owner.pageFooter,false);}
        }
        private void Ensure(double amount)
        {
            if(!double.IsFinite(amount)||amount>height+1e-9)throw new NotSupportedException("Flow line/block/row cannot fit a fresh page; content is not discarded.");
            if(pages==0||pageBreakPending||y+amount>bottom+1e-9)AdvanceColumnOrPage();
        }
        private List<Glyph> Parse(string text,ParagraphStyle style,bool variations=false)
        {
            var font=owner.fonts[style.Font-1].Metrics;var scale=style.Size/font.UnitsPerEm;var glyphs=new List<Glyph>();
            for(var at=0;at<text.Length;)
            {
                if(Rune.DecodeFromUtf16(text.AsSpan(at),out var rune,out var used)!=OperationStatus.Done)throw new ArgumentException("Invalid UTF16 in flow text.");
                if(++scalars>owner.limits.MaxScalars)throw new InvalidDataException("Flow scalar limit exceeded.");Charge(1);var cp=rune.Value;
                if(cp==10){glyphs.Add(new(cp,at,used,0,0,0,0,0));at+=used;continue;}
                if(!(cp is >=32 and <=0x24f or >=0x3000 and <=0x303f or >=0x3400 and <=0x9fff or >=0xff01 and <=0xff60 or >=0xffe0 and <=0xffe6 or >=0x20000 and <=0x323af)||Rune.GetUnicodeCategory(rune)is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control)throw new NotSupportedException("Flow supports unshaped Latin/Han only; no controls, marks, BiDi, Kana/Hangul composition or emoji.");
                ushort? variationGlyph=null;
                var id=font.GetGlyphId(cp);
                if(variations&&at+used<text.Length&&Rune.DecodeFromUtf16(text.AsSpan(at+used),out var selector,out var selectorLength)==OperationStatus.Done&&VariationSelector(selector.Value))
                {
                    if(++scalars>owner.limits.MaxScalars)throw new InvalidDataException("Flow scalar limit exceeded.");Charge(1);
                    ChargeVariationLookup(style.Font);
                    id=font.GetGlyphId(cp,selector.Value);if(id==0)throw new NotSupportedException($"Flow font does not declare variation sequence U+{cp:X} U+{selector.Value:X}.");
                    used+=selectorLength;variationGlyph=id;
                }
                if(id==0)throw new NotSupportedException($"Flow font has no glyph for U+{cp:X}.");
                var b=FlowOutline(style.Font,id);
                glyphs.Add(new(cp,at,used,font.GetGlyphMetrics(id).AdvanceWidth*scale,b.MinX*scale,b.MaxX*scale,b.Up*scale,b.Down*scale){VariationGlyph=variationGlyph});at+=used;
            }
            return glyphs;
        }
        private (double MinX,double MaxX,double Up,double Down) FlowOutline(int font,ushort id)
        {
            if(bounds.TryGetValue((font,id),out var b))return b;
            if(bounds.Count>=owner.limits.MaxGlyphs)throw new InvalidDataException("Flow distinct glyph limit exceeded.");
            var outline=owner.fonts[font-1].Metrics.GetOutline(id);Charge(outline.DecodingWork+outline.Commands.Count*8L);commands+=outline.Commands.Count;
            if(commands>owner.limits.MaxOutlineCommands)throw new InvalidDataException("Flow outline command limit exceeded.");
            var min=0d;var max=0d;var up=0d;var down=0d;
            foreach(var command in outline.Commands)for(var j=0;j<command.Values.Count;j+=2){min=Math.Min(min,command.Values[j]);max=Math.Max(max,command.Values[j]);up=Math.Max(up,command.Values[j+1]);down=Math.Max(down,-command.Values[j+1]);}
            b=(min,max,up,down);bounds.Add((font,id),b);return b;
        }
        private const string Opening="([{（【《「『〔〈［｛｟";
        private const string Closing=",.;:!?)]}，。．！？；：、）】》」』〕〉］｝｠％‰";
        private static bool Has(string set,int cp)=>cp<=char.MaxValue&&set.Contains((char)cp,StringComparison.Ordinal);
        private static bool Safe(Glyph a,Glyph b)=>a.Cp!=0xa0&&b.Cp!=0xa0&&!Has(Opening,a.Cp)&&!Has(Closing,b.Cp);
        private static bool Preferred(Glyph a,Glyph b)=>Safe(a,b)&&(a.Cp is 32 or 45||a.Cp>=0x3000||b.Cp>=0x3000);
        private List<Line> Wrap(string text,ParagraphStyle style,double available,bool indent,bool variations=false)
        {
            if(available<=0)throw new NotSupportedException("Flow text has no available width.");var gs=Parse(text,style,variations);var lines=new List<Line>();var at=0;var first=true;
            while(at<gs.Count||first||gs.Count>0&&gs[^1].Cp==10&&at==gs.Count)
            {
                Charge(1);if(++preparedLines>owner.limits.MaxLines)throw new InvalidDataException("Flow aggregate prepared-line limit exceeded.");
                var room=available-(indent&&first?style.FirstLineIndent:0);if(room<=0)throw new NotSupportedException("Flow first-line indent leaves no room.");
                var end=at;var advance=0d;var min=0d;var max=0d;var preferred=-1;var safe=-1;
                while(end<gs.Count&&gs[end].Cp!=10)
                {
                    Charge(1);var g=gs[end];var nextMin=Math.Min(min,advance+g.MinX);var nextMax=Math.Max(max,advance+g.MaxX);var nextAdvance=advance+g.Advance;
                    if(Math.Max(nextMax,nextAdvance)-nextMin>room+1e-9)break;
                    min=nextMin;max=nextMax;advance=nextAdvance;end++;
                    if(end<gs.Count&&gs[end].Cp!=10&&Safe(gs[end-1],gs[end])){safe=end;if(Preferred(gs[end-1],gs[end]))preferred=end;}
                }
                var hard=end<gs.Count&&gs[end].Cp==10;
                if(!hard&&end<gs.Count)
                {
                    end=preferred>at?preferred:safe>at?safe:throw new NotSupportedException("Flow glyph or unbreakable punctuation/NBSP sequence exceeds line width.");
                }
                var startUtf=at<gs.Count?gs[at].Start:text.Length;var stopUtf=end>at?gs[end-1].Start+gs[end-1].Length:startUtf;
                advance=0;min=0;max=0;var font=owner.fonts[style.Font-1].Metrics;var up=Math.Max(0d,font.Ascender)*(style.Size/font.UnitsPerEm);var down=Math.Max(0,-font.Descender)*(style.Size/font.UnitsPerEm);
                for(var i=at;i<end;i++){Charge(1);var g=gs[i];min=Math.Min(min,advance+g.MinX);max=Math.Max(max,advance+g.MaxX);advance+=g.Advance;up=Math.Max(up,g.Up);down=Math.Max(down,g.Down);}
                var h=Math.Max(style.Size*style.LineSpacing,up+down+Math.Max(0d,font.LineGap)*(style.Size/font.UnitsPerEm));
                if(end-at>16384||stopUtf-startUtf>32768)throw new InvalidDataException("Flow line exceeds downstream text-glyph/UTF16 limit.");
                var line=new Line(text[startUtf..stopUtf],startUtf,stopUtf-startUtf,hard,Math.Max(max,advance)-min,-min,h,up+(h-up-down)/2,end-at);
                if(variations)line=line with{Variation=PrepareVariationLine(line,gs,at,end)};
                lines.Add(line);
                first=false;if(end==gs.Count)break;at=hard?end+1:end;
            }
            return lines;
        }
        private FlowLine DrawLine(Line line,ParagraphStyle style,double x,double top,double room,int block,int row=-1,int column=-1,bool header=false,int? contentIndex=null,bool recordBody=true,Box? decorationFrame=null,int? pageNumber=null)
        {
            if(++emittedLines>owner.limits.MaxLines||line.Glyphs>owner.limits.MaxOutputGlyphs-outputGlyphs)throw new InvalidDataException("Flow emitted line/glyph budget exceeded.");outputGlyphs+=line.Glyphs;Charge(line.Glyphs+1);
            var offset=style.Alignment switch{FlowAlignment.Center=>(room-line.Width)/2,FlowAlignment.Right=>room-line.Width,_=>0};
            if(line.Runs is{}runs)DrawRuns(runs,line,new Box(x,top,room,line.Height),offset+line.Shift,decorationFrame);
            else if(line.Shaped is{}shaped&&line.Text.Length>0)
            {
                TextObjectBudget();ChargeShapedSource(line.Text,style.Font,true);Charge(shaped.LookupWork+line.Glyphs);
                current.AddShapedText(line.Text,new Box(x,top,room,line.Height),fontIds[style.Font-1],style.Size,x:offset+line.Shift,y:line.Baseline,style:ColorStyle(style.Color),script:shaped.Script);
            }
            else if(line.Text.Length>0)
            {
                double[]? justifyAdvances=null;
                if(style.Alignment==FlowAlignment.Justify&&!line.HardBreak&&line.Variation is null&&line.Glyphs>1&&room>line.Width)
                {
                    var measured=owner.fonts[style.Font-1].Metrics.Measure(line.Text,style.Size).Glyphs;
                    if(measured.Count>1)
                    {
                        var extra=(room-line.Width)/(measured.Count-1);
                        justifyAdvances=new double[measured.Count-1];
                        for(var k=0;k<justifyAdvances.Length;k++)justifyAdvances[k]=measured[k].Advance+extra;
                    }
                }
                TextObjectBudget();current.AddText(line.Text,new Box(x,top,room,line.Height),fontIds[style.Font-1],style.Size,x:offset+line.Shift,y:line.Baseline,advances:justifyAdvances??line.Variation?.Deltas,style:ColorStyle(style.Color));
                if(line.Variation is{}variation)current.SetLastTextGlyphTransforms(variation.Maps);
            }
            var trace=new FlowLine(pageNumber??pages,block,row,column,header,line.Text,line.Start,line.Length,line.HardBreak,x+offset+line.Shift,top,line.Width,line.Height,top+line.Baseline){ContentIndex=contentIndex};
            if(recordBody)result.Add(trace);return trace;
        }
        private void Rect(double x,double top,double w,double h,RgbColor color)
            =>current.AddPath(PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C"),new Box(x,top,w,h),stroke:false,fill:true,fillColor:color);
        private void DrawTable(Table table,int block)
        {
            if(table.RowFlow!=TableRowFlow.Whole){DrawSplitTextTable(table,block);return;}
            if(table.Rows.Any(row=>row.Any(cell=>cell.RowSpan>1))){DrawSpanningTable(table,block);return;}
            var weights=table.Weights;var widths=weights.Select(v=>width*(v/weights.Sum())).ToArray();
            var starts=table.Rows.Select(row=>{var at=0;return row.Select(cell=>{var start=at;at+=cell.ColumnSpan;return start;}).ToArray();}).ToArray();
            var cellWidths=table.Rows.Select((row,r)=>row.Select((cell,c)=>
            {
                var w=widths[starts[r][c]];if(cell.ColumnSpan>1)Charge(cell.ColumnSpan-1);
                for(var k=1;k<cell.ColumnSpan;k++)w+=widths[starts[r][c]+k];return w;
            }).ToArray()).ToArray();
            var rows=table.Rows.Select((row,r)=>row.Select((cell,i)=>
            {
                if(cell.Content!=null)return new List<Line>();
                if(cell.Image is not{}image)return cell.Spans is{}spans?WrapRich(new(spans,cell.Style),cellWidths[r][i]-2*table.Padding,false):WrapTableText(cell.Text,cell.Style,cellWidths[r][i]-2*table.Padding);
                Charge(1);if(image.Width>cellWidths[r][i]-2*table.Padding)throw new NotSupportedException("Flow cell image exceeds its inner column width; no implicit fit or clipping.");return new List<Line>();
            }).ToArray()).ToArray();
            var contents=table.Rows.Select((row,r)=>row.Select((cell,i)=>cell.Content is{}content?PrepareContent(content,cellWidths[r][i]-2*table.Padding):null).ToArray()).ToArray();
            var heights=rows.Select((row,i)=>{Charge(row.Length);return Math.Max(row.Select((cell,j)=>contents[i][j]?.Sum(part=>part.Height)??table.Rows[i][j].Image?.Height??cell.Sum(l=>l.Height)).Max()+2*table.Padding,table.Rows[i].Max(cell=>cell.MinimumHeight));}).ToArray();
            var header=heights.Take(table.HeaderRows).Sum();
            if(header>height||heights.Any(h=>h>height)||table.RepeatHeader&&heights.Skip(table.HeaderRows).Any(h=>h+header>height))throw new NotSupportedException("Flow table header plus unsplit row exceeds a fresh page.");
            Ensure(header+(table.HeaderRows<rows.Length?heights[table.HeaderRows]:0));
            void Row(int index,bool repeated)
            {
                var top=y;var h=heights[index];if(index<table.HeaderRows)Rect(owner.page.Left,top,width,h,new(235,240,248));
                // Paint the grid behind text, including the zero-padding case.
                var border=Math.Min(.2,Math.Min(h,width)/4);Rect(owner.page.Left,top,width,border,new(50,50,50));Rect(owner.page.Left,top+h-border,width,border,new(50,50,50));var gridX=owner.page.Left;
                for(var col=0;col<=table.Rows[index].Length;col++){Rect(Math.Min(gridX,owner.page.Left+width-border),top,border,h,new(50,50,50));if(col<table.Rows[index].Length)gridX+=cellWidths[index][col];}
                var x=owner.page.Left;for(var col=0;col<table.Rows[index].Length;col++)
                {
                    var cell=table.Rows[index][col];Charge(rows[index][col].Count+1);var parts=contents[index][col];var free=Math.Max(0,h-2*table.Padding-(parts?.Sum(part=>part.Height)??cell.Image?.Height??rows[index][col].Sum(line=>line.Height)));
                    var offset=cell.VerticalAlignment switch{FlowVerticalAlignment.Center=>free/2,FlowVerticalAlignment.Bottom=>free,_=>0};
                    var yy=top+table.Padding+offset;
                    if(parts!=null)DrawContent(parts,x+table.Padding,yy,cellWidths[index][col]-2*table.Padding,block,index,starts[index][col],index<table.HeaderRows);
                    else if(cell.Image is{}image)
                    {
                        EmittedImage(image.Asset.PixelWidth,image.Asset.PixelHeight);
                        if(!cellImages.TryGetValue(image.Asset,out var id)){Charge(image.Asset.Bytes.Length);id=writer.AddEncodedImage(image.Asset.Bytes,image.Asset.Format);cellImages.Add(image.Asset,id);}
                        var space=cellWidths[index][col]-2*table.Padding-image.Width;var dx=image.Alignment switch{FlowAlignment.Center=>space/2,FlowAlignment.Right=>space,_=>0};current.AddImage(id,new Box(x+table.Padding+dx,yy,image.Width,image.Height));
                    }
                    else foreach(var line in rows[index][col]){DrawLine(line,cell.Style,x+table.Padding,yy,cellWidths[index][col]-2*table.Padding,block,index,starts[index][col],index<table.HeaderRows);yy+=line.Height;}x+=cellWidths[index][col];
                }
                y+=h;
            }
            void Header(){for(var h=0;h<table.HeaderRows;h++)Row(h,true);}
            Header();
            for(var i=table.HeaderRows;i<rows.Length;i++){if(y+heights[i]>bottom+1e-9){NewPage();Header();}Row(i,false);}
        }
        private void EmittedImage(int pixelsX,int pixelsY)
        {
            if(++outputImages>owner.limits.MaxImages||(long)pixelsX*pixelsY>8*1024*1024-outputImagePixels)throw new InvalidDataException("Flow emitted image count/pixel budget exceeded.");outputImagePixels+=(long)pixelsX*pixelsY;Charge(1);
        }
        private void DrawParagraph(Paragraph paragraph,int block)
        {
            var style=paragraph.Style;
            if(activeFloats.Count>0&&columnCount==1)
            {
                DrawParagraphAroundFloats(paragraph,block);
                return;
            }
            var avail=ActiveWidth-style.LeftIndent-style.RightIndent;
            var lines=Wrap(paragraph.Text,style,avail,true);Paginate(lines,style,block);
        }
        private void Paginate(List<Line> lines,ParagraphStyle style,int block)
        {
            var prefix=new double[lines.Count+1];
            for(var i=0;i<lines.Count;i++){Charge(1);prefix[i+1]=prefix[i]+lines[i].Height;}
            if(style.KeepTogether)
            {
                Ensure(style.Before+prefix[^1]);y+=style.Before;
                for(var i=0;i<lines.Count;i++)Draw(i);
            }
            else
            {
                // Can a suffix fit fresh pages? O(n log n), including variable measured line heights.
                // Every nonfinal fragment needs OrphanLines; the final continuation needs WidowLines.
                // A short unsplit paragraph remains legal. Prefix/suffix counts avoid quadratic search.
                int Fit(int at,double room)
                {
                    var lo=at;var hi=lines.Count;
                    while(lo<hi){Charge(1);var mid=lo+(hi-lo+1)/2;if(prefix[mid]-prefix[at]<=room+1e-9)lo=mid;else hi=mid-1;}return lo;
                }
                var possible=new bool[lines.Count];var suffix=new int[lines.Count+1];
                for(var i=lines.Count-1;i>=0;i--)
                {
                    Charge(1);var last=Fit(i,height);var first=i+style.OrphanLines;var end=Math.Min(last,lines.Count-1);
                    possible[i]=last==lines.Count&&(i==0||lines.Count-i>=style.WidowLines)||first<=end&&suffix[first]>suffix[end+1];suffix[i]=suffix[i+1]+(possible[i]?1:0);
                }
                var previous=new int[lines.Count];var good=-1;
                for(var i=0;i<lines.Count;i++){Charge(1);if(possible[i])good=i;previous[i]=good;}
                Ensure(style.Before+lines[0].Height);var fresh=Math.Abs(y-columnTopY)<1e-9;y+=style.Before;var at=0;
                while(at<lines.Count)
                {
                    Charge(1);var last=Fit(at,bottom-y);var end=last==lines.Count&&(at==0||lines.Count-at>=style.WidowLines)?last:previous[Math.Min(last,lines.Count-1)];
                    if(end<=at||end<lines.Count&&end-at<style.OrphanLines)
                    {
                        if(fresh)throw new NotSupportedException("Flow orphan/widow constraints cannot fit fresh pages; content is not discarded.");
                        AdvanceColumnOrPage();fresh=true;if(at==0)y+=style.Before;continue;
                    }
                    for(var i=at;i<end;i++)Draw(i);at=end;
                    if(at<lines.Count){AdvanceColumnOrPage();fresh=true;}
                }
            }
            y=Math.Min(bottom,y+style.After);
            void Draw(int i)
            {
                var indent=i==0?style.FirstLineIndent:0;
                var colLeft=ActiveLeft;
                var colAvail=ActiveWidth-style.LeftIndent-style.RightIndent;
                DrawLine(lines[i],style,colLeft+style.LeftIndent+indent,y,colAvail-indent,block);
                y+=lines[i].Height;
            }
        }
        internal FlowResult Build()
        {
            if(owner.blocks.Count==0)throw new InvalidOperationException("Add flow content before building.");
            for(var index=0;index<owner.blocks.Count;index++)
            {
                switch(owner.blocks[index])
                {
                    case PageBreak:
                        Charge(1);
                        // The upstream analyzer opens a page before examining each segment,
                        // including a filler following another filler or an exactly full page.
                        if(pages==0||pageBreakPending||y==bottom)NewPage();
                        y=bottom;pageBreakPending=true;break;
                    case Paragraph p:
                        DrawParagraph(p,index);break;
                    case VariationParagraph p:Paginate(Wrap(p.Text,p.Style,width,true,true),p.Style,index);break;
                    case ShapedParagraph p:Paginate(WrapShaped(p),p.Style,index);break;
                    case RichParagraph rich:Paginate(WrapRich(rich),rich.Style,index);break;
                    case BoxedParagraph boxed:DrawBoxedParagraph(boxed,index);break;
                    case PositionedParagraph placed:DrawPositionedParagraph(placed,index);break;
                    case PositionedImage placedImage:DrawPositionedImage(placedImage,index);break;
                    case ImageBlock imageBlock:DrawImageBlock(imageBlock,index);break;
                    case Image image:
                        var w=Math.Min(width,image.Width??image.PixelsX*25.4/96);var h=w*image.PixelsY/image.PixelsX;if(h>height){w*=height/h;h=height;}Ensure(h);EmittedImage(image.PixelsX,image.PixelsY);var id=writer.AddEncodedImage(image.Bytes,image.Format);current.AddImage(id,new Box(owner.page.Left,y,w,h));y=Math.Min(bottom,y+h+image.After);break;
                    case Table table:DrawTable(table,index);break;
                    case SetColumnsBlock cols:ApplyColumns(cols);break;
                    case ColumnBreakBlock:AdvanceColumnOrPage();break;
                    case FloatImageBlock fImg:DrawFloatingImage(fImg,index);break;
                    case FloatBoxBlock fBox:DrawFloatingBox(fBox,index);break;
                    case ClearFloatsBlock:ClearActiveFloats();break;
                    case AnchorBlock anchor:RecordAnchor(anchor);break;
                    case DeferredParagraphBlock deferred:DrawDeferredParagraph(deferred,index);break;
                    case HorizontalRuleBlock hr:DrawHorizontalRule(hr);break;
                }
            }
            FinishDeferredHolders();
            FinishDeferredPageTexts();
            return new(writer.BuildPackage(),pages,result.AsReadOnly()){PageTexts=pageTexts.Count==0?null:pageTexts.AsReadOnly(),TableFragments=tableFragments.Count==0?null:tableFragments.AsReadOnly(),Boxes=boxTraces.Count==0?null:boxTraces.AsReadOnly(),PositionedParagraphs=positioned.Count==0?null:positioned.AsReadOnly(),PositionedImages=positionedImages.Count==0?null:positionedImages.AsReadOnly(),ImageBlocks=imageBlocks.Count==0?null:imageBlocks.AsReadOnly(),Floats=floatTraces.Count==0?null:floatTraces.AsReadOnly(),Anchors=anchorTraces.Count==0?null:anchorTraces.AsReadOnly()};
        }
    }
}
