import java.awt.*;
import java.awt.geom.*;
import java.nio.file.*;
import org.ofdrw.converter.renderer.DrawStyle;

/** Direct pinned DrawStyle -> public JDK stroke geometry. Queries exclude AA edges. */
public final class RoundDotOracle {
 public static void main(String[]args)throws Exception{
  float y=Float.parseFloat(args[0]),width=Float.parseFloat(args[1]),gap=Float.parseFloat(args[2]),phase=Float.parseFloat(args[3]);
  Shape shape=new DrawStyle(width,new float[]{0,gap},phase,BasicStroke.CAP_ROUND,BasicStroke.JOIN_MITER,10).toStroke().createStrokedShape(new Line2D.Double(10,y,90,y));
  var result=new StringBuilder();for(String row:Files.readAllLines(Path.of(args[4]))){var fields=row.split("\\t");result.append(shape.contains(Double.parseDouble(fields[0]),Double.parseDouble(fields[1]))?'1':'0');}System.out.println(result);
 }
}
