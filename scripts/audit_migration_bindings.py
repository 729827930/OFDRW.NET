#!/usr/bin/env python3
"""Check inventory cardinality and concrete source/evidence references, not API parity or completion percentages."""
import argparse, collections, hashlib, json, pathlib
p=argparse.ArgumentParser();p.add_argument('--output',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent
j=json.loads((root/'docs/inventory/java-main-files.json').read_text());items=[];errors=[]
for row in j['files']:
    if row['status']!='Partial':continue
    target=root/row['target'];issues=[]
    if not target.is_file():issues.append('missing target '+str(target))
    else:
        for symbol in row.get('target_symbols',[]):
            if symbol.split('.')[-1] not in target.read_text():issues.append('missing target member spelling '+symbol)
    evidence=row.get('evidence',[])
    if not evidence:issues.append('missing evidence')
    for entry in evidence:
        refs=[{'path':path.strip()}for path in entry.split(';')]if isinstance(entry,str)else[entry]
        for ref in refs:
            path=root/ref['path']
            if not path.is_file():issues.append('missing evidence '+str(path))
            else:
                for function in ref.get('test_functions',[]):
                    if function not in path.read_text():issues.append('missing named test/helper '+function)
    if issues:errors.append({'path':row['path'],'issues':issues})
    items.append({'path':row['path'],'target':row['target'],'targetSHA256':hashlib.sha256(target.read_bytes()).hexdigest()if target.is_file()else None,'evidence':evidence,'remainingScope':row.get('notes')})
report={'upstreamCommit':j['upstream_commit'],'counts':dict(collections.Counter(r['status']for r in j['files'])),'mainFiles':len(j['files']),'scope':'Concrete target/member-spelling/evidence references and bounded remaining-scope notes (qualified symbol member names are checked, not a C# semantic binding); existence alone does not prove behavior or full API parity. Functional acceptance and independent review remain separate.','partialBindings':items,'errors':errors,'passed':not errors}
a.output.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'counts':report['counts'],'errors':errors}));raise SystemExit(bool(errors))
