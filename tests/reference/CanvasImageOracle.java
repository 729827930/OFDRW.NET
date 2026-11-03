import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.concurrent.atomic.AtomicInteger;
import org.dom4j.Element;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.DrawContext;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;
import org.ofdrw.core.basicType.ST_Box;

/** Original cropped-image overload at explicit PPM=1. No general unit/clip/render parity. */
public final class CanvasImageOracle {
    public static void main(String[]args)throws Exception {
        Path output=Path.of(args[2]);
        try(OFDReader reader=new OFDReader(Path.of(args[0]))) {
            AtomicInteger ids=new AtomicInteger(10000);ResManager res=new ResManager(reader);CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());
            try(DrawContext c=new DrawContext(block,new ST_Box(10,15,80,60),ids,res)) {
                c.PPM=1;
                c.save().setTransform(1,.25,.5,1,5,4).beginPath().rect(2,2,40,32).clip().setGlobalAlpha(.5);
                c.drawImage(Path.of(args[1]),1,1,3,2,4,4,24,20);
                c.restore().drawImage(Path.of(args[1]),50,35,12,10);
            }
            int i=0;
            for(Element e:block.elements()) {
                if(!e.getName().equals("ImageObject"))continue;String id=e.attributeValue("ResourceID");Element media=null;
                for(Element group:res.docRes().elements())if(group.getName().equals("MultiMedias"))for(Element item:group.elements())if(id.equals(item.attributeValue("ID")))media=item;
                if(media==null)throw new AssertionError("Missing registered media");
                Files.copy(res.getDocDir().getResource(media.elementText("MediaFile")),output.resolve("image-"+(i++)+".png"));
            }
            if(i!=2)throw new AssertionError("Missing image paints");
            System.out.println(Base64.getEncoder().encodeToString(block.asXML().getBytes(StandardCharsets.UTF_8)));
            System.err.println("PPM=1 Java="+System.getProperty("java.version"));
        }
    }
}
