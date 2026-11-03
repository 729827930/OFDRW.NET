import java.nio.file.*;
import java.util.*;
import java.util.zip.*;
import org.dom4j.*;
import org.dom4j.io.SAXReader;
import org.ofdrw.core.OFDElement;
import org.ofdrw.core.basicStructure.pageObj.layer.PageBlockType;
import org.ofdrw.core.basicStructure.pageObj.layer.block.CT_PageBlock;
import org.ofdrw.core.compositeObj.CT_VectorG;

/** Execute pinned typed vector/content traversal, not a renderer or AWT oracle. */
public final class CanvasReuseOracle {
    static void leaves(CT_PageBlock block,List<String> names) {
        for(PageBlockType child:block.getPageBlocks()) {
            if(child instanceof CT_PageBlock)leaves((CT_PageBlock)child,names);
            else names.add(((OFDElement)child).getName());
        }
    }
    static void visit(Element e) {
        if(e.getName().equals("CompositeGraphicUnit")) {
            CT_VectorG vector=new CT_VectorG(e);List<String> names=new ArrayList<>();
            leaves(vector.getContent(),names);
            System.out.println(vector.getID()+"|"+vector.getWidth()+"|"+vector.getHeight()+"|"+String.join(",",names));
        }
        for(Element child:e.elements())visit(child);
    }
    public static void main(String[]args)throws Exception {
        SAXReader reader=new SAXReader();reader.setFeature("http://apache.org/xml/features/disallow-doctype-decl",true);
        reader.setFeature("http://xml.org/sax/features/external-general-entities",false);
        reader.setFeature("http://xml.org/sax/features/external-parameter-entities",false);
        try(ZipFile zip=new ZipFile(args[0])) {
            try(var input=zip.getInputStream(zip.getEntry("Doc_0/PublicRes.xml"))) {visit(reader.read(input).getRootElement());}
        }
    }
}
