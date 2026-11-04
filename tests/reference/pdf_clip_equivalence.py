"""Independent Fraction proof of narrowly redundant rectangular PDF mask USE.
Never rewrite a PDF or alter a rendering oracle. Normalize only a proved token.
"""
import hashlib,re
from fractions import Fraction as F
from pypdf.generic import ContentStream,DecodedStreamObject,NumberObject
I=(F(1),F(0),F(0),F(1),F(0),F(0))
class Unproved(ValueError):pass
def number(v):
    # pypdf FloatObject.__str__ may round a noninteger to an integer.
    # Without original lexical tokens, conservatively refuse EVERY FloatObject.
    if type(v)not in(NumberObject,int):raise Unproved('Noninteger lexical evidence')
    x=F(int(v))
    if abs(x)>10**12:raise Unproved('Number bound')
    return x
def point(m,p):a,b,c,d,e,f=m;x,y=p;return(a*x+c*y+e,b*x+d*y+f)
def concat(m,n):
    a,b,c,d,e,f=m;u,v,w,x,y,z=n
    return(a*u+c*v,b*u+d*v,a*w+c*x,b*w+d*x,a*y+c*z+e,b*y+d*z+f)
def rect(points):
    if len(points)!=4 or len(set(points))!=4:raise Unproved('Not four vertices')
    x0=min(x for x,y in points);x1=max(x for x,y in points);y0=min(y for x,y in points);y1=max(y for x,y in points)
    if x0>=x1 or y0>=y1 or set(points)!={(x0,y0),(x1,y0),(x1,y1),(x0,y1)}:raise Unproved('Not a rectangle')
    if any(a[0]!=b[0]and a[1]!=b[1]for a,b in zip(points,points[1:]+points[:1])):raise Unproved('Diagonal rectangle edges')
    return(x0,y0,x1,y1)
def contains(a,b):return a[0]<=b[0]and a[1]<=b[1]and a[2]>=b[2]and a[3]>=b[3]
def ops(raw,reader):
    if len(raw)>1024**2:raise Unproved('Control stream bound')
    stream=DecodedStreamObject();stream.set_data(raw)
    values=ContentStream(stream,reader).operations
    if len(values)>16384:raise Unproved('Control operation bound')
    return values
def fills(raw,reader,states=None,allow_boundary=False):
    matrix=I;alpha=F(1);stack=[];path=[];closed=False;paints=[];masks=[];clip_count=0
    for args,op in ops(raw,reader):
        if op==b'q':
            if len(stack)>=128:raise Unproved('Graphics depth bound')
            stack.append((matrix,alpha))
        elif op==b'Q':
            if not stack:raise Unproved('Unbalanced restore')
            matrix,alpha=stack.pop()
        elif op==b'cm':
            matrix=concat(matrix,tuple(number(v)for v in args))
            if any(abs(v)>10**12 for v in matrix):raise Unproved('Accumulated matrix bound')
        elif op==b'gs':
            if states is None:raise Unproved('Nested unknown state')
            name=str(args[0]);state=states[name].get_object()
            if '/SMask'in state:
                if set(state)!={'/Type','/SMask'}or matrix!=I:raise Unproved('Mask has another state or nonidentity frame')
                masks.append(name)
            else:
                if set(state)-{'/Type','/ca','/CA'}:raise Unproved('Another graphics state')
                if '/ca'in state:alpha=number(state['/ca'])
        elif op==b'm':
            if path:raise Unproved('Multiple contours')
            path=[point(matrix,tuple(number(v)for v in args))];closed=False
        elif op==b'l':path.append(point(matrix,tuple(number(v)for v in args)))
        elif op==b'h':closed=True
        elif op==b're':
            if path:raise Unproved('Multiple rectangles')
            x,y,w,h=map(number,args);path=[point(matrix,p)for p in[(x,y),(x+w,y),(x+w,y+h),(x,y+h)]];closed=True
        elif op in[b'W',b'W*']:
            if not allow_boundary:raise Unproved('Mask internal hard clip')
            clip_count+=1
            if clip_count!=1 or paints or matrix!=I:raise Unproved('Additional hard clip')
        elif op==b'n':path=[];closed=False
        elif op in[b'f',b'f*']:
            if not closed or alpha!=1:raise Unproved('Not closed opaque fill')
            paints.append(rect(path));path=[];closed=False
            if len(paints)>128:raise Unproved('Paint area bound')
        elif op in[b'rg',b'RG',b'g',b'G',b'w',b'J',b'j',b'M',b'd']:pass
        else:raise Unproved('Unsupported geometry/paint')
    if path or stack:raise Unproved('Incomplete path/state')
    return paints,masks

def mask_groups(form,reader,ink,budget=None,depth=0):
    if depth>128:raise Unproved('Mask depth bound')
    budget=dict(seen=set(),nodes=0,groups=0,operations=0,areas=0)if budget is None else budget
    budget['nodes']+=1
    if budget['nodes']>256:raise Unproved('Mask total node bound')
    obj=form.get_object();ref=getattr(obj,'indirect_reference',None);identity=(getattr(ref,'idnum',None),getattr(ref,'generation',None))
    if identity[0]is None or identity in budget['seen']:raise Unproved('Repeated/shared/cyclic mask reference')
    budget['seen'].add(identity)
    if set(obj)-{'/Type','/Subtype','/FormType','/BBox','/Group','/Resources','/Filter','/Length'}:raise Unproved('Unknown form key')
    g=obj['/Group']
    if g['/S']!='/Transparency'or g['/CS']!='/DeviceGray'or g['/I'].value is not True or g['/K'].value is not False:raise Unproved('Not a source mask group')
    if not contains(tuple(number(v)for v in obj['/BBox']),ink):raise Unproved('Mask BBox cuts ink')
    raw=obj.get_data();resources=obj['/Resources'];operations=ops(raw,reader)
    budget['operations']+=len(operations)
    if budget['operations']>32768:raise Unproved('Mask total operation bound')
    if [(str(a[0]),o)for a,o in operations if len(a)==1]==[('/Next',b'gs'),('/Previous',b'Do')]and len(operations)==2:
        state=resources['/ExtGState']['/Next'].get_object()
        if set(state)!={'/Type','/SMask'}:raise Unproved('Composite state')
        mask=state['/SMask']
        if set(mask)!={'/S','/G'}or mask['/S']!='/Alpha':raise Unproved('Composite mask')
        return mask_groups(resources['/XObject']['/Previous'],reader,ink,budget,depth+1)+mask_groups(mask['/G'],reader,ink,budget,depth+1)
    if resources:raise Unproved('Direct mask resources')
    budget['operations']+=len(operations) # Account for the second geometry pass, too.
    budget['groups']+=1
    if budget['operations']>32768 or budget['groups']>128:raise Unproved('Mask total work/group bound')
    rectangles,masks=fills(raw,reader)
    budget['areas']+=len(rectangles)
    if budget['areas']>1024:raise Unproved('Mask total area bound')
    if masks or not rectangles:raise Unproved('Empty mask')
    return [rectangles]

def normalized_redundant_masks(page,reader):
    """Return unmodified tokens except mask gs whose complete coverage is proved."""
    resources=page['/Resources'];states=resources.get('/ExtGState',{});proofs=[];budget=dict(seen=set(),nodes=0,groups=0,operations=0,areas=0)
    def block(m):
        raw=m.group(0)
        try:
            rectangles,names=fills(raw.encode(),reader,states,allow_boundary=True)
            if len(rectangles)!=1 or not names:return raw
            ink=rectangles[0]
            for name in names:
                state=states[name].get_object();mask=state['/SMask']
                if set(mask)!={'/S','/G'}or mask['/S']!='/Alpha':raise Unproved('Mask dictionary')
                groups=mask_groups(mask['/G'],reader,ink,budget)
                if not all(any(contains(area,ink)for area in group)for group in groups):raise Unproved('Area coverage not proved')
            result=raw
            for name in names:result=result.replace(name+' gs\n','')
            proofs.append(dict(maskNames=names,worldInk=[str(x)for x in ink],allClipGroupsCovered=True))
            return result
        except (Unproved,KeyError,TypeError,ValueError,IndexError,AttributeError):return raw
    data=page.get_contents().get_data().decode();updated=re.sub(r'q [^\n]+ re W n\n.*?\nQ\n',block,data,flags=re.S)
    return updated,proofs
