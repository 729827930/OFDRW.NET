import java.nio.charset.StandardCharsets;
import java.time.LocalDateTime;
import java.util.Base64;
import org.ofdrw.core.integrity.OFDEntries;
import org.ofdrw.core.integrity.FileList;
import org.ofdrw.core.basicType.ST_Loc;

/** Original declaration writer/getters only; never loads a signature or a private key. */
public final class EntryManifestOracle {
 public static void main(String[] args) {
  FileList files=new FileList().addFile("1","/OFD.xml").addFile("2","Data/中文.txt");
  OFDEntries entries=new OFDEntries().setID("manifest155").setCreatorName("中文 Producer").setVersion("1.0")
   .setCreationDate(LocalDateTime.of(2026,11,4,12,34,56)).setSignedValueLoc(new ST_Loc("/signedvalue.dat")).setFileList(files);
  System.out.println(Base64.getEncoder().encodeToString(entries.asXML().getBytes(StandardCharsets.UTF_8)));
  System.out.println(entries.getSignedValueLoc()+"|"+entries.getFileList().getFiles().size()+"|"+entries.attributeValue("CreationDate"));
  try {entries.getCreationDate();System.out.println("DATE_GETTER_ACCEPTED");}
  catch(java.time.format.DateTimeParseException e){System.out.println("DATE_GETTER_FAILED:"+e.getClass().getSimpleName());}
 }
}
