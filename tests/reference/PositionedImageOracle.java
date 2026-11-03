import java.nio.file.Paths;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.element.Img;
import org.ofdrw.layout.element.Position;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.engine.render.ImgRender;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;

/** Execute pinned original ImgRender, independently of the managed placement code. */
public final class PositionedImageOracle {
    public static void main(String[] args)throws Exception {
        try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
            AtomicInteger ids=new AtomicInteger(10000);ResManager resources=new ResManager(reader);
            for(double opacity:new double[]{0,0.5,1}) {
                Img image=new Img(30,4,Paths.get(args[1]));image.setPosition(Position.Absolute).setX(2d).setY(1d).setOpacity(opacity);
                CT_PageBlock block=new CT_PageBlock();block.setObjID(ids.incrementAndGet());ImgRender.render(block,resources,image,ids);
                System.out.println(Base64.getEncoder().encodeToString(block.asXML().getBytes(StandardCharsets.UTF_8)));
            }
        }
    }
}
