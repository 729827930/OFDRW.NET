import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import java.time.LocalDateTime;
import java.util.Base64;
import org.ofdrw.layout.OFDDoc;
import org.ofdrw.layout.VirtualPage;
import org.ofdrw.layout.edit.Attachment;

/** Original pinned first-name replacement/defaults. All files are owned tiny test data. */
public final class WriterAttachmentOracle {
 public static void main(String[] args)throws Exception {
  Path root=Paths.get(args[0]);Files.createDirectory(root);
  Path first=root.resolve("first.bin"),second=root.resolve("second.bin"),third=root.resolve("third.bin"),empty=root.resolve("empty.txt");
  Files.write(first,new byte[]{1});Files.write(second,new byte[]{2});Files.write(third,new byte[]{3});Files.write(empty,new byte[0]);
  Attachment raw=new Attachment("same",first).setCreationDate(LocalDateTime.of(2026,11,4,1,2,3)).setModDateTime(LocalDateTime.of(2026,11,3,4,5,6));
  System.out.println(Base64.getEncoder().encodeToString(raw.getAttachment().asXML().getBytes(StandardCharsets.UTF_8)));
  System.out.println(raw.getModDateTime().equals(raw.getCreationDateTime())?"MOD_GETTER_RETURNS_CREATION_DATE":"MOD_GETTER_DISTINCT");
  try(OFDDoc doc=new OFDDoc(root.resolve("original.ofd"))) {
   doc.addVPage(new VirtualPage(80d,100d));
   doc.addAttachment(new Attachment("same",first));
   doc.addAttachment(new Attachment("same",second,true));
   doc.addAttachment(new Attachment("same",third).setFormat("bin").setVisible(false).setUsage("invoice").setModDateTime(LocalDateTime.of(2026,11,3,4,5,6)));
   doc.addAttachment(new Attachment("空文件.txt",empty));
  }
  System.out.println("ORIGINAL_WRITER_COMPLETE");
 }
}
