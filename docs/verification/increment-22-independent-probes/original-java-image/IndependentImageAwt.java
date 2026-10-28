import java.nio.file.*;
import javax.imageio.ImageIO;
import java.awt.image.BufferedImage;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.converter.canvas.CanvasImageMaker;
// Owned test adapter; rendering is entirely unmodified pinned OFDRW.
public class IndependentImageAwt {
 public static void main(String[] a)throws Exception {
  try(OFDReader r=new OFDReader(Paths.get(a[0]))) {
   CanvasImageMaker maker=new CanvasImageMaker(r,8d);
   for(int i=0;i<r.getNumberOfPages();i++) {
    BufferedImage image=maker.makePage(i);
    if(!ImageIO.write(image,"png",Paths.get(a[1]+"-"+(i+1)+".png").toFile()))throw new Exception("No PNG writer");
    System.out.println("PAGE\t"+(i+1)+"\t"+image.getWidth()+"\t"+image.getHeight());
   }
   java.lang.reflect.Field field=org.ofdrw.converter.AWTMaker.class.getDeclaredField("fontCache");field.setAccessible(true);
   java.util.Map<?,?> cache=(java.util.Map<?,?>)field.get(maker);
   if(!cache.isEmpty())throw new Exception("Unexpected font use in image-only reference");
   System.out.println("FONT_CACHE\t0");
  }
 }
}
