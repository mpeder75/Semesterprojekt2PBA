# 12 · Hvem har lavet hvad

> Grundlag: read-only git-kommandoer (`log`, `shortlog`, `show --stat`, `blame`, `branch -a`) på `main`
> @ `9762388` (17. nov. 2026). Detaljer og alle kommandoer: `_arbejdsnoter/git.md`.
> Kun navne, ingen e-mails.

## 12.1 Afgrænsning og aliaser

- Gruppens første commit er `db9bb0b` (2026-08-27, "Initial commit"). Microsofts eShopOnWeb-historik
  blev flettet ind med merge-commit `2bfb21a` samme dag. Alle tal er derfor lavet med
  `--since=2026-08-27`.
- Alle branches er merget ind i `main` (`git branch -a --no-merged main` er tom).

| Navn i git | Commits (uden merges) | Merges | Tolkning |
|---|---|---|---|
| Michael Pedersen | 67 | 30 | Gruppemedlem |
| mpeder75 | 3 | 0 | Slået sammen med Michael Pedersen (repo-ejerens brugernavn; høj sikkerhed, men en navneslutning) |
| Mikkel Højer Jensen | 24 | 1 | Gruppemedlem |
| xabur | 22 | 6 | Gruppemedlem (rigtigt navn fremgår ikke af git; branches hedder `xzar/…`) |
| SnappyJensen | 0 | 5 | **Usikker** – sandsynligvis Mikkel Højer Jensen (samme efternavn); har kun merget PR'er via GitHub |
| copilot-swe-agent[bot] | 2 | 0 | GitHub Copilot-agent (to CI-rettelser i PR #101) |

## 12.2 Commits pr. mappe

Kommando: `git shortlog -sn --no-merges --since=2026-08-27 HEAD -- <mappe>` (Michael inkl. mpeder75).

| Mappe | Primær forfatter | Commits |
|---|---|---|
| Hele repoet | Michael Pedersen | Michael 70 · Mikkel 24 · xabur 22 · bot 2 |
| `src/OrderService.api` | **Michael Pedersen** | Michael 31 · xabur 3 |
| `src/BasketService.api` | **Mikkel Højer Jensen** | Mikkel 10 · xabur 2 · Michael 2 |
| `src/CatalogService.api` | **Mikkel Højer Jensen** | Mikkel 13 · xabur 3 · Michael 2 |
| `src/InventoryService.api` | **xabur** | xabur 11 |
| `src/ApiGateway` | **xabur** | xabur 16 · Michael 2 |
| `src/Web` | delt | Michael 5 · xabur 5 |
| `src/BlazorAdmin` | **xabur** | xabur 3 · Michael 1 |
| `tests/OrderService.Tests` | **Michael Pedersen** | Michael 10 · xabur 1 |
| `tests/ApiGateway.Tests` | **xabur** | xabur 8 · Michael 1 |
| `tests/InventoryService.Tests`, `tests/IntegrationTests/InventoryService` | **xabur** | xabur 4 + 8 |
| `tests/UnitTests/Web` | **Michael Pedersen** | Michael 2 · xabur 1 |
| `.github/workflows` | delt | Michael 9 · xabur 6 · bot 2 · Mikkel 1 |
| `docker-compose.rabbitmq.yml` | Michael Pedersen | Michael 1 |

`src/ApplicationCore`, `src/BlazorShared`, `tests/FunctionalTests` og `tests/PublicApiIntegrationTests`
har **ingen** commits fra gruppen – monolittens kerne er ikke ændret, hvilket passer med Strangler
Fig (man bygger nyt *ved siden af* i stedet for at ændre det gamle).

## 12.3 Linjer pr. forfatter

Metode: `git log --since=2026-08-27 --no-merges --numstat --format='@@%an' HEAD -- <mappe>` summeret
pr. forfatter; "uden gen." fratrækker EF-migrations, `wwwroot/lib`, `*.min.*`. Forbehold: linjetal
måler ændret tekst, ikke indsats; kode **kopieret** fra monolitten tælles hos den, der kopierede.

| Mappe | Michael Pedersen | Mikkel Højer Jensen | xabur |
|---|---|---|---|
| `src/` i alt (uden gen.) | ≈ +4 083 | ≈ +3 971 | ≈ +4 397 |
| `tests/` i alt | +2 264 | 0 | +4 978 |
| `src/OrderService.api` (uden gen.) | +2 987 | 0 | +214 |
| `src/BasketService.api` (uden gen.) | +141 | +2 082 | +41 |
| `src/CatalogService.api` (uden gen.) | +109 | +1 889 | +82 |
| `src/InventoryService.api` (uden gen.) | 0 | 0 | +1 518 |
| `src/ApiGateway` | +3 | 0 | +2 133 |
| `src/Web` | +841 | 0 | +34 |

## 12.4 Git blame på nøglefilerne

Kommando: `git blame -w --line-porcelain HEAD -- <fil> | grep "^author " | sort | uniq -c`.

| Fil | Linjer pr. forfatter |
|---|---|
| `src/OrderService.api/Services/CheckoutProcessManager.cs` (692) | Michael 594 (86 %) · xabur 98 (fra `f2441d8`, 12. nov.: lager-afstemning) |
| `src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs` | Michael 102 · xabur 2 |
| `src/OrderService.api/Producers/CheckoutRequestProducer.cs` | Michael 84 |
| `src/OrderService.api/Workers/CheckoutDeadlineWorker.cs` | Michael 70 · xabur 28 (afstemning) |
| `src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs` | Mikkel 107 · xabur 2 |
| `src/CatalogService.api/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs` | Mikkel 98 · Michael 7 (kontrakt-fix `6b40826`) · xabur 2 |
| `src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs` | xabur 100 |
| `src/InventoryService.api/Services/InventoryCheckoutHandler.cs` | xabur 160 |
| `src/ApiGateway/Program.cs` | xabur 106 |
| `src/ApiGateway/Middleware/GatewayCircuitBreakerMiddleware.cs` | xabur 97 |
| `src/Web/Services/CheckoutApiClient.cs` | Michael 78 · xabur 11 (logging) |
| `src/Web/Services/BasketApiClient.cs` | Michael 107 · xabur 1 |

(To Order-filer har ucommittede ændringer i arbejdskopien; blame er lavet på `HEAD`.)

## 12.5 De største ændringer pr. service

| Service | Commit | Dato | Forfatter | Besked |
|---|---|---|---|---|
| OrderService | `caf4723` | 2026-10-06 | Michael | Add mapping of OrderAggregate dependencies |
| OrderService | `d134dd5` | 2026-11-07 | Michael | refacrot CheckoutProcessManager |
| OrderService | `1a5d7a4` | 2026-11-08 | Michael | Added checkout deadline worker |
| OrderService | `f2441d8` | 2026-11-12 | xabur | Problemer mellem Order og Inventory resolved. Inventory upgraded to .net10 |
| BasketService | `42234f4` | 2026-10-22 | Mikkel | Added database. Added endpoints |
| BasketService | `584f4f5` | 2026-10-27 | Mikkel | Added the ability to consume RabbitMQ messages … added Dispatcher Pattern |
| BasketService | `8fa8917` | 2026-10-31 | Mikkel | Redid the flow. |
| CatalogService | `dcab4c0` | 2026-09-29 | Mikkel | Added endpoints aswell as associated classes. |
| CatalogService | `75f1733` | 2026-11-06 | Mikkel | Did the entire messaging flow. |
| InventoryService | `0da069c` | 2026-11-04 | xabur | inventory service first commit |
| InventoryService | `149d9dd` | 2026-11-09 | xabur | rabbitmq set up |
| ApiGateway | `b250960` | 2026-11-03 | xabur | circuitBreaker added to the gateway (+1 219 linjer tests) |
| Web | `3759a6b` | 2026-11-10 | Michael | Added checkout client and processing page |
| Web + Basket/Catalog | `6b40826` | 2026-11-14 | Michael | Fix checkout messaging in Basket and Catalog so they match the OrderService contract |

## 12.6 Tidslinje

| Dato | Milepæl | Hvem |
|---|---|---|
| 2026-08-27 | Repo oprettet, eShopOnWeb flettet ind | Michael |
| 2026-09-23 | Første CI-workflow (`dotnet.yml`) | Michael |
| 2026-09-29 | **CatalogService** oprettet | Mikkel |
| 2026-10-05 | **OrderService** oprettet | Michael |
| 2026-10-20/21 | **ApiGateway** oprettet; feature-styret catalog-routing (Strangler-facade) | xabur |
| 2026-10-22 | **BasketService** oprettet; **RabbitMQ** indført (`docker-compose.rabbitmq.yml`) | Mikkel; Michael |
| 2026-10-27/28 | RabbitMQ-klient i Order og Basket (Dispatcher Pattern) | Michael; Mikkel |
| 2026-11-03 | **Circuit Breaker** i gatewayen | xabur |
| 2026-11-04 | **InventoryService** oprettet | xabur |
| 2026-11-06 → 11-08 | **Checkout-saga**: `CheckoutProcess`, `CheckoutProcessManager`, reply-consumer, deadline-worker (PR #98, 21 commits) | Michael |
| 2026-11-09 | Inventory på RabbitMQ; `inventory.yml` | xabur |
| 2026-11-10 | Web: checkout-klient og status-side | Michael |
| 2026-11-12 | Order ↔ Inventory-integration (lager-afstemning) | xabur |
| 2026-11-14 | Basket/Catalog tilpasset Orders kontrakt; Web-kurvbro | Michael |
| 2026-11-15 → 11-17 | Gateway-rettelser, logging, warm-up (PR #105/#106, sidste merge) | xabur |

## 12.7 Arbejdsgang set fra git

- **Feature branches og pull requests** fra 2026-10-06; før det enkelte direkte commits på `main` i
  opstartsfasen.
- Branch-præfikser viser ejerskab: `MHJ-*` (Mikkel), `xzar/*` (xabur), `feature/*`, `fix/*`, `ci/*`,
  `chore/*` (Michael).
- **Ingen squash merges** – alle PR'er er almindelige merge-commits, så forfatterskab pr. commit er
  bevaret. (Det modsiger `docs/status.md`, der nævner "squash merge" som aftale – praksis i git er
  merge-commits.)
- Michael har merget 24 af 29 PR'er (integrator); hans egne Order-PR'er (#80, #85, #86, #93, #98) er
  merget af `SnappyJensen` – dvs. en anden end forfatteren har godkendt dem.

## 12.8 Opsummering pr. person

**Michael Pedersen** – OrderService og hele checkout-sagaen (`CheckoutProcessManager`,
`CheckoutRequestProducer`, `OrderCheckoutReplyConsumer`, `CheckoutDeadlineWorker`) og dens tests;
RabbitMQ-infrastruktur; CI-grundlaget (`dotnet.yml`, `catalog.yml`, `order.yml`); Web-siden af
checkout (`CheckoutApiClient`, `BasketApiClient`, status-siden); tilpasning af Basket/Catalog til
Order-kontrakten.

**Mikkel Højer Jensen** – CatalogService og BasketService: entiteter, endpoints, database og seed,
RabbitMQ-consumers med Dispatcher-pipeline og reply-flow; `basket.yml`.

**xabur** – ApiGateway (routing, feature-flags, Circuit Breaker, rate limiting, timeout,
`gateway.yml`), den nye InventoryService (domæne, consumer, checkout-handler, `inventory.yml`), næsten
alle gateway- og Inventory-tests (≈ 5 000 testlinjer), lager-UI i BlazorAdmin og den afsluttende
Order ↔ Inventory-integration.

**Til eksamen:** Du skal kunne forklare *alle* dele. Brug tabellen i 12.4 til at vide, hvilke filer
dine gruppemedlemmer har skrevet, så du kan læse dem igennem før eksamen (særligt gatewayens
`GatewayCircuitBreakerMiddleware`, `ServiceRoutingSelection` og Inventorys `InventoryCheckoutHandler`
og `StockService`).
