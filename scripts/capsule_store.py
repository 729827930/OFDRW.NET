#!/usr/bin/env python3
"""Exact, bounded legacy-container providers. Hash integrity is not authenticity.

The original ZIP identities are retained, not renamed or counted as fewer ZIPs.
Only their physical providers are consolidated. No nested recipes, disk fallback,
network, SDK, deletion or original-container rewriting. New direct objects may
use the same flat provider format without adding historical ZIP identities.
"""
from pathlib import Path
import argparse, hashlib, io, json, os, shutil, stat, struct, sys, types, zipfile
import recovery_chain as rc

M=rc.M
CHUNK=64*M
PROVIDER=512*M
COUNT=128
METADATA=16*M
RESERVE=128*M

def read_json(path):
    rc.require(path.is_file() and not path.is_symlink() and path.resolve()==path,'Unsafe catalog path')
    rc.require(path.stat().st_size<=METADATA,'Catalog byte budget')
    with path.open('rb') as f:raw=f.read(METADATA+1)
    rc.require(len(raw)<=METADATA,'Catalog grew')
    return json.loads(raw,object_pairs_hook=rc.no_duplicates,parse_constant=lambda _:(_ for _ in()).throw(rc.RecoveryError('Nonfinite metadata')))

def reference(store,p):
    return dict(path=p.relative_to(store).as_posix(),bytes=p.stat().st_size,sha256=rc.digest_file(p))

def checked(store,r):
    rc.ref(r,PROVIDER);p=rc.file_path(store,r['path'])
    rc.require(p.stat().st_size==r['bytes'] and rc.digest_file(p)==r['sha256'],'Missing/corrupt physical provider')
    return p

def directory_identity(path):
    rc.require(path.is_dir()and not path.is_symlink()and path.resolve(strict=True)==path,'Unsafe provider directory')
    s=path.stat();return(s.st_dev,s.st_ino)

def catalog_shape(c):
    rc.keys(c,'schema kind providers chunks originals objects originalBytes')
    rc.require(type(c['schema']) is int and c['schema']==1 and c['kind']=='exact-container-providers','Unknown capsule schema')
    rc.require(type(c['providers']) is list and 0<len(c['providers'])<=COUNT,'Physical provider count')
    providers={}
    for r in c['providers']:
        rc.ref(r,PROVIDER);rc.require(r['path'] not in providers,'Duplicate physical provider');providers[r['path']]=r
    rc.require(type(c['chunks']) is list and 0<len(c['chunks'])<=rc.MAX_ENTRIES,'Provider object count')
    chunks={};total=0;used_members=set()
    for e in c['chunks']:
        rc.keys(e,'provider entry bytes sha256');rc.relative(e['provider']);rc.relative(e['entry']);rc.integer(e['bytes'],CHUNK);rc.digest(e['sha256'])
        rc.require(e['bytes']>0 and e['provider'] in providers and e['entry']=='chunks/'+e['sha256'],'Unknown provider/noncanonical chunk')
        rc.require(e['sha256'] not in chunks,'Duplicate chunk digest');key=(e['provider'],e['entry']);rc.require(key not in used_members,'Duplicate chunk locator');used_members.add(key)
        chunks[e['sha256']]=e;total+=e['bytes'];rc.require(total<=rc.MAX_UNPACKED,'Provider raw-byte domain')
    rc.require(type(c['originals']) is list and 0<len(c['originals'])<=COUNT,'Frozen original identity count')
    originals={};used=set();original_bytes=0
    for e in c['originals']:
        rc.keys(e,'file chunks');r=e['file'];rc.ref(r,PROVIDER);rc.require(r['path'] not in originals,'Duplicate original identity')
        rc.require(type(e['chunks']) is list and 0<len(e['chunks'])<=8,'Original fixed-chunk count')
        n=0
        for i,h in enumerate(e['chunks']):
            rc.digest(h);rc.require(h in chunks,'Missing original chunk');part=chunks[h];rc.require(i==len(e['chunks'])-1 or part['bytes']==CHUNK,'Nonterminal chunk must have fixed size');n+=part['bytes'];used.add(h)
        rc.require(n==r['bytes'] and n>0,'Original coverage/length mismatch');originals[r['path']]=e;original_bytes+=n
        rc.require(original_bytes<=rc.MAX_UNPACKED,'Original compressed-container byte domain')
    rc.require(type(c['objects']) is list and len(c['objects'])<=rc.MAX_ENTRIES,'Direct object count')
    objects={};direct_raw=0
    for e in c['objects']:
        rc.keys(e,'bytes sha256 chunks');rc.integer(e['bytes'],128*M);rc.digest(e['sha256']);rc.require(e['sha256']not in objects,'Duplicate direct object')
        direct_raw+=e['bytes'];rc.require(original_bytes+direct_raw<=rc.MAX_UNPACKED,'Combined original/direct recipe byte domain')
        rc.require(type(e['chunks'])is list and len(e['chunks'])<=2,'Direct object fixed-chunk count');n=0
        for i,h in enumerate(e['chunks']):
            rc.digest(h);rc.require(h in chunks,'Missing direct chunk');part=chunks[h];rc.require(i==len(e['chunks'])-1 or part['bytes']==CHUNK,'Nonterminal direct chunk');n+=part['bytes'];used.add(h)
        rc.require(n==e['bytes'] and(bool(e['chunks'])or e['sha256']==hashlib.sha256(b'').hexdigest()),'Direct object length/empty digest');objects[e['sha256']]=e
    rc.integer(c['originalBytes'],rc.MAX_UNPACKED);rc.require(c['originalBytes']==original_bytes and used==set(chunks),'Unused chunks or original total mismatch')
    rc.path_closure(originals);rc.path_closure(providers)
    return providers,chunks,originals,objects

class View(io.RawIOBase):
    def __init__(self,owner,name,direct=False):
        super().__init__();self.owner=owner;self.counted=False;rc.require(not owner.closed,'Closed provider owner');table=owner.objects if direct else owner.originals;rc.require(name in table,'Unknown frozen original/direct object');rc.require(owner.active<COUNT,'Concurrent virtual view budget')
        self.owner=owner;self.name=name;self.direct=direct;self.pos=0;self.work=0;self.recipe=table[name];self.length=self.recipe['bytes']if direct else self.recipe['file']['bytes'];owner.active+=1
        self.counted=True
    def _live(self):self._checkClosed();rc.require(not self.owner.closed,'Closed provider owner')
    def stat(self):self._live();return types.SimpleNamespace(st_size=self.length)
    def open(self,mode):
        self._live();rc.require(mode=='rb','Read-only virtual archive');return View(self.owner,self.name,self.direct)
    def readable(self):return True
    def seekable(self):return True
    def tell(self):self._live();return self.pos
    def seek(self,offset,whence=0):
        self._live();rc.require(type(offset) is int and type(whence) is int and whence in[0,1,2],'Invalid seek')
        n=offset+(0 if whence==0 else self.pos if whence==1 else self.length);rc.require(0<=n<=self.length,'Seek outside original archive');self.pos=n;return n
    def read(self,n=-1):
        self._live();rc.require(type(n) is int and n>=-1,'Invalid read')
        if n==-1:n=self.length-self.pos
        rc.require(n<=CHUNK,'Single virtual read budget');n=min(n,self.length-self.pos);self.work+=n;self.owner.work+=n
        rc.require(self.work<=PROVIDER and self.owner.work<=self.owner.work_cap,'Cumulative virtual read budget; seek does not reset it')
        result=[]
        while n:
            index,offset=divmod(self.pos,CHUNK);h=self.recipe['chunks'][index];e=self.owner.chunks[h];take=min(n,e['bytes']-offset);rc.require(take>0,'Invalid chunk extent')
            fd,start=self.owner.locations[h];data=os.pread(fd,take,start+offset);rc.require(len(data)==take,'Provider changed/truncated');result.append(data);self.pos+=take;n-=take
        return b''.join(result)
    def close(self):
        if not self.closed and self.counted:self.owner.active-=1;self.counted=False
        super().close()

class Store:
    """Explicit provider-only resolver; original disk paths are never opened."""
    def __init__(self,root,catalog):
        self.root=Path(root).resolve(strict=True);self.catalog=catalog
        self.providers,self.chunks,self.originals,self.objects=catalog_shape(catalog);self.files={};self.locations={};self.active=0;self.work=0
        # Fixed validation phases may read the containers repeatedly. This is an
        # added encoded-I/O bound, separate from preserved sidecar512MiB work.
        self.work_cap=8*(catalog['originalBytes']+sum(e['bytes']for e in self.objects.values()))+64*M;self.closed=False
        try:
            expected={n:{} for n in self.providers}
            for h,e in self.chunks.items():expected[e['provider']][e['entry']]=e
            for n,r in self.providers.items():
                p=checked(self.root,r);count=rc.preflight_zip(p)
                fd=os.open(p,os.O_RDONLY|getattr(os,'O_NOFOLLOW',0));self.files[n]=fd
                rc.require(stat.S_ISREG(os.fstat(fd).st_mode),'Nonregular provider')
                with zipfile.ZipFile(p) as z:
                    rc.require(len(z.infolist())==count==len(expected[n]),'Provider exact member closure')
                    seen=set();ranges=[]
                    for i in z.infolist():
                        rc.relative(i.filename);rc.require(i.filename in expected[n] and i.filename not in seen,'Unknown/duplicate provider member');seen.add(i.filename);e=expected[n][i.filename]
                        mode=i.external_attr>>16;rc.require(stat.S_IFMT(mode) in[0,stat.S_IFREG] and not i.is_dir() and i.flag_bits==0 and i.compress_type==zipfile.ZIP_STORED,'Providers require regular unencrypted STORED chunks')
                        rc.require(i.file_size==i.compress_size==e['bytes']<=CHUNK,'Provider chunk length')
                        header=os.pread(fd,30,i.header_offset);rc.require(len(header)==30 and header[:4]==b'PK\x03\x04','Provider local header')
                        fields=struct.unpack('<4s5H3L2H',header);flags,method=fields[2],fields[3];nl,el=fields[-2:];start=i.header_offset+30+nl+el
                        rc.require(flags==i.flag_bits and method==0 and start+i.file_size<=z.start_dir,'Provider local extent')
                        rc.require(fields[6:9]==(i.CRC,i.compress_size,i.file_size),'Provider local/central sizes or CRC conflict')
                        rc.require(os.pread(fd,nl,i.header_offset+30)==i.filename.encode('ascii'),'Provider local/central name mismatch')
                        ranges.append((i.header_offset,start+i.file_size))
                        h=hashlib.sha256();got=0
                        with z.open(i) as f:
                            for data in iter(lambda:f.read(M),b''):got+=len(data);rc.require(got<=e['bytes'],'Growing chunk');h.update(data)
                        rc.require(got==e['bytes'] and h.hexdigest()==e['sha256'],'Provider chunk CRC/SHA mismatch');self.locations[e['sha256']]=(fd,start)
                    ranges.sort();rc.require(all(a[1]<=b[0] for a,b in zip(ranges,ranges[1:])),'Overlapping provider members')
            # Every original container, including supplements, is checked before
            # any restoration creates output; no absent-original disk fallback.
            for n,e in self.originals.items():
                h=hashlib.sha256();got=0
                with self.view(n) as f:
                    for data in iter(lambda:f.read(min(M,CHUNK)),b''):h.update(data);got+=len(data)
                rc.require(got==e['file']['bytes'] and h.hexdigest()==e['file']['sha256'],'Original ZIP identity mismatch')
            for h,e in self.objects.items():
                actual=hashlib.sha256();got=0
                with self.direct(h)as f:
                    for data in iter(lambda:f.read(min(M,CHUNK)),b''):got+=len(data);actual.update(data)
                rc.require(got==e['bytes']and actual.hexdigest()==h,'Direct object identity mismatch')
        except BaseException:self.close(check=False);raise
    def view(self,name):
        rc.require(not self.closed,'Closed provider store');return View(self,name)
    def original(self,r):
        rc.ref(r,PROVIDER);rc.require(r['path'] in self.originals and self.originals[r['path']]['file']==r,'Missing/conflicting frozen original');return self.view(r['path'])
    def direct(self,digest):
        rc.require(not self.closed,'Closed provider store');rc.digest(digest);return View(self,digest,True)
    def close(self,check=True):
        if self.closed:return
        self.closed=True
        try:
            rc.require(self.active==0,'Unclosed virtual archive views')
            if check:
                for r in self.providers.values():checked(self.root,r)
        finally:
            for fd in self.files.values():os.close(fd)
            self.files.clear()
    def __enter__(self):return self
    def __exit__(self,*args):self.close()

def build(store,originals,output,direct_files=None):
    store=Path(store).resolve(strict=True);output=Path(output).absolute();rc.require(output.is_relative_to(store)and output.parent.resolve(strict=True)==output.parent and not output.exists() and not output.is_symlink(),'Exclusive store-relative provider destination');rc.relative((output/'provider-128.zip').relative_to(store).as_posix());parent_id=directory_identity(output.parent)
    rc.require(type(originals) is list and 0<len(originals)<=COUNT,'Frozen original identity count');names=set();raw=0
    for r in originals:
        rc.ref(r,PROVIDER);rc.require(r['path'] not in names,'Duplicate original');names.add(r['path']);raw+=r['bytes'];checked(store,r)
    rc.require(raw<=rc.MAX_UNPACKED,'Original container byte domain');rc.path_closure(names)
    rc.require(shutil.disk_usage(output.parent).free>raw+RESERVE+32*M,'Provider creation peak/reserve precharge')
    direct_files=[]if direct_files is None else direct_files;rc.require(type(direct_files)is list and len(direct_files)<=rc.MAX_ENTRIES,'Direct input count');direct_bytes=0
    for r in direct_files:rc.ref(r,128*M);checked(store,r);direct_bytes+=r['bytes'];rc.require(raw+direct_bytes<=rc.MAX_UNPACKED,'Combined provider planning byte domain')
    rc.require(shutil.disk_usage(output.parent).free>raw+direct_bytes+RESERVE+32*M,'Direct object creation peak/reserve precharge')
    rc.require(directory_identity(output.parent)==parent_id and not output.exists()and not output.is_symlink(),'Provider parent/output changed during preflight');output.mkdir();output_id=directory_identity(output);providers=[];chunks={};recipes=[];objects={};z=None;serial=0;provider=None;unique_bytes=0
    try:
        def put(data):
            nonlocal z,serial,provider,unique_bytes
            h=hashlib.sha256(data).hexdigest()
            if h in chunks:rc.require(chunks[h]['bytes']==len(data),'Digest collision');return h
            name='chunks/'+h;overhead=30+len(name)+len(data)+46+len(name)+22
            if z is None or z.fp.tell()+overhead+len(chunks)*128>PROVIDER:
                if z is not None:z.close();providers.append(reference(store,provider))
                serial+=1;rc.require(serial<=COUNT,'Provider count cap');rc.require(directory_identity(output)==output_id,'Provider directory changed');provider=output/f'provider-{serial:03d}.zip';z=zipfile.ZipFile(provider,'x',zipfile.ZIP_STORED)
            rc.require(len(chunks)<rc.MAX_ENTRIES and unique_bytes+len(data)<=rc.MAX_UNPACKED,'Provider object/raw domain');rc.require(shutil.disk_usage(output.parent).free>RESERVE+len(data)+16*M,'Provider reserve before write')
            i=zipfile.ZipInfo(name,date_time=(2026,1,1,0,0,0));i.compress_type=zipfile.ZIP_STORED;z.writestr(i,data);unique_bytes+=len(data);chunks[h]=dict(provider=provider.relative_to(store).as_posix(),entry=name,bytes=len(data),sha256=h);return h
        for r in originals:
            path=checked(store,r);pieces=[];h=hashlib.sha256();got=0
            with path.open('rb') as f:
                for data in iter(lambda:f.read(CHUNK),b''):h.update(data);got+=len(data);pieces.append(put(data))
            rc.require(got==r['bytes'] and h.hexdigest()==r['sha256'],'Original changed during provider creation');recipes.append(dict(file=r,chunks=pieces));checked(store,r)
        for r in direct_files:
            if r['sha256']in objects:rc.require(objects[r['sha256']]['bytes']==r['bytes'],'Conflicting direct input');continue
            pieces=[];h=hashlib.sha256();got=0
            with checked(store,r).open('rb')as f:
                for data in iter(lambda:f.read(CHUNK),b''):h.update(data);got+=len(data);pieces.append(put(data))
            rc.require(got==r['bytes']and h.hexdigest()==r['sha256'],'Direct input changed');objects[r['sha256']]=dict(bytes=got,sha256=r['sha256'],chunks=pieces);checked(store,r)
        z.close();z=None;providers.append(reference(store,provider))
        c=dict(schema=1,kind='exact-container-providers',providers=providers,chunks=list(chunks.values()),originals=recipes,objects=list(objects.values()),originalBytes=raw);catalog_shape(c);encoded=(json.dumps(c,indent=2)+'\n').encode();rc.require(len(encoded)<=METADATA,'Catalog metadata cap');rc.require(directory_identity(output)==output_id,'Provider directory changed before catalog')
        with(output/'catalog.json').open('xb')as f:f.write(encoded)
        with Store(store,c) as reader:
            for n,e in reader.originals.items():
                with reader.view(n) as view:rc.preflight_zip(view)
        rc.require(directory_identity(output)==output_id and directory_identity(output.parent)==parent_id,'Provider output/parent changed');return c
    finally:
        if z is not None:z.close()

def export_one(store,catalog,name,output):
    output=Path(output).absolute();rc.require(not output.exists() and not output.is_symlink() and output.parent.resolve(strict=True)==output.parent,'Exclusive original export');rc.relative(name)
    with Store(store,catalog) as reader:
        rc.require(name in reader.originals,'Unknown original');e=reader.originals[name]['file'];rc.require(shutil.disk_usage(output.parent).free>e['bytes']+RESERVE,'Export allocation/reserve')
        with reader.view(name) as source,output.open('xb') as dest:
            for data in iter(lambda:source.read(M),b''):dest.write(data)
        rc.require(output.stat().st_size==e['bytes'] and rc.digest_file(output)==e['sha256'],'Actual exported ZIP differs');return dict(passed=True,bytes=e['bytes'],sha256=e['sha256'])

def append_direct(store,previous,files,output,source_reader=None):
    """Append flat ordinary payloads without minting a historical ZIP identity."""
    import copy
    store=Path(store).resolve(strict=True);output=Path(output).absolute();rc.require(output.is_relative_to(store)and output.parent.resolve(strict=True)==output.parent and not output.exists()and not output.is_symlink(),'Exclusive store-relative direct destination');rc.relative((output/'provider-128.zip').relative_to(store).as_posix());parent_id=directory_identity(output.parent)
    prior=copy.deepcopy(previous);providers,chunks,originals,objects=catalog_shape(prior);rc.require(type(files)is list and len(files)<=rc.MAX_ENTRIES,'Direct append input count');new={}
    for r in files:
        rc.ref(r,128*M)
        if source_reader is None:checked(store,r)
        if r['sha256']in objects:rc.require(objects[r['sha256']]['bytes']==r['bytes'],'Conflicting existing direct input');continue
        rc.require(r['sha256']not in new or new[r['sha256']]['bytes']==r['bytes'],'Conflicting new direct input');new.setdefault(r['sha256'],r)
    bound=sum(r['bytes']for r in new.values());rc.require(len(objects)+len(new)<=rc.MAX_ENTRIES and prior['originalBytes']+sum(e['bytes']for e in objects.values())+bound<=rc.MAX_UNPACKED,'Direct append count/recipe raw domain');rc.require(shutil.disk_usage(output.parent).free>bound+RESERVE+32*M,'Direct append peak/reserve precharge')
    with Store(store,prior):pass
    rc.require(directory_identity(output.parent)==parent_id and not output.exists()and not output.is_symlink(),'Direct append parent changed');output.mkdir();output_id=directory_identity(output);added=[];z=None;path=None;count=0;unique_raw=sum(e['bytes']for e in chunks.values())
    try:
        def put(data):
            nonlocal z,path,count,unique_raw
            h=hashlib.sha256(data).hexdigest()
            if h in chunks:rc.require(chunks[h]['bytes']==len(data),'Chunk digest collision');return h
            entry='chunks/'+h;overhead=30+len(entry)+len(data)+46+len(entry)+22
            if z is None or z.fp.tell()+overhead+len(chunks)*128>PROVIDER:
                if z is not None:z.close();added.append(reference(store,path))
                count+=1;rc.require(len(providers)+count<=COUNT,'Physical provider append cap');rc.require(directory_identity(output)==output_id,'Direct append output changed');path=output/f'provider-{count:03d}.zip';z=zipfile.ZipFile(path,'x',zipfile.ZIP_STORED)
            rc.require(len(chunks)<rc.MAX_ENTRIES and unique_raw+len(data)<=rc.MAX_UNPACKED,'Direct append chunk/raw cap');rc.require(shutil.disk_usage(output.parent).free>RESERVE+len(data)+16*M,'Direct append reserve before write');i=zipfile.ZipInfo(entry,(2026,1,1,0,0,0));i.compress_type=zipfile.ZIP_STORED;z.writestr(i,data);chunks[h]=dict(provider=path.relative_to(store).as_posix(),entry=entry,bytes=len(data),sha256=h);unique_raw+=len(data);return h
        for h,r in new.items():
            pieces=[];actual=hashlib.sha256();got=0
            if source_reader is None:
                with checked(store,r).open('rb')as f:
                    for data in iter(lambda:f.read(CHUNK),b''):got+=len(data);actual.update(data);pieces.append(put(data))
            else:
                # The closed-snapshot caller supplies its scanned-identity,
                # nofollow regular-file reader. Never path-open it again here.
                raw=source_reader(r);rc.require(type(raw)is bytes and len(raw)==r['bytes']and hashlib.sha256(raw).hexdigest()==h,'Pinned direct input length/digest')
                for offset in range(0,len(raw),CHUNK):
                    data=raw[offset:offset+CHUNK];got+=len(data);actual.update(data);pieces.append(put(data))
            rc.require(got==r['bytes']and actual.hexdigest()==h,'Direct append source changed');objects[h]=dict(bytes=got,sha256=h,chunks=pieces)
        if z is not None:z.close();z=None;added.append(reference(store,path))
        result=dict(prior,providers=prior['providers']+added,chunks=list(chunks.values()),objects=list(objects.values()));catalog_shape(result);rc.require(result['originals']==previous['originals'],'Frozen historical identities changed')
        raw=(json.dumps(result,indent=2)+'\n').encode();rc.require(len(raw)<=METADATA,'Appended catalog metadata cap');rc.require(directory_identity(output)==output_id,'Direct append catalog parent changed')
        with(output/'catalog.json').open('xb')as f:f.write(raw)
        with Store(store,result):pass
        rc.require(directory_identity(output)==output_id and directory_identity(output.parent)==parent_id,'Direct append output/parent changed');return result
    finally:
        if z is not None:z.close()

if __name__=='__main__':
    if not __debug__:raise RuntimeError('Optimized verification forbidden')
    p=argparse.ArgumentParser();p.add_argument('--store',type=Path,required=True);sub=p.add_subparsers(dest='action',required=True)
    b=sub.add_parser('build');b.add_argument('--originals',type=Path,required=True);b.add_argument('--output',type=Path,required=True)
    v=sub.add_parser('validate');v.add_argument('--catalog',type=Path,required=True)
    e=sub.add_parser('export');e.add_argument('--catalog',type=Path,required=True);e.add_argument('--name',required=True);e.add_argument('--output',type=Path,required=True)
    a=p.parse_args()
    try:
        if a.action=='build':c=build(a.store,read_json(a.originals.resolve()),a.output);print(json.dumps(dict(passed=True,physicalProviders=len(c['providers']),frozenOriginalIdentities=len(c['originals']),chunks=len(c['chunks']),originalBytes=c['originalBytes'])))
        elif a.action=='validate':
            with Store(a.store,read_json(a.catalog.resolve())) as r:print(json.dumps(dict(passed=True,physicalProviders=len(r.providers),frozenOriginalIdentities=len(r.originals),originalZIPBytesActuallyChecked=True)))
        else:print(json.dumps(export_one(a.store,read_json(a.catalog.resolve()),a.name,a.output)))
    except (rc.RecoveryError,OSError,ValueError,KeyError,TypeError,zipfile.BadZipFile) as e:print('Capsule failed: '+str(e),file=sys.stderr);raise SystemExit(1)
