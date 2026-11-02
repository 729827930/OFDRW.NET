# Independent continuation of local109

The original109 artifacts and failed browser records remain immutable. The managed browser refused the local HTML target with `ERR_BLOCKED_BY_ADMINISTRATOR`. This continuation does not retry it, change policy, use a different URI/server/browser, or treat static checks as display acceptance.

The full HTML probe now validates SVG `title` and its unique document metadata against the actual original/edited OFD DocInfo and page number. A fallback title legitimately changes after page reorder. Only that independently verified title and anonymous document metadata are excluded from the subsequent exact drawing-structure comparison; font notices and every remaining node/attribute/reference stay checked. Negative tests prove forged title/DocInfo/page numbers, changed drawing/colour/notices, duplicate IDs and unresolved/external references still fail. No pixel threshold or reference graphics changed.

```sh
python3 tests/reference/html_preview_probe.py --published /explicit/published --output /new/independent-output --static-only
```

This explicit mode never constructs or launches Browser. `staticPassed` may become true while `browser`, `passed` and `fullFeatureAcceptancePassed` remain false. Running the full display probe in the restricted environment is not authorized; later display acceptance requires an approved environment that permits the intended local-file navigation, followed by actual image loading and the unchanged zero-difference integration comparisons. No further credentials, cryptographic keys or deployments are required for these independent checks.

`TextExportOptions.IncludeTemplatesAndComposites` adds an explicit source-text export mode using the existing bounded reader scene sequence. The original four-parameter constructor/Deconstruct, default host/PageBlock text, zero-based page selection and LF output stay unchanged. CLI:

```sh
Ofdrw.Cli export-text source.ofd expanded.txt --include-templates-and-composites
Ofdrw.Cli export-text source.ofd selected.txt 3,1,3 --include-templates-and-composites
```

Template reference occurrences, supported Composite text and selected repeated pages are retained in the existing drawing-source order. This is literal source text, including hidden/clipped values, not OCR, visible ink, visual reading-order reconstruction, redaction or signature verification. The scene engine may resolve resources and validate annotation appearances before excluding annotation text. Unsupported/missing/cyclic resources still refuse explicitly. Combining this mode with the host-object callback filter is rejected before reader calls or callbacks, because repeated template/composite object identities are not that filter's existing host-only contract. Existing code/UTF8-byte/LF quotas count all expanded occurrences; output is fully built before touching the target and existing files are preserved.

Pinned upstream TextExporter/ContentExtractor export host source TextCodes. That default remains. The new opt-in is an explicit adaptation of already implemented reader template/composite traversal, not a change to upstream default semantics or a complete API/module parity claim. Existing MIT, Apache-derived NOTICE and OFL attributions remain. Counts are still14modules and570main-Java-file mappings, never a feature completion percentage. Old visual failures, NOT_VERIFIED and untested platforms/interoperability remain.
