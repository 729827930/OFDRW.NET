import java.nio.file.Paths;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.core.basicStructure.ofd.docInfo.CT_DocInfo;

/** Original pinned Java typed metadata getters, isolated test reference only. */
public final class DocumentInfoOracle {
    private static String encode(String value) { return value==null?"-":Base64.getEncoder().encodeToString(value.getBytes(StandardCharsets.UTF_8)); }
    public static void main(String[] args) throws Exception {
        if(args.length!=1)throw new IllegalArgumentException("one OFD path");
        try(OFDReader reader=new OFDReader(Paths.get(args[0]))) {
            CT_DocInfo info=reader.getOFDDir().getOfd().getDocBody().getDocInfo();
            System.out.println(encode(info.getDocID())+"|"+encode(info.getTile())+"|"+encode(info.getAuthor())+"|"+encode(info.getSubject()));
        }
    }
}
