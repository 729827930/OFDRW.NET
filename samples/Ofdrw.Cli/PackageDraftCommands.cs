using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Writer;

internal static class PackageDraftCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4)||args.Length==4&&args[3] is not("--baseline"or"--cached-xml"))throw new ArgumentException("create-container-sample <caller-licensed-font> <new.ofd> [--baseline|--cached-xml]");
        using var input=File.OpenRead(args[1]);var document=new FixedDocumentBuilder(new DocumentInfo("0123456789ABCDEF0123456789ABCDEF",Title:"Container baseline"),new Box(0,0,120,80));
        var font=document.AddEmbeddedFont("Caller-licensed CJK",SfntFont.ReadBoundedBytes(input));var image=document.AddRgbImage(2,1,[255,0,0,0,255,0]);
        document.AddPage().AddText("中文测试",new Box(10,8,100,20),font,8,y:12).AddImage(image,new Box(20,40,60,20));
        document.AddPage().AddText("中文",new Box(10,8,100,20),font,8,y:12);
        var package=document.BuildPackage();var root=package.GetMutableDirectory();
        var cached=args.Length==4&&args[3]=="--cached-xml";
        if(args.Length==3||cached)
        {
            var extra=root.CreateDirectory("Extra");_=extra.CreateDirectory("Empty");extra.PutPart("discard.bin",[1]);if(!extra.RemovePart("discard.bin"))throw new InvalidOperationException("Draft removal failed.");
            extra.PutXml("note.xml",OfdXml.Document(OfdXml.Element("Note","中文 XML snapshot")));
            if(cached)
            {
                using var cache=package.OpenXmlCache();
                var metadata=cache.GetXml("OFD.xml");metadata.Descendants(OfdXml.Namespace+"Title").Single().Value="中文容器测试";
                // Read-only cache use must retain the original page XML bytes.
                _=cache.GetXml("Doc_0/Pages/Page_0/Content.xml");var change=cache.Flush();
                if(change.ChangedParts.Count!=1||change.ChangedParts[0]!="OFD.xml")throw new InvalidOperationException("Unexpected cached XML change set.");
                metadata.Descendants(OfdXml.Namespace+"Title").Single().Value="DISPOSED PENDING CHANGE MUST NOT LEAK";
            }
            else
            {
                var metadata=root.ReadXml("OFD.xml");metadata.Descendants(OfdXml.Namespace+"Title").Single().Value="中文容器测试";root.PutXml("OFD.xml",metadata);metadata.Descendants(OfdXml.Namespace+"Title").Single().Value="MUTATION MUST NOT LEAK";
            }
            var res=root.GetDirectory("Doc_0/Res");var name=res.Files.Single(n=>n.StartsWith("image-",StringComparison.Ordinal));res.PutPart(name,PngEncoder.EncodeRgb(2,1,[0,0,255,255,255,0]));
        }
        package.Flush(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{scope="FRESH_BUILDER_DRAFT_SAMPLE",pages=2,wholePackageFlushed=true,XMLSnapshotsDetached=true,ExplicitLiveCache=cached,packageDirectoriesExtracted=false,cryptographicSignatureStatus="NOT_VERIFIED",arbitraryOFDGraphEditingSupported=false}));return 0;
    }
}
