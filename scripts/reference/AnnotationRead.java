import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.reader.model.AnnotionEntity;
import org.ofdrw.core.annotation.pageannot.Annot;
// Test-only adapter. All annotation resolution/model parsing belongs to pinned original OFDRW.
public class AnnotationRead {
 public static void main(String[] args) throws Exception {
  try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
   int pages=0,count=0;
   java.util.List<AnnotionEntity> entities=reader.getAnnotationEntities();
   if(entities!=null)for(AnnotionEntity page:entities) {
    pages++;
    for(Annot a:page.getAnnots()) {
     count++;
     System.out.println("ANNOT\t"+page.getPageId()+"\t"+a.getID()+"\t"+a.getType()+"\t"+a.getVisible()+"\t"+a.getReadOnly()+"\t"+a.getLastModDate()+"\t"+Base64.getEncoder().encodeToString(a.getCreator().getBytes(StandardCharsets.UTF_8))+"\t"+Base64.getEncoder().encodeToString((a.getRemark()==null?"":a.getRemark()).getBytes(StandardCharsets.UTF_8))+"\t"+Base64.getEncoder().encodeToString(a.getAppearance().asXML().getBytes(StandardCharsets.UTF_8)));
    }
   }
   System.out.println("OK\t"+reader.getNumberOfPages()+"\t"+pages+"\t"+count);
  }
 }
}
