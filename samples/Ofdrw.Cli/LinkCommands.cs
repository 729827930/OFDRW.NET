using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class LinkCommands
{
    private sealed record Plan(LinkSpec[] Operations);
    private sealed record LinkSpec(int Page,uint Object,int? DestinationPage=null,string? Bookmark=null,string? Type=null,double? Left=null,double? Top=null,double? Zoom=null,bool Remove=false);
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-links")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-links input.ofd [zero-based-document]");
            using var reader=OfdReader.Open(args[1]);var doc=args.Length==3?int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0;reader.ValidateAllLinks(doc);
            var pages=Enumerable.Range(1,reader.GetPageCount(doc)).Select(p=>new{Page=p,Links=reader.GetPageLinks(p,doc)}).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(pages,new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}}));return 0;
        }
        if(args.Length!=4)throw new ArgumentException("edit-links plan.json new.ofd input.ofd");
        using var input=File.OpenRead(args[1]);if(input.Length>512*1024)throw new InvalidDataException("Link plan exceeds512KiB.");var raw=new byte[(int)input.Length];input.ReadExactly(raw);if(input.ReadByte()!=-1)throw new InvalidDataException("Link plan grew during read.");
        var plan=JsonSerializer.Deserialize<Plan>(raw,new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=16})??throw new JsonException("Link plan missing.");
        if(plan.Operations==null||plan.Operations.Length>1024)throw new InvalidDataException("Link plan operation count exceeds1024.");
        using var source=OfdReader.Open(args[3]);var editor=new OfdLinkEditor(source);
        foreach(var item in plan.Operations)
        {
            if(item==null)throw new JsonException("Null link operation.");
            if(item.Remove)
            {if(item.DestinationPage!=null||item.Bookmark!=null||item.Type!=null||item.Left!=null||item.Top!=null||item.Zoom!=null)throw new JsonException("Remove cannot carry target fields.");editor.Remove(item.Page,new(item.Object));continue;}
            if((item.DestinationPage==null)==(item.Bookmark==null))throw new JsonException("Set requires exactly one DestinationPage or Bookmark.");
            NavigationTarget target;
            if(item.DestinationPage is { } page)
            {
                if(page<1||page>source.GetPageCount())throw new ArgumentOutOfRangeException(nameof(page));var kind=item.Type is null or "Fit"?DestinationKind.Fit:item.Type=="XYZ"?DestinationKind.XYZ:throw new NotSupportedException("Only Fit/complete XYZ internal targets are supported.");
                target=new(new(source.GetDocument().Pages[page-1].Id,kind,item.Left,item.Top,item.Zoom));
            }
            else
            {if(item.Type!=null||item.Left!=null||item.Top!=null||item.Zoom!=null)throw new JsonException("Bookmark targets cannot carry direct coordinate fields.");target=new(Bookmark:item.Bookmark);}
            editor.Set(item.Page,new(item.Object),target);
        }
        editor.Build().Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
}
