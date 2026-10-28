// SPDX-License-Identifier: MIT
// Owned harness; calls the pinned unmodified Java reader. No extraction path is supplied by metadata.
import org.ofdrw.reader.OFDReader;
import org.ofdrw.core.attachment.CT_Attachment;
import java.nio.file.*;import java.security.*;import java.util.*;import java.nio.charset.StandardCharsets;
public class AttachmentReference{
 static String b64(String s){return s==null?"-":Base64.getEncoder().encodeToString(s.getBytes(StandardCharsets.UTF_8));}
 public static void main(String[] args)throws Exception{
  try(OFDReader r=new OFDReader(Paths.get(args[0]))){
   for(CT_Attachment a:r.getAttachmentList()){
    byte[] bytes=a.getFileLoc()==null?null:Files.readAllBytes(r.getAttachmentFile(a));
    System.out.println("ATT\t"+b64(a.getID())+"\t"+b64(a.getAttachmentName())+"\t"+a.getVisible()+"\t"+b64(a.getUsage())+"\t"+(bytes==null?"-":bytes.length)+"\t"+(bytes==null?"-":HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(bytes))));
   }
  }
 }
}
