"""MIT owned scan patterns. libTIFF independently emits T.6; tiny hand controls follow spec mode words.
No downloaded scan, no copied codec implementation or reference pixels derived from product.
"""
import argparse,hashlib,io,json,random,struct
from pathlib import Path
from PIL import Image,features
from make_bilevel_tiff_fixtures import make,expected
EOFB='000000000001'*2

def bits_bytes(bits):return int(bits+'0'*(-len(bits)%8),2).to_bytes((len(bits)+7)//8,'big')
def pack(rows):return b''.join(bits_bytes(''.join(map(str,row)))for row in rows)
def encoded(w,h,raw):
 im=Image.frombytes('1',(w,h),raw);buf=io.BytesIO();im.save(buf,format='TIFF',compression='group4');data=buf.getvalue()
 with Image.open(io.BytesIO(data))as t:
  assert t.tag_v2[262]==1;assert len(t.tag_v2[273])==1
  return data[t.tag_v2[273][0]:t.tag_v2[273][0]+t.tag_v2[279][0]]
def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();a.output.mkdir(exist_ok=False);cases=[];bad=[]
 def add(name,rows,photo=0,endian='II',rps=3,streams=None,omit=False,options=True,**notes):
  width=len(rows[0]);height=len(rows);raw=pack(rows);rb=(width+7)//8
  if streams is None:streams=[encoded(width,min(rps,height-y),raw[y*rb:min(y+rps,height)*rb])for y in range(0,height,rps)]
  payload=make(width,height,photo,raw,endian=endian,rows=rps,compression=4,streams=streams,omit=omit,tags={293:(4,[0])}if options else{});want=expected(width,height,photo,raw)
  with Image.open(io.BytesIO(payload))as im:im.load();assert im.convert('RGBA').tobytes()==want,(name,'independent libTIFF decode')
  (a.output/(name+'.tif')).write_bytes(payload);Image.frombytes('RGBA',(width,height),want).save(a.output/(name+'.png'));cases.append(dict(name=name,width=width,height=height,photo=photo,packedHex=raw.hex(),sha256=hashlib.sha256(payload).hexdigest(),rgbaSHA256=hashlib.sha256(want).hexdigest(),**notes))
 # Independent libTIFF codebook coverage: long first white/black runs must use H.
 for color in ['white','black']:
  for n in [*range(64),*range(64,2561,64),2623,2624,5120,5183]:
   row=[0]*n+[1]*8+[0]*8 if color=='white'else[0]*8+[1]*n+[0]*8
   add(f'run-{color}-{n}',[row],rps=1,runLength=n,runColor=color,encoder='Pillow/libTIFF')
 for w in [1,7,8,9,17,63,64,65,257,513,1728]:
  rand=random.Random(204+w);rows=[[int((x+y)%3==0)if y%3==0 else rand.randrange(2)if y%3==1 else int(w//3<=x<2*w//3)for x in range(w)]for y in range(8)]
  for photo,en in [(0,'II'),(1,'MM')]:add(f'{en.lower()}-p{photo}-w{w}',rows,photo,en,3,encoder='Pillow/libTIFF strips',reversePhysicalStrips=True)
 # Exact mode controls, checked by independent libTIFF before storing reference pixels.
 modes={-3:'0000010',-2:'000010',-1:'010',0:'1',1:'011',2:'000011',3:'0000011'}
 for d,mode in modes.items():
  rows=[[0]*8+[1]*4+[0]*4,[0]*(8+d)+[1]*4+[0]*(4-d),[0]*16]
  # H white8/black4 then V0; signed V twice then V0; pass then V0.
  bits='001'+'10011'+'011'+'1'+mode+mode+'1'+'0001'+'1'+EOFB
  add('vertical-'+str(d),rows,rps=3,streams=[bits_bytes(bits)],mode=d,encoder='owned explicit mode words')
 rows=[[1]*4+[0]*12]*3;bits='001'+'00110101'+'011'+'1'+'111'+'111'+EOFB
 add('black-at-origin',rows,rps=3,streams=[bits_bytes(bits)],encoder='owned explicit mode words')
 # Horizontal terminating-zero after a full white64 run.
 add('horizontal-zero-terminal',[[0]*64],rps=1,streams=[bits_bytes('001'+'11011'+'00110101'+'0000110111'+EOFB)],encoder='owned explicit mode words')
 add('defaults-no-options',[[0]*9,[1]*9],rps=2,omit=True,options=False,encoder='Pillow/libTIFF strips',omittedDefaults=True)
 rows=[[int(2<=x<7 or x==11)for x in range(17)],[int(3<=x<8)for x in range(17)],[0]*17,[1]*17,[int(x%2==0)for x in range(17)]]
 add('main',rows,rps=2,encoder='Pillow/libTIFF strips')
 good=make(16,1,0,b'\0\0',compression=4,rows=1,streams=[bits_bytes('1'+EOFB)],tags={293:(4,[0])})
 def refuse(name,data):
  file='bad-'+name+'.tif';(a.output/file).write_bytes(data);bad.append(dict(file=file,sha256=hashlib.sha256(data).hexdigest()))
 def streambad(name,bits):refuse(name,make(16,1,0,b'\0\0',compression=4,rows=1,streams=[bits_bytes(bits)],tags={293:(4,[0])}))
 for name,tags in [('options-extension',{293:(4,[2])}),('options-unused',{293:(4,[1])}),('options-type',{293:(3,[0])}),('fill2',{266:(3,[2])}),('depth8',{258:(3,[8])}),('predict2',{317:(3,[2])}),('t4',{259:(3,[3])}),('t6-on-raw',{259:(3,[1])})]:refuse(name,make(16,1,0,b'\0\0',compression=4,rows=1,streams=[bits_bytes('1'+EOFB)],tags=tags))
 streambad('early-eofb',EOFB);streambad('extension','0000001111'+EOFB);streambad('vertical-outside','0000011'+EOFB)
 streambad('no-progress','001'+'00110101'+'0000110111'+EOFB);streambad('run-overflow','001'+'11011'+'00110101'+'010'+EOFB)
 streambad('missing-eofb','1');streambad('wrong-eofb','1'+'0'*24);streambad('extra-byte','1'+EOFB+'0'*15)
 # EOFB starts at bit1, total25bits: remaining7 padding bits must be0.
 streambad('nonzero-padding','1'+EOFB+'0000001')
 refuse('missing-rows',make(16,2,0,b'\0'*4,compression=4,rows=2,streams=[bits_bytes('1'+EOFB)],tags={293:(4,[0])}))
 (a.output/'cases.json').write_text(json.dumps(dict(license='MIT owned patterns/control streams; standard mode/codeword facts only, no copied codec',Pillow=Image.__version__,libTIFF=features.version('libtiff'),cases=cases,bad=bad),indent=2)+'\n');print(json.dumps(dict(cases=len(cases),bad=len(bad))))
if __name__=='__main__':main()
