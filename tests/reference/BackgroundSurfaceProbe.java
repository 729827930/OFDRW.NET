import java.awt.AlphaComposite;
import java.awt.Color;
import java.awt.Graphics2D;
import java.awt.image.BufferedImage;
import org.ofdrw.converter.canvas.CanvasSurface;
import org.ofdrw.converter.canvas.BufferedImageSurface;

/** Synthetic pixel-aligned operations on the two original pinned surface classes.
 * This is not an OFD reader or a complete AWT rendering parity claim. */
public final class BackgroundSurfaceProbe {
    public static void main(String[] args) {
        if(args.length!=0&&args.length!=3)throw new IllegalArgumentException("Three background channels required");
        Color background=args.length==0?new Color(17,31,47):new Color(Integer.parseInt(args[0]),Integer.parseInt(args[1]),Integer.parseInt(args[2]));
        CanvasSurface surface=CanvasSurface.create(8,4,background);
        Graphics2D g=surface.createGraphics();
        g.setColor(Color.WHITE);g.fillRect(0,0,2,4);
        g.setComposite(AlphaComposite.getInstance(AlphaComposite.SRC_OVER,128/255f));
        g.setColor(new Color(201,100,50));g.fillRect(2,0,2,4);
        g.setComposite(AlphaComposite.getInstance(AlphaComposite.SRC_OVER,64/255f));
        g.setColor(new Color(30,180,230));g.fillRect(2,0,2,4);
        BufferedImage source=new BufferedImage(3,1,BufferedImage.TYPE_INT_ARGB);
        source.setRGB(0,0,(201<<16)|(100<<8)|50);
        source.setRGB(1,0,(128<<24)|(201<<16)|(100<<8)|50);
        source.setRGB(2,0,0xff0000ff);
        g.setComposite(AlphaComposite.getInstance(AlphaComposite.SRC_OVER,128/255f));
        g.drawImage(source,4,0,3,4,null);g.dispose();
        BufferedImage image=((BufferedImageSurface)surface).getImage();
        StringBuilder result=new StringBuilder("{\"javaVersion\":\""+System.getProperty("java.version")+"\",\"RGB\":[");
        for(int y=0;y<4;y++)for(int x=0;x<8;x++) {
            int rgb=image.getRGB(x,y);if((rgb>>>24)!=255)throw new AssertionError("Opaque background lost alpha");
            if(x!=0||y!=0)result.append(',');
            result.append('[').append((rgb>>>16)&255).append(',').append((rgb>>>8)&255).append(',').append(rgb&255).append(']');
        }
        result.append("]}");System.out.println(result);surface.flush();
    }
}
