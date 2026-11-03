import java.nio.file.Paths;
import java.util.List;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.reader.keyword.KeywordExtractor;
import org.ofdrw.reader.keyword.KeywordPosition;
/** Only original page membership/count/order is compared; AWT rectangles are not a baseline oracle. */
public final class SourcePageSearchOracle {
 public static void main(String[] args)throws Exception {
  try(OFDReader r=new OFDReader(Paths.get(args[0]))) {
   int[][] selections={null,new int[0],new int[]{3,1,3}};String[] names={"all","empty","set"};
   for(int i=0;i<selections.length;i++)for(KeywordPosition p:KeywordExtractor.getKeyWordPositionList(r,"测试",selections[i]))System.out.println(names[i]+" "+p.getPage()+" "+p.getKeyword());
  }
 }
}
