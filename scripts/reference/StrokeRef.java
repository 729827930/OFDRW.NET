// SPDX-License-Identifier: MIT
// Authored isolated JDK API reference; never part of the .NET product.
import java.awt.*;import java.awt.geom.*;import java.nio.file.*;import java.io.*;
class StrokeRef {
 static Path target;
 static void ppm(Shape shape,String name)throws Exception{
  int dim=600,s=8;byte[] rgb=new byte[dim*dim*3];for(int y=0;y<dim;y++)for(int x=0;x<dim;x++){int n=0;for(int v=0;v<s;v++)for(int u=0;u<s;u++)if(shape.contains((x+(u+.5)/s)/20.,(y+(v+.5)/s)/20.))n++;int[]color={137,152,177};for(int c=0;c<3;c++)rgb[(y*dim+x)*3+c]=(byte)((255*(64-n)+color[c]*n+32)/64);}try(var f=new FileOutputStream(target.resolve(name+".ppm").toFile())){f.write("P6\n600 600\n255\n".getBytes());f.write(rgb);}
 }
 public static void main(String[]args)throws Exception{
  if(args.length!=1)throw new IllegalArgumentException("Pass a fresh output directory");target=Files.createDirectory(Path.of(args[0]));
  var p=new Path2D.Double();p.moveTo(2,2);p.lineTo(11,2);p.lineTo(11,11);p.lineTo(2,11);p.closePath();
  var a=new BasicStroke(1.8f,BasicStroke.CAP_SQUARE,BasicStroke.JOIN_BEVEL,3.528f,new float[]{30,5},1).createStrokedShape(p);
  var q=new Path2D.Double();q.moveTo(2,4);q.lineTo(2,2);q.lineTo(11,2);q.lineTo(11,11);q.lineTo(2,11);q.lineTo(2,9);
  var b=new BasicStroke(1.8f,BasicStroke.CAP_SQUARE,BasicStroke.JOIN_BEVEL,3.528f).createStrokedShape(q);
  System.out.println("closed dash outercorner1.2,1.2="+a.contains(1.2,1.2)+"; explicit run="+b.contains(1.2,1.2));
  ppm(a,"closed-dash");ppm(b,"explicit-on-run");System.out.println(System.getProperty("java.version"));
 }
}
