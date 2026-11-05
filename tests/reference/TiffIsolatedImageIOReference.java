/* SPDX-License-Identifier: MIT. Public ImageIO observations, failures stay failures per input. */
import javax.imageio.ImageIO;
import java.awt.image.BufferedImage;
import java.nio.file.Path;
import java.io.PrintWriter;
import java.io.StringWriter;
public class TiffIsolatedImageIOReference {
    static String quote(String text){return "\""+text.replace("\\","\\\\").replace("\"","\\\"").replace("\n","\\n").replace("\r","\\r").replace("\t","\\t")+"\"";}
    public static void main(String[] paths){
        for(String path:paths){
            String name=Path.of(path).getFileName().toString();
            try{
                BufferedImage image=ImageIO.read(Path.of(path).toFile());
                if(image==null)throw new IllegalArgumentException("No ImageIO reader");
                StringBuilder rgba=new StringBuilder();
                for(int y=0;y<image.getHeight();y++)for(int x=0;x<image.getWidth();x++){
                    int p=image.getRGB(x,y);rgba.append(String.format("%02x%02x%02x%02x",(p>>>16)&255,(p>>>8)&255,p&255,(p>>>24)&255));
                }
                System.out.println("{\"file\":"+quote(name)+",\"decoded\":true,\"width\":"+image.getWidth()+",\"height\":"+image.getHeight()+",\"rgbaHex\":"+quote(rgba.toString())+"}");
            }catch(Exception error){
                StringWriter trace=new StringWriter();error.printStackTrace(new PrintWriter(trace));
                System.out.println("{\"file\":"+quote(name)+",\"decoded\":false,\"errorClass\":"+quote(error.getClass().getName())+",\"error\":"+quote(error.toString())+",\"trace\":"+quote(trace.toString())+"}");
            }
        }
    }
}
