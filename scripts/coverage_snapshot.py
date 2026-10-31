"""Inventory counts derived from actual generated rows, never an API completion metric."""
from pathlib import Path,PurePosixPath
from collections import Counter,defaultdict
import hashlib,json,re
STATUSES=('Complete','Partial','Pending')
def _pairs(rows):
 out={}
 for k,v in rows:
  if k in out:raise ValueError('Duplicate inventory JSON key: '+k)
  out[k]=v
 return out

def load_coverage_snapshot(source_root):
 root=Path(source_root).resolve();values={};proof=[]
 for name in ['java-main-files.json','modules.json','summary.json']:
  p=root/'docs/inventory'/name
  if p.is_symlink()or not p.is_file()or p.resolve()!=p or p.stat().st_size>16*1024*1024:raise ValueError('Missing/unsafe/excessive inventory '+name)
  with p.open('rb')as f:raw=f.read(16*1024*1024+1)
  if len(raw)>16*1024*1024:raise ValueError('Inventory read byte limit')
  values[name]=json.loads(raw,object_pairs_hook=_pairs);proof.append(dict(sourceFile='docs/inventory/'+name,bytes=len(raw),sha256=hashlib.sha256(raw).hexdigest()))
 pins={v.get('upstream_commit')for v in values.values()}
 if len(pins)!=1 or not re.fullmatch('[0-9a-f]{40}',next(iter(pins))or''):raise ValueError('Inventory upstream pin mismatch')
 files=values['java-main-files.json']['files'];modules=values['modules.json']['modules'];summary=values['summary.json']['counts']
 if not isinstance(files,list)or not 0<len(files)<=10000 or not isinstance(modules,list)or not 0<len(modules)<=64:raise ValueError('Inventory cardinality limit')
 names=set();module_counts=Counter();by_module={};per_module=defaultdict(Counter)
 for row in modules:
  name=row['module'];status=row['status']
  if not isinstance(name,str)or not name or name in names or status not in STATUSES:raise ValueError('Invalid/duplicate inventory module or status')
  names.add(name);by_module[name]=row;module_counts[status]+=1
 paths=set();file_counts=Counter()
 for row in files:
  path=row['path'];module=row['module'];status=row['status']
  if not isinstance(path,str)or not path or PurePosixPath(path).is_absolute()or any(p in ['.','..','']for p in path.split('/'))or '\\'in path or path in paths or module not in names or status not in STATUSES:raise ValueError('Invalid/duplicate inventory file/module/status')
  paths.add(path);file_counts[status]+=1;per_module[module][status]+=1
 def normalized(counts):
  if not isinstance(counts,dict)or any(k not in STATUSES or type(v)is not int or v<0 for k,v in counts.items()):raise ValueError('Invalid count status/value')
  return {s:counts.get(s,0)for s in STATUSES}
 for module,row in by_module.items():
  if row['main_java_files']!=sum(per_module[module].values())or normalized(row['file_status_counts'])!=normalized(per_module[module]):raise ValueError('Per-module file count mismatch')
 if summary['modules']!=len(modules)or summary['main_java_files']!=len(files)or normalized(summary['main_file_status_counts'])!=normalized(file_counts):raise ValueError('Summary disagrees with actual inventory rows')
 return dict(actualModules=dict(total=len(modules),**normalized(module_counts)),javaMainSourceFileMappings=dict(total=len(files),**normalized(file_counts)),upstreamCommit=next(iter(pins)),inventorySources=proof,scope='Actual inventory row/status counts, not API parity, full module completion or completion percentage')
