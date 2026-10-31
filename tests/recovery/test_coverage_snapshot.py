"""Counter derivation and explicit rejection of inconsistent inventory snapshots."""
from pathlib import Path
import tempfile,json,sys,unittest,copy
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'scripts'))
from coverage_snapshot import load_coverage_snapshot
class CoverageSnapshotTests(unittest.TestCase):
 def fixture(self,root):
  p=Path(root)/'docs/inventory';p.mkdir(parents=True);pin='a'*40
  files=[dict(path='a/A.java',module='a',status='Partial'),dict(path='a/B.java',module='a',status='Pending'),dict(path='b/C.java',module='b',status='Pending')]
  data={'java-main-files.json':dict(upstream_commit=pin,files=files),'modules.json':dict(upstream_commit=pin,modules=[dict(module='a',status='Partial',main_java_files=2,file_status_counts=dict(Partial=1,Pending=1)),dict(module='b',status='Pending',main_java_files=1,file_status_counts=dict(Pending=1))]),'summary.json':dict(upstream_commit=pin,counts=dict(modules=2,main_java_files=3,main_file_status_counts=dict(Partial=1,Pending=2)))}
  for n,v in data.items():(p/n).write_text(json.dumps(v))
  return p,data
 def test_actual_repository(self):
  r=load_coverage_snapshot(ROOT);j=json.loads((ROOT/'docs/inventory/summary.json').read_text())['counts'];self.assertEqual(j['modules'],r['actualModules']['total']);self.assertEqual(j['main_java_files'],r['javaMainSourceFileMappings']['total']);self.assertEqual(j['main_file_status_counts'],{k:r['javaMainSourceFileMappings'][k]for k in ['Complete','Partial','Pending']})
 def test_changed_inventory_not_hardcoded(self):
  with tempfile.TemporaryDirectory()as d:
   self.fixture(d);r=load_coverage_snapshot(d);self.assertEqual(dict(total=2,Complete=0,Partial=1,Pending=1),r['actualModules']);self.assertEqual(dict(total=3,Complete=0,Partial=1,Pending=2),r['javaMainSourceFileMappings']);self.assertEqual(3,len(r['inventorySources']))
 def test_inconsistent_and_unknown(self):
  for mode in ['summary','module','pin','status','duplicate','unsafe']:
   with self.subTest(mode=mode),tempfile.TemporaryDirectory()as d:
    p,v=self.fixture(d)
    if mode=='summary':v['summary.json']['counts']['main_java_files']=99
    if mode=='module':v['modules.json']['modules'][0]['file_status_counts']['Partial']=2
    if mode=='pin':v['modules.json']['upstream_commit']='b'*40
    if mode=='status':v['java-main-files.json']['files'][0]['status']='Done'
    if mode=='duplicate':v['java-main-files.json']['files'][1]['path']='a/A.java'
    if mode=='unsafe':v['java-main-files.json']['files'][1]['path']='../B.java'
    for n,data in v.items():(p/n).write_text(json.dumps(data))
    with self.assertRaises(ValueError):load_coverage_snapshot(d)
 def test_missing_or_duplicate_json(self):
  with tempfile.TemporaryDirectory()as d:
   p,_=self.fixture(d);(p/'summary.json').write_text('{"upstream_commit":"a","upstream_commit":"b"}')
   with self.assertRaises(ValueError):load_coverage_snapshot(d)
   (p/'summary.json').unlink()
   with self.assertRaises(ValueError):load_coverage_snapshot(d)
if __name__=='__main__':unittest.main()
