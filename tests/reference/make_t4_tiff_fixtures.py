"""MIT owned fax patterns; independent libTIFF emits RLE/T.4/T.6, no outside image/codec source."""
import argparse,hashlib,io,json,random
from pathlib import Path
from PIL import Image,TiffImagePlugin,features
from make_bilevel_tiff_fixtures import make,expected
from make_group4_tiff_fixtures import pack,bits_bytes
EOL='000000000001'
def reverse(b):return bytes(int(format(v,'08b')[::-1],2)for v in b)
def encoded(w,h,raw,c,opts):
 info=TiffImagePlugin.ImageFileDirectory_v2()
 if c==3:info[292]=opts
 buf=io.BytesIO();Image.frombytes('1',(w,h),raw).save(buf,format='TIFF',compression={2:'tiff_ccitt',3:'group3',4:'group4'}[c],tiffinfo=info);data=buf.getvalue()
 with Image.open(io.BytesIO(data))as im:
  assert im.tag_v2[259]==c and im.tag_v2[262]==1 and len(im.tag_v2[273])==1
  if c==3:assert im.tag_v2[292]==opts
  at=im.tag_v2[273][0];return data[at:at+im.tag_v2[279][0]]
def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();a.output.mkdir(exist_ok=False);cases=[];bad=[]
 def add(name,rows,c=3,opts=0,fill=1,photo=0,endian='II',rps=3,streams=None,omitOptions=False,**notes):
  w,h=len(rows[0]),len(rows);raw=pack(rows);rb=(w+7)//8
  if streams is None:streams=[encoded(w,min(rps,h-y),raw[y*rb:min(y+rps,h)*rb],c,opts)for y in range(0,h,rps)]
  if fill==2:streams=list(map(reverse,streams))
  tags={266:(3,[fill])}
  if c==3 and not omitOptions:tags[292]=(4,[opts])
  if c==4:tags[293]=(4,[0])
  payload=make(w,h,photo,raw,endian=endian,rows=rps,compression=c,streams=streams,tags=tags);want=expected(w,h,photo,raw)
  with Image.open(io.BytesIO(payload))as im:im.load();assert im.convert('RGBA').tobytes()==want,(name,'independent libTIFF')
  (a.output/(name+'.tif')).write_bytes(payload);Image.frombytes('RGBA',(w,h),want).save(a.output/(name+'.png'));cases.append(dict(name=name,width=w,height=h,photo=photo,compression=c,options=opts,fillOrder=fill,packedHex=raw.hex(),sha256=hashlib.sha256(payload).hexdigest(),rgbaSHA256=hashlib.sha256(want).hexdigest(),**notes))
 for w in [1,7,8,9,17,65,257]:
  rand=random.Random(205+w);rows=[[int(x%2==0)if y%3==0 else rand.randrange(2)if y%3==1 else int(w//3<=x<2*w//3)for x in range(w)]for y in range(7)]
  for c,opts in [(2,0),(3,0),(3,1),(3,4),(3,5),(4,0)]:
   for fill in [1,2]:
    for photo,en in [(0,'II'),(1,'MM')]:add(f'c{c}-o{opts}-f{fill}-p{photo}-w{w}',rows,c,opts,fill,photo,en,encoder='Pillow/libTIFF independent strips',reversePhysicalStrips=True)
 for color in ['white','black']:
  for n in [0,1,2,3,4,63,64,65,1728,1792,2560,2624,5120]:
   row=[0]*n+[1]*8+[0]*8 if color=='white'else[0]*8+[1]*n+[0]*8
   for c,opts in [(2,0),(3,4)]:add(f'run-{color}-{n}-c{c}',[row],c,opts,fill=2,rps=1,encoder='Pillow/libTIFF')
 add('rle-nonzero-padding',[[0]*16]*3,2,rps=3,streams=[b'\xab'*3],encoder='owned row-tail controls')
 add('t4-default-options',[[0]*16]*2,3,streams=[bits_bytes((EOL+'101010')*2)],rps=2,omitOptions=True,encoder='owned EOL control')
 for opts in [1,5]:
  words=[]
  for tag,data in [('1','10011'+'011'+'1011'),('0','011'+'011'+'1'),('0','0001'+'1')]:
   if opts==5:words.append('0'*(-(sum(map(len,words))+12)%8))
   words.extend([EOL,tag,data])
  rows=[[0]*8+[1]*4+[0]*4,[0]*9+[1]*4+[0]*3,[0]*16]
  add('t4-owned-mixed-'+str(opts),rows,3,opts,fill=2,rps=3,streams=[bits_bytes(''.join(words))],encoder='owned first1D/vertical/pass words')
 rows=[[int(2<=x<7 or x==11)for x in range(17)],[int(3<=x<8)for x in range(17)],[0]*17,[1]*17,[int(x%2==0)for x in range(17)]]
 add('main',rows,3,5,2,rps=2,encoder='Pillow/libTIFF mixed byte-EOL strips')
 def refuse(name,payload):
  n='bad-'+name+'.tif';(a.output/n).write_bytes(payload);bad.append(dict(file=n,sha256=hashlib.sha256(payload).hexdigest()))
 def badstream(name,c,bits,opts=0,rows=1,tags=None):
  t={292:(4,[opts])}if c==3 else{};t.update(tags or{});refuse(name,make(16,rows,0,b'\0\0'*rows,compression=c,rows=rows,streams=[bits_bytes(bits)],tags=t))
 for name,tags in [('options2',{292:(4,[2])}),('options8',{292:(4,[8])}),('options-short',{292:(3,[0])}),('t6-on-t4',{293:(4,[0])}),('fill3',{266:(3,[3])}),('depth8',{258:(3,[8])}),('predict2',{317:(3,[2])})]:badstream(name,3,EOL+'101010',tags=tags)
 badstream('options-on-rle',2,'101010',tags={292:(4,[0])})
 badstream('missing-eol',3,'101010');badstream('early-eol',3,EOL+EOL);badstream('first-row-2d',3,EOL+'0'+'1',opts=1)
 badstream('missing-mode-bit',3,EOL,opts=1);badstream('eol-fill-one',3,'1000'+EOL+'101010',opts=4)
 badstream('eol-not-aligned',3,EOL+'101010',opts=4);badstream('long-eol-fill',3,'0'*12+EOL+'101010',opts=4)
 badstream('no-progress',2,'00110101'+'0000110111');badstream('run-overflow',2,'11011'+'00110101')
 badstream('rle-eol-forbidden',2,EOL+'101010');badstream('rle-surplus',2,'101010'+'00'+'11111111')
 badstream('t4-rtc',3,EOL+'101010'+EOL*6);badstream('t4-nonzero-final-pad',3,EOL+'101010'+'000001')
 badstream('t4-missing-row',3,EOL+'101010',rows=2);badstream('t4-extension',3,EOL+'1'+'101010'+EOL+'0'+'0000001111',opts=1,rows=2)
 (a.output/'cases.json').write_text(json.dumps(dict(license='MIT owned patterns; standard mode facts only; no copied codec',Pillow=Image.__version__,libTIFF=features.version('libtiff'),cases=cases,bad=bad),indent=2)+'\n');print(json.dumps(dict(cases=len(cases),bad=len(bad))))
if __name__=='__main__':main()
