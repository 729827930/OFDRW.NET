using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class ReadingCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4)||args.Length==4&&args[3]!="--position-control")throw new ArgumentException("create-reading-sample <licensed-font> <new.ofd> [--position-control]");
        using var stream=File.OpenRead(args[1]);var data=Ofdrw.Font.SfntFont.ReadBoundedBytes(stream);var metrics=Ofdrw.Font.SfntFont.Load(data);const string text="中文中文";
        foreach(var rune in text.EnumerateRunes())if(metrics.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks the sample's plain Han/Latin glyphs.");
        var control=args.Length==4;var d=new FixedDocumentBuilder(new("owned-reading66",Title:"中文阅读方向",CreationDate:new(2026,10,30)),new(0,0,120,100));var font=d.AddEmbeddedFont("Caller licensed CJK",data);
        void Text(FixedPageBuilder page,string value,Box box,int reading,int character,double h,Point origin,double dx,double dy,GraphicStyle? style=null)
        {
            var gaps=value.EnumerateRunes().Count()-1;
            if(!control){page.AddPositionedText(value,box,font,3,origin,Enumerable.Repeat(dx,gaps).ToArray(),Enumerable.Repeat(dy,gaps).ToArray(),reading,character,style,h);return;}
            // Independent placement oracle: ordinary one-scalar objects and literal CTMs;
            // no ReadDirection, positioned-text method or orientation helper.
            var r=character switch{0=>new AffineMatrix(1,0,0,1,0,0),90=>new(0,1,-1,0,0,0),180=>new(-1,0,0,-1,0,0),_=>new(0,-1,1,0,0,0)};var i=0;
            foreach(var rune in value.EnumerateRunes())
            {var m=r.Then(new(1,0,0,1,origin.X+dx*i,origin.Y+dy*i)).Then(style?.Transform??AffineMatrix.Identity);i++;page.AddText(rune.ToString(),box,font,3,0,0,style:(style??new())with{Transform=m},horizontalScale:h);}
        }
        var first=d.AddPage();var second=d.AddPage();
        for(var i=0;i<16;i++)
        {
            var local=i%8;var row=local/2;var column=local%2;var reading=i/4*90;var character=i%4*90;var x=column*60+(reading==180?21:12);var y=row*22+(reading==90?5:reading==270?14:13);
            var dx=reading==0?3:reading==180?-3:0;var dy=reading==90?3:reading==270?-3:0;
            Text(i<8?first:second,text,new(0,0,120,100),reading,character,1,new(x,y),dx,dy,new(FillColor:new OfdColor([20+20*(i/4),60+10*(i%4),120])));
        }
        var template=d.AddTemplate("Reading template");Text(template,"中文",new(0,0,120,100),90,0,1,new(55,75),0,3);second.UseTemplate(template.Id);
        var vector=d.AddComposite(30,25,c=>
        {
            if(!control)c.AddPositionedText("中文",new(0,0,30,25),font,3,new(10,15),[0],[-3],270,180);
            else{c.AddText("中",new(0,0,30,25),font,3,0,0,style:new(Transform:new(-1,0,0,-1,10,15)));c.AddText("文",new(0,0,30,25),font,3,0,0,style:new(Transform:new(-1,0,0,-1,10,12)));}
        });second.AddBlock(b=>b.AddComposite(vector,new(85,80,30,20)));
        var package=d.BuildPackage();using(var bytes=new MemoryStream()){package.Write(bytes);bytes.Position=0;using var reader=OfdReader.Open(bytes);for(var page=1;page<=reader.GetPageCount();page++)_=reader.GetRenderableSequence(page);}package.Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
}
