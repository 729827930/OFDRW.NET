import java.util.*;
import java.util.zip.ZipFile;
import org.dom4j.Element;
import org.dom4j.io.SAXReader;
import org.ofdrw.core.basicStructure.pageObj.layer.block.TextObject;
import org.ofdrw.core.text.CT_CGTransform;
import org.ofdrw.converter.CGTransformMap;

/** Original pinned declaration lookup plus independently expressed AWT output-ordinal
 * arithmetic. This is not a full AWT pixel-rendering or general shaping oracle. */
public final class GlyphClusterPositionOracle {
 static List<Double> deltas(String raw){
  var values=new ArrayList<Double>();if(raw==null||raw.isBlank())return values;
  var tokens=raw.trim().split("\\s+");
  for(int i=0;i<tokens.length;i++){int count=1;if(tokens[i].equals("g")){count=Integer.parseInt(tokens[++i]);i++;}for(int n=0;n<count;n++)values.add(Double.parseDouble(tokens[i]));}return values;
 }
 static double delta(List<Double> values,int i){return values.isEmpty()?0:values.get(Math.min(i,values.size()-1));}
 public static void main(String[]args)throws Exception{
  var reader=new SAXReader();reader.setFeature("http://apache.org/xml/features/disallow-doctype-decl",true);reader.setFeature("http://xml.org/sax/features/external-general-entities",false);reader.setFeature("http://xml.org/sax/features/external-parameter-entities",false);
  try(var zip=new ZipFile(args[0]);var input=zip.getInputStream(zip.getEntry("Doc_0/Pages/Page_0/Content.xml"))){
   Element owner=reader.read(input).getRootElement().element("Content").element("Layer").element("TextObject");var map=new CGTransformMap(new TextObject(owner));
   int global=0,codeIndex=0;double originX=0,originY=0;var rows=new ArrayList<String>();
   for(Element code:owner.elements("TextCode")){
    if(code.attributeValue("X")!=null)originX=Double.parseDouble(code.attributeValue("X"));if(code.attributeValue("Y")!=null)originY=Double.parseDouble(code.attributeValue("Y"));
    String text=code.getText();var sequence=new ArrayList<int[]>();
    for(int offset=0;offset<text.length();){CT_CGTransform cg=map.get(global);int count=cg==null?1:cg.getCodeCount();if(offset+count>text.length())throw new IllegalArgumentException("cross-code");if(cg!=null&&cg.getGlyphCount()!=1)throw new IllegalArgumentException("single-output oracle");int gid=cg==null?-1:cg.getGlyphs().expectIntArr(1)[0];sequence.add(new int[]{global,count,gid});offset+=count;global+=count;}
    var dx=deltas(code.attributeValue("DeltaX"));var dy=deltas(code.attributeValue("DeltaY"));double x=originX,y=originY;
    for(int i=0;i<sequence.size();i++){if(i>0){x+=delta(dx,i-1);y+=delta(dy,i-1);}var s=sequence.get(i);rows.add("["+codeIndex+","+s[0]+","+s[1]+","+s[2]+","+x+","+y+"]");}codeIndex++;
   }
   System.out.println("["+String.join(",",rows)+"]");
  }
 }
}
