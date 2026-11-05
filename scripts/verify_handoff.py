#!/usr/bin/env python3
"""Read-only handoff link/inventory checks. No SDK, network, cleanup or credential access."""
import argparse,hashlib,json,re,subprocess
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--require-cold',action='store_true');a=p.parse_args();root=Path(__file__).resolve().parents[1]
tracked=set(subprocess.check_output(['git','ls-files','-z'],cwd=root).decode().split('\0'));tracked.discard('')
docs=[root/'HANDOFF.md',root/'AGENTS.md',*sorted((root/'docs/handoff').glob('*.md'))];links=[]
for doc in docs:
 for target in re.findall(r'\]\(([^)]+)\)',doc.read_text()):
  if target.startswith(('https://','http://','#','mailto:')):continue
  clean=target.split('#',1)[0];path=(doc.parent/clean).resolve()
  if not path.is_relative_to(root)or not path.is_file():raise ValueError(f'Missing/escaping handoff link in {doc.name}: {target}')
  rel=path.relative_to(root).as_posix()
  if rel not in tracked:raise ValueError(f'Handoff link not tracked: {rel}')
  links.append(dict(document=doc.relative_to(root).as_posix(),target=rel))
mods=json.loads((root/'docs/inventory/modules.json').read_text())['modules'];counts={s:sum(r['status']==s for r in mods)for s in ['Complete','Partial','Pending']};sourceCounts={s:sum(r['file_status_counts'].get(s,0)for r in mods)for s in ['Complete','Partial','Pending']}
if sum(sourceCounts.values())!=sum(r['main_java_files']for r in mods):raise ValueError('Incomplete upstream source denominator')
cold=json.loads((root/'docs/handoff/cold-start.json').read_text())
if a.require_cold and cold.get('status')!='passed with explicit independent-reference failures':raise ValueError('Cold verification not completed')
required=['docs/PAGE-FIT.md','docs/verification/increment-226-page-fit.json','scripts/acceptance_page_fit.py','tests/Ofdrw.Tests/PageFitTests.cs','docs/verification/increment-225-single-position.json','scripts/acceptance_single_position.py','tests/Ofdrw.Tests/SinglePositionTests.cs','tests/reference/generate_single_position_fonts.py','docs/verification/increment-224-canvas-directions.json','scripts/acceptance_canvas_directions.py','tests/Ofdrw.Tests/CanvasDirectionTests.cs','docs/verification/increment-223-pdf-scoped-navigation.json','scripts/acceptance_pdf_scoped_navigation.py','tests/Ofdrw.Tests/PdfScopedNavigationTests.cs','global.json','NuGet.Config','Directory.Build.props','LICENSE','NOTICE','scripts/dev-env.sh','scripts/acceptance.py','scripts/acceptance_legacy_kern.py','scripts/acceptance_rle_bmp.py','tests/Ofdrw.Tests/Program.cs','tests/Ofdrw.Tests/LegacyKernTests.cs','tests/Ofdrw.Tests/RleBmpTests.cs','docs/verification/increment-214-legacy-kern.json','docs/verification/increment-215-rle-bmp.json','docs/verification/increment-216-unicode-variations.json','scripts/acceptance_variation_cmap.py','tests/Ofdrw.Tests/VariationCmapTests.cs','tests/Ofdrw.Tests/Fixtures/VariationCmap/variation.ttf','docs/verification/increment-217-variation-flow.json','scripts/acceptance_variation_flow.py','tests/Ofdrw.Tests/VariationFlowTests.cs','src/Ofdrw.Layout/VariationParagraphs.cs','docs/verification/increment-218-tiff-documents.json','scripts/acceptance_tiff_documents.py','tests/Ofdrw.Tests/TiffDocumentTests.cs','tests/Ofdrw.Tests/Fixtures/TiffDocuments/mixed.tif','src/Ofdrw.Tool/AttachmentMerge.cs','tests/Ofdrw.Tests/AttachmentMergeTests.cs','scripts/acceptance_attachment_merge.py','docs/verification/increment-219-attachment-merge.json','docs/verification/increment-222-xml-cache.json','scripts/acceptance_xml_cache.py','tests/Ofdrw.Tests/XmlCacheTests.cs','docs/verification/increment-221-bookmark-merge.json','scripts/acceptance_bookmark_merge.py','tests/Ofdrw.Tests/IdentityMergeTests.cs','docs/verification/increment-220-rich-variations.json','scripts/acceptance_rich_variations.py','tests/Ofdrw.Tests/RichVariationTests.cs']
for name in required:
 if name not in tracked or not(root/name).is_file():raise ValueError('Missing necessary tracked file: '+name)
print(json.dumps(dict(passed=True,checkedLocalLinks=links,moduleCount=len(mods),moduleStatus=counts,mainSourceStatus=sourceCounts,necessaryTrackedFiles=[dict(path=n,sha256=hashlib.sha256((root/n).read_bytes()).hexdigest())for n in required],fixtureFiles=sum(n.startswith('tests/Ofdrw.Tests/Fixtures/')for n in tracked),coldStatus=cold['status'],scope='New handoff local links and necessary tracked entry points; historical artifacts references are not claimed recoverable; no external links or remote CI checked'),ensure_ascii=False,indent=2))
