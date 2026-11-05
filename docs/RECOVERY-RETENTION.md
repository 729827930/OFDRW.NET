# Development recovery retention

> **Historical workflow:** new development follows [current handoff recovery](handoff/RECOVERY.md). This document is not a fresh-clone prerequisite; some historical local payloads were deliberately retired and are no longer replayable. Do not recreate cumulative copies each iteration.


Product source, tests, licenses and small reproducible examples are in Git. Large local evidence archives, build outputs and recovery containers remain outside Git; a repository clone alone does not contain the historical visual evidence corpus.

Retain at most the current verified recovery entry and its verified predecessor as active code recovery points. Each entry names one full Git bundle, exact immutable evidence archive references, required helper source and SHA256 identities. Reuse evidence bytes by hash rather than producing another cumulative ZIP or outer tar. Preserve unique historical payloads, failure reports and license provenance. A superseded compressed container may be retired only after actual source/content recovery and independent closure checks; keep its identity and reconstruction mapping. Reconstructing payloads is distinct from reproducing the old compressed container bytes.

A new entry must reject missing/corrupt components, path escape, conflicting references and source/tree mismatches. Validate every reference archive and whole/slice base entry before exclusive output. Actually restore into a fresh owned directory, hash every source blob and physical evidence file, run the relevant published CLI and historical gates, and retain independent review. Source/PDF/native behavior, known visual failures and exact same-commit/SDK/Linux binary reproduction are separate results. A successful command that intentionally expects a failed visual gate is not visual acceptance.

Recovery work directories and compiler/Git checkout caches are temporary owned resources. Close their managed processes, verify their retained code/results, then retire them. Do not infer ownership from names or probe denied process information. Unknown-use directories, sole data, credentials/certificates, system files and unrelated projects are excluded. Live capacity preflight reserves128MiB and accounts both persistent and temporary peaks; temporary cleanup is not persistent expansion. Unique evidence can still grow, so this policy reduces duplicate growth rather than promising unlimited space.

All SDK invocations source `/tmp/ofdrw-env42.sh`, explicitly disable ASP.NET certificate generation and use the existing CLI Home. No certificate, authentication or permission operation is part of recovery. No deployment, NuGet or Release publication is part of project delivery.
