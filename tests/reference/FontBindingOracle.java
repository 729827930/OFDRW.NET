import java.nio.file.*;
import java.security.MessageDigest;
import java.util.*;
import java.nio.charset.StandardCharsets;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.core.text.font.CT_Font;

/** Test-only original Java package/resource reader; no font discovery or rendering. */
public final class FontBindingOracle {
    private static String b64(String value) { return Base64.getEncoder().encodeToString(value.getBytes(StandardCharsets.UTF_8)); }
    public static void main(String[] args) throws Exception {
        if (args.length != 1) throw new IllegalArgumentException("one OFD path");
        try (OFDReader reader = new OFDReader(Paths.get(args[0]))) {
            System.out.println("pages="+reader.getNumberOfPages());
            List<CT_Font> fonts=reader.getResMgt().getFonts();
            fonts.sort(Comparator.comparingLong(f->Long.parseLong(f.getID().toString())));
            for (CT_Font font:fonts) {
                String location="-",hash="-";
                if (font.getFontFile()!=null) {
                    location=font.getFontFile().toString();
                    Path path=reader.getResourceLocator().getFile(font.getFontFile()).toAbsolutePath().normalize();
                    if (!path.startsWith(Paths.get(System.getProperty("java.io.tmpdir")).toAbsolutePath().normalize()))
                        throw new IllegalArgumentException("test font must remain inside owned extracted temp");
                    hash=HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(Files.readAllBytes(path)));
                }
                System.out.println(font.getID()+"|"+b64(font.getFontName())+"|"+b64(location)+"|"+hash);
            }
        }
    }
}
