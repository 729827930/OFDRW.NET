import java.nio.file.Paths;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.DrawContext;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;
import org.ofdrw.core.basicType.ST_Box;
import org.ofdrw.core.pageDescription.drawParam.LineCapType;
import org.ofdrw.core.pageDescription.drawParam.LineJoinType;

/** Original setters/wire and original saved-drawParam loss are separate controls. */
public final class CanvasPenOracle {
    private static void output(String value) {System.out.println(Base64.getEncoder().encodeToString(value.getBytes(StandardCharsets.UTF_8)));}
    public static void main(String[] args)throws Exception {
        try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
            AtomicInteger ids=new AtomicInteger(10000);ResManager res=new ResManager(reader);CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());
            try(DrawContext c=new DrawContext(block,new ST_Box(20,20,110,70),ids,res)) {
                c.setLineWidth(2).setLineCap(LineCapType.Round).setLineJoin(LineJoinType.Bevel).setMiterLimit(2d).setLineDash(1d,new Double[]{6d,3d});
                c.beginPath().moveTo(5,10).lineTo(95,10).stroke().save();
                c.setLineCap(LineCapType.Square).setLineJoin(LineJoinType.Miter).setMiterLimit(8d).setLineDash(-2d,new Double[]{2d,4d});c.beginPath().moveTo(5,25).lineTo(95,25).stroke();
                c.restore().beginPath().moveTo(5,40).lineTo(95,40).stroke();
                c.setLineWidth(2).setLineCap(LineCapType.Round).setLineJoin(LineJoinType.Bevel).setMiterLimit(2d).setLineDash(null,null);c.beginPath().moveTo(5,55).lineTo(95,55).stroke();
            }
            output(block.asXML());output(res.getDocDir().getDocumentRes().asXML());
        }
    }
}
