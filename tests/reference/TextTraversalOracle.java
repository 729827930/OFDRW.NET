import java.nio.file.Paths;
import java.nio.charset.StandardCharsets;
import java.util.*;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.reader.ContentExtractor;
import org.ofdrw.core.basicStructure.pageObj.layer.PageBlockType;
import org.dom4j.Element;
/** Actual pinned default/filter/empty-list traversal; page payloads are base64 UTF8. */
public final class TextTraversalOracle {
 static void row(String label,int page,List<String> items) {
  List<String> values=new ArrayList<>();for(String value:items)values.add(value==null?"NULL":Base64.getEncoder().encodeToString(value.getBytes(StandardCharsets.UTF_8)));
  System.out.println(label+" "+page+" "+items.size()+" "+String.join(",",values));
 }
 public static void main(String[] args)throws Exception {
  try(OFDReader r=new OFDReader(Paths.get(args[0]))) {
   new ContentExtractor(r).traverse((n,items)->row("normal",n,items));
   new ContentExtractor(r,(t,c)->c.getContent().contains("测试")?null:c.getContent()).traverse((n,items)->row("filtered",n,items));
  }
  try(OFDReader r=new OFDReader(Paths.get(args[1]))) {new ContentExtractor(r).traverse((n,items)->row("emptyPage",n,items));}
  try(OFDReader r=new OFDReader(Paths.get(args[2]))) {new ContentExtractor(r).traverse((n,items)->row("emptyCode",n,items));}
  try(OFDReader r=new OFDReader(Paths.get(args[3]))) {
   Element child=(Element)r.getPage(2).getContent().getLayers().get(0).elements().get(0);
   System.err.println("prefix="+child.getQualifiedName()+" supported="+(PageBlockType.getInstance(child)!=null));
   new ContentExtractor(r).traverse((n,items)->row("alternatePrefix",n,items));
  }
 }
}
