// SPDX-License-Identifier: MIT. Owned harness using existing audited test-only PDFBox2.0.27.
import org.apache.pdfbox.pdmodel.PDDocument;import org.apache.pdfbox.pdmodel.common.filespecification.*;import java.nio.file.*;import java.security.*;import java.util.*;import java.nio.charset.StandardCharsets;
public class PdfAttachmentReference{
 static String b64(String s){return Base64.getEncoder().encodeToString(s.getBytes(StandardCharsets.UTF_8));}
 public static void main(String[] a)throws Exception{int errors=0;try(PDDocument pdf=PDDocument.load(Paths.get(a[0]).toFile())){var files=pdf.getDocumentCatalog().getNames().getEmbeddedFiles().getNames();for(var item:files.entrySet()){PDComplexFileSpecification fs=item.getValue();PDEmbeddedFile ef=fs.getEmbeddedFileUnicode();if(ef==null)ef=fs.getEmbeddedFile();try{byte[] data=ef.toByteArray();System.out.println("OK\t"+b64(item.getKey())+"\t"+b64(fs.getFileUnicode())+"\t"+data.length+"\t"+HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(data)));}catch(Exception e){errors++;System.out.println("ERR\t"+b64(item.getKey())+"\t"+b64(e.toString()));}}}if(errors>0)System.exit(1);}
}
