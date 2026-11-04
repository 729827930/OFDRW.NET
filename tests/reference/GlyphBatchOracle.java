import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.Arrays;
import org.ofdrw.core.text.CT_CGTransform;
import org.ofdrw.core.basicType.ST_Array;
import org.ofdrw.core.basicStructure.pageObj.layer.block.TextObject;
import org.ofdrw.converter.CGTransformMap;

/** Pinned original wire/global-offset lookup; not general glyph positioning parity. */
public final class GlyphBatchOracle {
 public static void main(String[] args) {
  CT_CGTransform batch=new CT_CGTransform().setCodePosition(2).setCodeCount(3).setGlyphCount(3).setGlyphs(new ST_Array(3,4,1));
  System.out.println(Base64.getEncoder().encodeToString(batch.asXML().getBytes(StandardCharsets.UTF_8)));
  TextObject owner=new TextObject(1);owner.addCGTransform(batch);CGTransformMap map=new CGTransformMap(owner);
  System.out.println(map.get(2).getCodeCount()+"|"+map.get(2).getGlyphCount()+"|"+Arrays.toString(map.get(2).getGlyphs().expectIntArr(3)));
  System.out.println(map.get(3)==null?"RAW_LOOKUP_ONLY_AT_DECLARATION_START":"UNEXPECTED_LOOKUP");
  owner.addCGTransform(new CT_CGTransform().setCodePosition(2).setGlyphs(new ST_Array(2)));
  System.out.println("DUPLICATE_LAST_WINS:"+new CGTransformMap(owner).get(2).getGlyphs());
  TextObject missing=new TextObject(2);missing.addCGTransform(new CT_CGTransform().setGlyphs(new ST_Array(1)));
  try {new CGTransformMap(missing);System.out.println("MISSING_POSITION_UNEXPECTEDLY_ACCEPTED");}
  catch(IllegalArgumentException e){System.out.println("MISSING_POSITION_GETTER_THROWS:"+e.getClass().getSimpleName());}
 }
}
