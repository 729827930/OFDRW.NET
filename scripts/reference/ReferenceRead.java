import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.reader.ContentExtractor;
// Test-only harness for pinned Java source; never shipped with the .NET product.
public class ReferenceRead {
 public static void main(String[] args) throws Exception {
  for(String path:args) {
   try(OFDReader reader=new OFDReader(Paths.get(path))) {
    String text=String.join("|",new ContentExtractor(reader).extractAll());
    if(reader.getResMgt().getFonts().size()>0) System.out.println("FONTS\t"+reader.getResMgt().getFonts().size());
    for(org.ofdrw.core.basicStructure.res.CT_MultiMedia media:reader.getResMgt().getMultiMedias()) {
     if(media.getType()==org.ofdrw.core.basicStructure.res.MediaType.Image) { java.awt.image.BufferedImage image=reader.getResMgt().getImage(media.getID().toString()); if(image==null)throw new Exception("Image decode failed"); System.out.println("IMAGE\t"+image.getWidth()+"\t"+image.getHeight()+"\t"+Integer.toHexString(image.getRGB(0,0))+"\t"+Integer.toHexString(image.getRGB(image.getWidth()-1,0))); }
    }
    System.out.println("OK\t"+Paths.get(path).getFileName()+"\t"+reader.getNumberOfPages()+"\t"+Base64.getEncoder().encodeToString(text.getBytes(StandardCharsets.UTF_8))+"\t"+reader.getDoc(0).getCommonData().getMaxUnitID());
   }
  }
 }
}
