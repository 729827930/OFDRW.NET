"""Independent declarative matching oracle, using Python string operations and UTF16 mapping.
No project reader or matching implementation is imported. Source order only, not visible ink.
"""
def u16(text):return len(text.encode('utf-16-le'))//2

def source_spans(codes,keyword,pages=None):
    assert keyword and u16(keyword)<=256
    pages=pages or[1]*len(codes);result=[]
    for i,text in enumerate(codes):
        if not text or all(ord(c)<=32 for c in text):continue
        start=text.find(keyword)
        if start>=0:
            while start>=0:
                result.append([[i,u16(text[:start]),u16(keyword)]])
                start=text.find(keyword,start+len(keyword))
            continue
        if keyword.startswith(text):start=0
        else:
            raw=text.encode('utf-16-le');first=keyword.encode('utf-16-le')[:2]
            units=[raw[n:n+2]for n in range(0,len(raw),2)]
            unit=next((n for n in range(len(units)-1,-1,-1)if units[n]==first),-1)
            if unit<0:continue
            start=len(raw[:2*unit].decode('utf-16-le'))
            if not keyword.startswith(text[start:]):continue
        parts=[[i,u16(text[:start]),u16(text[start:])]];combined=text[start:]
        for j in range(i+1,len(codes)):
            tail=codes[j]
            if not tail or all(ord(c)<=32 for c in tail):continue
            if pages[j]!=pages[i]:break
            after=combined+tail
            if after.startswith(keyword):
                parts.append([j,0,u16(keyword[len(combined):])]);result.append(parts);break
            if keyword.startswith(after):parts.append([j,0,u16(tail)]);combined=after
            else:break
    return result

def cases():
    rows=[('中文测试',['xx中','文','测试Z']),('AB',['ABABXAB','AB']),('BAB',['AB','ABAB']),('ABC',['AXAB','C']),('AB',['AXYZ','B']),('AB',['A','X','B']),('AB',['A',' \t\r\n','','B']),('AB',['A','\u00a0','B']),('A\u00a0B',['A','\u00a0','B']),('𠀀中𠀀',['x𠀀','中𠀀']),('AA',['AAA','A']),('ABC',['ABABC','ABC']),('ABAB',['xAB','ABAB']),('aba',['AB','aba']),('a a',['a',' ','a']),('中文',['中','文']),('中文',['中文中文','中文']),('𠀀A𠀁B',['x𠀀A𠀁','B']),('𠀀A𠀁B',['𠀀A𠀁','B'])]
    # Exhaustive small source/keyword language with deterministic enumeration. Keep selected
    # rows bounded for actual CLI files; independent API consumer can cover the full language.
    import itertools
    alphabet=['A','B','AB','BA','AA','X','',' ','\u00a0']
    for i,codes in enumerate(itertools.product(alphabet,repeat=3)):
        if i%17==0:rows.append((['AB','ABA','AAB','BA'][i%4],list(codes)))
    return[dict(keyword=k,codes=c,expected=source_spans(c,k))for k,c in rows]
