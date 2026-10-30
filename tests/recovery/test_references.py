import copy, hashlib, json, pathlib, struct, sys, tempfile, unittest, zipfile
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[2]/'scripts'))
import recovery_references as rr

class ReferenceTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory(prefix='ofdrw-reference65-test-');self.root=pathlib.Path(self.tmp.name);self.store=self.root/'store';self.store.mkdir();self.archive=self.store/'owned.zip';self.data=b'owned original\x00\xff bytes'
        with zipfile.ZipFile(self.archive,'x',zipfile.ZIP_DEFLATED)as z:z.writestr('blobs/payload',self.data)
        self.m={'schema':1,'roots':['r'],'files':[{'root':'r','path':'a/b.bin','bytes':len(self.data),'sha256':hashlib.sha256(self.data).hexdigest(),'mode':0o644,'mtimeNS':1000000000,'archive':'owned.zip','entry':'blobs/payload'}],'archives':[rr.reference(self.store,self.archive)]}
    def tearDown(self):self.tmp.cleanup()
    def reject(self,m=None):
        with self.assertRaises((ValueError,OSError,KeyError,zipfile.BadZipFile)):rr.restore(self.store,m or self.m,self.root/'out')
        self.assertFalse((self.root/'out').exists())
    def test_actual_original_bytes_and_metadata(self):
        r=rr.restore(self.store,self.m,self.root/'out');self.assertTrue(r['passed']);p=self.root/'out/r/a/b.bin';self.assertEqual(p.read_bytes(),self.data);self.assertEqual(p.stat().st_mtime_ns,1000000000)
    def test_missing_archive(self):self.archive.unlink();self.reject()
    def test_changed_archive(self):self.archive.write_bytes(b'changed');self.reject()
    def test_schema_boolean_refused(self):self.m['schema']=True;self.reject()
    def test_timestamp_boolean_refused(self):self.m['files'][0]['mtimeNS']=True;self.reject()
    def test_wrong_member_hash(self):self.m['files'][0]['sha256']='0'*64;self.reject()
    def test_wrong_member_size(self):self.m['files'][0]['bytes']+=1;self.reject()
    def test_missing_dependency(self):self.m['archives']=[];self.reject()
    def test_missing_member(self):self.m['files'][0]['entry']='absent';self.reject()
    def test_unused_missing_dependency_before_output(self):
        self.m['archives'].append({'path':'unused.zip','bytes':0,'sha256':'0'*64});self.reject()
    def test_unused_bad_hash_before_output(self):
        other=self.store/'other.zip';other.write_bytes(self.archive.read_bytes());r=rr.reference(self.store,other);r['sha256']='0'*64;self.m['archives'].append(r);self.reject()
    def test_zero_files_still_check_dependency_before_output(self):
        self.m['files']=[];self.archive.unlink();self.reject()
    def test_duplicate_archive(self):self.m['archives']*=2;self.reject()
    def test_duplicate_path(self):self.m['files']*=2;self.reject()
    def test_file_directory_conflict(self):
        second=copy.deepcopy(self.m['files'][0]);second['path']='a';self.m['files'].append(second);self.reject()
    def test_unsafe_paths(self):
        for field,value in [('path','../escape'),('path','/abs'),('path','a\\b'),('path','a/.git/config'),('entry','../escape'),('archive','../outside')]:
            with self.subTest(field=field):
                m=copy.deepcopy(self.m);m['files'][0][field]=value;self.reject(m)
    def test_symlink_archive(self):
        renamed=self.store/'actual.zip';self.archive.rename(renamed);self.archive.symlink_to(renamed);self.reject()
    def test_output_exists_untouched(self):
        out=self.root/'out';out.write_bytes(b'sentinel')
        with self.assertRaises(ValueError):rr.restore(self.store,self.m,out)
        self.assertEqual(out.read_bytes(),b'sentinel')
    def test_output_parent_alias(self):
        alias=self.root/'alias';alias.symlink_to(self.store,target_is_directory=True)
        with self.assertRaises(ValueError):rr.restore(self.store,self.m,alias/'out')
        self.assertFalse((self.store/'out').exists())
    def test_directory_budget_before_zipfile_materialization(self):
        from unittest.mock import patch
        raw=bytearray(self.archive.read_bytes());offset=raw.rfind(b'PK\x05\x06');struct.pack_into('<L',raw,offset+12,17*1024**2);self.archive.write_bytes(raw);self.m['archives']=[rr.reference(self.store,self.archive)]
        with patch.object(rr.zipfile,'ZipFile',side_effect=AssertionError('Directory allocated before preflight')):self.reject()
    def test_crc_failure_without_output(self):
        raw=bytearray(self.archive.read_bytes())
        with zipfile.ZipFile(self.archive)as z:offset=z.start_dir
        raw[offset+16]^=0x80;self.archive.write_bytes(raw);self.m['archives']=[rr.reference(self.store,self.archive)];self.reject()
    def test_bad_modes_and_budget(self):
        for field,value in [('mode',0o444),('mode',0o4644),('bytes',128*1024**2+1),('mtimeNS',-1)]:
            with self.subTest(field=field):
                m=copy.deepcopy(self.m);m['files'][0][field]=value;self.reject(m)
    def test_duplicate_zip_members(self):
        import warnings
        with warnings.catch_warnings():
            warnings.simplefilter('ignore')
            with zipfile.ZipFile(self.archive,'a')as z:z.writestr('blobs/payload',self.data)
        self.m['archives']=[rr.reference(self.store,self.archive)];self.reject()

if __name__=='__main__':unittest.main()
