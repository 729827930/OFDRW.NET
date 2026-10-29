import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.core.basicStructure.pageObj.layer.block.*;
public class CurrentFormRead {
 static String b64(String s){return Base64.getEncoder().encodeToString(s.getBytes(StandardCharsets.UTF_8));}
 static int objects; static OFDReader activeReader;
 static void walk(CT_PageBlock block,int page){for(Object b:block.getPageBlocks()){if(b instanceof TextObject){TextObject t=(TextObject)b;StringBuilder text=new StringBuilder();for(org.ofdrw.core.text.TextCode c:t.getTextCodes())text.append(c.getContent());if(t.getBoundary()==null||t.getFont()==null||t.getSize()<=0)throw new AssertionError("missing geometry/font");if(activeReader.getResMgt().getFont(t.getFont().toString())==null)throw new AssertionError("unresolved Font");objects++;System.out.println("TEXT\t"+page+"\t"+t.getID()+"\t"+b64(text.toString())+"\t"+b64(t.asXML()));}else if(b instanceof CT_PageBlock)walk((CT_PageBlock)b,page);}}
 public static void main(String[]args)throws Exception{System.out.println("READER_LOCATION\t"+OFDReader.class.getProtectionDomain().getCodeSource().getLocation());for(String a:args){objects=0;try(OFDReader r=new OFDReader(Paths.get(a))){activeReader=r;System.out.println("FILE\t"+Paths.get(a).getFileName()+"\t"+r.getNumberOfPages()+"\t"+r.getResMgt().getFonts().size());for(int p=1;p<=r.getNumberOfPages();p++)for(org.ofdrw.core.basicStructure.pageObj.layer.CT_Layer layer:r.getPageInfo(p).getAllLayer())walk(layer,p);System.out.println("DONE\t"+objects);}}}
}
