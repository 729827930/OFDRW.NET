import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.font.Font;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.DrawContext;
import org.ofdrw.layout.element.canvas.FontSetting;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;
import org.ofdrw.core.basicType.ST_Box;

/** Pinned fillText with an explicit loaded BMP CJK font. No fallback or renderer parity. */
public final class CanvasTextOracle {
    public static void main(String[]args)throws Exception {
        Font font=new Font("Owned canvas CJK",Path.of(args[1]));
        if(font.getFontObj()==null)throw new AssertionError("Explicit font failed; environment fallback forbidden");
        try(OFDReader reader=new OFDReader(Path.of(args[0]))) {
            AtomicInteger ids=new AtomicInteger(10000);ResManager res=new ResManager(reader);
            CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());
            try(DrawContext c=new DrawContext(block,new ST_Box(10,15,80,60),ids,res)) {
                c.setFont(new FontSetting(4,font));c.fillText("中文绘制测试",4,12);
                if(block.elements().size()!=1)throw new AssertionError("Missing plain text paint");
                System.out.println(Base64.getEncoder().encodeToString(block.asXML().getBytes(StandardCharsets.UTF_8)));
            }
        }
        System.err.println("Explicit font only; Java="+System.getProperty("java.version"));
    }
}
