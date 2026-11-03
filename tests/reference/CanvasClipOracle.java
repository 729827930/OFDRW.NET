import java.nio.file.Paths;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.DrawContext;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;
import org.ofdrw.core.basicType.ST_Box;

/** Original API clip capture/state evidence, not original inverse-CTM wire/render parity. */
public final class CanvasClipOracle {
    public static void main(String[] args)throws Exception {
        try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
            AtomicInteger ids=new AtomicInteger(10000);ResManager res=new ResManager(reader);
            CT_PageBlock first=new CT_PageBlock();first.setObjID(ids.incrementAndGet());
            try(DrawContext c=new DrawContext(first,new ST_Box(10,15,80,60),ids,res)) {
                c.fillRect(0,0,80,60).save();
                c.translate(5,4).beginPath().moveTo(0,0).lineTo(45,0).lineTo(0,40).closePath().clip();
                c.setTransform(1,0,0,1,0,0).fillRect(0,0,80,60).save();
                c.beginPath().rect(55,5,15,20).clip().fillRect(0,0,80,60);
                c.restore().fillRect(5,25,15,10).save();
                c.beginPath().rect(10,8,25,20).clip().setTransform(1,.25,.5,1,2,1).fillRect(-100,-100,300,300);
                c.restore().setLineWidth(2).beginPath().moveTo(0,40).lineTo(80,40).stroke();
                c.restore().fillRect(70,50,5,5);
            }
            CT_PageBlock second=new CT_PageBlock();second.setObjID(ids.incrementAndGet());
            try(DrawContext c=new DrawContext(second,new ST_Box(20,20,60,40),ids,res)) {
                c.rect(0,0,60,40).moveTo(20,10).lineTo(20,30).lineTo(40,30).lineTo(40,10).closePath().clip();
                c.fillRect(-10,-10,100,100);
            }
            for(CT_PageBlock p:new CT_PageBlock[]{first,second})
                System.out.println(Base64.getEncoder().encodeToString(p.asXML().getBytes(StandardCharsets.UTF_8)));
        }
    }
}
