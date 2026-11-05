# Chinese legacy ZIP entry-name compatibility

`legacy-gbk.ofd` stores its Chinese resource/document paths as unflagged two-byte GBK.
`utf8-control.ofd` contains the identical decoded file bytes under UTF8/EFS names.
`python-stored-gbk.ofd` and `python-mixed.ofd` are independently written ZIP controls,
including an explicit empty directory and a GBK character whose second byte is5C.

```sh
Ofdrw.Cli repack-ofd legacy-gbk.ofd normalized.ofd --legacy-entry-names gbk
```

`normalized.ofd` retains all12 decoded payloads/directories, writing UTF8/EFS names.
`edited.ofd/pdf`: duplicate original page and rotate page2 by90 degrees.
`merged.ofd/pdf`: explicit same-source page order1,2,1, with one retained attachment.
The Chinese template text, embedded font, image and passive text attachment are real
file content; original OFL font notices are in `Licenses/OFL.txt` and
`Licenses/COPYRIGHT.txt`. These project-authored test files contain no user document.

Default UTF8 interpretation is unchanged; no guessed encoding or extraction.
Signed/protected/restricted inputs, alternate Unicode Path extras, malformed names,
collisions and CRC mismatches refuse. Two independent documents with colliding
attachment IDs still refuse. [Full bounded policy](../../../docs/LEGACY-ZIP-NAMES.md).
This is not arbitrary ZIP/OFD validity, authentication, OCR or whole-library visual
acceptance; all earlier strict pixel/metadata failures remain.
