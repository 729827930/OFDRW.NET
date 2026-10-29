import java.nio.file.*;
import org.ofdrw.converter.font.*;
public class CollectionOriginalReference {
 public static void main(String[] args)throws Exception {
 System.out.println("LOCATION\t"+TrueTypeCollection.class.getProtectionDomain().getCodeSource().getLocation());
 for(String arg:args){
 MemoryTTFDataStream stream=new MemoryTTFDataStream(Files.readAllBytes(Path.of(arg)));
 TrueTypeCollection c=new TrueTypeCollection().parse(stream);
 System.out.println("COLLECTION\t"+Path.of(arg).getFileName()+"\t"+c.getNumFonts()+"\t"+stream.getCurrentPosition());
 for(int i=0;i<c.getNumFonts();i++){TrueTypeFont f=c.getFontAtIndex(i);int gid=f.getUnicodeCmapLookup().getGlyphId(0x4e2d);System.out.println("FACE\t"+i+"\t"+f.psName+"\t"+gid+"\t"+f.getAdvanceWidth(gid)+"\t"+f.getPath(gid).getBounds2D());}
 for(int i:new int[]{-1,c.getNumFonts()}){try{c.getFontAtIndex(i);throw new Exception("Invalid index accepted");}catch(IllegalArgumentException e){System.out.println("REJECT\t"+i);}}
 }
 }
}
