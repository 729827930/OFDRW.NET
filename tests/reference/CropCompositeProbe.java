import java.awt.*;
import java.awt.image.*;
import java.nio.file.*;
import java.io.*;
import javax.imageio.ImageIO;

/** Independent public API operation controls; no copied JDK internals. */
public final class CropCompositeProbe {
    static void save(BufferedImage im,Path path)throws Exception {
        if(!ImageIO.write(im,"png",path.toFile()))throw new AssertionError("PNG writer missing");
    }
    static BufferedImage copy(BufferedImage src,int x,int y,int w,int h) {
        BufferedImage out=new BufferedImage(w,h,BufferedImage.TYPE_INT_ARGB);
        for(int yy=0;yy<h;yy++)for(int xx=0;xx<w;xx++)out.setRGB(xx,yy,src.getRGB(x+xx,y+yy));return out;
    }
    static BufferedImage draw(BufferedImage src,int x,int y,int w,int h,boolean replace,boolean pre) {
        BufferedImage out=new BufferedImage(w,h,pre?BufferedImage.TYPE_INT_ARGB_PRE:BufferedImage.TYPE_INT_ARGB);
        Graphics2D g=out.createGraphics();
        if(replace)g.setComposite(AlphaComposite.Src);
        g.drawImage(src,0,0,w,h,x,y,x+w,y+h,null);g.dispose();return out;
    }
    public static void main(String[]args)throws Exception {
        Path out=Path.of(args[1]);BufferedImage input=ImageIO.read(Path.of(args[0]).toFile());
        if(input.getWidth()!=6||input.getHeight()!=4)throw new AssertionError("Original6x4 control required");
        save(input,out.resolve("decoded.png"));save(copy(input,1,1,3,2),out.resolve("raw-copy.png"));
        save(input.getSubimage(1,1,3,2),out.resolve("subimage.png"));
        save(draw(input,1,1,3,2,false,false),out.resolve("src-over.png"));save(draw(input,1,1,3,2,true,false),out.resolve("src.png"));
        save(draw(input,1,1,3,2,false,true),out.resolve("src-over-pre.png"));
        BufferedImage ramp=new BufferedImage(256,256,BufferedImage.TYPE_INT_ARGB);
        for(int a=0;a<256;a++)for(int c=0;c<256;c++)ramp.setRGB(c,a,a<<24|c<<16|((c*73+19)&255)<<8|((c*137+47)&255));
        save(ramp,out.resolve("ramp.png"));save(draw(ramp,0,0,256,256,false,false),out.resolve("ramp-over.png"));save(draw(ramp,0,0,256,256,true,false),out.resolve("ramp-src.png"));
        Graphics2D g=input.createGraphics();AlphaComposite composite=(AlphaComposite)g.getComposite();g.dispose();
        System.out.println("{\"javaVersion\":\""+System.getProperty("java.version")+"\",\"defaultCompositeRule\":"+composite.getRule()+",\"SRC_OVER\":"+AlphaComposite.SRC_OVER+",\"SRC\":"+AlphaComposite.SRC+",\"defaultCompositeAlpha\":"+composite.getAlpha()+",\"inputPremultiplied\":"+input.isAlphaPremultiplied()+"}");
    }
}
