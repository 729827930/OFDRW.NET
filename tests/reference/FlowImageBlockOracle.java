import java.nio.file.Paths;
import java.util.*;
import org.ofdrw.layout.PageLayout;
import org.ofdrw.layout.VirtualPage;
import org.ofdrw.layout.element.*;
import org.ofdrw.layout.engine.*;
/** Actual pinned Img/Segment/StreamingLayoutAnalyzer; no managed trace as input. */
public final class FlowImageBlockOracle {
 public static void main(String[] args)throws Exception {
  PageLayout page=new PageLayout(120d,90d).setMargin(10d);
  List<Segment> rows=new ArrayList<>();
  double[][] dims={{20,10,2},{40,15,2},{30,30,2},{60,30,0}};
  AFloat[] align={AFloat.left,AFloat.center,AFloat.right,AFloat.center};
  for(int i=0;i<dims.length;i++) {
   Img im=new Img(dims[i][0],dims[i][1],Paths.get(args[0]));
   im.setFloat(align[i]).setClear(Clear.both).setMarginBottom(dims[i][2]);
   Segment row=new Segment(100d);if(!row.tryAdd(im))throw new AssertionError("Original segment refused");rows.add(row);
  }
  int n=0;for(VirtualPage p:new StreamingLayoutAnalyzer(page).analyze(rows)) {
   n++;for(Div im:p.getContent())System.out.println(n+" "+im.getX()+" "+im.getY()+" "+im.getWidth()+" "+im.getHeight());
  }
 }
}
