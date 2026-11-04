import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.font.Font;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.*;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;
import org.ofdrw.core.basicType.ST_Box;

/** Actual pinned original horizontal alignment; explicit font, no fallback/render claim. */
public final class CanvasTextAlignmentOracle {
 public static void main(String[] args)throws Exception {
  Font font=new Font("Owned form CJK",Path.of(args[1]));
  if(font.getFontObj()==null)throw new AssertionError("Explicit font failed; no environment fallback");
  try(OFDReader reader=new OFDReader(Path.of(args[0]))) {
   AtomicInteger ids=new AtomicInteger(10000);ResManager res=new ResManager(reader);CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());
   try(DrawContext c=new DrawContext(block,new ST_Box(10,15,80,60),ids,res)) {
    c.setFont(new FontSetting(4,font));int n=0;
    for(TextAlign align:TextAlign.values()){c.setTextAlign(align);if(c.getTextAlign()!=align)throw new AssertionError("Getter");c.fillText("中文测试",40,10+5*n++);}
    c.setTextAlign(TextAlign.center);c.save();c.setTextAlign(TextAlign.right);c.fillText("中文测试",40,40);c.restore();
    if(c.getTextAlign()!=TextAlign.center)throw new AssertionError("Restore");c.fillText("中文测试",40,45);
    if(block.elements().size()!=7)throw new AssertionError("Missing texts");
    System.out.println(Base64.getEncoder().encodeToString(block.asXML().getBytes(StandardCharsets.UTF_8)));
   }
  }
  System.err.println("Explicit font only; Java="+System.getProperty("java.version"));
 }
}
