/* SPDX-License-Identifier: MIT. Own public ImageIO observation only. */
import javax.imageio.*;import javax.imageio.stream.*;import java.nio.file.*;import java.awt.image.*;
public class PackBitsPublicProbe {
 public static void main(String[] args)throws Exception {
  for(String arg:args)try(ImageInputStream in=ImageIO.createImageInputStream(Path.of(arg).toFile())){
   ImageReader r=ImageIO.getImageReaders(in).next();try{r.setInput(in);BufferedImage im=r.read(0);StringBuilder raw=new StringBuilder();for(int y=0;y<im.getHeight();y++)for(int x=0;x<im.getWidth();x++)for(int b=0;b<im.getRaster().getNumBands();b++)raw.append(String.format("%02x",im.getRaster().getSample(x,y,b)));
   System.out.println("{\"file\":\""+Path.of(arg).getFileName()+"\",\"reader\":\""+r.getClass().getName()+"\",\"provider\":\""+r.getOriginatingProvider().getClass().getName()+"\",\"providerVersion\":\""+r.getOriginatingProvider().getVersion()+"\",\"javaVersion\":\""+System.getProperty("java.version")+"\",\"javaVendor\":\""+System.getProperty("java.vendor")+"\",\"rawHex\":\""+raw+"\"}");}finally{r.dispose();}
  }
 }
}
