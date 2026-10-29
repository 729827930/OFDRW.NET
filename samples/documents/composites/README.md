# Reusable composite vectors (increment31)

Owned generated Path/PNG/Latin/Han data, with an existing audited OFL1.1 subset font embedded only in the CJK source/edited documents. Project code/plans/data are MIT. Complete font notice: FONT-LICENSE.txt. No personal/business files or new font download.

`source.ofd` has3pages, one shared document-level CompositeGraphicUnit with3children (Path,PNG,Chinese Text),5placements, separate Path/text annotations,2owned attachments including empty, a bookmark/outline and3ordinary internal template links. `edited.ofd` has4pages after reorder/duplicate/90° rotation/contained crop,8placements and5links. Unit/child/resource IDs are freshly rebound during merge and page composition; the unit definition remains reusable. `simple.ofd/pdf` is the two-page no-font sample produced by the public CLI.

Unit Width/Height clip nominal coordinates; they never auto-fit to a larger wrapper Boundary. Child point mapping is childCTM → child Boundary offset → wrapperCTM → wrapper Boundary offset. Child Boundary, nominal unit rectangle and wrapper Boundary intersect as separate clips; child/wrapper TransFlag clips are preserved. Page/template placement follows the existing first-level template rules. Child alpha is retained. Wrapper Alpha must255: group opacity, parent style/DrawParam inheritance, PageRes-only/shadowed closure resources, nested composites/cycles, fallback Thumbnail/Substitution and actions are explicitly Unsupported. Direct composite-owner/resource-child object editing is also Unsupported; whole-page edits and unrelated normal host-object edits are supported. Crop/delete/flatten are not redaction.

After .NET10 publish, set `$PROJECT` to the absolute checkout and `$CLI` to the published Ofdrw.Cli. From an empty output directory, these commands reproduce six tracked outputs (source.pdf,edited.ofd,edited.pdf,preview.png,simple.ofd/pdf):

```sh
"$CLI" inspect-composites "$PROJECT/samples/documents/composites/source.ofd"
"$CLI" convert-pdf "$PROJECT/samples/documents/composites/source.ofd" source.pdf --flatten-annotations --embed-attachments
"$CLI" edit-ofd "$PROJECT/samples/documents/composites/page-plan.json" edited.ofd "$PROJECT/samples/documents/composites/source.ofd"
"$CLI" convert-pdf edited.ofd edited.pdf --flatten-annotations --embed-attachments
"$CLI" render "$PROJECT/samples/documents/composites/source.ofd" 1 360 300 preview.png
"$CLI" create-composite simple.ofd
"$CLI" convert-pdf simple.ofd simple.pdf
```

Existing-file protection is enabled. To generate a new Chinese vector sample, use `create-composite new.ofd /path/to/caller-licensed-font.otf`; a font missing the requested Chinese glyphs fails before output. No font is downloaded. `inspect-composites input.ofd [zero-based-document]` reports definitions, actual instance expansion and budgets. `Reader.GetPageTextWithTemplates` includes literal vector text in drawing order, excludes sidecar annotations and does not reconstruct reading order; direct GetPageText/ExtractText retain their documented direct-host scope.

Independent Fraction-based flat controls check actual coordinates, searchable Unicode and rendered bodies. The representative source/edited/clip cases pass14Cairo/Splash comparisons and seven Native controls. A separate independent four-page clip/TransFlag stress corpus still fails Splash fullbuffer tolerance1 (max29); Native analytic buffers and Cairo pass. Independent raw PDFs reproduce the mask-edge difference. A hard-clip candidate worsened Splash to235 and was rejected; all original failures/reference inputs/thresholds remain. This is not general pixel/GUI/full API parity. Windows/macOS/OFD GUI/PDFUA and full schema are unverified. Region remains at increment30's explicitly bounded interpretation, with no action-specific frame/GUI proof.

See [increment31](../../../docs/INCREMENT-31.md) for exact supported scope, known Java backend differences, quotas and recovery evidence. `manifest.json` hashes every deliverable except itself.
# 当前视觉限制（增量32复核）

这些文件可以实际生成、读取、编辑、合并和导出，但不代表全部视觉门槛通过。独立几何检查已确认 `source.pdf` 第3页在360×300的标称裁剪边缘存在 Splash 最大误差18>1；第2页选定重复透明填充区域的 Cairo 误差2>1也保留。`edited.pdf` 第4页继承 Splash18边缘差异，第1/2页继承 Cairo2；不是全部页面都受同一项影响。原生和部分区域的通过不能替代全页多渲染器验收。原有展开对照共用同一PDF裁剪器，因此不能发现所有共同误差。[冻结四页失败/命令](../composite-clipping/README.md) 和[完整诊断](../../../docs/INCREMENT-32.md) 说明可用边界；文件本身未改写。
