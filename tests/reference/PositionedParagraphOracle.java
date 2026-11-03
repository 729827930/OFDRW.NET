import java.nio.file.Paths;
import java.util.Base64;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.font.Font;
import org.ofdrw.layout.element.Paragraph;
import org.ofdrw.layout.element.Position;
import org.ofdrw.layout.element.TextAlign;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.engine.render.ParagraphRender;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;

/** Original absolute Paragraph API/render controls; not .NET line-metric parity. */
public final class PositionedParagraphOracle {
    public static void main(String[] args)throws Exception {
        Font font=new Font("Owned explicit CJK",Paths.get(args[1]));
        if(!font.getFontObj().canDisplay('中'))throw new IllegalArgumentException("Explicit font lacks Chinese; no fallback control allowed");
        try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
            AtomicInteger ids=new AtomicInteger(10000);ResManager resources=new ResManager(reader);
            for(TextAlign alignment:new TextAlign[]{TextAlign.left,TextAlign.center,TextAlign.right}) {
                Paragraph p=new Paragraph(12,17,40,25);p.setDefaultFont(font).setFontSize(4d).setLineSpace(2d).setTextAlign(alignment).add("中文\nOFD");p.doPrepare(40d);
                if(p.getPosition()!=Position.Absolute)throw new IllegalStateException("Not absolute");
                CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());ParagraphRender.render(block,resources,p,ids);
                System.out.println(Base64.getEncoder().encodeToString(block.asXML().getBytes(StandardCharsets.UTF_8)));
            }
            Paragraph overflow=new Paragraph(12,17,40,1);overflow.setDefaultFont(font).setFontSize(4d).add("中文\nOFD");overflow.doPrepare(40d);
            CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());ParagraphRender.render(block,resources,overflow,ids);
            System.out.println(Base64.getEncoder().encodeToString(block.asXML().getBytes(StandardCharsets.UTF_8)));
        }
    }
}
