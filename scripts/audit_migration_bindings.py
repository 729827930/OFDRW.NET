#!/usr/bin/env python3
"""Check inventory cardinality and concrete source/evidence references, not API parity or completion percentages."""
import argparse, collections, hashlib, json, pathlib, re
p=argparse.ArgumentParser();p.add_argument('--output',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent
j=json.loads((root/'docs/inventory/java-main-files.json').read_text(encoding='utf-8'));items=[];errors=[]
for row in j['files']:
    if row['status']!='Partial':continue
    issues=[];target_names=[]
    # Inventory targets may name multiple real files, separated by semicolons.
    # A member of a partial class can live in any explicitly recorded target.
    for value in row['target'] if isinstance(row['target'],list) else [row['target']]:
        for name in (value or '').split(';'):
            name=name.strip()
            if name and name not in target_names:target_names.append(name)
    if not target_names:issues.append('missing target declaration')
    texts={};target_hashes={}
    for name in target_names:
        target=root/name
        if not target.is_file():issues.append('missing target '+str(target))
        else:
            texts[name]=target.read_text(encoding='utf-8')
            target_hashes[name]=hashlib.sha256(target.read_bytes()).hexdigest()
    symbol_matches={}
    for symbol in row.get('target_symbols',[]):
        member=symbol.split('.')[-1]
        pattern=r'\b'+re.escape(member)+r'\b'
        matches=[name for name,text in texts.items() if re.search(pattern,text)]
        symbol_matches[symbol]=matches
        if not matches:issues.append('missing target member spelling '+symbol+' across declared targets')
    evidence=row.get('evidence',[])
    if not evidence:issues.append('missing evidence')
    for entry in evidence:
        refs=[{'path':path.strip()}for path in entry.split(';')]if isinstance(entry,str)else[entry]
        for ref in refs:
            path=root/ref['path']
            if not path.is_file():issues.append('missing evidence '+str(path))
            else:
                for function in ref.get('test_functions',[]):
                    if function not in path.read_text(encoding='utf-8'):issues.append('missing named test/helper '+function)
    if issues:errors.append({'path':row['path'],'issues':issues})
    items.append({'path':row['path'],'target':row['target'],'targets':target_names,'targetSHA256':next(iter(target_hashes.values()))if len(target_names)==1 and target_hashes else None,'targetSHA256ByPath':target_hashes,'symbolMatches':symbol_matches,'evidence':evidence,'remainingScope':row.get('notes')})
counts=collections.Counter(r['status']for r in j['files'])
report={'upstreamCommit':j['upstream_commit'],'counts':{status:counts[status]for status in ['Partial','Pending','Complete']},'mainFiles':len(j['files']),'scope':'Concrete target/member-spelling/evidence references and bounded remaining-scope notes. Semicolon targets are split into real files; each qualified symbol member spelling must occur in at least one explicitly declared target and matching paths are recorded. This is not C# semantic binding or declaration/type validation; existence alone does not prove behavior or full API parity. Functional acceptance and independent review remain separate.','partialBindings':items,'errors':errors,'passed':not errors}
a.output.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'counts':report['counts'],'errors':errors}));raise SystemExit(bool(errors))
