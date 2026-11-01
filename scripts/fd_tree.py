"""Nonfollowing component walks and bounded owned-file reads for private trees."""
from pathlib import PurePosixPath
from contextlib import contextmanager
import os,stat,hashlib
FLAGS=os.O_RDONLY|os.O_DIRECTORY|os.O_NOFOLLOW

def identity(fd):
 s=os.fstat(fd)
 if not stat.S_ISDIR(s.st_mode):raise ValueError('Not a directory FD')
 return s.st_dev,s.st_ino

def parts(relative):
 p=PurePosixPath(relative)
 if not relative or p.is_absolute()or '\\'in relative or any(x in['','.','..']for x in relative.split('/')):raise ValueError('Unsafe tree path')
 return p.parts

@contextmanager
def parent(rootfd,relative,*,create=False,known=None):
 components=parts(relative);fd=os.dup(rootfd);opened=[fd];prefix=[]
 try:
  for name in components[:-1]:
   prefix.append(name);rel='/'.join(prefix)
   if create:
    try:os.mkdir(name,0o700,dir_fd=fd)
    except FileExistsError:pass
   before=os.stat(name,dir_fd=fd,follow_symlinks=False)
   child=os.open(name,FLAGS,dir_fd=fd);opened.append(child);iid=identity(child)
   if not stat.S_ISDIR(before.st_mode)or iid!=(before.st_dev,before.st_ino):raise ValueError('Tree directory changed')
   if known is not None:
    if rel in known and known[rel]!=iid:raise ValueError('Tree directory identity changed')
    known[rel]=iid
   fd=child
  yield fd,components[-1]
  for i,name in enumerate(components[:-1]):
   named=os.stat(name,dir_fd=opened[i],follow_symlinks=False)
   if not stat.S_ISDIR(named.st_mode)or(named.st_dev,named.st_ino)!=identity(opened[i+1]):raise ValueError('Tree component detached/replaced')
 finally:
  for fd in reversed(opened):os.close(fd)

def signature(s):return s.st_dev,s.st_ino,s.st_size,s.st_mtime_ns,stat.S_IMODE(s.st_mode),s.st_nlink

def read_owned(rootfd,relative,*,expected=None,max_bytes=64*1024**2,known=None):
 with parent(rootfd,relative,known=known)as(pfd,name):
  initial=os.stat(name,dir_fd=pfd,follow_symlinks=False);saved=signature(initial)
  if not stat.S_ISREG(initial.st_mode)or initial.st_nlink!=1 or not 0<=initial.st_size<=max_bytes or expected is not None and saved!=tuple(expected):raise ValueError('Unowned/oversized/changed tree file')
  fd=os.open(name,os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK,dir_fd=pfd)
  try:
   if not stat.S_ISREG(os.fstat(fd).st_mode)or signature(os.fstat(fd))!=saved:raise ValueError('Opened tree file changed before read')
   data=bytearray();remaining=initial.st_size+1
   while remaining:
    chunk=os.read(fd,min(1024**2,remaining))
    if not chunk:break
    data.extend(chunk);remaining-=len(chunk)
   named=os.stat(name,dir_fd=pfd,follow_symlinks=False)
   if len(data)!=initial.st_size or not stat.S_ISREG(named.st_mode)or signature(named)!=saved or signature(os.fstat(fd))!=saved:raise ValueError('Tree file changed during bounded read')
   return bytes(data),saved
  finally:os.close(fd)
