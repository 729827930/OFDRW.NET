import java.awt.image.BufferedImage;
import javax.imageio.ImageIO;
import java.nio.file.*;
import java.io.*;

/** Independent JDK ImageIO consumer/reencoder, not the original OFD exporter. */
public final class BmpCodecOracle {
    public static void main(String[] args) throws Exception {
        Path output=Path.of(args[0]);
        for(int n=1;n<args.length;n++) {
            BufferedImage im=ImageIO.read(Path.of(args[n]).toFile());if(im==null)throw new AssertionError("Cannot decode BMP");
            try(OutputStream raw=Files.newOutputStream(output.resolve(n+".rgb"),StandardOpenOption.CREATE_NEW)) {
                for(int y=0;y<im.getHeight();y++)for(int x=0;x<im.getWidth();x++){int c=im.getRGB(x,y);if((c>>>24)!=255)throw new AssertionError("Opaque BMP lost alpha");raw.write(c>>>16&255);raw.write(c>>>8&255);raw.write(c&255);}
            }
            BufferedImage rgb=new BufferedImage(im.getWidth(),im.getHeight(),BufferedImage.TYPE_INT_RGB);for(int y=0;y<im.getHeight();y++)for(int x=0;x<im.getWidth();x++)rgb.setRGB(x,y,im.getRGB(x,y));
            if(!ImageIO.write(rgb,"BMP",output.resolve(n+".bmp").toFile()))throw new AssertionError("No BMP writer");
            System.out.println(n+" "+im.getWidth()+" "+im.getHeight()+" "+System.getProperty("java.version"));
        }
    }
}
