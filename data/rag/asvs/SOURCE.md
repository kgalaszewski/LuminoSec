# OWASP ASVS 5.0 — pinned copy for the RAG knowledge base

| | |
|---|---|
| Source | https://github.com/OWASP/ASVS/tree/6a978d7611d4bb189cf20ad9e9ee1fa16a81c019/5.0/en |
| Pinned commit | `6a978d7611d4bb189cf20ad9e9ee1fa16a81c019` (latest change to `5.0/en`, 2026-12-01) |
| Downloaded | 2026-12-05 |
| License | [Creative Commons Attribution-ShareAlike 4.0](https://creativecommons.org/licenses/by-sa/4.0/) |
| Attribution | OWASP Application Security Verification Standard 5.0, © OWASP Foundation and ASVS contributors |
| Changes | None — files are byte-for-byte copies of the upstream files at the pinned commit. |

Included: chapters V1–V17, Appendix A (Glossary), Appendix C (Cryptography Standards).
Excluded: front matter (preface, frontispiece, "what is the ASVS", assessment, migration from 4.0),
Appendix B (references), Appendix D (recommendations), Appendix E (contributors).

## Why a pinned copy instead of downloading at seed time

This content is injected into the LLM prompt. Pulling the latest upstream version at runtime would let
any upstream change — including a malicious one — flow straight into the model's context
(RAG data poisoning / indirect prompt injection). Updating the knowledge base is therefore an explicit,
reviewable commit: change the pinned SHA above, re-download, review the diff, re-run `seed-rag`.
