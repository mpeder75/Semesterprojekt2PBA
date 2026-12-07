# 07 · Build og deployment

> Grundlag: alle seks filer i `.github/workflows/`, Docker-filer, `infra/`, `global.json`,
> `Directory.Packages.props` og read-only kald til GitHub (`gh api`, `gh run list`, `gh secret list` –
> kun navne). Detaljer: `_arbejdsnoter/cicd.md`.

## 7.1 Overblik: ét workflow pr. deploybar enhed

```mermaid
flowchart LR
    subgraph GitHub
        PR[Pull request mod main] -->|kun .NET, ApiGateway, Inventory| CI[CI: build + test]
        PUSH[Push/merge til main] --> W1[dotnet.yml<br/>hele sln + test → Web]
        PUSH --> W2[order.yml]
        PUSH --> W3[basket.yml]
        PUSH --> W4[catalog.yml]
        PUSH --> W5[inventory.yml]
        PUSH --> W6[gateway.yml]
    end
    W1 -->|artefakt → webapps-deploy| A1[app-eshop-web]
    W2 --> A2[app-eshop-order]
    W3 --> A3[app-eshop-basket]
    W4 --> A4[app-eshop-catalog]
    W5 --> A5[app-eshop-inventory]
    W6 --> A6[eshop-yarp-gateway]
```

Hvert workflow følger samme mønster: et **build-job** (`dotnet publish` → `actions/upload-artifact@v4`)
og et **deploy-job** (`needs: build` → `actions/download-artifact@v4` → `azure/webapps-deploy@v3`).
Path filters gør, at en ændring i fx `src/OrderService.api/**` kun bygger og deployer OrderService.
Det er **uafhængig deployment** – en kerneegenskab ved microservices.

## 7.2 Workflows i detaljer

| Workflow | Triggers | Path filter | Runner | .NET | Tests i pipeline | Deploy-guard | App Service | Secret (navn) |
|---|---|---|---|---|---|---|---|---|
| `dotnet.yml` (Web) | push + PR på `main` (`:3-7`) | **Ingen** – kører altid | windows (`:20`) | 8.0.x + 10.0.x (`:26-28`) | **`dotnet test eShopOnWeb.sln`** – alle 8 testprojekter (`:33-34`) | `if: github.event_name == 'push' && github.ref == 'refs/heads/main'` (`:50`) | `app-eshop-web` (`:15`) | `AZURE_WEBAPP_PUBLISH_PROFILE` (`:61`) |
| `order.yml` | push på `main` + dispatch (`:3-10`); **ingen PR** | `src/OrderService.api/**`, `tests/OrderService.Tests/**`, workflow-filen | ubuntu | 8.0.x + 10.0.x (`:24-26`) | `dotnet test tests/OrderService.Tests` (`:27-28`) | **ingen `if:`** | `app-eshop-order` (`:15`) | `AZURE_ORDER_PUBLISH_PROFILE` (`:48`) |
| `basket.yml` | push på `main` + dispatch (`:3-9`); ingen PR | `src/BasketService.api/**`, workflow-filen | ubuntu | 10.0.x (`:22`) | **Ingen** | ingen `if:` | `app-eshop-basket` (`:13`) | `AZURE_BASKET_PUBLISH_PROFILE` (`:42`) |
| `catalog.yml` | push på `main` + dispatch (`:3-9`); ingen PR | `src/CatalogService.api/**`, workflow-filen | ubuntu | 10.0.x (`:22`) | **Ingen** | ingen `if:` | `app-eshop-catalog` (`:13`) | `AZURE_CATALOG_PUBLISH_PROFILE` (`:42`) |
| `inventory.yml` | push + PR på `main` + dispatch (`:3-22`) | Inventory src + begge testmapper + `global.json` + `Directory.Packages.props` | ubuntu (unit) + **windows** (integration, LocalDB) | 10.0.x (`:41`, `:60`) | Unit (`:42-43`) **og** integration mod LocalDB (`:61-62`) som separate jobs | `needs: [build, integration-tests]` + `if: github.ref == 'refs/heads/main'` (`:65-66`) | `app-eshop-inventory` (`:28`) | `AZURE_INVENTORY_PUBLISH_PROFILE` (`:77`) |
| `gateway.yml` | push + PR på `main` + dispatch (`:3-22`) | gateway src + tests + `global.json` + `Directory.Packages.props` | windows (`:34`) | 8.0.x + 10.0.x (`:43-46`) | `dotnet test tests/ApiGateway.Tests` (`:54-55`) | `if: github.ref == 'refs/heads/main' && (push ‖ dispatch)` (`:69`) | `eshop-yarp-gateway` (`:30`) | `YARP_PUBLISH_PROFILE` (`:83`) |

Uddrag – Inventorys fan-in (deploy kun hvis begge testjobs er grønne):

```yaml
# .github/workflows/inventory.yml:64-66
  deploy:
    needs: [build, integration-tests]
    if: github.ref == 'refs/heads/main'
```

Uddrag – Webs CI-gate (hele løsningen testes, deploy kun fra main):

```yaml
# .github/workflows/dotnet.yml:31-34 og :48-51
    - name: Build
      run: dotnet build ${{ env.SOLUTION }} --no-restore --configuration Release
    - name: Test
      run: dotnet test ${{ env.SOLUTION }} --no-build --configuration Release --verbosity normal
  …
  deploy:
    needs: build
    if: github.event_name == 'push' && github.ref == 'refs/heads/main'
```

### 7.2.1 Køres tests i pipelinen?

| Service | Egne tests i eget workflow | Testet af `dotnet.yml` (hele sln) |
|---|---|---|
| Web/monolit | – | Ja (Unit, Integration, Functional, PublicApi) |
| OrderService | Ja (kun ved push, ikke på PR) | Ja |
| InventoryService | Ja (unit + integration) | Ja |
| ApiGateway | Ja | Ja |
| BasketService | **Nej** (ingen tests findes) | – |
| CatalogService | **Nej** (ingen tests findes) | – |

Vigtigt: Service-workflowsene **venter ikke** på `dotnet.yml` – de starter parallelt på samme push
(bekræftet med `gh run list`: alle seks startede 2026-11-17T09:29:14Z på merge af PR #106). Order kan
altså deployes, selv om `dotnet.yml` fejler for en anden del af løsningen.

## 7.3 Build once – eller pr. miljø?

**Build once, deploy once.** Hvert workflow bygger artefaktet én gang og uploader det; deploy-jobbet
downloader *det samme* artefakt og deployer det. Der er kun **ét miljø** (produktion), så "promovering"
mellem miljøer (test → staging → prod) findes ikke:

- Ingen `environment:` (GitHub Environments/approvals) i nogen workflow.
- Ingen deployment slots (`slot-name` findes ikke) – der deployes direkte til produktion.
- Ingen `concurrency:` – to hurtige pushes kan deploye i vilkårlig rækkefølge.

Konfiguration pr. miljø ligger ikke i artefaktet men i App Service (App Settings/Connection strings) og
i `appsettings.Production.json` (fx gatewayens destinations, `src/ApiGateway/appsettings.Production.json:54-93`).

## 7.4 Hvordan deployes der til Azure?

- **Mål:** Azure App Service, én app pr. service (`app-eshop-web`, `-order`, `-basket`, `-catalog`,
  `-inventory`, `eshop-yarp-gateway`). Ifølge `docs/status.md`: resource group `rg-eshop-pba2`
  (Sweden Central), plan på **Free F1** (apps går i dvale; ingen Always On), Azure SQL-databaser pr.
  service og **CloudAMQP** som broker.
- **Mekanisme:** `azure/webapps-deploy@v3` med en **publish profile** pr. app gemt som GitHub secret.
  `gh secret list` viser præcis de seks secrets, workflowsene bruger (kun navne). Ingen `azure/login`/OIDC.
- **Kode-deploy, ikke containere:** Ingen workflow bygger eller pusher Docker-images.
- **Konfiguration og secrets i Azure** (ikke i repoet): connection strings (`OrderConnection` m.fl.),
  `RabbitMQ__Uri` (`amqps://…` til CloudAMQP), Webs `CheckoutService__…` – sat som App Settings
  (ifølge `docs/status.md`; kan ikke verificeres fra repoet).
- **Database-migration:** hver service migrerer sig selv ved opstart (`Database.Migrate()`), fx
  `src/OrderService.api/Data/OrderContextSeed.cs:15-18` og `src/InventoryService.api/Program.cs:29`.
  Der er ingen separat migrations-trin i pipelinen.
- **Infrastructure as Code:** `infra/main.bicep` + `azure.yaml` er **uændrede rester** fra eShopOnWeb
  (seneste commit 2023) og beskriver kun Web + to SQL-databaser + Key Vault – ingen af de nye services,
  ingen gateway, ingen RabbitMQ. Azure-ressourcerne er altså oprettet manuelt.

## 7.5 Docker og lokal opsætning

| Fil | Indhold | Bruges til |
|---|---|---|
| `docker-compose.rabbitmq.yml` (gruppens egen) | `rabbitmq:4.3-management-alpine`, porte 5672 (AMQP) og 15672 (UI), named volume, healthcheck `rabbitmq-diagnostics -q ping` (`:1-17`). Ingen bruger sat → standard `guest/guest` | Lokal broker |
| `src/ApiGateway/Dockerfile` (gruppens egen) | Multi-stage: `sdk:10.0` → `aspnet:8.0`, restore-lag før kildekode, port 8080, `USER app` (non-root) (`:1-24`) | Ikke brugt i CI/Azure |
| `src/Web/Dockerfile`, `src/PublicApi/Dockerfile` | Fra eShopOnWeb (build-image opdateret til SDK 10) | Original compose |
| `docker-compose.yml` + `.override.yml` | Fra eShopOnWeb: Web, PublicApi, Azure SQL Edge (SA-password i klartekst, `docker-compose.yml:23`) | Original lokal kørsel |

**Ingen Dockerfile** for OrderService, BasketService, CatalogService eller InventoryService, og
ingen af de nye services, gatewayen eller RabbitMQ er med i `docker-compose.yml`. Kravspecifikationen
nævner "CI/CD-pipeline med Docker" – det er opfyldt for gatewayen (Dockerfile) og lokal RabbitMQ, men
ikke som containeriseret deployment.

Lokal kørsel (ifølge README'er): start RabbitMQ med `docker compose -f docker-compose.rabbitmq.yml up -d`,
start hver service med `dotnet run`, og gatewayen på `https://localhost:7153` (`src/ApiGateway/README.md:395`).

## 7.6 SDK og versioner

- `global.json` kræver **SDK 10.0.100** (`rollForward: latestFeature`) – ændret fra 8.0.100 i commit
  `062504a` (xabur, 2026-11-12, "fixed inventory"). CLAUDE.md's "kun .NET 8 SDK" er forældet.
- Alle services targeter **net8.0** undtagen **InventoryService (net10.0)** og dens testprojekter.
  Derfor installerer flere workflows både 8.0.x og 10.0.x.
- `.devcontainer/devcontainer.json:5` bruger stadig et .NET 8-image (**Usikker**: kan formentlig ikke
  bygge med `global.json` = 10.0.100; ikke afprøvet).

## 7.7 Branch-strategi og beskyttelse af main

| Hvad | Fund | Kilde |
|---|---|---|
| Branch-model | Kortlivede feature-branches → PR → `main` ("GitHub flow"/trunk-based-lignende). Main merges ind i feature-branches for at holde dem ajour | `git log --merges` |
| Direkte commits på main | Kun i opstarten (2026-09-02 → 10-05). Derefter alt via PR | `git log --first-parent main --no-merges` |
| Merge-metode | **Merge-commits** – ingen squash eller rebase i projektperioden | `git log --first-parent main --merges` |
| Branch protection | `required_approving_review_count: 1`, ingen force push, ingen sletning | `gh api …/branches/main/protection` |
| Ruleset "PR rules" | Aktiv på `refs/heads/main`: PR med 1 review, `non_fast_forward`, `deletion`, Copilot code review ved push; admin kan bypass via PR | `gh api …/rulesets` |
| Required status checks | **Ingen** – en PR kan merges, selv om CI er rød | samme |
| PR'er | 29 merged, 12 lukkede | `gh pr list --state all` |

## 7.8 Monolit vs. microservices – build og deploy (til eksamensspørgsmål 4A)

| | Monolit (eShopOnWeb) | Microservices (projektet) |
|---|---|---|
| Build | Én løsning, ét artefakt | Ét artefakt pr. service; path filters |
| Deploy | Hele appen på én gang | Hver service for sig (uafhængig deploy) |
| Fejlradius | Fejl i én del stopper hele deploy | Fejl i Basket-deploy påvirker ikke Order |
| Test | Ét testsæt | Testsæt pr. service – men behov for contract/E2E-tests på tværs (mangler) |
| Database-ændringer | Én migration | Migration pr. service ved opstart |
| Kompleksitet | Én pipeline | Seks pipelines, seks secrets, seks App Services |
| Kendt svaghed her | – | Basket/Catalog uden tests; ingen required status checks; ingen staging; service-workflows venter ikke på fælles CI |

## 7.9 Risici fundet i pipelinen

1. **Deploy uden tests** for Basket og Catalog (ingen testprojekter, ingen test-trin).
2. `workflow_dispatch` uden branch-guard i `basket.yml`, `catalog.yml`, `order.yml`: en manuel kørsel
   fra en feature-branch ville deploye den til produktion.
3. Ingen `required_status_checks` på `main` – rød CI blokerer ikke merge.
4. Ingen staging/slots – al deploy går direkte i produktion.
5. `order.yml` kører kun ved push, ikke på PR – OrderService-tests ses først efter merge (de køres dog
   på PR via `dotnet.yml`).
