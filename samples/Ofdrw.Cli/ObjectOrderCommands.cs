using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class ObjectOrderCommands
{
    private sealed record Operation(int Page, uint Container, uint[] Order);
    private sealed record Plan(Operation[] Operations);
    internal static int Run(string[] args)
    {
        if (args[0] == "create-order-sample") return Sample(args);
        if (args[0] == "inspect-object-order")
        {
            if (args.Length != 3) throw new ArgumentException("inspect-object-order input.ofd page");
            using var input = OfdReader.Open(args[1]); var page = int.Parse(args[2], CultureInfo.InvariantCulture);
            var groups = new OfdObjectOrderEditor(input).GetContainers(page); long reservation = 1024;
            foreach (var group in groups)
            {
                reservation += 256 + 32L * group.Children.Count;
                if (reservation > 2 * 1024 * 1024) throw new InvalidDataException("Object-order inspection exceeds2MiB output reservation.");
            }
            var data = JsonSerializer.SerializeToUtf8Bytes(new { Page=page, Scope="host page only; back-to-front immediate sibling order", Containers=groups.Select(g => new { Id=g.Id.Value, g.Kind, Children=g.Children.Select(c => c.Value) }) }, new JsonSerializerOptions { WriteIndented=true });
            if (data.Length > 2 * 1024 * 1024) throw new InvalidDataException("Object-order inspection exceeds2MiB.");
            Console.WriteLine(Encoding.UTF8.GetString(data)); return 0;
        }
        if (args.Length != 4) throw new ArgumentException("edit-object-order plan.json new.ofd input.ofd");
        using var planFile = File.OpenRead(args[1]);
        if (planFile.Length > 512 * 1024) throw new InvalidDataException("Object-order plan exceeds512KiB.");
        var bytes = new byte[(int)planFile.Length]; planFile.ReadExactly(bytes);
        if (planFile.ReadByte() != -1) throw new InvalidDataException("Object-order plan grew during read.");
        var plan = JsonSerializer.Deserialize<Plan>(bytes, new JsonSerializerOptions
        {
            PropertyNamingPolicy=JsonNamingPolicy.CamelCase, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters=true, RespectNullableAnnotations=true, AllowDuplicateProperties=false, MaxDepth=16
        }) ?? throw new JsonException("Object-order plan missing.");
        if (plan.Operations == null || plan.Operations.Length > OfdObjectOrderEditor.MaxOperations)
            throw new InvalidDataException("Object-order plan exceeds1024operations.");
        using var reader = OfdReader.Open(args[3]); var editor = new OfdObjectOrderEditor(reader);
        foreach (var item in plan.Operations)
        {
            if (item == null || item.Order == null) throw new JsonException("Null object-order operation/list.");
            if (item.Order.Length > OfdObjectOrderEditor.MaxChildren) throw new InvalidDataException("Object-order sibling list exceeds4096.");
            editor.Reorder(item.Page, new(item.Container), item.Order.Select(id => new OfdId(id)).ToArray());
        }
        editor.Build().Write(args[2]); Console.WriteLine("Wrote " + Path.GetFullPath(args[2])); return 0;
    }

    private static int Sample(string[] args)
    {
        if (args.Length is not (2 or 3)) throw new ArgumentException("create-order-sample new.ofd [caller-licensed-CJK-font]");
        var document = new FixedDocumentBuilder(new("object-order-sample", Title:"对象绘制顺序", CreationDate:new(2026,11,3)), new(0,0,120,90));
        OfdId? font = null;
        if (args.Length == 3)
        {
            using var file = File.OpenRead(args[2]); var data = Ofdrw.Font.SfntFont.ReadBoundedBytes(file);
            var metrics = Ofdrw.Font.SfntFont.Load(data);
            foreach (var rune in "中文测试OFD".EnumerateRunes())
                if (metrics.GetGlyphId(rune.Value) == 0) throw new NotSupportedException("Caller font lacks a sample glyph; no fallback.");
            font = document.AddEmbeddedFont("Caller licensed CJK", data);
        }
        var image = document.AddRgbImage(2,1,[240,150,20,20,170,100]);
        var first = document.AddPage(); var last = document.AddPage();
        var rectangle = PathData.Parse("M 0 0 L 50 0 L 50 30 L 0 30 C");
        first.AddBlock(block =>
        {
            block.AddPath(rectangle,new(10,10,50,30),stroke:false,fill:true,fillColor:new(220,30,40));
            block.AddPath(rectangle,new(25,20,50,30),stroke:false,fill:true,fillColor:new(30,70,220));
            if (font is { } bodyFont) block.AddText("中文测试",new(10,58,70,10),bodyFont,4,y:6);
            block.AddBlock(nested =>
            {
                nested.AddImage(image,new(80,10,24,14));
                if (font is { } nestedFont) nested.AddText("OFD 中文",new(80,30,25,10),nestedFont,4,y:6);
                nested.SetLastObjectLink(new(new(last.Id)));
            });
        });
        if (font is { } finalFont) last.AddText("中文",new(10,10,70,12),finalFont,4,y:6);
        document.Navigation = new([new("末页",new(last.Id))],[new("顺序样例",new(Bookmark:"末页"))]);
        using var raw = new MemoryStream(); document.BuildPackage().Write(raw); raw.Position=0;
        using var source = OfdReader.Open(raw);
        using var taggedBytes = new MemoryStream();
        new OfdCustomTagsEditor(source).Build([new CustomTagContent("urn:order",Encoding.UTF8.GetBytes("<order xmlns='urn:order'>中文原始数据</order>"))]).Write(taggedBytes);
        taggedBytes.Position=0; using var tagged = OfdReader.Open(taggedBytes);
        new OfdAttachmentEditor(tagged).Add(new("order-proof","保留.txt"),Encoding.UTF8.GetBytes("原始载荷\n")).Build().Write(args[1]);
        Console.WriteLine("Wrote " + Path.GetFullPath(args[1])); return 0;
    }
}
