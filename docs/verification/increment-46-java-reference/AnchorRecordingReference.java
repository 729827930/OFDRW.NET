import java.nio.file.*;
import java.awt.geom.AffineTransform;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.converter.AWTMaker;
import org.ofdrw.converter.renderer.*;
import org.ofdrw.converter.renderer.command.*;
public class AnchorRecordingReference extends AWTMaker {
 AnchorRecordingReference(OFDReader r){super(r,1d);}
 public static void main(String[]a)throws Exception{
 System.out.println("AWT_LOCATION\t"+AWTMaker.class.getProtectionDomain().getCodeSource().getLocation());
 try(OFDReader r=new OFDReader(Paths.get(a[0])); RecordingRenderer rec=new RecordingRenderer()) {
  AnchorRecordingReference m=new AnchorRecordingReference(r);rec.beginPage(1000,1000);m.writePage(rec,m.pages.get(0),null);rec.endPage();
  AffineTransform tx=new AffineTransform();int i=0;java.util.List<AffineTransform> positions=new java.util.ArrayList<>();
  for(DrawCommand cmd:rec.getDisplayList().getCommands()){
   if(cmd instanceof SetTransformCommand)tx=((SetTransformCommand)cmd).getTransform();
   if(cmd instanceof FillShapeCommand){positions.add(new AffineTransform(tx));System.out.println("FILL\t"+(i++)+"\t"+tx+"\t"+((FillShapeCommand)cmd).getShape().getBounds2D());}
  }
  int[] indices={9,10,11,12,13,22,23};double[][] want={{12,19},{18,19},{12,31},{18,31},{46,31},{46,43},{52,43}};
  for(int k=0;k<indices.length;k++){AffineTransform t=positions.get(indices[k]);if(t.getTranslateX()!=want[k][0]||t.getTranslateY()!=want[k][1])throw new AssertionError("real-package-position"+k);}
  System.out.println("PASS\treal-package-inherited-coordinate-assertions\t7");
  java.lang.reflect.Field f=AWTMaker.class.getDeclaredField("styleResolver");f.setAccessible(true);
  org.ofdrw.core.basicStructure.pageObj.layer.CT_Layer layer=new org.ofdrw.core.basicStructure.pageObj.layer.CT_Layer(org.dom4j.DocumentHelper.parseText("<ofd:Layer xmlns:ofd='http://www.ofdspec.org/2016' ID='999'><ofd:TextObject ID='1000' Boundary='0 0 100 100' Font='1' Size='6'><ofd:TextCode X='0' Y='0' DeltaX='2'>AA</ofd:TextCode><ofd:TextCode X='7' Y='9'></ofd:TextCode><ofd:TextCode Y='11'>B</ofd:TextCode><ofd:TextCode X='13'>C</ofd:TextCode><ofd:TextCode>D</ofd:TextCode></ofd:TextObject></ofd:Layer>").getRootElement());
  rec.beginPage(1000,1000);m.writePageBlock(rec,layer,(org.ofdrw.converter.style.StyleResolver)f.get(m));rec.endPage();positions.clear();
  for(DrawCommand cmd:rec.getDisplayList().getCommands()){if(cmd instanceof SetTransformCommand)tx=((SetTransformCommand)cmd).getTransform();if(cmd instanceof FillShapeCommand)positions.add(new AffineTransform(tx));}
  double[][] isolated={{0,0},{2,0},{7,11},{13,11},{13,11}};if(positions.size()!=isolated.length)throw new AssertionError("isolated count");
  for(int k=0;k<isolated.length;k++){AffineTransform t=positions.get(k);if(t.getTranslateX()!=isolated[k][0]||t.getTranslateY()!=isolated[k][1])throw new AssertionError("isolated-position"+k+":"+t);System.out.println("PASS\tzero-origin-empty-code-axis-control-"+k+"\t"+t.getTranslateX()+","+t.getTranslateY());}
 }
 }
}
