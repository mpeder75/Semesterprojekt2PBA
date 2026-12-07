# 01 · Overblik

## 1.1 Hvad systemet gør

Systemet er Microsofts referencebutik **eShopOnWeb** (en ASP.NET Core-monolit med katalog, kurv,
ordrer og login), som gruppen gradvist har brudt op i microservices med **Strangler Fig-mønstret**:
den gamle monolit kører videre, mens funktionalitet "skæres ud" i nye services bag en API Gateway.

En kunde kan stadig gøre det samme som i den oprindelige butik – se varer, lægge i kurv, logge ind og
bestille – men **bestillingen (checkout)** kan nu køre som en asynkron, beskedbaseret proces på tværs
af fire services, koordineret af en **Process Manager** i OrderService. Derudover er der kommet en
helt ny **lagerstyring** (InventoryService), som ikke fandtes i eShopOnWeb.

## 1.2 Services og komponenter

| Komponent | Projekt | Ansvar | Kommunikation |
|---|---|---|---|
| **OrderService** | `src/OrderService.api` | Ordrer + checkout-sagaen (Process Manager) | HTTP ind (start/status/læs), RabbitMQ ud (requests) og ind (replies) |
| **BasketService** | `src/BasketService.api` | Kurv | HTTP (bro fra Web), RabbitMQ request/reply |
| **CatalogService** | `src/CatalogService.api` | Varekatalog | HTTP (admin via gateway), RabbitMQ request/reply |
| **InventoryService** | `src/InventoryService.api` | **Ny**: lager og reservationer | HTTP (admin via gateway), RabbitMQ request/reply |
| **ApiGateway** | `src/ApiGateway` | YARP-gateway, strangler-facade, circuit breaker, rate limiting, timeout | HTTP |
| **Web** (monolit) | `src/Web` + `ApplicationCore` + `Infrastructure` | Butikkens UI, login, katalogvisning, egen kurv, gammel checkout | HTTP til Order/Basket (broer) |
| **PublicApi** (monolit) | `src/PublicApi` | Gammel admin-API (JWT) – lokal fallback for katalog | HTTP |
| **BlazorAdmin** | `src/BlazorAdmin` | Admin-UI (WebAssembly) inkl. ny "Manage stock" | HTTP via gateway |
| **RabbitMQ** | `docker-compose.rabbitmq.yml` (lokalt), CloudAMQP (Azure, ifølge `docs/status.md`) | Message broker | AMQP 0-9-1 |

## 1.3 Arkitekturdiagram

```mermaid
flowchart TB
    Browser["Browser<br/>(kunde / admin)"]

    subgraph Edge["Indgang"]
        GW["ApiGateway (YARP 2.3.0)<br/>routing · feature-flags · circuit breaker<br/>rate limit · timeout"]
    end

    subgraph Mono["Monolit (eShopOnWeb)"]
        WEB["Web (MVC/Razor + Identity)<br/>CheckoutService:UseOrderService"]
        PAPI["PublicApi (JWT)<br/>lokal fallback"]
        BA["BlazorAdmin (WASM)"]
        CDB[("CatalogDb<br/>katalog + kurv + ordrer")]
        IDB[("Identity-db")]
    end

    subgraph Services["Nye microservices"]
        ORD["OrderService<br/>CheckoutProcessManager"]
        BSK["BasketService"]
        CAT["CatalogService"]
        INV["InventoryService (net10.0)"]
        ODB[("OrderDb")]
        BDB[("BasketDb")]
        KDB[("CatalogService-db")]
        VDB[("InventoryDb")]
    end

    MQ{{"RabbitMQ<br/>basket.requests · catalog.requests<br/>inventory.requests · order.checkout.replies<br/>DLX eshop.checkout.dead"}}

    Browser -->|HTTPS| GW
    GW -->|"/ (catch-all, Order 100)"| WEB
    GW -->|"/api/catalog-* (flag)"| CAT
    GW -.->|"/api/catalog-* (flag fra)"| PAPI
    GW -->|"/api/orders/*"| ORD
    GW -->|"/api/baskets/* → /basket"| BSK
    GW -->|"/api/inventory/*"| INV
    WEB -->|serverer| BA
    BA -->|"apiBase = gateway"| GW

    WEB -->|"HTTP: start checkout + polling<br/>(CheckoutService:BaseUrl)"| ORD
    WEB -->|"HTTP: kurv-bro<br/>(CheckoutService:BasketBaseUrl)"| BSK

    ORD <-->|"requests / replies"| MQ
    BSK <-->|request/reply| MQ
    CAT <-->|request/reply| MQ
    INV <-->|request/reply| MQ

    WEB --- CDB
    WEB --- IDB
    PAPI --- CDB
    ORD --- ODB
    BSK --- BDB
    CAT --- KDB
    INV --- VDB
```

Læsevejledning:

- **Fuld streg fra gatewayen** = de routes, gatewayen kender (`src/ApiGateway/appsettings.json:23-146`).
- **Web → Order/Basket** går ifølge standardkonfigurationen **direkte** til servicen (porte 5233 og
  62002, `src/Web/Configuration/ConfigureWebServices.cs:22-43`), ikke via gatewayen. Det kan ændres
  med `CheckoutService:BaseUrl` for Order (stierne matcher gatewayens `order-api`), men ikke for Basket
  uden kodeændring (stien `basket/…` matcher ikke `/api/baskets/…`).
- **RabbitMQ** bruges kun mellem services, aldrig fra browser eller Web. Det svarer til gruppens
  "Opsætning A": HTTP udefra via gatewayen, service til service via RabbitMQ (`docs/status.md`, afsnit 5).
- Hver ny service har **sin egen database**. Monolitten har stadig sin delte `CatalogDb`.

## 1.4 Teknologier og versioner

| Teknologi | Version | Hvor |
|---|---|---|
| .NET target | **net8.0** for alle projekter undtagen Inventory; **net10.0** for `InventoryService.api` og dens to testprojekter | `Directory.Packages.props:4`; `src/InventoryService.api/InventoryService.api.csproj:3` |
| .NET SDK | `global.json`: `"version": "10.0.100"`, `rollForward: latestFeature` | `global.json:3-4` (**NB:** CLAUDE.md siger 8.0 – det er forældet) |
| Central Package Management | `ManagePackageVersionsCentrally = true` | `Directory.Packages.props:3` |
| RabbitMQ-klient | `RabbitMQ.Client` **7.2.2** (AMQP 0-9-1, async API) | `Directory.Packages.props` |
| RabbitMQ-broker lokalt | `rabbitmq:4.3-management-alpine`, porte 5672/15672 | `docker-compose.rabbitmq.yml:3`, `:6-7` |
| ORM | Entity Framework Core **8.0.2** + SQL Server-provider | `Directory.Packages.props` |
| Database | SQL Server LocalDB lokalt; Azure SQL i drift (ifølge `docs/status.md`) | `src/*/appsettings.json` |
| API Gateway | **Yarp.ReverseProxy 2.3.0**, **Microsoft.FeatureManagement 4.3.0**, **Polly.Core 8.9.0** | `Directory.Packages.props` |
| Endpoints | `MinimalApi.Endpoint` 1.3.0 (`IEndpoint`-klasser i Order, Catalog og PublicApi; Basket refererer pakken men mapper sine endpoints manuelt), rene Minimal APIs (Basket, Inventory) | csproj-filer; fx `src/PublicApi/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:18` |
| Repository/specification | `Ardalis.Specification` 7.0.0 | `Directory.Packages.props` |
| Tests | xUnit 2.7.0, NSubstitute 5.1.0, `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Extensions.TimeProvider.Testing` 8.10.0, MSTest (kun PublicApiIntegrationTests) | `Directory.Packages.props` |
| CI/CD | GitHub Actions, ét workflow pr. deploybar enhed | `.github/workflows/*.yml` |
| Hosting | Azure App Service (Free F1, Sweden Central ifølge `docs/status.md`) | workflows + `docs/status.md` |

## 1.5 Repo-strukturen forklaret

```text
Semesterprojekt2PBA/
├── src/
│   ├── Web, PublicApi, BlazorAdmin, BlazorShared,     ← monolitten (eShopOnWeb, Clean Architecture)
│   │   ApplicationCore, Infrastructure
│   ├── OrderService.api                                ← ny service (Process Manager)
│   ├── BasketService.api                               ← ny service
│   ├── CatalogService.api                              ← ny service (kopieret fra PublicApi)
│   ├── InventoryService.api                            ← ny service (helt ny forretningsfunktion)
│   └── ApiGateway                                      ← YARP-gateway
├── tests/                                              ← 8 testprojekter (se afsnit 8)
├── .github/workflows/                                  ← 6 workflows (se afsnit 7)
├── infra/, azure.yaml                                  ← Bicep/azd fra original eShopOnWeb
├── docker-compose*.yml                                 ← original compose + RabbitMQ
├── docs/                                               ← ADR, diagrammer, denne rapport
├── Directory.Packages.props, global.json               ← fælles versioner
└── eShopOnWeb.sln / Everything.sln                     ← løsninger
```

Vigtige strukturvalg:

1. **Hver service er ét projekt** (ikke Clean Architecture med flere assemblies som monolitten).
   Lagdeling sker med mapper: `Endpoints/`, `Entities/`, `Data/`, `Messaging/` eller `Messages/`,
   `Services/`, `Specifications/`. Inventory kalder det selv "folder-based onion-style structure within
   one project" (`src/InventoryService.api/README.md:9`).
2. **Intet delt kontraktprojekt.** Hver service har sine egne beskedklasser – fx findes
   `CheckoutMessageEnvelope` både i `src/OrderService.api/Messages/` og `src/InventoryService.api/Messages/`.
   Gruppen besluttede det ved afstemning for at undgå, at services kobles via et fælles bibliotek
   (`docs/status.md`, afsnit 5). Prisen er, at feltnavne skal holdes ens manuelt.
3. **Ingen ny service refererer monolittens projekter** (ingen `ProjectReference` til `ApplicationCore`
   eller `Infrastructure` i `src/*Service.api/*.csproj` eller `src/ApiGateway/ApiGateway.csproj`).
   Kode er i stedet *kopieret* (fx Catalogs entities).
4. **Én løsning til det hele** (`eShopOnWeb.sln`) – praktisk for udvikling, men hver service bygges og
   deployes af sit eget workflow.

## 1.6 Hvad er tilbage af monolitten, og hvad er splittet ud?

| Funktion | Status | Begrundelse/kode |
|---|---|---|
| Login/Identity | **Monolit** | `src/Web/Program.cs:48-61`, `Identity`-database |
| Katalogvisning i butikken | **Monolit** (læser `CatalogDb`) | `src/Web/Services/CatalogViewModelService.cs:21-23` |
| Katalog-admin | **Udtrukket** (CatalogService; monolit som fallback) | Gateway-flag `UseCatalogService`, `src/ApiGateway/ServiceRoutingSelection.cs:9-10` |
| Kurv (læg i, vis, ret) | **Monolit**; kopieres til BasketService ved checkout | `src/Web/Pages/Basket/Index.cshtml.cs:28-66`; bro `Checkout.cshtml.cs:121-124` |
| Checkout/oprettelse af ordre | **Udtrukket bag flag** (OrderService-saga) / monolit som standard | `src/Web/Pages/Basket/Checkout.cshtml.cs:78-86` |
| "Mine ordrer" | **Udtrukket bag samme flag** | `src/Web/Controllers/OrderController.cs:41-56` |
| Lagerstyring | **Ny** service | `src/InventoryService.api` |
| Gamle ordrer og kurve | Ligger stadig i `CatalogDb` ("to sandheder") | `src/Infrastructure/Data/CatalogContext.cs:14-20` |

**Hvorfor er det sådan?** Gruppen fulgte rækkefølgen fra `CLAUDE.md`: først fælles fundament
(gateway foran monolitten), derefter Catalog (mest læsning, nemmest), så Order (skrivning og
forretningslogik), og til sidst Basket og Inventory. UI, login og katalogvisning er bevidst blevet i
monolitten, fordi server-renderet HTML og Identity ligger der (`docs/status.md`, afsnit 5:
"Monolittens ordre-sider (controller/views) bliver i Web").

**Hvad betyder "bag flag"?** Strangler Fig kræver, at man kan skifte tilbage. Projektet har to typer
kontakter:

- **Gatewayens feature-flags** (`FeatureManagement:Use…Service`) styrer HTTP-routing til de nye
  services (`src/ApiGateway/appsettings.json:3-8`; Production: alle `true`).
- **Webs `CheckoutService:UseOrderService`** styrer, om monolitten bruger sin egen checkout eller
  OrderService-sagaen (`src/Web/Configuration/CheckoutServiceSettings.cs:14`; standard `false`).

## 1.7 Kort om det vigtigste designvalg: orkestreret saga

Checkout er implementeret som en **orkestreret saga** med OrderService som **Process Manager**:
Order sender *målrettede requests* til Basket, Catalog og Inventory og går videre, når *replies*
kommer tilbage. Alternativet – en **koreograferet** saga, hvor Basket starter og services reagerer på
hinandens events – blev overvejet og fravalgt (gruppebeslutning 2026-11-04, `docs/status.md`, afsnit 3).
Begrundelse: ét sted at se hele forløbet, nemmere fejlhåndtering og kompensation, og eksplicit
tilstand. Prisen: Order kender de andre services' kønavne og kontrakter (tættere kobling), og Order
er et centralt punkt.
