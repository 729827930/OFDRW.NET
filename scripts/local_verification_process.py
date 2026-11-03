"""Bounded local verification processes, independent of historical recovery carriers.

Only an exact child created here may be terminated on timeout/reserve failure.
No process discovery, group killing, certificate/auth action or remote access.
An interrupted child never establishes descendant closure: preserve its workspace.
"""
import shutil,subprocess,threading,time
M=1024**2;RESERVE=128*M

class Sampler:
    def __init__(self,persistent,temporary):
        self.persistent=persistent;self.temporary=temporary;self.stop=threading.Event()
        self.count=0;self.minimumP=self.minimumT=2**63;self.maxGap=0.;self.last=None;self.violation=None
    def sample(self):
        now=time.monotonic();p=shutil.disk_usage(self.persistent).free;t=shutil.disk_usage(self.temporary).free
        self.count+=1;self.minimumP=min(self.minimumP,p);self.minimumT=min(self.minimumT,t)
        if self.last is not None:self.maxGap=max(self.maxGap,now-self.last)
        self.last=now
        if min(p,t)<=RESERVE:self.violation='Observed global filesystem reserve breach'
    def loop(self):
        try:
            while not self.stop.wait(.01):self.sample()
        except BaseException as e:self.violation='Filesystem sampler failed: '+type(e).__name__
    def __enter__(self):
        self.sample();self.thread=threading.Thread(target=self.loop);self.thread.start();return self
    def __exit__(self,*_):
        self.stop.set();self.thread.join();self.sample()
    def report(self):
        return dict(minimumObservedPersistentFreeBytes=self.minimumP,minimumObservedTemporaryFreeBytes=self.minimumT,
                    samples=self.count,requestedSampleIntervalSeconds=.01,maximumObservedSampleGapSeconds=self.maxGap,
                    sampledNotContinuousPeak=True,globalFilesystemNotExclusiveAttribution=True,reserveViolation=self.violation)

class ManagedInterruption(RuntimeError):
    def __init__(self,result):
        self.result=result
        super().__init__('Known child interrupted; descendant closure uncertain; preserve all phase roots.')

def run(command,*,cwd,env,pass_fds=(),timeout=1800,persistent_root='/workspace',temporary_root='/tmp'):
    began=time.monotonic();interrupted=False
    with Sampler(persistent_root,temporary_root)as sampler:
        assert sampler.violation is None,'Reserve failure before child creation'
        child=subprocess.Popen(command,cwd=cwd,env=env,pass_fds=pass_fds,stdout=subprocess.PIPE,stderr=subprocess.PIPE,start_new_session=True)
        while True:
            try:stdout,stderr=child.communicate(timeout=.05);break
            except subprocess.TimeoutExpired:
                if sampler.violation or time.monotonic()-began>timeout:
                    interrupted=True;child.terminate()
                    try:stdout,stderr=child.communicate(timeout=10)
                    except subprocess.TimeoutExpired:child.kill();stdout,stderr=child.communicate(timeout=30)
                    break
    result=dict(returncode=child.returncode,stdout=stdout,stderr=stderr,measurement=sampler.report(),
                elapsedSeconds=time.monotonic()-began,interruptedManagedLifecycle=interrupted)
    if interrupted:raise ManagedInterruption(result)
    assert len(stdout)+len(stderr)<2*M,'Managed log byte budget'
    assert sampler.violation is None
    return result
