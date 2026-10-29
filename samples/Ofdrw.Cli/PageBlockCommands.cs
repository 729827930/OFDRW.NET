using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class PageBlockCommands
{
    internal static int Run(string[] args)
    {
        if(args[0]=="inspect-blocks")return Inspect(args);
        if(args.Length is not(2 or 3))throw new ArgumentException("create-block-sample new.ofd [caller-licensed-font]");
        var d=new FixedDocumentBuilder(new("d59673308ea2475094d891b3e6b93301",Title:"Nested PageBlock 中文",CreationDate:new(2026,10,29)),new(0,0,100,80));OfdId? font=null;
        if(args.Length==3)
        {
            using var input=File.OpenRead(args[2]);var bytes=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var metrics=Ofdrw.Font.SfntFont.Load(bytes);
            foreach(var rune in "中文测试".EnumerateRunes())if(metrics.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks the sample's CJK glyphs.");
            font=d.AddEmbeddedFont("Caller licensed CJK",bytes);
        }
        var image=d.AddRgbImage(2,1,[240,30,20,20,80,220]);var rect=PathData.Parse("M 0 0 L 20 0 L 20 10 L 0 10 C");
        var template=d.AddTemplate("Ordered nested group");template.AddBlock(b=>b.AddPath(rect,new(60,10,20,10),stroke:false,fill:true,fillColor:new(20,90,180)));
        d.AddPage().UseTemplate(template.Id).AddBlock(b=>
        {
            b.AddPath(rect,new(10,10,20,10),stroke:false,fill:true,fillColor:new(220,30,40));
            b.AddBlock(c=>{c.AddImage(image,new(10,30,20,10));if(font is{}f)c.AddText("中文测试",new(10,45,40,10),f,4,x:1,y:6);});
            b.AddBlock(_=>{});
        });
        d.AddPage().AddBlock(b=>b.AddPath(rect,new(40,60,20,10),stroke:false,fill:true,fillColor:new(50,150,70)));
        var package=d.BuildPackage();using(var s=new MemoryStream()){package.Write(s);s.Position=0;using var r=OfdReader.Open(s,parsing:OfdParsingOptions.Strict);for(var p=1;p<=r.GetPageCount();p++)_=r.GetDrawingSequence(p);}package.Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
    private static int Inspect(string[] args)
    {
        if(args.Length is <2 or >4)throw new ArgumentException("inspect-blocks input.ofd [zero-based-document] [--strict-blocks]");
        var strict=args[^1]=="--strict-blocks";var end=args.Length-(strict?1:0);if(end is not(2 or 3))throw new ArgumentException("Unexpected inspect-blocks arguments.");
        var index=end==3?int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):0;
        using var r=OfdReader.Open(args[1],parsing:new(){AllowAnonymousPageBlocks=!strict});var doc=r.GetDocument(index);
        if(doc.Pages.Count>1000||doc.Templates.Count>1000)throw new InvalidDataException("Block inspection source count exceeds1000pages/templates.");
        long reserved=1024;var sources=new List<object>();
        void Source(string path,OfdPage page,string kind,uint id)
        {
            if(path.Length>4096)throw new InvalidDataException("Block inspection path exceeds4096characters.");
            reserved+=512+6L*path.Length;if(reserved>2*1024*1024)throw new InvalidDataException("Block inspection output reservation exceeds2MiB.");
            var entries=new List<object>();
            void Walk(IReadOnlyList<PageBlockEntry> nodes,string parent)
            {
                for(var i=0;i<nodes.Count;i++)
                {
                    var node=nodes[i];reserved+=512;if(reserved>2*1024*1024)throw new InvalidDataException("Block inspection entry reservation exceeds2MiB.");
                    var address=parent+"/"+i;
                    if(node.Block is{}block){entries.Add(new{Path=address,Kind="PageBlock",Id=block.Id?.Value});Walk(block.Entries,address);}
                    else
                    {
                        var leaf=node.Object!;if(leaf.Name.Namespace!=OfdXml.Namespace||leaf.Name.LocalName is not("PathObject"or"TextObject"or"ImageObject"or"CompositeObject"))throw new NotSupportedException("Block inspector cannot summarize an unknown graphic kind.");
                        entries.Add(new{Path=address,Kind=leaf.Kind,Id=leaf.Id?.Value});
                    }
                }
            }
            for(var i=0;i<page.Layers.Count;i++)Walk(page.Layers[i].Entries!,"Layer"+i);
            sources.Add(new{Kind=kind,Id=id,Part=path,page.Structure,Entries=entries});
        }
        for(var p=1;p<=doc.Pages.Count;p++)Source(r.GetPagePath(p,index),r.GetPage(p,index),"Page",doc.Pages[p-1].Id.Value);
        foreach(var template in doc.Templates)Source(r.GetTemplatePath(template.Id,index),r.GetTemplate(template.Id,index),"Template",template.Id.Value);
        var output=JsonSerializer.SerializeToUtf8Bytes(new{AnonymousCompatibility=!strict,Sources=sources,Usage=r.PageStructureUsage},new JsonSerializerOptions{WriteIndented=true});if(output.Length>2*1024*1024)throw new InvalidDataException("Block inspection output exceeds2MiB.");Console.WriteLine(Encoding.UTF8.GetString(output));return 0;
    }
}
