import java.nio.file.Paths;
import java.util.Base64;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.font.Font;
import org.ofdrw.layout.element.Paragraph;
import org.ofdrw.layout.element.Span;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.engine.render.ParagraphRender;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;

/** Pinned original span underline geometry; not a Java line-height/pixel parity claim. */
public final class PositionedUnderlineOracle {
 public static void main(String[] args)throws Exception {
  Font font=new Font("Owned explicit CJK",Paths.get(args[1]));
  if(!font.getFontObj().canDisplay('中'))throw new IllegalArgumentException("No explicit Chinese glyph");
  try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
   AtomicInteger ids=new AtomicInteger(10000);ResManager resources=new ResManager(reader);
   for(double width:new double[]{0,.4}) {
    Paragraph p=new Paragraph(12,17,40,25);p.setDefaultFont(font).setFontSize(4d);
    p.add(new Span(font,4d,"中文").setColor(20,100,220).setLetterSpacing(.3).setUnderline(true,1.2,width));p.doPrepare(40d);
    CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());ParagraphRender.render(block,resources,p,ids);
    System.out.println(Base64.getEncoder().encodeToString(block.asXML().getBytes(StandardCharsets.UTF_8)));
   }
  }
 }
}
