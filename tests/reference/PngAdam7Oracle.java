import java.nio.file.*;
import java.util.Base64;
import java.io.ByteArrayOutputStream;
import javax.imageio.ImageIO;
public final class PngAdam7Oracle {
 public static void main(String[]args)throws Exception {
  for(String arg:args){Path path=Path.of(arg);var im=ImageIO.read(path.toFile());if(im==null)throw new AssertionError("No image");var r=im.getRaster();var raw=new ByteArrayOutputStream();
   for(int y=0;y<im.getHeight();y++)for(int x=0;x<im.getWidth();x++)for(int n:r.getPixel(x,y,(int[])null))raw.write(n);
   System.out.println(path.getFileName()+"|"+im.getWidth()+"|"+im.getHeight()+"|"+r.getNumBands()+"|"+Base64.getEncoder().encodeToString(raw.toByteArray()));
  }
  System.err.println("ImageIO raw Raster samples, not ColorModel sRGB or rendering parity; Java="+System.getProperty("java.version"));
 }
}
