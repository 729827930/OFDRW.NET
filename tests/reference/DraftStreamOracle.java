import java.io.*;
import java.nio.file.*;
import java.util.Base64;
import org.ofdrw.pkg.container.VirtualContainer;
/** Actual pinned addRaw/putFile. Files remain in this owned evidence directory. */
public final class DraftStreamOracle {
 static final class Chunks extends InputStream {
  final byte[] bytes;final int failAt;int at=0;boolean closed=false;
  Chunks(byte[] b,int fail){bytes=b;failAt=fail;}
  public int read()throws IOException {if(at>=failAt)throw new IOException("source interrupted");return at==bytes.length?-1:bytes[at++]&255;}
  public int read(byte[] b,int o,int n)throws IOException {if(at>=failAt)throw new IOException("source interrupted");if(at==bytes.length)return -1;int k=Math.min(n,Math.min(1,Math.min(bytes.length-at,failAt-at)));System.arraycopy(bytes,at,b,o,k);at+=k;return k;}
  public void close(){closed=true;}
 }
 static void row(String name,Path file,Chunks input)throws Exception {System.out.println(name+" "+Base64.getEncoder().encodeToString(Files.readAllBytes(file))+" "+input.closed+" "+input.at);}
 public static void main(String[] args)throws Exception {
  Path dir=Paths.get(args[0]);Files.createDirectory(dir);VirtualContainer box=new VirtualContainer(dir);
  Chunks normal=new Chunks(new byte[]{0,1,2,(byte)255,0,60,38},Integer.MAX_VALUE);box.addRaw("part.bin",normal);row("normal",dir.resolve("part.bin"),normal);
  Chunks empty=new Chunks(new byte[0],Integer.MAX_VALUE);box.addRaw("part.bin",empty);row("empty",dir.resolve("part.bin"),empty);
  Chunks other=new Chunks(new byte[]{9,8,7},Integer.MAX_VALUE);box.putFile("part.bin",other);row("putFile",dir.resolve("part.bin"),other);
  Chunks fail=new Chunks(new byte[]{1,2,3,4},2);try{box.addRaw("part.bin",fail);throw new AssertionError("Expected original I/O failure");}catch(IOException expected){}row("failedPrefix",dir.resolve("part.bin"),fail);
 }
}
