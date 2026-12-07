# LuminoSec

LuminoSec is my portfolio project: a platform that reviews software architecture for
security problems with the help of AI. I want it to show how I approach **security
engineering** in a real application, not only how to call an LLM.

What is in it right now:

- **AI architecture review with RAG.** The API looks up relevant **OWASP ASVS 5.0**
  requirements using **hybrid search** (**pgvector** plus PostgreSQL full-text search)
  and gives them to **Claude on AWS Bedrock** as context.
- **Security by design.** Protection against **prompt injection** and **RAG data
  poisoning**, input limits, **least-privilege IAM** and no static cloud keys
  (**OIDC**).
- **Retrieval quality I can measure** with a **golden set** of test questions.
- **Working CI pipeline.** **GitHub Actions** run **unit and integration tests**
  (**Testcontainers**), **CodeQL** and **Checkov** for Terraform.

## Status

| Area | State |
|---|---|
| **Architecture Reviewer** | **Works end to end** locally: Angular, .NET API, RAG, Claude |
| Knowledge base | PostgreSQL + pgvector in Docker, 508 chunks of ASVS 5.0 |
| Frontend hosting | S3 + CloudFront with Terraform, deployed by GitHub Actions |
| Security score and findings list | Placeholder rules engine (the AI summary is the real analysis) |
| Incident Responder | Placeholder |
| API in the cloud (ECS Fargate, RDS) | Planned |

## How it works

```mermaid
flowchart LR
    UI[Angular] -->|description| API[.NET 10 API]
    API -->|text| Titan[Titan Embeddings V2]
    Titan -->|vector| API
    API -->|vector + keywords| PG[(PostgreSQL + pgvector)]
    PG -->|top 8 ASVS excerpts| API
    API -->|instructions + excerpts + description| Claude[Claude Sonnet 4.6]
    Claude -->|analysis| API --> UI
```

**Seeding.** I run the `seed-rag` command once, and again only when the documents
change. It splits ASVS into small chunks (one requirement, one glossary term or one
section each), creates an **embedding** for every chunk with **Titan** and stores the
text and the vector in PostgreSQL. A second run only adds chunks that are new.

**Search.** For every request one SQL query runs two searches at the same time. The
**semantic** one compares vectors (**HNSW** index) and finds text with a similar
meaning. The **keyword** one uses full-text search (**GIN** index) and finds exact
terms like `JWT` or `MD5`, also in other word forms. The two result lists are merged
with **Reciprocal Rank Fusion**. Chunks that are too far from the question are dropped
and the **top 8** go into the prompt.

**Answer.** Claude gets my instructions, the ASVS excerpts and the user's description.
Bedrock only receives text. The vectors never leave the database.

## Design decisions

### Security

**Pinned knowledge base.** The ASVS files are copied from one fixed commit of the
official repository and are never downloaded at runtime. Updating them means a new
commit that I can review, so a change upstream cannot reach the prompt without me
seeing it (**RAG data poisoning**).

**Prompt injection.** ASVS excerpts and user input go into separate XML tags, are
encoded and are described to the model as data, not instructions. Claude may only cite
ASVS ids it actually received.

**SQL.** Every value is a SQL parameter. The keyword query keeps only letters and
digits, so user input cannot change its meaning. I test this with malicious input.

**Cost.** Each request calls Bedrock twice, so the description is limited to **10,000
characters** and validated before anything is called.

**Model output.** I treat it as untrusted. The UI shows it as plain text, never as HTML.

**No "sources" list for the user.** Claude also uses its own knowledge, so presenting
the retrieved excerpts as the sources of the answer would not be true. The UI shows a
**disclaimer** instead. I can still see what was retrieved in the logs (without the
user's text) and measure it with `eval-rag`.

**IAM.** The app can call only the two models it needs. There are no keys in the
repository: locally I use the normal AWS credential chain, CI uses **OIDC**.

**Configuration.** Required settings have no default values in code and are checked
at startup, so a missing value stops the app instead of silently using a guess. The
connection string is in User Secrets (Secrets Manager in the cloud, planned).

**Developer tools** (`seed-rag`, `eval-rag`, `embed`) are command line commands, not API
endpoints, so they add nothing that could be attacked.

### Search

**Hybrid search, but no query rewriting by an LLM.** I considered letting an LLM
rewrite the user's text before searching. I decided against it: one more model call
costs money, gives different results each time and is one more place for prompt
injection. The known downside: a description in pure business language ("customers
can see other customers' orders by changing the number in the URL") may not match any
ASVS requirement. Claude still recognizes the problem (IDOR) by itself.

**Thresholds come from measurements.** For example, a looser threshold found one more
correct requirement, but for another question it returned unrelated ones where the
right answer was "nothing". I kept the stricter value. A wrong reference is worse than
no reference.

### AWS Bedrock

**Data stays in the EU.** Claude is called through the **EU inference profile**, so
requests are processed in EU regions. Titan runs in eu-central-1.

**Models get retired.** Bedrock marks old models as *Legacy* and blocks them after
some time without use. I already had to move from Claude Sonnet 4.5 to 4.6, which was
only a configuration change. Changing the **embedding model** would be bigger: every
chunk has to be embedded again and `eval-rag` run again.

## Quality

- **Unit tests** (xUnit): chunker (with a snapshot of a real ASVS chapter), prompt
  builder, keyword query, configuration, evaluation metrics.
- **Integration tests** with **Testcontainers**: a real PostgreSQL + pgvector container
  with the real migrations, used to test the seeder and the hybrid search SQL. Instead
  of Titan they use a simple fake embedder, so they need no AWS access and cost
  nothing.
- **Angular tests**: input limits, error messages, model output shown as text.
- **CI**: build and all .NET tests on pull requests to `master`, without any cloud
  credentials.
- **Retrieval evaluation** (`eval-rag`): 19 security questions with the ASVS
  requirements I expect to find, plus 2 questions that have nothing to do with
  security. I run it by hand after changing documents, chunking, the embedding model
  or thresholds. Current result:

  | Hit rate | Recall@8 | MRR | Wrong results | Unrelated questions with no results |
  |---|---|---|---|---|
  | 68% | 68% | 0.55 | 0 / 19 | 2 / 2 |

  The report also lists what it missed (IDOR, SSRF and brute force described without
  security terms).

## Run locally

You need .NET 10 SDK, Node.js 24, Docker Desktop and an AWS account with Bedrock access
to **Titan Text Embeddings V2** and **Claude Sonnet 4.6** (EU inference profile) in
eu-central-1. AWS credentials must be available to the SDK, for example after
`aws login`.

```powershell
# 1. Database
copy .env.example .env            # set a real password
docker compose up -d

# 2. Connection string (User Secrets, not appsettings)
dotnet user-secrets --project src/LuminoSec.Api set "ConnectionStrings:LuminoSec" "Host=localhost;Port=5432;Database=luminosec;Username=luminosec;Password=<password>"

# 3. Schema and knowledge base
dotnet ef database update --project src/LuminoSec.Api
dotnet run --project src/LuminoSec.Api -- seed-rag     # ~508 Titan calls, a few cents

# 4. Start
dotnet run --project src/LuminoSec.Api                  # http://localhost:5086
cd client; npm ci; npm start                            # http://localhost:4200
```

| Command | What it does |
|---|---|
| `dotnet test` | all tests (needs Docker) |
| `dotnet test --filter "Category!=Integration"` | tests without Docker |
| `dotnet run --project src/LuminoSec.Api -- eval-rag` | retrieval quality report |
| `dotnet run --project src/LuminoSec.Api -- embed "text"` | check access to Titan |

## Stack

- **Backend:** .NET 10, EF Core 10, PostgreSQL 17 + pgvector
- **Frontend:** Angular 20 (standalone components, Signals)
- **AI:** AWS Bedrock with Claude Sonnet 4.6 and Titan Text Embeddings V2
- **Infra:** AWS and Terraform (S3, CloudFront; ECS Fargate, RDS and Secrets Manager planned)
- **CI/CD:** GitHub Actions with tests, CodeQL, Terraform plan + Checkov and frontend deploy

## What's next

- Run the API in the cloud: ECS Fargate, RDS with pgvector, database password in
  Secrets Manager or IAM database authentication.
- Add AWS Well-Architected and CIS Benchmarks, because ASVS does not cover cloud
  infrastructure. I will add questions for them to the golden set first.
- Let users upload an architecture diagram (image, draw.io, Mermaid) next to the text,
  with safe file handling as described in ASVS V5: size limits, file type checked by
  content, no stored files and no raw SVG.
- A real rules engine and the Incident Responder.
- Kubernetes (EKS) is postponed on purpose. The control plane alone costs about
  $73/month, which is too much for one service. ECS Fargate is enough until there are
  many independent services.

## Attribution

The knowledge base contains the **OWASP Application Security Verification Standard
5.0**, © OWASP Foundation and ASVS contributors, licensed under
[CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). The files in
`data/rag/asvs/` are unchanged copies from a pinned commit of
[OWASP/ASVS](https://github.com/OWASP/ASVS/tree/6a978d7611d4bb189cf20ad9e9ee1fa16a81c019/5.0/en)
(details in `SOURCE.md`).
