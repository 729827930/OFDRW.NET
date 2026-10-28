import java.nio.file.*;
import javax.imageio.ImageIO;
import java.awt.image.BufferedImage;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.converter.canvas.CanvasImageMaker;
// Thin test adapter. All page/font/image/annotation drawing is unmodified pinned OFDRW.
public class AnnotationCompositionAwt {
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
   if((cache.isEmpty()&&a.length<3)||cache.size()>16)throw new Exception("Unexpected font cache size");
   for(Object value:cache.values()) {
    org.ofdrw.converter.font.FontWrapper<?> font=(org.ofdrw.converter.font.FontWrapper<?>)value;
    if(!font.isEmbedded()||font.isEnableSimilarFontReplace()||font.isUseSimulatedGlyphIndex()||font.getFont()==null)throw new Exception("Embedded font fallback detected");
    org.ofdrw.converter.font.TrueTypeFont actual=(org.ofdrw.converter.font.TrueTypeFont)font.getFont();
    for(int c:new int[]{0x4e2d,0x6587,0x6d4b,0x8bd5})if(actual.getUnicodeCmapLookup().getGlyphId(c)==0)throw new Exception("Missing CJK glyph");
    System.out.println("FONT\tembedded=true\tsimilar=false\tsimulated=false\tCJK4=true");
   }
  }
 }
}
