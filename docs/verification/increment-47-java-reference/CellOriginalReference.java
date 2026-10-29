import java.nio.file.*;
import java.util.*;
import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.*;
import org.ofdrw.core.basicStructure.pageObj.layer.CT_Layer;
import org.ofdrw.core.basicStructure.pageObj.layer.block.TextObject;
import org.ofdrw.core.basicType.ST_Box;
public class CellOriginalReference {
 static int checks;
 static void run(OFDReader reader,Path font,String name,String value,VerticalAlign vertical,TextAlign horizontal,double width,double height,double[] xs,double[] ys)throws Exception{
  ResManager rm=new ResManager(reader); CT_Layer layer=new CT_Layer();DrawContext context=new DrawContext(layer,new ST_Box(0,0,width,height),new AtomicInteger(10000),rm);
  CellContentDrawer drawer=new CellContentDrawer(0,0,width,height);drawer.setFont("OwnedCJK47",font);drawer.setValue(value).setFontSize(4).setLineSpace(1d).setVerticalAlign(vertical).setTextAlign(horizontal);drawer.draw(context);
  java.util.List<TextObject> texts=new ArrayList<>();for(Object b:layer.getPageBlocks())if(b instanceof TextObject)texts.add((TextObject)b);
  if(texts.size()!=ys.length)throw new AssertionError(name+" count "+texts.size()+" != "+ys.length);
  for(int i=0;i<ys.length;i++){double x=texts.get(i).getTextCodes().get(0).getX();double y=texts.get(i).getTextCodes().get(0).getY();if(Math.abs(y-ys[i])>1e-8||xs!=null&&Math.abs(x-xs[i])>1e-8)throw new AssertionError(name+" coordinate "+x+","+y);System.out.println("POINT\t"+name+"\t"+texts.get(i).getTextCodes().get(0).getContent()+"\t"+x+"\t"+y);}
  checks++;System.out.println("PASS\t"+name+"\t"+texts.size());
 }
 public static void main(String[]a)throws Exception {
  System.out.println("DRAWER_LOCATION\t"+CellContentDrawer.class.getProtectionDomain().getCodeSource().getLocation());System.out.println("CONTEXT_LOCATION\t"+DrawContext.class.getProtectionDomain().getCodeSource().getLocation());
  try(OFDReader reader=new OFDReader(Paths.get(a[0]))){Path font=Paths.get(a[1]);
   run(reader,font,"top","中文\n测试",VerticalAlign.top,TextAlign.left,20,30,new double[]{0,0},new double[]{4,9});
   run(reader,font,"center","中文\n测试",VerticalAlign.center,TextAlign.left,20,30,new double[]{0,0},new double[]{14,19});
   run(reader,font,"bottom","中文\n测试",VerticalAlign.bottom,TextAlign.left,20,30,new double[]{0,0},new double[]{24,29});
   run(reader,font,"null-vertical-is-bottom","中文\n测试",null,TextAlign.left,20,30,new double[]{0,0},new double[]{24,29});
   run(reader,font,"empty","",VerticalAlign.center,TextAlign.left,20,30,new double[]{},new double[]{});
   run(reader,font,"null-value",null,VerticalAlign.center,TextAlign.left,20,30,new double[]{},new double[]{});
   run(reader,font,"width-wrap","中文测试",VerticalAlign.top,TextAlign.left,8.01,30,new double[]{0,0},new double[]{4,9});
   run(reader,font,"overflow-bottom-negative-origin","中文\n测试",VerticalAlign.bottom,TextAlign.left,20,4,new double[]{0,0},new double[]{-2,3});
   run(reader,font,"horizontal-center","中文\n测试",VerticalAlign.center,TextAlign.center,20,30,new double[]{6,6},new double[]{14,19});
   run(reader,font,"horizontal-right","中文\n测试",VerticalAlign.center,TextAlign.right,20,30,new double[]{12,12},new double[]{14,19});
   run(reader,font,"trailing-newline-not-blank-line","中文\n",VerticalAlign.center,TextAlign.left,20,30,new double[]{0},new double[]{16.5});
  }
  System.out.println("CHECKS\t"+checks);
 }
}
