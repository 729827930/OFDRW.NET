"""Independent baseline bitstream/coefficient inspection; no product decoder or renderer.
High-precision FDCT checks the quantization bin, not equality with a lossy source.
"""
import math,hashlib
import mpmath as mp
mp.mp.dps=60
ZZ=[0,1,8,16,9,2,3,10,17,24,32,25,18,11,4,5,12,19,26,33,40,48,41,34,27,20,13,6,7,14,21,28,35,42,49,56,57,50,43,36,29,22,15,23,30,37,44,51,58,59,52,45,38,31,39,46,53,60,61,54,47,55,62,63]
B=[[mp.cos((2*x+1)*u*mp.pi/16)*(1/mp.sqrt(2)if u==0 else 1)/2 for u in range(8)]for x in range(8)]
class Bits:
 def __init__(self,data):self.data=data;self.at=0
 def read(self,n):
  v=0
  for _ in range(n):assert self.at<len(self.data)*8;v=v*2+((self.data[self.at//8]>>(7-self.at%8))&1);self.at+=1
  return v
 def symbol(self,table):
  code=0
  for n in range(1,17):
   code=code*2+self.read(1)
   if(n,code)in table:return table[n,code]
  raise AssertionError('Unrecognized Huffman code')
 def signed(self,n):
  v=self.read(n);return v if n==0 or v>=1<<(n-1)else v-((1<<n)-1)
def parse(data):
 assert data[:2]==b'\xff\xd8';at=2;quant={};tables={};markers=[];frame=None;jfif=None
 while True:
  assert data[at]==255;marker=data[at+1];length=int.from_bytes(data[at+2:at+4],'big');payload=data[at+4:at+2+length];assert len(payload)==length-2;at+=length+2;markers.append(marker)
  if marker==0xe0:
   assert payload[:5]==b'JFIF\0'and payload[5:7]==bytes([1,2])and len(payload)==14;jfif={'units':payload[7],'x':int.from_bytes(payload[8:10],'big'),'y':int.from_bytes(payload[10:12],'big')}
  elif marker==0xdb:
   p=0
   while p<len(payload):
    tag=payload[p];assert tag in[0,1]and p+65<=len(payload);q=[0]*64
    for i,v in enumerate(payload[p+1:p+65]):assert v>0;q[ZZ[i]]=v
    quant[tag]=q;p+=65
  elif marker==0xc0:
   assert payload[0]==8 and payload[5:]==bytes([3,1,17,0,2,17,1,3,17,1]);frame=(int.from_bytes(payload[3:5],'big'),int.from_bytes(payload[1:3],'big'))
  elif marker==0xc4:
   p=0
   while p<len(payload):
    tag=payload[p];counts=payload[p+1:p+17];p+=17;values=payload[p:p+sum(counts)];p+=len(values);assert len(values)==sum(counts);code=0;i=0;table={}
    for n,count in enumerate(counts,1):
     for _ in range(count):assert code<(1<<n)-1;table[n,code]=values[i];i+=1;code+=1
     code*=2
    tables[tag]=table
  elif marker==0xda:
   assert payload==bytes([3,1,0,2,0,3,0,0,63,0]);break
  else:raise AssertionError('Unexpected marker '+str(marker))
 assert markers==[224,219,192,196,218]and set(quant)=={0,1}and set(tables)=={0,16}
 entropy=bytearray();stuffed=0
 while at<len(data):
  v=data[at];at+=1
  if v==255:
   code=data[at];at+=1
   if code==0:stuffed+=1
   else:assert code==217 and at==len(data);break
  entropy.append(v)
 else:raise AssertionError('Missing EOI')
 width,height=frame;bits=Bits(entropy);previous=[0]*3;blocks=[]
 for by in range((height+7)//8):
  for bx in range((width+7)//8):
   for c in range(3):
    coeff=[0]*64;n=bits.symbol(tables[0]);assert n<=11;previous[c]+=bits.signed(n);coeff[0]=previous[c];k=1
    while k<64:
     rs=bits.symbol(tables[16])
     if rs==0:break
     run,size=rs>>4,rs&15
     if rs==240:k+=16;assert k<=64;continue
     assert 1<=size<=10;k+=run;assert k<64;coeff[ZZ[k]]=bits.signed(size);k+=1
    blocks.append((bx,by,c,coeff))
 remaining=len(entropy)*8-bits.at;assert remaining<8 and bits.read(remaining)==(1<<remaining)-1
 return dict(width=width,height=height,quant=quant,jfif=jfif,blocks=blocks,stuffed=stuffed,fixedHeaders=len(data)-len(entropy)-stuffed)
def inspect(data,rgb,quality,dpi):
 p=parse(data);w,h=p['width'],p['height'];assert len(rgb)==w*h*3 and p['jfif']==dict(units=1 if dpi else 0,x=dpi or 1,y=dpi or 1)
 from PIL import Image
 import io
 b=io.BytesIO();Image.new('RGB',(1,1)).save(b,format='JPEG',quality=quality,subsampling=0);q=Image.open(io.BytesIO(b.getvalue())).quantization;assert p['quant']==q
 worst=mp.mpf(0);mismatches=0;total=0
 # Forward-error allowance for binary64 FDCT arithmetic is fixed before comparison.
 # It is in coefficient units, not a pixel or original-image visual tolerance.
 arithmetic=mp.mpf(2)**-28
 for bx,by,c,actual in p['blocks']:
  samples=[]
  for y in range(8):
   row=[]
   for x in range(8):
    at=(min(h-1,by*8+y)*w+min(w-1,bx*8+x))*3;r,g,b=rgb[at:at+3]
    numer,denom=[(299*r+587*g+114*b,1000),(-1687*r-3313*g+5000*b+1280000,10000),(5000*r-4187*g-813*b+1280000,10000)][c]
    row.append(max(0,min(255,(numer+denom//2)//denom))-128)
   samples.append(row)
  temp=[[mp.fsum(samples[y][x]*B[x][u]for x in range(8))for u in range(8)]for y in range(8)]
  for v in range(8):
   for u in range(8):
    ideal=mp.fsum(temp[y][u]*B[y][v]for y in range(8));step=q[0 if c==0 else 1][v*8+u];excess=abs(actual[v*8+u]*step-ideal)-mp.mpf(step)/2;worst=max(worst,excess);mismatches+=excess>arithmetic;total+=1
 return dict(width=w,height=h,coefficients=total,quantizationBinViolations=mismatches,maxExcessCoefficientUnits=float(worst),binary64CoefficientAllowance=float(arithmetic),stuffedBytes=p['stuffed'],formatAndQuantizationTablesExact=True,quantizationBinsPassed=mismatches==0,jpegSHA256=hashlib.sha256(data).hexdigest())
