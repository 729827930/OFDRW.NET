#!/usr/bin/env python3
"""Create new local immutable components; does not publish or mark runtime acceptance."""
import argparse,pathlib,json,os,re,tempfile,zipfile,shutil,stat
import recovery_chain as rc

def create(project,store,parent,checkpoint_id,evidence_root,scratch_root=None):
 project=pathlib.Path(project).resolve(strict=True);store=pathlib.Path(store).resolve(strict=True);evidence_root=pathlib.Path(evidence_root).resolve(strict=True)
 rc.require(re.fullmatch('[a-z0-9][a-z0-9_-]{0,63}',checkpoint_id)is not None,'Invalid checkpoint ID')
 rc.require(not rc.git(['status','--porcelain'],project),'Commit the reviewed source before packaging')
 parent_file=rc.file_path(store,parent);parent_size=parent_file.stat().st_size;parent_hash=rc.digest_file(parent_file,rc.MAX_METADATA)
 parent_report=rc.restore(store,parent,scratch_root=scratch_root)
 rc.require(parent_file.stat().st_size==parent_size and rc.digest_file(parent_file,parent_size)==parent_hash,'Parent descriptor changed during verification')
 head=rc.git(['rev-parse','HEAD'],project).decode().strip();tree=rc.git(['rev-parse','HEAD^{tree}'],project).decode().strip()
 rc.git(['merge-base','--is-ancestor',parent_report['commit'],head],project)
 directory=store/'checkpoints';rc.require(not directory.is_symlink(),'Checkpoint directory symlink')
 if directory.exists():rc.require(directory.is_dir(),'Checkpoint parent is not a directory')
 output=directory/checkpoint_id;rc.require(not output.exists()and not output.is_symlink(),'Checkpoint already exists; immutable components cannot be overwritten')
 files=[];total=0
 for folder,dirs,names in os.walk(evidence_root,followlinks=False):
  for d in dirs:rc.require(not(pathlib.Path(folder)/d).is_symlink(),'Evidence directory symlink')
  for n in names:
   f=pathlib.Path(folder)/n;rc.require(f.is_file()and not f.is_symlink(),'Nonregular evidence input');relative=f.relative_to(evidence_root).as_posix();rc.relative(relative)
   size=f.stat().st_size;total+=size;rc.require(size<=4*rc.M and total<=16*rc.M and len(files)<2048,'New evidence input budget exceeded')
   files.append((f,checkpoint_id+'/'+relative,size,rc.digest_file(f,size)))
 rc.require(files,'Empty new evidence');rc.path_closure([n for _,n,_,_ in files])
 with tempfile.TemporaryDirectory(prefix='ofdrw-increment-',dir=scratch_root)as temp:
  temp=pathlib.Path(temp);bundle=temp/'source.bundle';rc.git(['bundle','create',bundle,'--all'],project);rc.git(['bundle','verify',bundle],project);rc.require(bundle.stat().st_size<=10*rc.M,'Full source bundle budget exceeded')
  archive=temp/'evidence.zip'
  with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED)as z:
   for f,name,size,h in sorted(files,key=lambda e:e[1]):
    rc.require(f.stat().st_size==size,'Evidence changed while packaging')
    info=zipfile.ZipInfo(name,date_time=(2026,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED
    flags=os.O_RDONLY|getattr(os,'O_NOFOLLOW',0)|getattr(os,'O_NONBLOCK',0);got=0;digest=__import__('hashlib').sha256()
    with os.fdopen(os.open(f,flags),'rb')as src,z.open(info,'w')as dst:
     rc.require(stat.S_ISREG(os.fstat(src.fileno()).st_mode),'Nonregular evidence while copying')
     for chunk in iter(lambda:src.read(rc.M),b''):
      got+=len(chunk);rc.require(got<=size,'Evidence grew during copy');digest.update(chunk);dst.write(chunk)
    rc.require(got==size and digest.hexdigest()==h,'Evidence changed while packaging')
  entries=[{'path':name,'bytes':size,'sha256':h}for _,name,size,h in sorted(files,key=lambda e:e[1])];rc.zip_index(archive,entries)
  def file_ref(p,name):return{'path':'checkpoints/'+checkpoint_id+'/'+name,'bytes':p.stat().st_size,'sha256':rc.digest_file(p)}
  rc.require(rc.git(['rev-parse','HEAD'],project).decode().strip()==head and not rc.git(['status','--porcelain'],project),'Source changed during packaging')
  heads=rc.git(['bundle','list-heads',bundle],project).decode().splitlines();rc.require(head+' HEAD'in heads,'Bundle HEAD differs from source snapshot')
  rc.require(parent_file.stat().st_size==parent_size and rc.digest_file(parent_file,parent_size)==parent_hash,'Parent descriptor changed during packaging')
  manifest={'schema':1,'kind':'increment','id':checkpoint_id,'parent':{'path':parent,'bytes':parent_size,'sha256':parent_hash},'source':{'file':file_ref(bundle,'source.bundle'),'commit':head,'tree':tree,'trackedFiles':len(list(filter(None,rc.git(['ls-tree','-rz','--name-only',head],project).split(b'\0'))))},'evidence':{'file':file_ref(archive,'evidence.zip'),'entries':entries}}
  data=(json.dumps(manifest,indent=2)+'\n').encode();rc.require(len(data)<=rc.MAX_METADATA,'Checkpoint metadata budget exceeded');needed=bundle.stat().st_size+archive.stat().st_size+2*len(data);rc.require(needed<=32*rc.M,'Increment package exceeds32MiB planning bound; preserve evidence and reassess capacity')
  v=os.statvfs(store);rc.require(v.f_bavail*v.f_frsize>=needed+128*rc.M,'Insufficient persistent capacity with128MiB reserve')
  rc.require(not directory.is_symlink(),'Checkpoint parent changed to symlink')
  if not directory.exists():directory.mkdir()
  rc.require(directory.is_dir()and not directory.is_symlink(),'Unsafe checkpoint parent')
  output.mkdir()
  for p,entry in[(bundle,manifest['source']['file']),(archive,manifest['evidence']['file'])]:
   rc.checked_copy(temp,{'path':p.name,'bytes':entry['bytes'],'sha256':entry['sha256']},output/p.name)
  with(output/'checkpoint.pending.json').open('xb')as f:f.write(data)
 pending='checkpoints/'+checkpoint_id+'/checkpoint.pending.json';proof=rc.restore(store,pending,scratch_root=scratch_root)
 with(output/'checkpoint.json').open('xb')as f:f.write(data)
 checkpoint='checkpoints/'+checkpoint_id+'/checkpoint.json'
 return{'checkpoint':checkpoint,'checkpointSHA256':rc.digest_file(output/'checkpoint.json'),'newPersistentComponentBytes':needed,'immutablePreparationDescriptorRetained':True,'evidencePayloads':len(entries),'newEvidenceRawBytes':total,'integrityVerified':proof['integrityVerified'],'runtimeRegressionExecuted':False,'parent':parent,'commit':head,'tree':tree}

if __name__=='__main__':
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--project',required=True);p.add_argument('--store',required=True);p.add_argument('--parent',required=True);p.add_argument('--id',required=True);p.add_argument('--evidence-root',required=True);p.add_argument('--scratch-root');a=p.parse_args()
 try:print(json.dumps(create(a.project,a.store,a.parent,a.id,a.evidence_root,a.scratch_root)));raise SystemExit(0)
 except (rc.RecoveryError,OSError,ValueError,RuntimeError)as e:print('Increment refused: '+str(e),file=__import__('sys').stderr);raise SystemExit(1)
