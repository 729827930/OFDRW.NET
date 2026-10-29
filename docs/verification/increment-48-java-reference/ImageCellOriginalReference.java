import java.nio.file.*;import java.util.*;import java.util.concurrent.atomic.AtomicInteger;import javax.imageio.ImageIO;import java.awt.image.BufferedImage;
import org.ofdrw.reader.OFDReader;import org.ofdrw.layout.engine.ResManager;import org.ofdrw.layout.element.canvas.*;import org.ofdrw.core.basicStructure.pageObj.layer.CT_Layer;import org.ofdrw.core.basicStructure.pageObj.layer.block.*;import org.ofdrw.core.basicType.ST_Box;
public class ImageCellOriginalReference {
 static int checks;
 static void check(OFDReader r,Path img,String name,double w,double h,TextAlign x,VerticalAlign y,double ew,double eh,double ex,double ey)throws Exception {
  CT_Layer layer=new CT_Layer();DrawContext ctx=new DrawContext(layer,new ST_Box(0,0,30,20),new AtomicInteger(20000),new ResManager(r));CellContentDrawer drawer=new CellContentDrawer(0,0,30,20);drawer.setValue(img,w,h).setTextAlign(x).setVerticalAlign(y);drawer.draw(ctx);
  if(layer.getPageBlocks().size()!=1||!(layer.getPageBlocks().get(0) instanceof ImageObject))throw new AssertionError(name+" object");ImageObject image=(ImageObject)layer.getPageBlocks().get(0);Double[] m=image.getCTM().toDouble();double[] want={ew,0,0,eh,ex,ey};for(int i=0;i<6;i++)if(Math.abs(m[i]-want[i])>1e-10)throw new AssertionError(name+" CTM "+Arrays.toString(m)+" want "+Arrays.toString(want));
  checks++;System.out.println("PASS\t"+name+"\t"+Arrays.toString(m)+"\tBoundary="+image.getBoundary());
 }
 public static void main(String[]a)throws Exception{
  System.out.println("DRAWER_LOCATION\t"+CellContentDrawer.class.getProtectionDomain().getCodeSource().getLocation());System.out.println("CONTEXT_LOCATION\t"+DrawContext.class.getProtectionDomain().getCodeSource().getLocation());Path dir=Paths.get(a[1]);Files.createDirectories(dir);BufferedImage pixels=new BufferedImage(12,6,BufferedImage.TYPE_INT_RGB);for(int y=0;y<6;y++)for(int x=0;x<12;x++)pixels.setRGB(x,y,x<6?0xff0000:0x00aaff);
  try(OFDReader r=new OFDReader(Paths.get(a[0]))){for(String format:new String[]{"png","jpg"}){Path img=dir.resolve("owned-two-color."+format);if(!ImageIO.write(pixels,format,img.toFile()))throw new AssertionError("writer");
   for(TextAlign h:new TextAlign[]{TextAlign.left,TextAlign.center,TextAlign.right})for(VerticalAlign v:VerticalAlign.values())check(r,img,format+"-"+h+"-"+v,8,6,h,v,8,6,h==TextAlign.left?0:h==TextAlign.center?11:22,v==VerticalAlign.top?0:v==VerticalAlign.center?7:14);
   double nw=3.175,nh=1.587;check(r,img,format+"-natural",0,0,TextAlign.left,VerticalAlign.top,nw,nh,0,0);check(r,img,format+"-width-only-resets-both",8,0,TextAlign.left,VerticalAlign.top,nw,nh,0,0);check(r,img,format+"-height-only-resets-both",0,6,TextAlign.left,VerticalAlign.top,nw,nh,0,0);check(r,img,format+"-overflow-negative",40,30,TextAlign.right,VerticalAlign.bottom,40,30,-10,-10);
  }
  CT_Layer empty=new CT_Layer();DrawContext ctx=new DrawContext(empty,new ST_Box(0,0,30,20),new AtomicInteger(20000),new ResManager(r));new CellContentDrawer(0,0,30,20).draw(ctx);if(!empty.getPageBlocks().isEmpty())throw new AssertionError("empty");checks++;System.out.println("PASS\tempty-drawer\t0");
  for(boolean horizontal:new boolean[]{true,false}){CellContentDrawer bad=new CellContentDrawer(0,0,30,20);bad.setValue(dir.resolve("owned-two-color.png"),8,6);if(horizontal)bad.setTextAlign(null);else bad.setVerticalAlign(null);try{bad.draw(ctx);throw new AssertionError("expected null switch");}catch(NullPointerException ok){checks++;System.out.println("PASS\tnull-"+(horizontal?"horizontal":"vertical")+"-throws\tNullPointerException");}}
  }
  System.out.println("CHECKS\t"+checks);
 }
}
