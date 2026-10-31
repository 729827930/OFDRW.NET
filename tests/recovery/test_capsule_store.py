"""MIT small real-container checks, without SDK or original-disk fallback."""
from pathlib import Path
import copy,hashlib,json,os,struct,sys,tempfile,unittest,zipfile
from unittest import mock
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'scripts'))
import capsule_store as c
import recovery_chain as rc

class Capsules(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory(prefix='ofdrw89-capsule-');self.root=Path(self.temp.name).resolve();self.old=self.root/'old';self.old.mkdir();self.saved=[]
        for n in range(3):
            p=self.old/f'{n}.zip'
            with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED) as z:z.writestr(f'payload/{n}.bin',bytes((i*73+n)%256 for i in range(12000+n)))
            self.saved.append((p,p.read_bytes()))
        self.refs=[c.reference(self.root,p)for p,_ in self.saved];self.catalog=c.build(self.root,self.refs,self.root/'capsule')
    def tearDown(self):self.temp.cleanup()
    def bad(self,value):
        with self.assertRaises((rc.RecoveryError,ValueError,KeyError,zipfile.BadZipFile)):
            with c.Store(self.root,value):pass
    def test_exact_without_originals_seek_and_inner_crc(self):
        for p,_ in self.saved:p.unlink()
        with c.Store(self.root,self.catalog) as store:
            for (p,data),r in zip(self.saved,self.refs):
                with store.original(r) as f:
                    self.assertEqual(f.read(len(data)),data);f.seek(-22,2);self.assertEqual(f.read(),data[-22:]);f.seek(0)
                    index,total=rc.zip_index(f);self.assertEqual(len(index),1);self.assertGreater(total,10000)
            self.assertEqual(store.active,0)
    def test_actual_export_and_exclusive_target(self):
        out=self.root/'original.zip';v=c.export_one(self.root,self.catalog,self.refs[1]['path'],out);self.assertTrue(v['passed']);self.assertEqual(out.read_bytes(),self.saved[1][1])
        with self.assertRaises(rc.RecoveryError):c.export_one(self.root,self.catalog,self.refs[1]['path'],out)
    def test_missing_provider_does_not_fall_back_to_original(self):
        (self.root/self.catalog['providers'][0]['path']).unlink();self.bad(self.catalog);self.assertTrue(self.saved[0][0].is_file())
    def test_corrupt_provider_fails_before_export(self):
        p=self.root/self.catalog['providers'][0]['path'];raw=bytearray(p.read_bytes());raw[70]^=4;p.write_bytes(raw);self.bad(self.catalog)
        target=self.root/'not-created.zip'
        with self.assertRaises(rc.RecoveryError):c.export_one(self.root,self.catalog,self.refs[0]['path'],target)
        self.assertFalse(target.exists())
    def test_original_identity_digest_is_checked(self):
        v=copy.deepcopy(self.catalog);v['originals'][0]['file']['sha256']='0'*64;self.bad(v)
    def test_chunk_digest_and_missing_chunk(self):
        for key in ['bytes','sha256']:
            v=copy.deepcopy(self.catalog);v['chunks'][0][key]=1 if key=='bytes'else'0'*64;self.bad(v)
        v=copy.deepcopy(self.catalog);v['originals'][0]['chunks']=['f'*64];self.bad(v)
    def test_duplicate_and_unsafe_identifiers(self):
        for name in ['providers','chunks','originals']:
            v=copy.deepcopy(self.catalog);v[name].append(v[name][0]);self.bad(v)
        for path in ['../x.zip','/x.zip','a\\b.zip','a/.git/b.zip','x:y','a//b','a/./b']:
            v=copy.deepcopy(self.catalog);v['originals'][0]['file']['path']=path;self.bad(v)
    def test_extra_fields_bool_counts_and_recursive_recipes(self):
        v=copy.deepcopy(self.catalog);v['surprise']=0;self.bad(v)
        v=copy.deepcopy(self.catalog);v['schema']=True;self.bad(v)
        v=copy.deepcopy(self.catalog);v['originals'][0]['chunks']=[dict(original='old/1.zip')];self.bad(v)
        v=copy.deepcopy(self.catalog);v['chunks'][0]['bytes']=True;self.bad(v)
    def test_cap_metadata_refuses_without_allocating_large_files(self):
        for f in [lambda v:v.update(originalBytes=rc.MAX_UNPACKED+1),lambda v:v['originals'][0]['file'].update(bytes=c.PROVIDER+1),lambda v:v['chunks'][0].update(bytes=c.CHUNK+1)]:
            v=copy.deepcopy(self.catalog);f(v);self.bad(v)
        v=copy.deepcopy(self.catalog);v['originals']*=43;self.bad(v)
    def test_unknown_original_cannot_open_disk(self):
        with c.Store(self.root,self.catalog) as s:
            with self.assertRaises(rc.RecoveryError):s.view('old/unknown.zip')
            r=copy.deepcopy(self.refs[0]);r['sha256']='0'*64
            with self.assertRaises(rc.RecoveryError):s.original(r)
            self.assertEqual(s.active,0)
    def test_view_seek_and_work_budget_does_not_reset(self):
        with c.Store(self.root,self.catalog) as s:
            with s.view(self.refs[0]['path']) as f:
                for n,w in [(-1,0),(1,2),(0,3),(True,0),(0,True)]:
                    with self.assertRaises(rc.RecoveryError):f.seek(n,w)
                with self.assertRaises(rc.RecoveryError):f.read(c.CHUNK+1)
                s.work_cap=s.work+f.length
                self.assertEqual(len(f.read(f.length)),f.length);f.seek(0)
                with self.assertRaises(rc.RecoveryError):f.read(1)
    def test_open_view_budget_and_close(self):
        with c.Store(self.root,self.catalog) as s:
            views=[s.view(self.refs[0]['path'])for _ in range(c.COUNT)]
            try:
                with self.assertRaises(rc.RecoveryError):s.view(self.refs[0]['path'])
            finally:
                for f in views:f.close()
            self.assertEqual(s.active,0)
    def test_json_duplicate_keys(self):
        p=self.root/'duplicate.json';p.write_text('{"schema":1,"schema":1}')
        with self.assertRaises(rc.RecoveryError):c.read_json(p)
    def test_direct_objects_do_not_mint_historical_identities(self):
        inputs=[];data=[b'ordinary new evidence',b'',b'ordinary new evidence']
        for n,raw in enumerate(data):
            p=self.root/f'direct-{n}.bin';p.write_bytes(raw);inputs.append(c.reference(self.root,p))
        v=c.build(self.root,self.refs,self.root/'with-direct',inputs)
        self.assertEqual(len(v['originals']),3);self.assertEqual(len(v['objects']),2)
        for p,_ in self.saved:p.unlink()
        for r in inputs:(self.root/r['path']).unlink()
        with c.Store(self.root,v)as s:
            for raw in data:
                with s.direct(hashlib.sha256(raw).hexdigest())as f:self.assertEqual(f.read(),raw)
        bad=copy.deepcopy(v);bad['objects'][0]['sha256']='0'*64;self.bad(bad)
    def test_extra_provider_payload_even_when_outer_hash_is_updated(self):
        v=copy.deepcopy(self.catalog);p=self.root/v['providers'][0]['path']
        with zipfile.ZipFile(p,'a')as z:z.writestr('unlisted',b'extra')
        v['providers'][0]=c.reference(self.root,p);self.bad(v)
    def test_builder_outside_store_refuses_before_any_output(self):
        outside=self.root.parent/(self.root.name+'-outside')
        with self.assertRaises(rc.RecoveryError):c.build(self.root,self.refs,outside)
        self.assertFalse(outside.exists())
    def test_builder_parent_replacement_during_preflight(self):
        parent=self.root/'provider-parent';parent.mkdir();real_checked=c.checked;moved=False
        def checked(root,r):
            nonlocal moved
            p=real_checked(root,r)
            if not moved:parent.rename(self.root/'original-parent');parent.mkdir();moved=True
            return p
        with mock.patch.object(c,'checked',checked):
            with self.assertRaisesRegex(rc.RecoveryError,'parent/output changed'):c.build(self.root,self.refs,parent/'output')
        self.assertFalse((parent/'output').exists());self.assertEqual(list(parent.iterdir()),[])
    def test_catalog_unreferenced_objects_and_path_prefix_conflict(self):
        v=copy.deepcopy(self.catalog);v['originals']=v['originals'][1:];v['originalBytes']=sum(x['file']['bytes']for x in v['originals']);self.bad(v)
        v=copy.deepcopy(self.catalog);v['originals'][0]['file']['path']='old';self.bad(v)
    def test_provider_mutation_at_close_and_no_resource_leak(self):
        s=c.Store(self.root,self.catalog);p=self.root/self.catalog['providers'][0]['path'];p.write_bytes(p.read_bytes()+b'x')
        with self.assertRaises(rc.RecoveryError):s.close()
        self.assertFalse(s.files);self.assertTrue(s.closed)
    def test_surviving_view_cannot_use_reused_closed_owner_fds(self):
        s=c.Store(self.root,self.catalog);v=s.view(self.refs[0]['path'])
        with self.assertRaises(rc.RecoveryError):s.close()
        p=self.root/'unrelated-owned-fixture';p.write_bytes(b'UNRELATED')
        with p.open('rb')as unrelated:
            for action in[lambda:v.read(1),lambda:v.open('rb'),lambda:v.seek(0),lambda:v.tell(),lambda:v.stat()]:
                with self.assertRaises(rc.RecoveryError):action()
            self.assertEqual(unrelated.read(),b'UNRELATED')
        v.close();self.assertEqual(s.active,0);self.assertFalse(s.files)
    def test_combined_direct_recipe_raw_domain_before_file_access(self):
        v=copy.deepcopy(self.catalog);h='d'*64;entry=dict(provider=v['providers'][0]['path'],entry='chunks/'+h,bytes=c.CHUNK,sha256=h);v['chunks'].append(entry)
        v['objects']=[dict(bytes=128*c.M,sha256=hashlib.sha256(str(n).encode()).hexdigest(),chunks=[h,h])for n in range(17)]
        with self.assertRaisesRegex(rc.RecoveryError,'Combined original/direct recipe byte domain'):c.catalog_shape(v)
    def test_fixed_chunks_multiple_providers_byte_exact(self):
        oldchunk,oldprovider=c.CHUNK,c.PROVIDER
        try:
            c.CHUNK=131072;c.PROVIDER=400000;refs=[];saved={}
            for n in range(5):
                p=self.old/f'large{n}.zip'
                with zipfile.ZipFile(p,'x',zipfile.ZIP_STORED) as z:z.writestr('a.bin',bytes((i*13+n)%256 for i in range(369000)))
                refs.append(c.reference(self.root,p));saved[p.relative_to(self.root).as_posix()]=p.read_bytes()
            v=c.build(self.root,refs,self.root/'many');self.assertGreater(len(v['providers']),1)
            with c.Store(self.root,v) as s:
                for name,data in saved.items():
                    with s.view(name) as f:
                        f.seek(131064);self.assertEqual(f.read(60),data[131064:131124]);f.seek(0);parts=[]
                        while piece:=f.read(10000):parts.append(piece)
                        self.assertEqual(b''.join(parts),data)
        finally:c.CHUNK,c.PROVIDER=oldchunk,oldprovider

if __name__=='__main__':unittest.main()
