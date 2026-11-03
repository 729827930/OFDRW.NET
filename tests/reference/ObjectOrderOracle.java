import java.nio.file.Paths;
import java.util.ArrayList;
import java.util.List;
import org.ofdrw.reader.OFDReader;
import org.ofdrw.core.OFDElement;
import org.ofdrw.core.basicStructure.pageObj.layer.CT_Layer;
import org.ofdrw.core.basicStructure.pageObj.layer.PageBlockType;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;

/** Test-only original Java model traversal; never part of the .NET runtime. */
public final class ObjectOrderOracle {
    private static void walk(CT_PageBlock parent) {
        List<PageBlockType> children = parent.getPageBlocks();
        List<String> ids = new ArrayList<>();
        for (PageBlockType value : children) ids.add(((OFDElement)value).attributeValue("ID"));
        System.out.println(parent.getName()+":"+parent.attributeValue("ID")+":"+String.join(",",ids));
        for (PageBlockType value : children) {
            OFDElement element = (OFDElement)value;
            if (element.getName().equals("PageBlock")) walk((CT_PageBlock)value);
        }
    }
    public static void main(String[] args) throws Exception {
        if (args.length != 1) throw new IllegalArgumentException("one OFD input required");
        try (OFDReader reader = new OFDReader(Paths.get(args[0]))) {
            System.out.println("pages="+reader.getNumberOfPages());
            for (CT_Layer layer : reader.getPage(1).getContent().getLayers()) walk(layer);
        }
    }
}
