using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class LinkCommands
{
    private sealed record Plan(LinkSpec[] Operations);
    private sealed record LinkSpec(uint Object,int? Page=null,uint? Template=null,int? DestinationPage=null,string? Bookmark=null,string? Type=null,double? Left=null,double? Top=null,double? Zoom=null,bool Remove=false,double[]? Region=null,bool DefaultBoundary=false,double? Right=null,double? Bottom=null);
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-templates")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-templates input.ofd [zero-based-document]");using var r=OfdReader.Open(args[1]);var doc=args.Length==3?int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0;var d=r.GetDocument(doc);
            if(d.Templates.Count>1000)throw new InvalidDataException("Template inspection exceeds1000definitions.");long count=0,reserved=0;
            var items=d.Templates.Select(t=>
            {
                var path=r.GetTemplatePath(t.Id,doc);if((t.Name?.Length??0)>1024||path.Length>4096)throw new InvalidDataException("Template inspection metadata length exceeds its budget.");
                reserved+=512+6L*((t.Name?.Length??0)+path.Length);if(reserved>2*1024*1024)throw new InvalidDataException("Template inspection output reservation exceeds2MiB.");
                var page=r.GetTemplate(t.Id,doc);count+=page.Objects.Count;if(count>4096)throw new InvalidDataException("Template inspection exceeds4096objects.");
                foreach(var o in page.Objects)
                {
                    if(o.Name.Namespace!=OfdXml.Namespace||o.Name.LocalName is not("TextObject"or"PathObject"or"ImageObject"))throw new NotSupportedException("Template inspection supports exact OFD Text/Path/Image names only.");
                    reserved+=512;if(reserved>2*1024*1024)throw new InvalidDataException("Template inspection output reservation exceeds2MiB.");
                }
                return new{Id=t.Id.Value,t.Name,t.Order,Path=path,Objects=page.Objects.Select(o=>new{Id=o.Id?.Value,o.Kind,o.Boundary})};
            }).ToArray();
            var data=JsonSerializer.SerializeToUtf8Bytes(items,new JsonSerializerOptions{WriteIndented=true});if(data.Length>2*1024*1024)throw new InvalidDataException("Template inspection output exceeds2MiB.");Console.WriteLine(System.Text.Encoding.UTF8.GetString(data));return 0;
        }
        if(args[0]=="inspect-links")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-links input.ofd [zero-based-document]");
            using var reader=OfdReader.Open(args[1]);var doc=args.Length==3?int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0;reader.ValidateAllLinks(doc);
            long reserved=0;
            var pages=Enumerable.Range(1,reader.GetPageCount(doc)).Select(p=>
            {
                var links=reader.GetPageLinks(p,doc);var unsupported=reader.GetPageUnsupportedActions(p,doc);reserved+=128;
                foreach(var link in links)
                {
                    if((link.SourcePath?.Length??0)>4096)throw new InvalidDataException("Link inspection source path exceeds4096characters.");
                    reserved+=1024+6L*(link.SourcePath?.Length??0);
                    if(reserved>2*1024*1024)throw new InvalidDataException("Link inspection output reservation exceeds2MiB.");
                }
                foreach(var action in unsupported){reserved+=512;if((action.SourcePath?.Length??0)>4096)throw new InvalidDataException("Unsupported-action inspection source path exceeds4096characters.");reserved+=6L*(action.SourcePath?.Length??0);if(reserved>2*1024*1024)throw new InvalidDataException("Link inspection output reservation exceeds2MiB.");}
                return new{Page=p,Links=links,UnsupportedActions=unsupported};
            }).ToArray();
            var data=JsonSerializer.SerializeToUtf8Bytes(pages,new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}});
            if(data.Length>2*1024*1024)throw new InvalidDataException("Link inspection output exceeds2MiB.");Console.WriteLine(System.Text.Encoding.UTF8.GetString(data));return 0;
        }
        if(args.Length!=4)throw new ArgumentException("edit-links plan.json new.ofd input.ofd");
        using var input=File.OpenRead(args[1]);if(input.Length>512*1024)throw new InvalidDataException("Link plan exceeds512KiB.");var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Link plan grew during read.");
        var plan=JsonSerializer.Deserialize<Plan>(raw,new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=16})??throw new JsonException("Link plan missing.");
        if(plan.Operations==null||plan.Operations.Length>1024)throw new InvalidDataException("Link plan operation count exceeds1024.");
        using var source=OfdReader.Open(args[3]);var editor=new OfdLinkEditor(source);
        foreach(var item in plan.Operations)
        {
            if(item==null)throw new JsonException("Null link operation.");
            if((item.Page==null)==(item.Template==null))throw new JsonException("Specify exactly one Page or Template.");
            if(item.Remove)
            {if(item.DestinationPage!=null||item.Bookmark!=null||item.Type!=null||item.Left!=null||item.Top!=null||item.Zoom!=null||item.Right!=null||item.Bottom!=null||item.Region!=null||item.DefaultBoundary)throw new JsonException("Remove cannot carry target fields.");if(item.Template is{}tid)editor.RemoveTemplate(new(tid),new(item.Object));else editor.Remove(item.Page!.Value,new(item.Object));continue;}
            if((item.DestinationPage==null)==(item.Bookmark==null))throw new JsonException("Set requires exactly one DestinationPage or Bookmark.");
            NavigationTarget target;
            if(item.DestinationPage is { } page)
            {
                if(page<1||page>source.GetPageCount())throw new ArgumentOutOfRangeException(nameof(page));var kind=item.Type switch{null or "Fit"=>DestinationKind.Fit,"XYZ"=>DestinationKind.XYZ,"FitH"=>DestinationKind.FitH,"FitV"=>DestinationKind.FitV,"FitR"=>DestinationKind.FitR,_=>throw new NotSupportedException("Only Fit/XYZ with OFD zero axis defaults/bounded FitH/FitV/FitR internal targets are supported.")};
                target=new(new(source.GetDocument().Pages[page-1].Id,kind,item.Left,item.Top,item.Zoom){Right=item.Right,Bottom=item.Bottom});
            }
            else
            {if(item.Type!=null||item.Left!=null||item.Top!=null||item.Zoom!=null||item.Right!=null||item.Bottom!=null)throw new JsonException("Bookmark targets cannot carry direct coordinate fields.");target=new(Bookmark:item.Bookmark);}
            if(item.Region!=null&&item.DefaultBoundary)throw new JsonException("Region and DefaultBoundary cannot be combined.");
            if(item.Region is{}region)
            {if(region.Length!=4)throw new JsonException("Region requires[x,y,width,height].");var value=new OfdLinkRegion(new(region[0],region[1],region[2],region[3]));if(item.Template is{}t)editor.SetTemplateRegion(new(t),new(item.Object),target,value);else editor.SetRegion(item.Page!.Value,new(item.Object),target,value);}
            else if(item.DefaultBoundary)
            {if(item.Template is{}t)editor.SetTemplateDefaultBoundary(new(t),new(item.Object),target);else editor.SetDefaultBoundary(item.Page!.Value,new(item.Object),target);}
            else if(item.Template is{}template)editor.SetTemplate(new(template),new(item.Object),target);else editor.Set(item.Page!.Value,new(item.Object),target);
        }
        editor.Build().Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
}
