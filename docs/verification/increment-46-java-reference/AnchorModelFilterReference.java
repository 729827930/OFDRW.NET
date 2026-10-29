import java.awt.Rectangle;
import java.nio.file.*;
import java.util.*;
import java.util.zip.*;
import org.dom4j.*;
import org.ofdrw.core.basicStructure.pageObj.layer.block.TextObject;
import org.ofdrw.core.text.TextCode;
import org.ofdrw.reader.extractor.RegionTextExtractorFilter;
public class AnchorModelFilterReference {
 static void eq(String n,Object got,Object want){if(!Objects.equals(got,want))throw new AssertionError(n+": "+got+" != "+want);System.out.println("PASS\t"+n+"\t"+got);}
 public static void main(String[]a)throws Exception {
  System.out.println("MODEL_LOCATION\t"+TextCode.class.getProtectionDomain().getCodeSource().getLocation());
  System.out.println("FILTER_LOCATION\t"+RegionTextExtractorFilter.class.getProtectionDomain().getCodeSource().getLocation());
  TextCode missing=new TextCode();eq("omitted-X-getter-null",missing.getX(),null);eq("omitted-Y-getter-null",missing.getY(),null);
  TextCode one=new TextCode().setX(36d);eq("declared-X-getter",one.getX(),36d);eq("independent-omitted-Y-null",one.getY(),null);
  try(ZipFile z=new ZipFile(a[0])) {
   String xml=new String(z.getInputStream(z.getEntry("Doc_0/Pages/Page_0/Content.xml")).readAllBytes(),java.nio.charset.StandardCharsets.UTF_8);
   Element e=(Element)DocumentHelper.parseText(xml).getRootElement().selectSingleNode("//*[local-name()='TextObject']");
   TextObject t=new TextObject(e);List<TextCode> codes=t.getTextCodes();eq("real-CJK-code-count",codes.size(),4);
   eq("real-second-X-null",codes.get(1).getX(),null);eq("real-second-Y",codes.get(1).getY(),21d);
   eq("real-third-X",codes.get(2).getX(),36d);eq("real-third-Y-null",codes.get(2).getY(),null);
   eq("legacy-filter-CJK-zero-X-contrast",new RegionTextExtractorFilter(new Rectangle(12,31,8,1)).getAllowText(t,codes.get(1)),"试");
   eq("legacy-filter-Latin-zero-Y-contrast",new RegionTextExtractorFilter(new Rectangle(46,31,50,1)).getAllowText(t,codes.get(2)),null);
   eq("legacy-filter-last-zero-X-contrast",new RegionTextExtractorFilter(new Rectangle(46,43,10,1)).getAllowText(t,codes.get(3)),null);
  }
 }
}
