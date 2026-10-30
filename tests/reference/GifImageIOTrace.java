/* Copyright (c) OFDRW.NET contributors. SPDX-License-Identifier: MIT
 * Independent diagnostic using public javax.imageio APIs only.
 */
import java.awt.image.BufferedImage;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Iterator;
import java.util.List;
import javax.imageio.ImageIO;
import javax.imageio.ImageReader;
import javax.imageio.event.IIOReadUpdateListener;
import javax.imageio.event.IIOReadWarningListener;
import javax.imageio.stream.ImageInputStream;

public final class GifImageIOTrace {
    private static String classSHA256(Class<?> type) throws Exception {
        String resource="/"+type.getName().replace('.','/')+".class";
        try(var input=type.getResourceAsStream(resource)) {
            if(input==null)throw new IllegalStateException("Cannot fingerprint actual reader class");
            return java.util.HexFormat.of().formatHex(java.security.MessageDigest.getInstance("SHA-256").digest(input.readAllBytes()));
        }
    }
    private static String quote(String s) {
        StringBuilder b=new StringBuilder("\"");
        for(char c:s.toCharArray()) {
            if(c=='"'||c=='\\')b.append('\\').append(c);
            else if(c<32)b.append(String.format("\\u%04x",(int)c));
            else b.append(c);
        }
        return b.append('"').toString();
    }
    private static String row(BufferedImage image,int y) {
        if(y<0||y>=image.getHeight())return "null";
        StringBuilder b=new StringBuilder("[");
        for(int x=0;x<image.getWidth();x++) {
            if(x>0)b.append(',');b.append(image.getRaster().getSample(x,y,0));
        }
        return b.append(']').toString();
    }
    private static String rgba(BufferedImage image) {
        StringBuilder b=new StringBuilder();
        for(int y=0;y<image.getHeight();y++)for(int x=0;x<image.getWidth();x++) {
            int p=image.getRGB(x,y);
            b.append(String.format("%02x%02x%02x%02x",(p>>>16)&255,(p>>>8)&255,p&255,(p>>>24)&255));
        }
        return b.toString();
    }
    private static final class Trace implements IIOReadUpdateListener,IIOReadWarningListener {
        final List<String> events=new ArrayList<>();
        final List<String> warnings=new ArrayList<>();
        int activePass=-1;
        public void passStarted(ImageReader source,BufferedImage image,int pass,int minPass,int maxPass,
                                int minX,int minY,int periodX,int periodY,int[] bands) {
            activePass=pass;
            events.add("{\"type\":\"pass\",\"pass\":"+pass+",\"minPass\":"+minPass+
                ",\"maxPass\":"+maxPass+",\"minX\":"+minX+",\"y\":"+minY+
                ",\"periodX\":"+periodX+",\"periodY\":"+periodY+"}");
        }
        public void imageUpdate(ImageReader source,BufferedImage image,int minX,int minY,int width,int height,
                                int periodX,int periodY,int[] bands) {
            events.add("{\"type\":\"row\",\"pass\":"+activePass+",\"minX\":"+minX+
                ",\"y\":"+minY+",\"width\":"+width+",\"height\":"+height+
                ",\"periodX\":"+periodX+",\"periodY\":"+periodY+",\"rowIndices\":"+row(image,minY)+"}");
        }
        public void passComplete(ImageReader source,BufferedImage image) {
            // Completion is implicit in the next pass event or end of decoding.
        }
        public void warningOccurred(ImageReader source,String warning) {warnings.add(quote(warning));}
        public void thumbnailPassStarted(ImageReader s,BufferedImage i,int p,int min,int max,int x,int y,int px,int py,int[] b) {}
        public void thumbnailUpdate(ImageReader s,BufferedImage i,int x,int y,int w,int h,int px,int py,int[] b) {}
        public void thumbnailPassComplete(ImageReader s,BufferedImage i) {}
    }
    public static void main(String[] paths) throws Exception {
        for(String name:paths) {
            ImageReader reader=null;
            try(ImageInputStream input=ImageIO.createImageInputStream(Path.of(name).toFile())) {
                if(input==null)throw new IllegalArgumentException("No image input stream");
                Iterator<ImageReader> available=ImageIO.getImageReaders(input);
                if(!available.hasNext())throw new IllegalArgumentException("No ImageIO reader");
                reader=available.next();Trace trace=new Trace();
                reader.setInput(input,false,false);reader.addIIOReadUpdateListener(trace);reader.addIIOReadWarningListener(trace);
                BufferedImage image=reader.read(0);
                List<String> rows=new ArrayList<>(); List<String> indices=new ArrayList<>();
                for(int y=0;y<image.getHeight();y++){rows.add(row(image,y));for(int x=0;x<image.getWidth();x++)indices.add(Integer.toString(image.getRaster().getSample(x,y,0)));}
                System.out.println("{\"path\":"+quote(name)+",\"file\":"+quote(Path.of(name).getFileName().toString())+
                    ",\"readerClass\":"+quote(reader.getClass().getName())+",\"javaVersion\":"+quote(System.getProperty("java.version"))+
                    ",\"readerClassSHA256\":"+quote(classSHA256(reader.getClass()))+
                    ",\"javaVendor\":"+quote(System.getProperty("java.vendor"))+",\"width\":"+image.getWidth()+",\"height\":"+image.getHeight()+
                    ",\"rgbaHex\":"+quote(rgba(image))+",\"indices\":["+String.join(",",indices)+"],\"paletteIndexRows\":["+String.join(",",rows)+"],\"events\":["+
                    String.join(",",trace.events)+"],\"warnings\":["+String.join(",",trace.warnings)+"]}");
            } finally {if(reader!=null)reader.dispose();}
        }
    }
}
