// Test-only MIT source-extracted matching reference, pinned OFDRW cfff87a210109080fbdf2bdf4025da5c3a70d3a3.
// Original KeywordExtractor author minghu-zhang; upstream copyright/permission in root LICENSE.
// Four methods below are exact source. Adapter/collector do not execute or validate AWT boxes.
import java.util.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
public class SourceSpanOracle {
 static class TextCode { final String text; final int index; TextCode(String t,int i){text=t;index=i;} String getContent(){return text;} }
 static class KeywordResource { final int page; KeywordResource(int p){page=p;} int getPage(){return page;} }
 static class KeywordPosition { final List<int[]> fragments=new ArrayList<>(); }
 static void addNormalKeyword(String keyword,Map<TextCode,KeywordResource> map,List<KeywordPosition> out,TextCode code,int start){while(start!=-1){KeywordPosition p=new KeywordPosition();p.fragments.add(new int[]{code.index,start,keyword.length()});out.add(p);start=code.text.indexOf(keyword,start+keyword.length());}}
 static void mergeKeywordPosition(String keyword,int start,List<KeywordPosition> out,List<TextCode> codes,Map<TextCode,KeywordResource> map){KeywordPosition p=new KeywordPosition();int remain=keyword.length();for(TextCode c:codes){int take=Math.min(c.text.length()-start,remain);p.fragments.add(new int[]{c.index,start,take});remain-=take;start=0;if(remain==0)break;}if(remain!=0)throw new AssertionError("Incomplete adapter span");out.add(p);}
 static List<KeywordPosition> matches(List<TextCode> textCodeList,Map<TextCode,KeywordResource> boundaryMapping,String[] keywords){List<KeywordPosition> positionList=new ArrayList<>();
        //处理文字定位
        for (int i = 0; i < textCodeList.size(); i++) {
            TextCode textCode = textCodeList.get(i);
            if (textCode != null) {
                String content = textCode.getContent();
                if (content != null && !"".equals(content.trim())) {
                    for (String keyword : keywords) {
                        int textIndex = content.indexOf(keyword);
                        if (textIndex != -1) {
                            //完整包含关键字
                            addNormalKeyword(keyword, boundaryMapping, positionList, textCode, textIndex);
                        } else if (keyword.indexOf(content) == 0 && i != textCodeList.size() - 1) {
                            //前缀匹配关键字
                            addPrefixBreakTextCodeList(keyword, boundaryMapping, textCodeList, positionList, i, textCode);
                        } else {
                            int startIndex = checkPostfixMatch(content, keyword);
                            //后缀匹配关键字
                            if (startIndex != -1) {
                                addPostfixBreakTextCodeList(keyword, boundaryMapping, textCodeList, positionList, i, startIndex, textCode);
                            }
                        }
                    }
                }
            }
        }

 return positionList; }
    private static int checkPostfixMatch(String content, String keyword) {
        int startIndex;
        boolean match = true;
        if ((startIndex = content.lastIndexOf(keyword.charAt(0))) != -1) {
            for (int j = startIndex, k = 0; j < content.length(); j++, k++) {
                if (content.charAt(j) != keyword.charAt(k)) {
                    match = false;
                    break;
                }
            }
        }
        return match ? startIndex : -1;
    }

    private static void searchNextText(String keyword, List<TextCode> textCodeList, List<TextCode> mergeTextCodeList,
                                       Map<TextCode, KeywordResource> boundaryMapping, int textCodeIndex, String firstMatchString,
                                       TextCode textCode) {
        StringBuilder mergeText = new StringBuilder(firstMatchString);
        KeywordResource kr = boundaryMapping.get(textCode);
        if (kr != null) {
            int currentPage = kr.getPage();
            for (int j = textCodeIndex + 1; j < textCodeList.size(); j++) {
                TextCode next = textCodeList.get(j);
                if ("".equals(next.getContent().trim())) {
                    continue;
                }
                KeywordResource nextKr = boundaryMapping.get(next);
                if (nextKr != null) {
                    //不是同一页则不定位
                    if (currentPage != nextKr.getPage()) {
                        break;
                    }
                    //自然顺序检索
                    mergeText.append(next.getContent());
                    String mergeTextString = mergeText.toString();
                    if (mergeTextString.equals(keyword) || mergeTextString.startsWith(keyword)) {
                        mergeTextCodeList.add(next);
                        break;
                    }
                    if (keyword.startsWith(mergeTextString)) {
                        mergeTextCodeList.add(next);
                    } else {
                        break;
                    }
                }
            }
        }
    }

    private static void addPrefixBreakTextCodeList(String keyword, Map<TextCode, KeywordResource> boundaryMapping, List<TextCode> textCodeList,
                                                   List<KeywordPosition> positionList, int textCodeIndex, TextCode textCode) {
        //文字定位合并列表
        List<TextCode> mergeTextCodeList = new ArrayList<>();
        //加入合并列表
        mergeTextCodeList.add(textCode);
        //匹配下一个字
        searchNextText(keyword, textCodeList, mergeTextCodeList, boundaryMapping, textCodeIndex, textCode.getContent(), textCode);
        //判断是否包含
        StringBuilder builder = new StringBuilder();
        for (TextCode code : mergeTextCodeList) {
            builder.append(code.getContent());
        }
        if (builder.indexOf(keyword) != -1) {
            mergeKeywordPosition(keyword, 0, positionList, mergeTextCodeList, boundaryMapping);
        }
    }

    private static void addPostfixBreakTextCodeList(String keyword, Map<TextCode, KeywordResource> boundaryMapping, List<TextCode> textCodeList,
                                                    List<KeywordPosition> positionList, int textCodeIndex, int startIndex, TextCode textCode) {
        //文字定位合并列表
        List<TextCode> mergeTextCodeList = new ArrayList<>();
        //加入合并列表
        mergeTextCodeList.add(textCode);
        //匹配下一个字
        searchNextText(keyword, textCodeList, mergeTextCodeList, boundaryMapping, textCodeIndex, textCode.getContent().substring(startIndex), textCode);
        //判断是否包含
        StringBuilder builder = new StringBuilder();
        for (TextCode code : mergeTextCodeList) {
            builder.append(code.getContent());
        }
        if (builder.indexOf(keyword) != -1) {
            mergeKeywordPosition(keyword, startIndex, positionList, mergeTextCodeList, boundaryMapping);
        }

    }
 public static void main(String[]args)throws Exception{try(BufferedReader reader=new BufferedReader(new InputStreamReader(System.in,StandardCharsets.UTF_8))){String line;while((line=reader.readLine())!=null){String[]parts=line.split("\\t",-1);String keyword=new String(Base64.getDecoder().decode(parts[0]),StandardCharsets.UTF_8);List<TextCode>codes=new ArrayList<>();Map<TextCode,KeywordResource>map=new HashMap<>();for(int i=1;i<parts.length;i++){int colon=parts[i].indexOf(':');TextCode c=new TextCode(new String(Base64.getDecoder().decode(parts[i].substring(colon+1)),StandardCharsets.UTF_8),i-1);codes.add(c);map.put(c,new KeywordResource(Integer.parseInt(parts[i].substring(0,colon))));}try{List<KeywordPosition> result=matches(codes,map,new String[]{keyword});StringJoiner all=new StringJoiner(",","[","]");for(KeywordPosition m:result){StringJoiner f=new StringJoiner(",","[","]");for(int[]v:m.fragments)f.add(Arrays.toString(v));all.add(f.toString());}System.out.println(all);}catch(RuntimeException e){System.out.println("{\"originalJavaError\":\""+e.getClass().getSimpleName()+"\"}");}}}}
}
