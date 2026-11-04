import java.awt.*;
import java.awt.geom.*;
import java.nio.file.*;
import org.ofdrw.converter.renderer.DrawStyle;

/** Test-only pinned DrawStyle/JDK shape query, not product runtime code. */
public final class ZeroSegmentOracle {
 public static void main(String[] args) throws Exception {
  var p=new Path2D.Double();p.moveTo(10,10);p.lineTo(10,10);p.lineTo(10,10);
  if(args[0].equals("overlap")){p.moveTo(11,10);p.lineTo(11,10);}
  Shape shape=new DrawStyle(4,null,0,BasicStroke.CAP_ROUND,BasicStroke.JOIN_MITER,10).toStroke().createStrokedShape(p);
  if(args[0].equals("affine"))shape=new AffineTransform(2,.25,.5,1,0,0).createTransformedShape(shape);
  else if(!args[0].equals("plain")&&!args[0].equals("overlap"))throw new IllegalArgumentException("Unknown owned case");
  var result=new StringBuilder();
  for(var row:Files.readAllLines(Path.of(args[1]))){var f=row.split("\\t");result.append(shape.contains(Double.parseDouble(f[0]),Double.parseDouble(f[1]))?'1':'0');}
  System.out.println(result);
 }
}
