using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class DirectionCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4)||args.Length==4&&args[3]!="--affine-control")throw new ArgumentException("create-direction-sample <licensed-font> <new.ofd> [--affine-control]");
        using var input=File.OpenRead(args[1]);var bytes=Ofdrw.Font.SfntFont.ReadBoundedBytes(input);var metrics=Ofdrw.Font.SfntFont.Load(bytes);const string text="中A文B";
        foreach(var rune in text.EnumerateRunes())if(metrics.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller font lacks the sample's CJK/Latin glyphs.");
        var control=args.Length==4;var d=new FixedDocumentBuilder(new("owned-character-direction62",Title:"中文字符方向",CreationDate:new(2026,10,30)),new(0,0,120,100));var f=d.AddEmbeddedFont("Caller licensed CJK",bytes);
        void Text(FixedPageBuilder page,int angle,double h,double x,double y,GraphicStyle? style=null)
        {
            if(!control){page.AddOrientedText(text,new(0,0,120,100),f,5,angle,x,y,advances:[8,8,8],style:style,horizontalScale:h);return;}
            // Independent geometric control: rotate each ordinary one-glyph TextObject's CTM;
            // no CharDirection and no production orientation helper used to construct the reference.
            var rotate=angle switch{0=>new AffineMatrix(1,0,0,1,0,0),90=>new(0,1,-1,0,0,0),180=>new(-1,0,0,-1,0,0),_=>new(0,-1,1,0,0,0)};var i=0;
            foreach(var rune in text.EnumerateRunes())
            {var matrix=rotate.Then(new(1,0,0,1,x+8*i++,y)).Then(style?.Transform??AffineMatrix.Identity);page.AddText(rune.ToString(),new(0,0,120,100),f,5,0,0,style:(style??new())with{Transform=matrix},horizontalScale:h);}
        }
        var first=d.AddPage();for(var i=0;i<4;i++)foreach(var h in new[]{.5,1.5})Text(first,i*90,h,h==.5?10:65,15+20*i);
        var template=d.AddTemplate("Direction template");Text(template,90,1,15,18);var second=d.AddPage().UseTemplate(template.Id);Text(second,270,1.25,25,60,new(Transform:new(1,.125,.0625,1,0,0),FillColor:new OfdColor([20,90,160])));
        var vector=d.AddComposite(40,20,c=>{if(!control)c.AddOrientedText("中文",new(0,0,40,20),f,4,180,10,8,advances:[10]);else{c.AddText("中",new(0,0,40,20),f,4,0,0,style:new(Transform:new(-1,0,0,-1,10,8)));c.AddText("文",new(0,0,40,20),f,4,0,0,style:new(Transform:new(-1,0,0,-1,20,8)));}});second.AddBlock(b=>b.AddComposite(vector,new(65,65,40,20)));
        var package=d.BuildPackage();using(var s=new MemoryStream()){package.Write(s);s.Position=0;using var r=OfdReader.Open(s);for(var i=1;i<=r.GetPageCount();i++)_=r.GetRenderableSequence(i);}package.Write(args[2]);Console.WriteLine("Wrote "+Path.GetFullPath(args[2]));return 0;
    }
}
