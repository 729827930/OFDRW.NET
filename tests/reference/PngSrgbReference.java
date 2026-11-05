import java.awt.image.BufferedImage;
import java.nio.file.*;
import javax.imageio.ImageIO;

/** Test-only JDK ImageIO reference, no OFDRW code or network. */
public final class PngSrgbReference {
    public static void main(String[] args) throws Exception {
        if (args.length != 2) throw new IllegalArgumentException("input output");
        BufferedImage image = ImageIO.read(Path.of(args[0]).toFile());
        if (image == null || (long)image.getWidth() * image.getHeight() > 100000)
            throw new IllegalArgumentException("owned small PNG only");
        byte[] data = new byte[image.getWidth() * image.getHeight() * 4];
        for (int y=0; y<image.getHeight(); y++) for (int x=0; x<image.getWidth(); x++) {
            int pixel=image.getRGB(x,y), at=(y*image.getWidth()+x)*4;
            data[at]=(byte)(pixel>>16); data[at+1]=(byte)(pixel>>8);
            data[at+2]=(byte)pixel; data[at+3]=(byte)(pixel>>24);
        }
        Files.write(Path.of(args[1]), data, StandardOpenOption.CREATE_NEW);
    }
}
