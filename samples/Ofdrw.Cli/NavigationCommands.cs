using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class NavigationCommands
{
    private sealed record Plan(BookmarkSpec[] Bookmarks,OutlineSpec[] Outlines);
    private sealed record BookmarkSpec(string Name,int Page,string Type="Fit",double? Left=null,double? Top=null,double? Zoom=null,double? Right=null,double? Bottom=null);
    private sealed record OutlineSpec(string Title,int? Page=null,string? Bookmark=null,string? Type=null,double? Left=null,double? Top=null,double? Zoom=null,bool Expanded=true,int? Count=null,OutlineSpec[]? Children=null,double? Right=null,double? Bottom=null);
    public static int Run(string[] args)
    {
        if(args[0]=="inspect-navigation")
        {
            if(args.Length is not(2 or 3))throw new ArgumentException("inspect-navigation input.ofd [documentIndex]");using var r=OfdReader.Open(args[1]);var d=args.Length==3?int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0;
            Console.WriteLine(JsonSerializer.Serialize(r.GetNavigation(d),new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}}));return 0;
        }
        if(args.Length!=4)throw new ArgumentException("edit-navigation plan.json new.ofd input.ofd; both arrays replace the complete navigation (empty arrays clear)");
        using var input=File.OpenRead(args[1]);if(input.Length>512*1024)throw new InvalidDataException("Navigation plan exceeds512KiB.");var data=new byte[(int)input.Length];input.ReadExactly(data);if(input.ReadByte()!=-1)throw new InvalidDataException("Navigation plan grew during read.");
        var plan=JsonSerializer.Deserialize<Plan>(data,new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=48})??throw new JsonException("Navigation plan is missing.");
        if(plan.Bookmarks==null||plan.Outlines==null||plan.Bookmarks.Length>256||plan.Outlines.Length>512)throw new InvalidDataException("Navigation arrays/counts invalid.");using var reader=OfdReader.Open(args[3]);var count=0;
        OfdDestination Dest(int page,string type,double? left,double? top,double? zoom,double? right,double? bottom)
        {if(page<1||page>reader.GetPageCount())throw new ArgumentOutOfRangeException(nameof(page));var kind=type switch{"Fit"=>DestinationKind.Fit,"XYZ"=>DestinationKind.XYZ,"FitH"=>DestinationKind.FitH,"FitV"=>DestinationKind.FitV,"FitR"=>DestinationKind.FitR,_=>throw new NotSupportedException("Only Fit, XYZ with OFD zero axis defaults and bounded FitH/FitV/FitR navigation plans are supported.")};return new(reader.GetDocument().Pages[page-1].Id,kind,left,top,zoom){Right=right,Bottom=bottom};}
        OfdOutline Node(OutlineSpec node,int depth)
        {
            if(node==null||depth>16||++count>512)throw new InvalidDataException("Navigation outline occurrence/depth limit.");if(node.Page!=null&&node.Bookmark!=null)throw new ArgumentException("Outline cannot target both page and bookmark.");
            if(node.Page==null&&(node.Type!=null||node.Left!=null||node.Top!=null||node.Zoom!=null||node.Right!=null||node.Bottom!=null))throw new ArgumentException("Coordinate fields require a direct Page target.");
            var target=node.Page is{}page?new NavigationTarget(Dest(page,node.Type??"Fit",node.Left,node.Top,node.Zoom,node.Right,node.Bottom)):node.Bookmark is{}name?new(Bookmark:name):null;
            return new(node.Title,target,(node.Children??[]).Select(c=>Node(c,depth+1)),node.Expanded,node.Count);
        }
        var nav=new OfdNavigation(plan.Bookmarks.Select(b=>b==null?throw new JsonException("Null bookmark."):new OfdBookmark(b.Name,Dest(b.Page,b.Type,b.Left,b.Top,b.Zoom,b.Right,b.Bottom))),plan.Outlines.Select(n=>Node(n,1)));
        new OfdNavigationEditor(reader).Set(nav).Build().Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
}
