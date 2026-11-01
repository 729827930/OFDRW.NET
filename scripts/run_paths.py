"""Explicit run namespaces; never find or silently reuse an older workspace."""
from pathlib import Path
import json,os
import capsule_store as cap

def expected_paths(store,batch):
    store=Path(store).resolve(strict=True)
    if type(batch)is not int or not 1<=batch<=9999:raise ValueError('Invalid run number')
    return dict(store=str(store),local=str(store/f'local-increment-{batch}'),checkpoint=str(store/f'checkpoints/capsule-{batch}'),temporary=f'/tmp/ofdrw-increment{batch}',functional=str(store/f'restore-work-{batch}'),draftTemporary=str(store/f'local-increment-{batch}/draft-temporary'))

def validate(plan,store,batch,*,closed=()):
    if set(plan)!= {'schema','batch','paths','identities'}or plan['schema']!=1 or plan['batch']!=batch or plan['paths']!=expected_paths(store,batch):raise ValueError('Run path namespace mismatch')
    if set(plan['identities'])!={'local','checkpoint','temporary','draftTemporary'}:raise ValueError('Run identity set mismatch')
    if set(closed)-{'temporary','draftTemporary'}:raise ValueError('Unexpected closed role')
    for role,identity in plan['identities'].items():
        p=Path(plan['paths'][role])
        if role in closed:
            if p.exists()or p.is_symlink():raise ValueError('Closed run root unexpectedly exists')
        elif list(cap.directory_identity(p))!=identity:raise ValueError('Run root identity changed')
    return plan

def create(store,batch):
    from contextlib import ExitStack
    import fd_tree
    paths=expected_paths(store,batch);store=Path(paths['store']);checkpoints=store/'checkpoints';tmp=Path('/tmp');parents={store:cap.directory_identity(store),checkpoints:cap.directory_identity(checkpoints),tmp:cap.directory_identity(tmp)}
    with ExitStack()as scope:
        fds={};created={}
        for p,iid in parents.items():
            fd=os.open(p,fd_tree.FLAGS);scope.callback(os.close,fd)
            if fd_tree.identity(fd)!=iid:raise ValueError('Run creation parent changed')
            fds[p]=fd
        def stable():
            for p,iid in parents.items():
                if cap.directory_identity(p)!=iid or fd_tree.identity(fds[p])!=iid:raise ValueError('Run creation namespace changed')
            for p,iid in created.items():
                if cap.directory_identity(p)!=iid:raise ValueError('New run root detached')
        stable()
        for role in ['local','checkpoint','temporary','functional']:
            p=Path(paths[role])
            if p.exists()or p.is_symlink():raise ValueError('Run destination already exists')
        for role,parent in [('local',store),('checkpoint',checkpoints),('temporary',tmp)]:
            stable();os.mkdir(Path(paths[role]).name,0o700,dir_fd=fds[parent]);n=os.stat(Path(paths[role]).name,dir_fd=fds[parent],follow_symlinks=False);created[Path(paths[role])]=(n.st_dev,n.st_ino)
        local=Path(paths['local']);checkpoint=Path(paths['checkpoint']);lfd=os.open(local.name,fd_tree.FLAGS,dir_fd=fds[store]);scope.callback(os.close,lfd);cfd=os.open(checkpoint.name,fd_tree.FLAGS,dir_fd=fds[checkpoints]);scope.callback(os.close,cfd);li=fd_tree.identity(lfd);ci=fd_tree.identity(cfd)
        stable()
        if cap.directory_identity(local)!=li or cap.directory_identity(checkpoint)!=ci:raise ValueError('New run roots replaced')
        os.mkdir('draft-temporary',0o700,dir_fd=lfd);n=os.stat('draft-temporary',dir_fd=lfd,follow_symlinks=False);created[Path(paths['draftTemporary'])]=(n.st_dev,n.st_ino);stable();os.mkdir('delivery',0o700,dir_fd=cfd);os.mkdir('independent',0o700,dir_fd=lfd)
        plan=dict(schema=1,batch=batch,paths=paths,identities={r:list(cap.directory_identity(Path(paths[r])))for r in ['local','checkpoint','temporary','draftTemporary']});validate(plan,store,batch);stable()
        fd=os.open('run-plan.json',os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600,dir_fd=lfd)
        with os.fdopen(fd,'w')as f:
            json.dump(plan,f,indent=2);f.write('\n');f.flush();os.fsync(f.fileno());n=os.stat('run-plan.json',dir_fd=lfd,follow_symlinks=False)
            if(n.st_dev,n.st_ino)!=(os.fstat(f.fileno()).st_dev,os.fstat(f.fileno()).st_ino):raise ValueError('New plan output replaced')
        stable();validate(plan,store,batch);os.fsync(lfd);return plan
