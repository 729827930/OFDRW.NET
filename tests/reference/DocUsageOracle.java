// MIT test-only reference against the pinned upstream enum; not a product dependency.
import org.ofdrw.core.basicStructure.ofd.docInfo.DocUsage;
import java.util.*;
import java.nio.charset.StandardCharsets;

public final class DocUsageOracle {
    public static void main(String[] args) {
        if(args.length==1 && args[0].equals("folds")) {
            var letters=new TreeSet<Character>();
            for(var value:DocUsage.values()) for(char c:value.toString().toUpperCase(Locale.ROOT).toCharArray()) letters.add(c);
            System.out.print("{");boolean first=true;
            for(char target:letters) {
                if(!first)System.out.print(",");first=false;System.out.print("\""+target+"\":[");boolean one=true;
                for(int c=0;c<=65535;c++) if(String.valueOf((char)c).equalsIgnoreCase(String.valueOf(target))) {if(!one)System.out.print(",");one=false;System.out.print(c);}
                System.out.print("]");
            }
            System.out.println("}");return;
        }
        for(String arg:args) {
            String value=arg.equals("NULL")?null:new String(Base64.getDecoder().decode(arg),StandardCharsets.UTF_8);
            System.out.println(DocUsage.getInstance(value));
        }
    }
}
