"""Test-only libTIFF sample reader plus independent linear16 to sRGB8 formula.
libTIFF is an optional installed reference, never a product dependency. No writing.
"""
import ctypes as C,ctypes.util,math

def read_samples(path,width,height):
 lib=C.CDLL(ctypes.util.find_library('tiff'));lib.TIFFOpen.argtypes=[C.c_char_p,C.c_char_p];lib.TIFFOpen.restype=C.c_void_p;lib.TIFFClose.argtypes=[C.c_void_p];lib.TIFFScanlineSize64.argtypes=[C.c_void_p];lib.TIFFScanlineSize64.restype=C.c_uint64;lib.TIFFReadScanline.argtypes=[C.c_void_p,C.c_void_p,C.c_uint32,C.c_uint16];lib.TIFFReadScanline.restype=C.c_int
 assert 0<width<=256 and 0<height<=256
 tif=lib.TIFFOpen(str(path).encode(),'r'.encode());assert tif
 try:
  assert lib.TIFFScanlineSize64(tif)==width*2;row=(C.c_uint16*width)();out=[]
  for y in range(height):assert lib.TIFFReadScanline(tif,row,y,0)==1;out.extend(row)
  return out
 finally:lib.TIFFClose(tif)

def rgba(samples,width,height,photo=1,orientation=1):
 assert photo in[0,1];out=bytearray(width*height*4);nw,nh=(height,width)if orientation>=5 else(width,height)
 for y in range(height):
  for x in range(width):
   value=samples[y*width+x];value=65535-value if photo==0 else value;t=value/65535;c=int(math.floor(255*(12.92*t if t<=.0031308 else 1.055*t**(1/2.4)-.055)+.5))
   dx,dy={1:(x,y),2:(width-1-x,y),3:(width-1-x,height-1-y),4:(x,height-1-y),5:(y,x),6:(height-1-y,x),7:(height-1-y,width-1-x),8:(y,width-1-x)}[orientation];out[(dy*nw+dx)*4:(dy*nw+dx+1)*4]=bytes([c,c,c,255])
 return bytes(out),(nw,nh)

def version():
 lib=C.CDLL(ctypes.util.find_library('tiff'));lib.TIFFGetVersion.restype=C.c_char_p;return lib.TIFFGetVersion().decode().splitlines()[0]
