import java.nio.file.Paths;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.DrawContext;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;
import org.ofdrw.core.basicType.ST_Box;

/** Executes the original imperative API; output is geometry/state evidence, not pixel parity. */
public final class VectorCanvasOracle {
    private static String encode(String value) {return Base64.getEncoder().encodeToString(value.getBytes(StandardCharsets.UTF_8));}
    public static void main(String[] args) throws Exception {
        try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
            AtomicInteger ids=new AtomicInteger(10000);ResManager resources=new ResManager(reader);
            CT_PageBlock first=new CT_PageBlock();first.setObjID(ids.incrementAndGet());
            try(DrawContext c=new DrawContext(first,new ST_Box(10,15,80,60),ids,resources)) {
                c.fillStyle="#1e46dc";c.rect(0,0,80,60).fill();
                c.beginPath().moveTo(4,4).lineTo(20,4).lineTo(4,20).closePath();c.fillStyle="#dc1e28";c.fill();
                c.save().translate(30,0);c.fillStyle="#14a046";c.fill();
                c.beginPath().rect(0,30,20,20);c.fillStyle="#dc7814";c.fill();
                c.restore();c.fillStyle="#8232be";c.fill();
                c.fillStyle="#f0c814";c.fillRect(28,30,15,12).stroke();
                c.beginPath().moveTo(52,35).quadraticCurveTo(65,20,74,42).bezierCurveTo(74,55,52,55,52,35).closePath();c.fillStyle="#14aabe";c.fill();
                c.fillStyle="#dc1e28";c.fillRect(75,-10,20,20);
            }
            CT_PageBlock second=new CT_PageBlock();second.setObjID(ids.incrementAndGet());
            try(DrawContext c=new DrawContext(second,new ST_Box(20,20,60,40),ids,resources)) {
                c.fillStyle="#0000c8";c.fillRect(0,0,60,40).save().setGlobalAlpha(.5);c.fillStyle="#c80000";c.fillRect(10,10,20,20).restore();
                c.setTransform(1.5,.25,.5,1,4,3).setLineWidth(2).beginPath().moveTo(4,12).lineTo(24,12).stroke();
                c.setTransform(1,0,0,1,0,0).translate(45,10).rotate(90);c.fillStyle="#00b432";c.fillRect(0,0,8,8);
            }
            System.out.println(encode(first.asXML()));System.out.println(encode(second.asXML()));
        }
    }
}
