# Git-analyse: hvem har arbejdet hvor

> Arbejdsnote til eksamensrapporten. Lavet ud fra read-only git-kommandoer
> (`log`, `shortlog`, `show --stat`, `blame`, `branch -a`) på `main` @ `9762388`
> (2026-11-17). Kun forfatternavne, ingen e-mails.

## 0. Afgrænsning, forfattere og aliaser

- **Gruppens første commit:** `db9bb0b` 2026-08-27 "Initial commit" (Michael Pedersen).
- Microsofts eShopOnWeb-historik blev flettet ind med merge-commit `2bfb21a`
  (2026-08-27, "Add eShopOnWeb as starting point, keep our README and gitignore").
  Sidste Microsoft-commit før det: `4da8212` 2025-01-13.
- Alle tal nedenfor er derfor lavet med `--since=2026-08-27` på `HEAD`.
  Alle remote/lokale branches er merget ind i `main` (`git branch -a --no-merged main` er tom),
  så `HEAD` dækker alt arbejde.

| Navn i git | Commits (no-merges) | Merge-commits | Tolkning |
|---|---|---|---|
| Michael Pedersen | 67 | 30 | Gruppemedlem |
| mpeder75 | 3 | 0 | **Slået sammen med Michael Pedersen** (se nedenfor) |
| Mikkel Højer Jensen | 24 | 1 | Gruppemedlem |
| xabur | 22 | 6 | Gruppemedlem (rigtigt navn fremgår ikke af git; branches hedder `xzar/...`) |
| SnappyJensen | 0 | 5 | **Usikker** – sandsynligvis Mikkel Højer Jensen (se nedenfor) |
| copilot-swe-agent[bot] | 2 | 0 | GitHub Copilot-agent, ikke en person |

**Alias-begrundelser (kun ud fra navne):**

- `mpeder75` = Michael Pedersen: navnet er "m" + "peder(sen)" + 75, og det er samme navn som
  GitHub-ejeren af repoet (`mpeder75/Semesterprojekt2PBA`). GitHub-web-branches
  `mpeder75-patch-1/2` (PR #87/#88) indeholder commits med forfatter "Michael Pedersen".
  Høj sikkerhed, men det er en navne-slutning.
- `SnappyJensen`: optræder kun som merger af PR'er via GitHub-weben (committer = GitHub).
  Efternavnet "Jensen" matcher Mikkel Højer Jensen, og der er ingen anden Jensen i gruppen.
  Alle 5 PR'er det har merget er Michaels Order-branches (dvs. en *anden* person end
  Michael har godkendt dem). **Usikker** – kan ikke bekræftes ud fra git alene.
- `zedy` (37 commits) hører til den originale Microsoft-historik (2022–2023) og er ikke med i gruppens periode.

## 1. Commits pr. mappe (gruppens periode)

Kommando: `git shortlog -sn --no-merges --since=2026-08-27 HEAD -- <mappe>`.
(Michael-tal er inkl. `mpeder75`, vist i parentes.)

| Mappe | Primær forfatter | Commits pr. forfatter |
|---|---|---|
| **Hele repoet** | Michael Pedersen | Michael 70 (67 + 3 mpeder75) · Mikkel 24 · xabur 22 · copilot-bot 2 |
| src/OrderService.api | **Michael Pedersen** | Michael 31 (30+1) · xabur 3 |
| src/BasketService.api | **Mikkel Højer Jensen** | Mikkel 10 · xabur 2 · Michael 2 (1+1) |
| src/CatalogService.api | **Mikkel Højer Jensen** | Mikkel 13 · xabur 3 · Michael 2 (1+1) |
| src/InventoryService.api | **xabur** | xabur 11 |
| src/ApiGateway | **xabur** | xabur 16 · Michael 2 |
| src/Web | Michael Pedersen / xabur (delt) | Michael 5 · xabur 5 |
| src/BlazorAdmin | **xabur** | xabur 3 · Michael 1 |
| src/PublicApi | **xabur** | xabur 4 |
| tests/OrderService.Tests | **Michael Pedersen** | Michael 10 · xabur 1 |
| tests/ApiGateway.Tests | **xabur** | xabur 8 · Michael 1 |
| tests/InventoryService.Tests | **xabur** | xabur 4 |
| tests/IntegrationTests/InventoryService | **xabur** | xabur 8 |
| tests/UnitTests/Web | **Michael Pedersen** | Michael 2 · xabur 1 |
| .github/workflows | Michael Pedersen / xabur | Michael 9 (8+1) · xabur 6 · copilot-bot 2 · Mikkel 1 |
| docker-compose*.yml | Michael Pedersen | Michael 1 (kun `docker-compose.rabbitmq.yml`; `docker-compose.yml` er urørt Microsoft-kode) |

Øvrige: `src/Infrastructure` xabur 2 · `docs/` xabur 6, Michael 3 · `README.md` Michael 9, xabur 6, Mikkel 1 ·
`eShopOnWeb.sln` xabur 6, Mikkel 3, Michael 2. `src/ApplicationCore`, `src/BlazorShared`,
`tests/FunctionalTests`, `tests/PublicApiIntegrationTests`: ingen commits fra gruppen
(monolittens kerne er ikke ændret – i tråd med Strangler Pattern).

**Commits pr. uge** (ISO-uge, no-merges, Michael inkl. mpeder75):

| Uge | Michael | Mikkel | xabur |
|---|---|---|---|
| 35–37 (27/8–13/9) | 14 | – | – |
| 39–41 (21/9–11/10) | 15 | 7 | – |
| 43 (19/10–25/10) | 10 | 8 | 4 |
| 44 (26/10–1/11) | 7 | 3 | 3 |
| 45 (2/11–8/11) | 22 | 3 | 3 |
| 46 (9/11–15/11) | 2 | 3 | 10 (+2 copilot-bot) |
| 47 (16/11–17/11) | – | – | 2 |

## 2. Linjer tilføjet/slettet pr. forfatter pr. service

**Metode:** `git log --since=2026-08-27 --no-merges --numstat --format='@@%an' HEAD -- <mappe>`
summeret med `awk` pr. forfatter (tilføjet = kolonne 1, slettet = kolonne 2; binære filer
med `-` er sprunget over). Merge-commits er udeladt, så linjer tælles kun én gang (hos den
der skrev commit'en, ikke den der mergede). Kolonnen "uden genereret" fratrækker filer under
`Migrations/` (EF-genererede migrations/snapshots), `wwwroot/lib/`, `*.min.*` og `package-lock`.

**Forbehold:** Linjetal måler *ændret tekst*, ikke indsats eller kvalitet. Kode der er
*kopieret/flyttet* fra monolitten (Strangler Pattern) tælles som ny kode hos den der kopierede.
Flytninger af hele projekter tæller også (fx Mikkels "Made the project in the wrong directory.
Moved it", 354 linjer). Store "batch-commits" giver store tal i én commit.

| Mappe | Michael Pedersen (+mpeder75) | Mikkel Højer Jensen | xabur |
|---|---|---|---|
| **Hele repoet** | +10 197 / −2 302 (uden gen.: +7 503) | +4 625 / −641 (uden gen.: +4 060) | +11 893 / −1 823 (uden gen.: +10 545) |
| **src/** i alt | +6 777 / −779 (uden gen.: +4 083) | +4 536 / −621 (uden gen.: +3 971) | +5 745 / −892 (uden gen.: +4 397) |
| **tests/** i alt | +2 264 / −500 | 0 | +4 978 / −176 |
| src/OrderService.api | +5 681 / −729 (uden gen.: +2 987) | 0 | +591 / −57 (uden gen.: +214) |
| src/BasketService.api | +141 / −6 | +2 317 / −533 (uden gen.: +2 082) | +41 / −14 |
| src/CatalogService.api | +109 / −26 | +2 219 / −88 (uden gen.: +1 889) | +82 / −69 |
| src/InventoryService.api | 0 | 0 | +2 489 / −227 (uden gen.: +1 518) |
| src/ApiGateway | +3 / −3 | 0 | +2 133 / −479 |
| src/Web | +841 / −13 | 0 | +34 / −21 |
| src/BlazorAdmin | +2 / −2 | 0 | +315 / −7 |
| src/PublicApi | 0 | 0 | +12 / −10 |
| tests/OrderService.Tests | +1 776 / −498 | 0 | +70 / −2 |
| tests/ApiGateway.Tests | +11 / −2 | 0 | +3 158 / −42 |
| tests/InventoryService.Tests | 0 | 0 | +510 / −3 |
| tests/IntegrationTests/InventoryService | 0 | 0 | +1 173 / −120 |
| tests/UnitTests/Web | +477 / 0 | 0 | +15 / −7 |
| .github/workflows | +158 / −57 | +43 / 0 | +206 / −40 (copilot-bot +4 / −1) |
| docker-compose.rabbitmq.yml | +17 / 0 | 0 | 0 |

EF-migrations alene: Michael 2 694 linjer, xabur 1 348, Mikkel 565.
Michaels repo-total indeholder også ca. 1 200 linjers "churn" i README, .gitignore og
docs-filer (`TrunkBasedDevelopmentAndFeatureToggeling.md`, `CatalogStrangler.md` – tilføjet og senere fjernet).

## 3. Største commits pr. service

Kommando: `git log --since=2026-08-27 --no-merges --shortstat HEAD -- <mappe>`, sorteret efter
indsatte linjer *inden for mappen*.

| Mappe | Hash | Dato | Forfatter | +/− | Besked |
|---|---|---|---|---|---|
| OrderService.api | `caf4723` | 2026-10-06 | Michael Pedersen | +628/−3 | Add mapping of OrderAggregate dependencies |
| OrderService.api | `f2441d8` | 2026-11-12 | xabur | +570/−48 | Problemer mellem Order og Inventory resolved. Inventory upgraded to .net10 (heraf ca. 377 linjer EF-migration/snapshot) |
| OrderService.api | `1a5d7a4` | 2026-11-08 | Michael Pedersen | +480/−2 | Added checkout deadline worker ... |
| OrderService.api | `d134dd5` | 2026-11-07 | Michael Pedersen | +466/−36 | refacrot CheckoutProcessManager |
| BasketService.api | `8fa8917` | 2026-10-31 | Mikkel Højer Jensen | +521/−355 | Redid the flow. |
| BasketService.api | `42234f4` | 2026-10-22 | Mikkel Højer Jensen | +477/−103 | Added database. Added endpoints ... |
| BasketService.api | `584f4f5` | 2026-10-27 | Mikkel Højer Jensen | +448/−0 | Added the ability to consume RabbitMQ messages ... added Dispatcher Pattern |
| CatalogService.api | `dcab4c0` | 2026-09-29 | Mikkel Højer Jensen | +764/−0 | Added endpoints aswell as associated classes. |
| CatalogService.api | `75f1733` | 2026-11-06 | Mikkel Højer Jensen | +604/−1 | Did the entire messaging flow. ... |
| CatalogService.api | `ce46555` | 2026-10-20 | Mikkel Højer Jensen | +366/−2 | Added db and Seeder. |
| InventoryService.api | `0da069c` | 2026-11-04 | xabur | +1 059/−0 | inventory service first commit (+562 linjer integrationstests) |
| InventoryService.api | `f2441d8` | 2026-11-12 | xabur | +518/−90 | Problemer mellem Order og Inventory resolved ... |
| InventoryService.api | `149d9dd` | 2026-11-09 | xabur | +329/−9 | rabbitmq set up |
| ApiGateway | `d8ba6fc` | 2026-10-27 | xabur | +387/−132 | fixed the comments (indeholdt også +1 515 linjer nye gateway-tests) |
| ApiGateway | `b250960` | 2026-11-03 | xabur | +382/−34 | circuitBreaker added to the gateway (+1 219 linjer tests) |
| ApiGateway | `0c8b9f7` | 2026-10-27 | xabur | +340/−104 | test |
| Web | `6b40826` | 2026-11-14 | Michael Pedersen | +455/−8 | Fix checkout messaging in Basket and Catalog so they match the OrderService contract |
| Web | `3759a6b` | 2026-11-10 | Michael Pedersen | +379/−1 | Added checkout client and processing page ... |
| OrderService.Tests | `9e00036` | 2026-10-21 | Michael Pedersen | +409/−0 | Post endpoints, Seeder funktionalitet for order |
| OrderService.Tests | `e8d644e` | 2026-11-07 | Michael Pedersen | +289/−0 | Test added |
| IntegrationTests/InventoryService | `6dba1d8` | 2026-11-09 | xabur | +278/−0 | Endpoints and repo made |
| .github/workflows | `0c8b9f7` | 2026-10-27 | xabur | +54/−23 | test |

Observation: Commit-beskeder beskriver ikke altid indholdet (fx `d8ba6fc` "fixed the comments"
tilføjer 11 nye testfiler). xabur arbejder i få, store commits; Michael i mange små.

## 4. PR-historik og arbejdsgang

Kommando: `git log --merges --since=2026-08-27 HEAD` + forfattere af commits i hver PR
(`git log --no-merges <merge>^1..<merge>^2`). **Ingen squash-commits** fundet (ingen
commit-beskeder med "(#NN)"), så alle PR'er er almindelige merge-commits – original
forfatter på hver commit er bevaret.

| PR | Branch | Merget af | Commits i PR (forfatter) |
|---|---|---|---|
| #12 | MHJ/CatalogEntities | Michael Pedersen | 5 (Mikkel) |
| #13 | MHJ-EndpointToService | Michael Pedersen | 1 (Mikkel) |
| #14 | chore/remove-old-controller | Michael Pedersen | 1 (mpeder75) |
| #15 | ci/catalog-deploy | Michael Pedersen | 2 (Michael) |
| #80 | feature/ordering-domain | SnappyJensen | 2 (Michael) |
| #82 | MHJ-CatalogBranch | Michael Pedersen | 1 (Mikkel) |
| #83 | MHJ-CatalogBranch2 | Michael Pedersen | 2 (Mikkel) |
| #84 | MHJ-CatalogBranch3 | Michael Pedersen | 1 (Mikkel) |
| #85 | feature/order-read-repository | SnappyJensen | 4 (Michael) |
| #86 | feature/order-create-endpoint | SnappyJensen | 1 (Michael) |
| #87 | mpeder75-patch-1 | Michael Pedersen | 1 (Michael) |
| #88 | mpeder75-patch-2 | Michael Pedersen | 1 (Michael) |
| #89 | MHJ4 | Michael Pedersen | 3 (Mikkel) |
| #90 | MHJ-Azure | Michael Pedersen | 3 (Mikkel 1, mpeder75 2) |
| #91 | xzar/NewService | Michael Pedersen | 9 (xabur 7, Michael 2) |
| #92 | MHJ-BasketMessaging | Michael Pedersen | 1 (Mikkel) |
| #93 | feature/rabbitmq-infra | SnappyJensen | 6 (Michael) |
| #94 | MHJ-BasketRequestConsumer | Michael Pedersen | 2 (Mikkel) |
| #95 | MHJ-BasketMessageRefactor | Michael Pedersen | 1 (Mikkel) |
| #96 | xzar/CircuitBreaker | Michael Pedersen | 2 (xabur) |
| #97 | MHJ-CatalogServiceMessaging | Michael Pedersen | 5 (Mikkel) |
| #98 | feature/order-checkout-process | SnappyJensen | 21 (Michael) |
| #99 | fix/gateway-circuit-breaker-test | Michael Pedersen | 1 (Michael) |
| #100 | feature/web-checkout-client | Michael Pedersen | 1 (Michael) |
| #101 | xzar/inventoryUI | Michael Pedersen | 8 (xabur 6, copilot-bot 2) |
| #102 | xzar/inventoryUI | Michael Pedersen | 1 (xabur) |
| #103 | xzar/inventoryUI | Michael Pedersen | 1 (xabur) |
| #105 | feature/web-basket-bridge | Michael Pedersen | 4 (xabur 3, Michael 1) |
| #106 | feature/web-basket-bridge | Michael Pedersen | 2 (xabur) |

**Hvad viser det om arbejdsgangen:**

- **Feature branches + pull requests** fra 2026-10-06 og frem. Direkte commits på `main`
  findes kun i opstartsfasen (8 commits 2026-08-27 + 17 stk. 2026-09-02 → 2026-10-05: README, .gitignore, første
  CI-workflow, Mikkels oprettelse af CatalogService.api, ER-diagram).
- **Branch-navne afslører ejerskab:** `MHJ-*` = Mikkel Højer Jensen, `xzar/*` = xabur,
  `feature/*`, `fix/*`, `ci/*`, `chore/*` = Michael Pedersen.
- **Michael Pedersen fungerer som integrator/repo-ejer:** han har merget 24 af 29 PR'er.
  Hans egne Order-PR'er (#80, #85, #86, #93, #98) er merget af `SnappyJensen` – altså
  "fire eyes"-princip på hans egen kode (hvis SnappyJensen = Mikkel, **usikker**).
- **Main merges ind i feature branches** for at holde dem opdateret (xabur 4×, Michael 4×, Mikkel 1×;
  derudover xabur's `3a947ab` "merge made" og `5189e52` branch-til-branch-merge).
- Flere PR'er fra samme branch (`xzar/inventoryUI` #101–#103, `feature/web-basket-bridge`
  #105–#106) = branchen genbruges efter merge.
- **Usikker:** PR-numre #1–#11, #16–#79, #81 og #104 optræder ikke som merges. De kan være
  lukkede PR'er, issues (GitHub deler nummerserie) eller automatiske PR'er – kan ikke afgøres med git alene.
- **Usikker:** Hvem der satte Copilot-agenten i gang (2 commits i PR #101 på xabur's branch) fremgår ikke.

## 5. git blame på nøglefiler

Kommando: `git blame -w --line-porcelain HEAD -- <fil> | grep "^author " | sort | uniq -c`
(`-w` ignorerer whitespace-ændringer; ingen `-C`, så kopierede linjer tilskrives den der kopierede).

| Fil | Linjer (HEAD) | Linjer pr. forfatter |
|---|---|---|
| src/OrderService.api/Services/CheckoutProcessManager.cs | 692 | Michael 594 (86 %) · xabur 98 (14 %, alle fra `f2441d8` 2026-11-12) |
| src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs | 104 | Michael 102 · xabur 2 |
| src/OrderService.api/Producers/CheckoutRequestProducer.cs | 84 | Michael 84 |
| src/OrderService.api/Workers/CheckoutDeadlineWorker.cs | 98 | Michael 70 · xabur 28 (fra `f2441d8`) |
| src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs | 109 | Mikkel 107 · xabur 2 |
| src/CatalogService.api/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs | 107 | Mikkel 98 · Michael 7 (`6b40826` kontrakt-fix) · xabur 2 (`afbbb02` logging) |
| src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs | 100 | xabur 100 |
| src/InventoryService.api/Services/InventoryCheckoutHandler.cs | 160 | xabur 160 |
| src/ApiGateway/Program.cs | 106 | xabur 106 |
| src/ApiGateway/Middleware/GatewayCircuitBreakerMiddleware.cs | 97 | xabur 97 |
| src/Web/Services/CheckoutApiClient.cs | 89 | Michael 78 · xabur 11 (`afbbb02` logging) |
| src/Web/Services/BasketApiClient.cs | 108 | Michael 107 · xabur 1 |

Bemærk: `OrderCheckoutReplyConsumer.cs` og `CheckoutRequestProducer.cs` har **uncommittede
ændringer** i arbejdskopien (git status = M). Blame er lavet på `HEAD`; de lokale ændringer
er ikke tilskrevet nogen.

Workflows/compose (blame på HEAD): `basket.yml` Mikkel 41/43 · `catalog.yml` Michael 42/43 ·
`dotnet.yml` Michael 55, copilot-bot 4, xabur 3 · `gateway.yml` xabur 84/84 ·
`inventory.yml` xabur 78/78 · `order.yml` Michael 46/49 · `docker-compose.rabbitmq.yml` Michael 17/17.

## 6. Tidslinje og milepæle

Første commit der rører hver mappe (`git log --reverse ... -- <mappe> | head -1`):

| Dato | Hændelse | Hvem | Commit/PR |
|---|---|---|---|
| 2026-08-27 | Repo oprettet, eShopOnWeb flettet ind som udgangspunkt | Michael | `db9bb0b`, `2bfb21a` |
| 2026-09-02 → 09-10 | Dependabot-config fjernet, README/.gitignore, SDK-krav | Michael | direkte på main |
| 2026-09-23 | Microsofts gamle workflows slettet; første CI-workflow `dotnet.yml` | Michael | `888e0e7` |
| 2026-09-29 | **CatalogService.api oprettet** | Mikkel | `db59b0f`, PR #12/#13 |
| 2026-09-30 | CI/CD-workflow `catalog.yml` | Michael | `2640a52`, PR #15 |
| 2026-10-05 | **OrderService.api oprettet** ("init commit"); ER-diagram | Michael | `14cfe37`, `19485e0` |
| 2026-10-20 | **ApiGateway oprettet** | xabur | `700b280` |
| 2026-10-21 | Feature-styret catalog-routing i gateway (Strangler-facade) | xabur | `d954206` |
| 2026-10-21 | `order.yml` + første OrderService-tests | Michael | `9e00036` |
| 2026-10-22 | **BasketService.api oprettet** (flyttet til rigtig mappe) | Mikkel | `65fbc49` |
| 2026-10-22 | `docker-compose.rabbitmq.yml` – **RabbitMQ indføres** | Michael | `de82440` |
| 2026-10-23 | `basket.yml` | Mikkel | `b58f170` |
| 2026-10-26 | `gateway.yml` | xabur | `82769c6` |
| 2026-10-27 | RabbitMQ-klient + CreateOrderConsumer i Order; Basket-consumer med Dispatcher Pattern | Michael; Mikkel | `5e017a5`, `2cc5bcc`; `584f4f5` (PR #92) |
| 2026-10-28 | PR #93 `feature/rabbitmq-infra` merget; Basket reply-funktionalitet | Michael; Mikkel | `afe94fe`; `971f64a` |
| 2026-11-03 | **Gateway Circuit Breaker** | xabur | `b250960`, `3e33545`, PR #96 |
| 2026-11-04 | **InventoryService.api oprettet** (ny lagerservice) | xabur | `0da069c` |
| 2026-11-06 | Catalog messaging-flow; ProcessManager/CheckoutProcess i Order (**checkout-saga starter**) | Mikkel; Michael | `75f1733`; `b11d4df`, `42d5394` |
| 2026-11-07 | CheckoutLine, OrderCheckoutReplyConsumer, refaktor af CheckoutProcessManager | Michael | `f7cbb85`, `d134dd5` |
| 2026-11-08 | **CheckoutDeadlineWorker** (timeout/kompensation); PR #98 (21 commits) | Michael | `1a5d7a4`, `4e7ccbb` |
| 2026-11-09 | Inventory på RabbitMQ; `inventory.yml` | xabur | `149d9dd`, `fb691eb` |
| 2026-11-10 | Web: CheckoutApiClient + processing-side; omdøbning af beskeder | Michael; Mikkel | `3759a6b`; `f384cd5` |
| 2026-11-12 | Order↔Inventory-integration rettet (stock-release recovery) | xabur | `f2441d8` |
| 2026-11-12 | Copilot-agent: Windows-runner + token-permissions i `dotnet.yml` | copilot-bot | `0f2fe8f`, `a3a3de4` |
| 2026-11-14 | Basket/Catalog tilpasset OrderService-kontrakten; Web BasketApiClient | Michael | `6b40826` |
| 2026-11-15 → 11-17 | Gateway-fix, logging, warm-up; PR #105/#106 (sidste merge) | xabur | `c469fab`, `afbbb02`, `ca15b5d` |

## 7. Opsummering pr. person

**Michael Pedersen (inkl. alias mpeder75)** – 70 commits, 30 merges.
Repo-ejer og integrator: oprettede repo, CI-grundlag (`dotnet.yml`, `catalog.yml`, `order.yml`),
RabbitMQ-infrastruktur (`docker-compose.rabbitmq.yml`, Order-consumer) og hele **OrderService**
inkl. checkout-sagaen (`CheckoutProcessManager` 86 %, `CheckoutRequestProducer`,
`OrderCheckoutReplyConsumer`, `CheckoutDeadlineWorker`) og dens tests. Byggede også Web-siden
af checkout (`CheckoutApiClient`, `BasketApiClient`) og rettede Basket/Catalog til Order-kontrakten.
Merget 24 af 29 PR'er.

**Mikkel Højer Jensen** – 24 commits (+ sandsynligvis 5 PR-merges som "SnappyJensen", **usikker**).
Ejer af **CatalogService** og **BasketService**: entiteter, endpoints, database/seeder,
RabbitMQ-consumers (Dispatcher Pattern) og reply-flow, samt `basket.yml`.
Arbejdede på `MHJ-*`-branches i mange små PR'er (11 PR'er).

**xabur** – 22 commits, 6 merges (rigtigt navn fremgår ikke af git).
Ejer af **ApiGateway** (routing, Circuit Breaker, `gateway.yml`) og den nye
**InventoryService** (consumer, checkout-handler, `inventory.yml`), plus næsten alle tests
for disse (ca. 5 000 testlinjer: ApiGateway.Tests, InventoryService.Tests, integrationstests).
Lavede også lager-UI i BlazorAdmin og den afsluttende integration Order↔Inventory, logging og warm-up.
Arbejder i få, store commits.

## Usikkerheder samlet

1. `SnappyJensen` = Mikkel Højer Jensen er kun en navne-slutning (efternavn).
2. `mpeder75` = Michael Pedersen er en navne-slutning (høj sikkerhed).
3. xabur's rigtige navn fremgår ikke af git.
4. Ingen squash merges, så forfatterskab er bevaret – men parprogrammering, kode skrevet af én og
   committet af en anden, eller kode kopieret fra monolitten kan ikke ses i git.
5. Manglende PR-numre (#1–#11, #16–#79, #81, #104) kan ikke forklares med git alene.
6. Hvem der startede Copilot-agenten i PR #101 fremgår ikke.
7. Uncommittede lokale ændringer i to OrderService-filer er ikke med i blame.
