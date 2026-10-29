# Increment37 isolated original Java axial getter control

**Actual structural reference:14/14 checks passed.** `/usr/bin/java` OpenJDK21.0.12.1 source-launched the owned MIT adapter against the already-audited18 classpath. Original OFDReader and CT_AxialShd loaded from `artifacts/local-increment-12/tools/java/classes`; selected class-file SHA values and existing jar hashes are in `manifest.json`. No dependency installation, downloads, renderer, source-class modification or new third-party asset was used.

Input: owned `artifacts/local-increment-37/axial-edits/source.ofd`, SHA256 `c5bf9afb4eef95491e30507b9f23e36337fc618ec8b9c4fe954add76dd0d000e`. Its SHA remained unchanged. Original OFDReader.getPageInfo reports2pages, each with physical box0 0 100 80.

| Actual model/reader observation | Result |
|---|---|
| Physical AxialShd definitions |7:4page1,2page2,1PublicRes vector definition |
| Host-expanded Path paint usages |8:6direct page paints plus2uses of the reusable vector |
| Reusable vector |ResourceID2, Width25/Height25; host CompositeObject15 and template CompositeObject8 |
| Template |TemplateID6 referenced by hostPage1 |
| Getter axes |All StartPoint5 0, EndPoint15 0 |
| Getter MapType |AllDirect |
| Getter Extend |Page1direct paints0,1,2,3; page2both3; reusable definition3 |
| Getter stop data |Exactly2: Position0/1; RGB20 160 80 then220 40 200; bothAlpha255, ColorSpace/Indexnull |
| Getter MapUnit |null, correctly retained as the raw/model result |

Seven positive **in-memory model variants** clone each original AxialShd and omit MapType, Extend and both Position attributes. Original getters actually return Direct andExtend0, but **both Segment.getPosition values remain null**. The report separately records `formatResolvedPositionsForThisTwoStopSubset:[0,1]` as the owned format interpretation; it does not falsely claim Java getters return those defaults. These are model variants, not a second whole-package reader replay.

`getter-checks.json` contains every actual paint/stop, physical part+owner identity, template/composite instance context and individual check. `java-attempt-01.json` retains the exact command, complete stdout/stderr, JDK version and input/harness hashes. The Java source compilation/execution succeeded on its first attempt; stderr contains the retained known SLF4J no-binding warning. `harness-notes.json` retains an earlier read-only source-path lookup error that was corrected before compiling.

This proves bounded structural getters and reader traversal for the actual owned sample. It does **not** render AWT/PDFBox, validate gradient pixels, prove the coordinate implementation, test Repeat/Reflect/multistop behavior or establish visual/API parity. Known AWT axial omissions, Java rendering disagreements109/225 and other original failed gates remain unchanged. The original Java Region-first action getter defect was not exercised or repaired here. Only this evidence directory was written; no product or Git mutation occurred.
