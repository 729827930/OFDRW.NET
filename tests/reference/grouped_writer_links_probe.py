#!/usr/bin/env python3
"""Body PageBlock writer CLI through the independent XML/PDF/pixel/composition controls."""
import argparse
from pathlib import Path
from writer_links_probe import run
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--legacy-baseline',type=Path)
    a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.legacy_baseline.resolve()if a.legacy_baseline else None,grouped=True)
