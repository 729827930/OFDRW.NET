import org.ofdrw.layout.engine.ResManager;
import org.ofdrw.layout.element.canvas.TextAlign;
import java.nio.file.*;import java.util.*;import java.util.concurrent.atomic.AtomicInteger;
import org.ofdrw.reader.OFDReader;import org.ofdrw.layout.*;import org.ofdrw.layout.element.canvas.*;import org.ofdrw.core.basicStructure.pageObj.layer.CT_Layer;import org.ofdrw.core.basicStructure.pageObj.layer.block.*;import org.ofdrw.core.basicType.ST_Box;
public class TallCellOriginalReference {
 static int checks;static void eq(String n,Object a,Object b){if(!Objects.equals(a,b))throw new AssertionError(n+":"+a+" != "+b);checks++;System.out.println("PASS\t"+n+"\t"+a);}
 static void emit(OFDReader reader,Path image,Path font,double h,VerticalAlign align,boolean text)throws Exception{
  CellContentDrawer cell=new CellContentDrawer(3,4,20,h);cell.setVerticalAlign(align).setTextAlign(TextAlign.left);
  if(text){cell.setValue("A\nB").setFontSize(4).setLineSpace(1d);cell.setFont("Tall53",font);}else cell.setValue(image,8,6);
  CT_Layer layer=new CT_Layer();cell.draw(new DrawContext(layer,new ST_Box(3,4,20,h),new AtomicInteger(60000),new ResManager(reader)));
  eq("objects-"+h+align+text,layer.getPageBlocks().size(),text?2:1);
  for(int i=0;i<layer.getPageBlocks().size();i++){
   Object o=layer.getPageBlocks().get(i);
   if(text){TextObject t=(TextObject)o;org.dom4j.Element code=t.element("TextCode");double expected=(align==VerticalAlign.top?4:align==VerticalAlign.center?h/2-5+4:h-10+4)+5*i;eq("text-y-"+h+align+i,Double.parseDouble(code.attributeValue("Y")),expected);System.out.println("XML\ttext-"+h+align+i+"\t"+Base64.getEncoder().encodeToString(t.asXML().getBytes(java.nio.charset.StandardCharsets.UTF_8)));}
   else{ImageObject v=(ImageObject)o;Double[] m=v.getCTM().toDouble();eq("image-width-"+h+align,m[0],8d);eq("image-height-"+h+align,m[3],6d);eq("image-y-"+h+align,m[5],align==VerticalAlign.top?0d:align==VerticalAlign.center?(h-6)/2:h-6);eq("context-height-"+h+align,v.getBoundary().getHeight(),h);System.out.println("XML\timage-"+h+align+"\t"+Base64.getEncoder().encodeToString(v.asXML().getBytes(java.nio.charset.StandardCharsets.UTF_8)));}
  }
 }
 public static void main(String[]args)throws Exception{
  System.out.println("CELL_LOCATION\t"+CellContentDrawer.class.getProtectionDomain().getCodeSource().getLocation());
  Canvas c=new Canvas(3,4,20,40);eq("canvas-width-explicit",c.doPrepare(10d).getWidth(),20d);eq("canvas-height-explicit",c.doPrepare(10d).getHeight(),40d);c.setPadding(1d,2d,3d,4d);eq("canvas-padding-width-once",c.doPrepare(10d).getWidth(),26d);eq("canvas-padding-height-once",c.doPrepare(10d).getHeight(),44d);
  Cell cell=new Cell(3,4,20,40);eq("cell-height",cell.getHeight(),40d);eq("cell-drawer-shared-canvas",cell.getDrawer().getCanvas()==cell,true);
  try(OFDReader reader=new OFDReader(Paths.get(args[0]))){for(double h:new double[]{20,40})for(VerticalAlign a:VerticalAlign.values()){emit(reader,Paths.get(args[2]),Paths.get(args[1]),h,a,false);emit(reader,Paths.get(args[2]),Paths.get(args[1]),h,a,true);}}
  System.out.println("CHECKS\t"+checks);
 }
}
