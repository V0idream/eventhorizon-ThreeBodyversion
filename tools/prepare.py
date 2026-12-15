"""Offline source restoration for ThreeBody Event Horizon 1.0.
No downloads or external commands. Only verified inputs are copied; existing files are never overwritten.
"""
from __future__ import annotations
import argparse,hashlib,json,os,stat,sys
from pathlib import Path,PurePosixPath
ROOT=Path(__file__).resolve().parents[1]
UPSTREAM={'main':'7989912d6437cff244aa6d38ec1c31d0fc64b8bd','modules':'58cfe74220b47ddd9ac728e22adc2283058fecdf'}

def require(ok,msg):
    if not ok:raise ValueError(msg)

def child(root,name):
    key=PurePosixPath(name)
    require(name and not key.is_absolute() and key.as_posix()==name and '..'not in key.parts and not any(c in name for c in ':\\\n\r\t*?"<>|') and not any(x.startswith('.git')for x in key.parts),'Unsafe input: '+name)
    p=root
    for part in key.parts:
        p=p/part
        if not os.path.lexists(p):continue
        st=p.lstat()
        require(not stat.S_ISLNK(st.st_mode) and not (getattr(st,'st_file_attributes',0)&0x400),'Links or junctions not accepted: '+name)
    require(p.resolve()==p and p.is_relative_to(root),'Wrong root: '+name)
    return p

def read_checked(p,r):
    require(p.is_file() and p.stat().st_size==r['bytes'],'Missing or wrong size: '+str(p))
    data=p.read_bytes()
    require(hashlib.sha256(data).hexdigest()==r['sha256'],'Different bytes: '+str(p))
    if 'git' in r:
        require(hashlib.sha1(b'blob '+str(len(data)).encode()+b'\0'+data).hexdigest()==r['git'],'Wrong Git object: '+str(p))
    return data

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--main',type=Path,help='Root extracted from event-horizon-main at '+UPSTREAM['main'])
    parser.add_argument('--modules',type=Path,help='Root extracted from event-horizon-modules at '+UPSTREAM['modules'])
    parser.add_argument('--verify-only',action='store_true',help='Check all files but do not copy. Pending must equal zero before opening Unity.')
    args=parser.parse_args()
    roots={k:getattr(args,k).resolve(strict=True) for k in UPSTREAM if getattr(args,k)}
    for d in roots.values():require(d.is_dir()and d!=ROOT and not d.is_relative_to(ROOT),'Point to independent upstream roots')
    plan=json.loads(child(ROOT,'tools/inputs-1.0.json').read_bytes())
    require(plan['upstream']==UPSTREAM and plan['version']=='1.0'and plan['versionCode']==140111 and plan['build']==2032,'Wrong source index')
    require(not set(plan['project']).intersection(plan['restore']),'Unexpected source overlap')
    for bad in ('Assets/SimpleZip','Assets/SimpleZip.meta','Assets/Modules/Database/Plugins/eToile','Assets/Modules/Database/Plugins/eToile.meta','Assets/Fonts/Bicubik.otf','Assets/Fonts/Hyperspace Bold.ttf','Assets/Modules/Database/.Editor'):
        require(not os.path.lexists(child(ROOT,bad)),'Obsolete input: '+bad)
    for name,r in plan['project'].items():read_checked(child(ROOT,name),r)
    pending=[]
    for name,r in plan['restore'].items():
        require(name.startswith('Assets/')and not name.lower().endswith(('.exe','.bat','.cmd','.ps1','.py','.apk','.exe.meta')),'Not an import input: '+name)
        dst=child(ROOT,name)
        if dst.exists():
            read_checked(dst,r)
            continue
        if r['kind']=='upstream':
            key=r['repository']
            require(key in UPSTREAM and key in roots,'Provide --'+key+' from the revision listed in BUILD.md')
            require(name.lower().endswith(('.jpg','.png','.psd','.ttf','.dll','.aar'))and 'git'in r,'Invalid upstream type')
            src=child(roots[key],r['from'])
        elif r['kind']=='template':
            require(r['from']=='BuildSupport/'+name.removeprefix('Assets/')+'.in','Invalid template path')
            src=child(ROOT,r['from'])
        else: raise ValueError('Unexpected prerequisite')
        read_checked(src,r)
        pending.append((src,dst,r))
    count=len(pending)
    if not args.verify_only:
        for src,dst,r in pending:
            dst.parent.mkdir(parents=True,exist_ok=True)
            require(child(ROOT,dst.relative_to(ROOT).as_posix())==dst,'Destination moved')
            with dst.open('xb')as f:f.write(read_checked(src,r))
            read_checked(dst,r)
    print('Source files verified:',len(plan['project']),'inputs:',len(plan['restore']))
    print('Pending (dry run):'if args.verify_only else 'Restored:',count)
    print('No download, overwrite or Unity launch occurred.')
if __name__=='__main__':
    try:main()
    except (OSError,ValueError,KeyError,TypeError)as error:
        print('Preflight stopped:',error,file=sys.stderr);sys.exit(2)
