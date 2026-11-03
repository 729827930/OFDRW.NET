import java.awt.image.BufferedImage;
import java.nio.file.Files;
import java.nio.file.Paths;
import java.util.Base64;
import javax.imageio.ImageIO;
import org.ofdrw.reader.tools.ImageUtils;

/** Executes the entire original pinned ImageUtils class, including its B/R extraction. */
public final class ImageMaskOracle {
    public static void main(String[] args)throws Exception {
        var root=Paths.get(args[0]);
        for(String line:Files.readAllLines(root.resolve("actions.txt"))) {
            String[] p=line.split("\\|");BufferedImage image=ImageIO.read(root.resolve(p[2]).toFile());
            BufferedImage result=p[1].equals("clear")?ImageUtils.clearWhiteBackground(image,Integer.parseInt(p[3])):
                ImageUtils.renderMask(image,ImageIO.read(root.resolve(p[3]).toFile()));
            byte[] data=new byte[result.getWidth()*result.getHeight()*4];int at=0;
            for(int y=0;y<result.getHeight();y++)for(int x=0;x<result.getWidth();x++) {
                int rgb=result.getRGB(x,y);data[at++]=(byte)(rgb>>16);data[at++]=(byte)(rgb>>8);data[at++]=(byte)rgb;data[at++]=(byte)(rgb>>24);
            }
            System.out.println(p[0]+"|"+result.getWidth()+"|"+result.getHeight()+"|"+Base64.getEncoder().encodeToString(data));
        }
        System.out.println("gray|"+ImageUtils.gray(255,0,0)+"|"+ImageUtils.gray(0,255,0)+"|"+ImageUtils.gray(0,0,255));
    }
}
