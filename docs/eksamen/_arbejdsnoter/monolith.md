# Monolitten efter udtræk – faktanoter (Web, PublicApi, BlazorAdmin, BlazorShared, ApplicationCore, Infrastructure)

Kilde: arbejdskopien (working tree) på `main`, 2026-12-01. Alle stier er relative til repo-roden.
Uncommittede ændringer i arbejdskopien rører kun `src/OrderService.api/...` (git status), ikke de seks projekter her.
Hemmeligheder er maskeret (`***`). Ingen nøgler/passwords er kopieret ind.

---

## 0. Mappeoversigt (én linje pr. mappe)

### src/Web (ASP.NET Core MVC + Razor Pages, selve butikken – "monolitten")
- `.config/` – dotnet-tools manifest (dotnet-ef).
- `Areas/Identity/` – ASP.NET Identity UI: Login/Logout/Register/ConfirmEmail (login flytter anonym kurv over, se §1).
- `Configuration/` – DI-udvidelser: cookie-opsætning, core services, web services (typed HttpClients), `CheckoutServiceSettings` (feature-flag), revoke-events.
- `Controllers/` – `OrderController` (My orders/Detail), `UserController` (giver BlazorAdmin brugerinfo + JWT), `ManageController` (konto), `Api/BaseApiController` (ubrugt).
- `Extensions/` – cache-nøgler, e-mail- og URL-helpers.
- `Features/` – MediatR-handlers `MyOrders` og `OrderDetails` (læser ordrer fra CatalogDb).
- `HealthChecks/` – `ApiHealthCheck`, `HomePageHealthCheck`.
- `Interfaces/` – view-model-services + de nye bro-klienter `IBasketApiClient`, `ICheckoutApiClient`, `IOrderApiClient`.
- `Pages/` – Razor Pages: forside (katalog), `Basket/*` (kurv, checkout, CheckoutProcessing, Success), `Admin/*` (host-side for Blazor-admin + gammel edit-side), Shared-partials.
- `Properties/` – launchSettings (Web på https://localhost:5001).
- `Services/` – view-model-services mod CatalogDb + nye HTTP-klienter `BasketApiClient`, `CheckoutApiClient`, `OrderApiClient`.
- `ViewModels/` – view-modeller inkl. nye `BasketBridgeViewModels.cs`, `CheckoutViewModels.cs`.
- `Views/` – MVC-views (Order, Manage, Shared/_Layout, _LoginPartial).
- `wwwroot/` – statiske filer (css, js, billeder, lib).
- Rodfiler: `Program.cs`, `appsettings*.json`, `Dockerfile`, `key-768c1632-…xml` (Data Protection-nøgle, se §5.6).

### src/PublicApi (monolittens gamle REST-API bag admin)
- `AuthEndpoints/` – `POST api/authenticate` (udsteder JWT).
- `CatalogBrandEndpoints/`, `CatalogTypeEndpoints/` – GET lister.
- `CatalogItemEndpoints/` – CRUD på katalogvarer (skrivende kræver Administrators-JWT).
- `Middleware/` – `ExceptionMiddleware`.
- `Properties/` – launchSettings (https://localhost:5099).

### src/BlazorAdmin (Blazor WebAssembly admin-UI, hostet af Web på /admin)
- `Helpers/` – basisklasser for komponenter, refresh-broadcast, toast.
- `JavaScript/` – JS-interop (cookies, css, route).
- `Pages/` – `CatalogItemPage/*` (List/Create/Edit/Delete/Details + ny `ManageStock.razor`), `Logout.razor`.
- `Properties/` – launchSettings.
- `Services/` – `HttpService`, `CatalogItemService`, `CatalogLookupDataService`, cachede decorators (localStorage), ny `InventoryStockService`.
- `Shared/` – layout, navmenu, spinner, toast.
- `wwwroot/` – `appsettings*.json` (baseUrls) og css.

### src/BlazorShared (delte DTO'er mellem Web/BlazorAdmin/ApplicationCore)
- `Attributes/` – `EndpointAttribute` (navn på API-endpoint pr. lookup-type).
- `Authorization/` – `Constants.Roles.ADMINISTRATORS`, `UserInfo`, `ClaimValue`.
- `Interfaces/` – `ICatalogItemService`, `ICatalogLookupDataService`, `ILookupDataResponse`.
- `Models/` – katalog-DTO'er, `ErrorDetails`.
- `BaseUrlConfiguration.cs` – konfigurationssektionen `baseUrls` (ApiBase/WebBase).

### src/ApplicationCore (domæne + forretningslogik)
- `Constants/` – `AuthorizationConstants` (hardcodede nøgler/demo-password, se §6).
- `Entities/` – Basket-, Buyer-, Order-aggregater + CatalogItem/Brand/Type.
- `Exceptions/` – BasketNotFound, Duplicate, EmptyBasketOnCheckout.
- `Extensions/` – guard- og JSON-extensions.
- `Interfaces/` – repository-, service-, logger-interfaces.
- `Services/` – `BasketService`, `OrderService`, `UriComposer`.
- `Specifications/` – Ardalis-specifikationer (kurv, katalog, ordrer).

### src/Infrastructure (data access, identity, logging)
- `Data/` – `CatalogContext` (én DbContext for katalog+kurv+ordre), `Config/*` (EF-mapping), `Migrations/`, `EfRepository`, `Queries/BasketQueryService`, seed.
- `Identity/` – `AppIdentityDbContext`, seed, `IdentityTokenClaimService` (JWT), `JwtSigningKey`, migrations.
- `Logging/` – `LoggerAdapter<T>` (IAppLogger).
- `Services/` – `EmailSender` (stub).

---

## 1. Hvad er stadig i monolitten, og hvad er flyttet? (pr. domæne)

### Overblik: der findes TO "kontakter"
1. **I Web (intern Strangler-kontakt):** `CheckoutService:UseOrderService` (bool).
   - Klassen: `src/Web/Configuration/CheckoutServiceSettings.cs:6-24` (`SectionName = "CheckoutService"` :8, `UseOrderService` :14, `BaseUrl` :17, `BasketBaseUrl` :23).
   - Bindes i `src/Web/Configuration/ConfigureWebServices.cs:21`.
   - Bruges i: `src/Web/Pages/Basket/Checkout.cshtml.cs:78`, `src/Web/Controllers/OrderController.cs:41` og `:64`.
   - **Standard = false** (bool-default; kommentar `ConfigureWebServices.cs:20`). **Der findes ingen `CheckoutService`-sektion i nogen af Webs appsettings** (`src/Web/appsettings.json`, `.Development.json`, `.Docker.json`, `.Production.json` – grep efter "CheckoutService|UseOrderService|BasketBaseUrl" i hele repoet giver kun kodefiler + gateway). Den skal altså sættes som miljøvariabel (`CheckoutService__UseOrderService=true`), jf. `docs/status.md:320` og `:425-426`. Om den er sat i Azure: **Usikker** – `docs/status.md:449` nævner "Azure App Settings for Web (UseOrderService, BaseUrl, BasketBaseUrl)" som et muligt restpunkt.
   - Der findes **ingen** `UseBasketService`/`UseCatalogService`/`UseInventoryService` i Web. De navne findes kun i gatewayen.
2. **I API Gateway (YARP):** `FeatureManagement:UseCatalogService/UseBasketService/UseOrderService/UseInventoryService`
   - `src/ApiGateway/appsettings.json:3-8` (alle false), `src/ApiGateway/appsettings.Production.json:3-8` (alle true).
   - Logik: `src/ApiGateway/ServiceRoutingSelection.cs:9-19` – Catalog har fallback til `monolith-api` (PublicApi), Basket/Order/Inventory har fallback `null` (= 503, `src/ApiGateway/ServiceRoutingFilter.cs:30-33`; tabel i `src/ApiGateway/README.md:123-128`).

### Identity / login – **stadig i monolitten**
- Cookie-auth + ASP.NET Identity i Web: `src/Web/Program.cs:48-61`, cookie-opsætning `src/Web/Configuration/ConfigureCookieSettings.cs:13-39`.
- Login-side: `src/Web/Areas/Identity/Pages/Account/Login.cshtml.cs:77-84`; flytter anonym kurv (cookie `eShop`) til brugerens kurv i **monolittens** `BasketService.TransferBasketAsync` (`:106-117`, kald :114).
- Identity-database `Microsoft.eShopOnWeb.Identity` via `AppIdentityDbContext` (`src/Infrastructure/Identity/AppIdentityDbContext.cs:7`, connection string `src/Web/appsettings.json:8`).
- Admin (Blazor) får brugerinfo + JWT fra Web: `GET /User` i `src/Web/Controllers/UserController.cs:35-39`, token lavet :100-101; Blazor henter det i `src/BlazorAdmin/CustomAuthStateProvider.cs:57` og sætter Bearer-header :82.
- PublicApi kan også logge ind: `POST api/authenticate` (`src/PublicApi/AuthEndpoints/AuthenticateEndpoint.cs:29-58`). Ingen kode i Web/BlazorAdmin/BlazorShared kalder `authenticate` (grep: ingen fund).
- Ingen af de nye services validerer JWT (grep efter `JwtBearer|IssuerSigningKey|Authorize|RequireAuthorization` i `src/CatalogService.api`, `src/OrderService.api`, `src/BasketService.api`, `src/InventoryService.api`, `src/ApiGateway`: ingen fund). Det er et bevidst valg ("Opsætning A … ingen identity/tokens i kald", `docs/status.md:124`).

### Catalog
- **Butikkens katalogvisning (forsiden) bruger stadig CatalogDb direkte** – ikke CatalogService:
  - `src/Web/Pages/Index.cshtml.cs:18-21` → `ICatalogViewModelService` → `CachedCatalogViewModelService` (`src/Web/Configuration/ConfigureWebServices.cs:17`, IMemoryCache `src/Web/Services/CachedCatalogViewModelService.cs:31-40`) → `CatalogViewModelService` som bruger `IRepository<CatalogItem/CatalogBrand/CatalogType>` (`src/Web/Services/CatalogViewModelService.cs:21-23`, :49-50, :83, :99) → `EfRepository` over `CatalogContext` (`src/Infrastructure/Data/EfRepository.cs:6-8`).
  - "Add to basket" henter pris fra CatalogDb: `src/Web/Pages/Basket/Index.cshtml.cs:40-48`.
- **Admin (BlazorAdmin) går via `baseUrls:apiBase`** (`src/BlazorAdmin/Services/HttpService.cs:22`, :28, :40, :54, :74; `CatalogItemService.cs:31-84`; `CatalogLookupDataService.cs:32-40`).
  - I Development er `apiBase` = gatewayen `https://localhost:7153/api/` (`src/BlazorAdmin/wwwroot/appsettings.Development.json:3`; gatewayen startes på 7153 ifølge `src/ApiGateway/README.md:395`).
  - Gatewayen sender `/api/catalog-items|brands|types` til CatalogService hvis `UseCatalogService=true`, ellers til PublicApi (`src/ApiGateway/appsettings.json:50-82`, `src/ApiGateway/ServiceRoutingSelection.cs:9-10`).
  - I Docker er `apiBase` = `http://localhost:5200/api/` (= PublicApi-containeren, `docker-compose.override.yml:42`) → ingen gateway i Docker (`src/BlazorAdmin/wwwroot/appsettings.Docker.json:3`).
- Den gamle Razor-admin-redigering skriver direkte til CatalogDb: `src/Web/Pages/Admin/EditCatalogItem.cshtml.cs:29-37` → `src/Web/Services/CatalogItemViewModelService.cs:18-27`. Partialen `_editCatalog.cshtml` der linker til den (`src/Web/Pages/Shared/_editCatalog.cshtml:3`) bruges ikke nogen steder (grep i `Pages/Index.cshtml` og `Pages/Admin/*.cshtml`: kun `_pagination` og `_product`). Altså reelt "dødt" men nåbart via URL.
- **Konsekvens:** Med `UseCatalogService=true` skriver admin til CatalogService' database (`Initial Catalog=OrderService.api.CatalogDb`, `src/CatalogService.api/appsettings.json:3`), mens butikken læser `Microsoft.eShopOnWeb.CatalogDb` (`src/Web/appsettings.json:7`). Se risici §11.

### Basket
- **Kurven ejes stadig af monolitten (CatalogDb, tabellerne Baskets/BasketItems).**
  - Vis kurv: `src/Web/Pages/Basket/Index.cshtml.cs:28-31` → `BasketViewModelService.GetOrCreateBasketForUser` (`src/Web/Services/BasketViewModelService.cs:28-39`).
  - Læg i kurv: `src/Web/Pages/Basket/Index.cshtml.cs:33-53` → `ApplicationCore BasketService.AddItemToBasket` (`src/ApplicationCore/Services/BasketService.cs:23-38`).
  - Opdater antal: `src/Web/Pages/Basket/Index.cshtml.cs:55-66` → `BasketService.SetQuantities` (`BasketService.cs:47-64`).
  - Kurv-tæller i headeren: `src/Web/Pages/Shared/Components/BasketComponent/Basket.cs:33-46` → `BasketQueryService` (`src/Infrastructure/Data/Queries/BasketQueryService.cs:22-30`, direkte på `CatalogContext.Baskets`).
- **BasketService (microservicen) bruges kun som "bro" ved checkout** når `UseOrderService=true`: `src/Web/Pages/Basket/Checkout.cshtml.cs:121-124` → `BasketApiClient.ReplaceBasketAsync` (se §2). Kommentar der bekræfter det: `src/Web/Interfaces/IBasketApiClient.cs:5-8`, `Checkout.cshtml.cs:101-105`.

### Order
- **Skrivesiden (opret ordre) skifter på `UseOrderService`:** `src/Web/Pages/Basket/Checkout.cshtml.cs:78-86`.
  - true → `StartCheckoutAtOrderServiceAsync()` (`:106-156`) → OrderService over HTTP.
  - false → gammel monolit-sti: `_orderService.CreateOrderAsync(...)` + `_basketService.DeleteBasketAsync(...)` (`:85-86`) → CatalogDb (Orders/OrderItems).
- **Læsesiden ("My orders"/Detail) skifter på samme flag:** `src/Web/Controllers/OrderController.cs:41-56` og `:64-86` (se §4).

### Inventory (ny service – findes ikke i eShopOnWeb)
- Web/butikken bruger **ikke** Inventory direkte (grep efter "inventory" i `src/Web`: kun i Blazor-host-sammenhæng, ingen kald). Lager reserveres af OrderService via RabbitMQ (uden for disse projekter).
- BlazorAdmin har "Manage stock": knap i `src/BlazorAdmin/Pages/CatalogItemPage/List.razor:54-56`, komponent `ManageStock.razor`, service `src/BlazorAdmin/Services/InventoryStockService.cs` (registreret `src/BlazorAdmin/Program.cs:27`). Kaldes via `apiBase` → gateway → `/api/inventory/**` (`src/ApiGateway/appsettings.json:96-108`).
- Der er **ingen** Inventory-tabel i CatalogDb (`src/Infrastructure/Data/CatalogContext.cs:14-20`).

---

## 2. De nye bro-klienter i Web/BlazorAdmin

### Registrering (alle tre i Web)
`src/Web/Configuration/ConfigureWebServices.cs:19-43` – typed HttpClients via `IHttpClientFactory`:
```csharp
22 services.AddHttpClient<ICheckoutApiClient, CheckoutApiClient>(client =>
24     var baseUrl = configuration[$"{CheckoutServiceSettings.SectionName}:BaseUrl"];
25     client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(baseUrl) ? "http://localhost:5233/" : baseUrl);
26     client.Timeout = TimeSpan.FromSeconds(10);
```
- `ICheckoutApiClient` og `IOrderApiClient`: BaseAddress = `CheckoutService:BaseUrl`, fallback `http://localhost:5233/` (:24-25, :32-33), timeout 10 s (:26, :34).
- `IBasketApiClient`: BaseAddress = `CheckoutService:BasketBaseUrl`, fallback `http://localhost:62002/` (:40-41), timeout 10 s (:42).
- **Ingen Polly/resilience-handler, ingen retry, ingen circuit breaker** på disse klienter (ingen `AddPolicyHandler`/`AddResilienceHandler`/`AddStandardResilienceHandler` i `src/Web`; `src/Web/Web.csproj:15-37` har ingen Polly/Http.Resilience-pakke. `Polly.Core` findes kun til gatewayen, `Directory.Packages.props:64`).
- **Direkte eller via gateway?**
  - `5233` er OrderService' egen HTTP-port (`src/OrderService.api/Properties/launchSettings.json:17`, `:27`), ikke gatewayen (gatewayen: `src/ApiGateway/Properties/launchSettings.json:9` = 50266/50267, eller 7153 jf. `src/ApiGateway/README.md:395`). XML-kommentaren "OrderService' adresse (gatewayen). Standard: http://localhost:5233/" (`CheckoutServiceSettings.cs:16`) er derfor misvisende: **standard er direkte til OrderService, uden om gatewayen.**
  - `62002` er BasketService' HTTP-port (`src/BasketService.api/Properties/launchSettings.json:9`) → direkte.
  - CheckoutApiClient/OrderApiClient bruger stier `api/orders/...`, som matcher gatewayens rute `order-api` (`src/ApiGateway/appsettings.json:83-95`), så de **kan** køre via gatewayen hvis `BaseUrl` sættes til gatewayen (og gatewayens `UseOrderService=true`).
  - BasketApiClient bruger stien `basket/{buyerId}/items` (`src/Web/Services/BasketApiClient.cs:46`) og `basket/{id}/items/quantities` (:60). Gatewayens Basket-rute matcher kun `/api/baskets/{**remainder}` og omskriver til `/basket` (`src/ApiGateway/appsettings.json:109-123`). **Peger man BasketBaseUrl på gatewayen, rammer `/basket/...` i stedet catch-all-ruten `web` → monolitten** (`src/ApiGateway/appsettings.json:140-145`). Kommentaren "(eller gatewayen)" i `BasketApiClient.cs:9` passer altså ikke uden ændret sti.
  - Azure: `docs/status.md:425-426` planlægger `CheckoutService__BaseUrl=<OrderService-url>` og `CheckoutService__BasketBaseUrl=<BasketService-url>` → også direkte. (Faktiske App Settings ligger uden for repoet: **Usikker**.)

### CheckoutApiClient (`src/Web/Services/CheckoutApiClient.cs`)
- `StartAsync` (:26-72):
  - `POST api/orders/checkouts` (:30), body `{ basketId, buyerId, shipToAddress }` camelCase (:32, JsonSerializerDefaults.Web :15).
  - Header `Idempotency-Key: <checkoutId>` (:34).
  - Svar: 202 → `Accepted` (:40-43); 409 → `Conflict` (:49); 400 → `Rejected` (:50); alt andet → `Unavailable` + `LogError` (:51-58).
  - `HttpRequestException` → `Unavailable` (:62-66); `TaskCanceledException` (timeout, når det ikke er brugerens cancel) → `Unavailable` (:67-71).
  - 202-svarets `StatusUrl`/Location (OrderService sætter det: `src/OrderService.api/Endpoints/OrderEndpoints/StartCheckoutEndpoint.cs:62-70`) ignoreres; Web bygger selv status-URL'en ud fra checkoutId.
  - Ingen retry i klienten; "prøv igen" overlades til brugeren med samme nøgle (`src/Web/ViewModels/CheckoutViewModels.cs:18-19`).
- `GetStatusAsync` (:74-85): `GET api/orders/checkouts/{checkoutId}` (:76); 404 → `null` (:78-81); ellers `EnsureSuccessStatusCode()` (:83, kaster `HttpRequestException`) og JSON → `CheckoutStatusViewModel` (:84). **Fanger ikke timeout** (`TaskCanceledException`) – det skal kalderen gøre (gør den ikke, se §3/§11).
- Server-siden af kontrakten: `StartCheckoutEndpoint.cs:16-19` (manglende nøgle → 400), :36-42 (samme nøgle + samme indhold = genforsøg → 202; andet indhold → 409), :45-50 (anden nøgle på kurv med aktiv checkout → 409).

### BasketApiClient (`src/Web/Services/BasketApiClient.cs`)
- `ReplaceBasketAsync(buyerId, lines)` (:28-77). Idé (kommentar :12-16): BasketService kan kun lægge til (antal lægges sammen) og rette antal pr. linje-id. Derfor:
  1. For hver linje: `POST basket/{buyerId}/items` med `{ catalogItemId, price, quantity }` (:42-48).
  2. Beregn ønskede antal pr. vare (:51-53), map BasketService' linje-id → ønsket antal, 0 for uønskede (:55-57).
  3. `PUT basket/{basketId}/items/quantities` med `{ quantities }` (:59-60).
  4. Returnér BasketService' kurv-id (:67).
- Resultat: idempotent slutresultat (gentagelse giver samme kurv), men **ikke atomisk** – N+1 HTTP-kald; fejler PUT, står kurven i BasketService midlertidigt med dobbelte antal indtil næste forsøg.
- Fejl: ikke-2xx → `BasketBridgeException` (:62-65, :81-84), tom/ugyldig kurv (:88-91), `HttpRequestException` (:69-72), timeout (:73-76). Ingen retry.
- Guard: mindst én linje (:33-36).
- Endpoints findes i BasketService: `src/BasketService.api/Endpoints/BasketEndpoints.cs:11-25`.
- `BasketLine`/`BasketBridgeException`: `src/Web/ViewModels/BasketBridgeViewModels.cs:4`, `:7-12`.
- Bemærk: prisen der sendes (:44) bruges ikke af OrderService – Order tager prisen fra Catalog-svaret (`src/OrderService.api/Services/CheckoutProcessManager.cs:244`, :498-503).

### OrderApiClient (`src/Web/Services/OrderApiClient.cs`)
- `GetOrdersAsync(buyerId)` (:24-42): `GET api/orders?buyerId=...` (:28-29), sorteret nyeste først (:32), status oversat (:38, mapping :90-97: `PendingInventory` → "Processing").
- `GetOrderAsync(buyerId, orderId)` (:44-87): **ejerskabstjek** ved først at hente købers liste (:46-52), derefter `GET api/orders/{orderId}` (:54); 404 → null (:56-59); ellers `EnsureSuccessStatusCode` (:61).
- Bruger `GetFromJsonAsync` (kaster `HttpRequestException` ved ikke-2xx). Ingen retry, ingen egen try/catch.
- Mapper til monolittens view-modeller (`OrderViewModel`, `OrderDetailViewModel`, `Address` fra ApplicationCore :4, :99-100) → views genbruges uændret.

### Interfaces
- `src/Web/Interfaces/ICheckoutApiClient.cs:9-23` (dok.: "Web sletter aldrig selv kurven; det gør BasketService" :7 – men se §3: Web sletter monolit-kurven efter Completed).
- `src/Web/Interfaces/IBasketApiClient.cs:9-17`.
- `src/Web/Interfaces/IOrderApiClient.cs:9-19`.

### ViewModels
- `src/Web/ViewModels/CheckoutViewModels.cs`: `CheckoutAddress` (:4), `StartCheckoutOutcome` Accepted/Conflict/Rejected/Unavailable (:7-20), `StartCheckoutResult` (:22), `CheckoutStatusViewModel` med `Status` (Processing/Completed/Failed), `State`, `FailureReason`, `OrderId`, `IsFinished` (:25-41).

### InventoryStockService (BlazorAdmin) (`src/BlazorAdmin/Services/InventoryStockService.cs`)
- URL: `configuration.Value.ApiBase + "inventory"` (:15) → i Development `https://localhost:7153/api/inventory` (gateway).
- `GetAsync`: `GET {ApiBase}inventory/{id}` (:19); 404 → null (:20-23); ellers `EnsureSuccessStatusCode` (:25) + JSON (:26-27).
- `SaveAsync`: create → `POST {ApiBase}inventory` `{catalogItemId, quantity}`; ellers `PUT {ApiBase}inventory/{id}` `{quantity}` (:32-34); `EnsureSuccessStatusCode` (:36).
- `DeleteAsync`: `DELETE {ApiBase}inventory/{id}` (:41-42).
- HttpClient: den fælles scoped klient med BaseAddress = host (`src/BlazorAdmin/Program.cs:23`), **ingen eksplicit timeout** (standard 100 s), ingen retry. Bearer-token fra `CustomAuthStateProvider.cs:82` sendes med, men Inventory validerer det ikke.
- Fejlhåndtering i UI: `src/BlazorAdmin/Pages/CatalogItemPage/ManageStock.razor:136-139` (load), :165-174 (save: 409/404 → genindlæs "Stock changed…", andre → "Could not save stock"), :213-220 (delete). Minimum = reserveret mængde (:105, :153-157); slet kun hvis 0/0 (:104).
- Via gateway: ja (ApiBase). Med gatewayens `UseInventoryService=false` svarer gatewayen 503 (`src/ApiGateway/README.md:127`).

---

## 3. Checkout fra brugerens side (linje for linje)

### Indgang
- Kurvsiden: `[ Checkout ]` er et **GET-link** til `./Checkout` (`src/Web/Pages/Basket/Index.cshtml:74`).
- Checkout kræver login: `[Authorize]` (`src/Web/Pages/Basket/Checkout.cshtml.cs:17`) + `AuthorizePage("/Basket/Checkout")` (`src/Web/Program.cs:86`). Anonym kurv flyttes ved login (`Login.cshtml.cs:83`, :106-117).

### GET /Basket/Checkout
- `OnGet` (`Checkout.cshtml.cs:58-62`): **CheckoutKey genereres her** – `CheckoutKey = Guid.NewGuid()` (:60) og kurven læses fra monolitten (:61, `SetBasketModelAsync` :158-170 → `GetOrCreateBasketForUser(User.Identity.Name)` :163).
- CheckoutKey er `[BindProperty]` (:55-56) og lægges som skjult felt i formularen (`src/Web/Pages/Basket/Checkout.cshtml:17`). Kommentar om formålet: dobbeltklik/genforsøg giver samme checkout (`Checkout.cshtml.cs:51-54`).
- Formularen sender linjer som skjulte felter `Items[i].Id/Quantity` (`Checkout.cshtml:39-40`); knappen er `[ Pay Now ]` (`Checkout.cshtml:71`). Fejl vises i `asp-validation-summary` (`Checkout.cshtml:27`).

### POST (bruger trykker "Pay Now") – `OnPost` (`Checkout.cshtml.cs:64-96`)
1. :68 – kurven læses igen fra monolitten (`SetBasketModelAsync`).
2. :70-73 – ugyldig ModelState → 400.
3. :75-76 – antal fra formularen skrives til **monolittens** kurv (`_basketService.SetQuantities`); resultatet (`Result<Basket>`) ignoreres.
4. :78-82 – **Strangler-kontakten**: hvis `UseOrderService` → log + `StartCheckoutAtOrderServiceAsync()`.
5. :84-86 – ellers gammel sti: log, `CreateOrderAsync(BasketModel.Id, new Address("123 Main St.", "Kent", "OH", "United States", "44240"))` (:85) og `DeleteBasketAsync` (:86) → redirect `Success` (:95).
6. :88-93 – `EmptyBasketOnCheckoutException` (kun monolit-stien) → tilbage til kurven.

### `StartCheckoutAtOrderServiceAsync` (`Checkout.cshtml.cs:106-156`)
1. :108-111 – tom kurv → redirect til kurven.
2. :113-114 – **adressen er hardcodet**: `new CheckoutAddress("123 Main St.", "Kent", "OH", "United States", "44240")` (kommentar: "der er endnu ingen adresseformular"). Samme hardcodede adresse i monolit-stien :85.
3. :115 – **BuyerId** = `BasketModel.BuyerId ?? User.Identity!.Name!` → brugernavnet (e-mail) fra monolittens kurv.
4. :116 – CheckoutKey fra formularen; tom → ny Guid (fallback).
5. :118-132 – **broen**: monolittens linjer mappes til `BasketLine(CatalogItemId, UnitPrice, Quantity)` (:121-123) og `ReplaceBasketAsync(buyerId, lines)` (:124) giver **BasketService' kurv-id** (det er det id OrderService skal bruge – ikke monolittens `BasketModel.Id`). Fejl → `LogError` + besked "We could not prepare your basket…" + samme CheckoutKey bevares + `Page()` (:126-132).
6. :134 – `_checkoutApiClient.StartAsync(checkoutKey, basketServiceBasketId, buyerId, address)`.
7. :136-152 – udfald:
   - `Accepted` → `RedirectToPage("CheckoutProcessing", new { checkoutId = checkoutKey })` (:138-139).
   - `Conflict` → "A checkout is already in progress for your basket…" (:141-143).
   - `Rejected` → `LogWarning` (:146-149) + generisk "We could not start your checkout right now. Please try again." (:150).
   - `Unavailable` → samme generiske besked (:150).
8. :154-155 – samme CheckoutKey sættes tilbage → nyt tryk på "Pay Now" = genforsøg med samme Idempotency-Key.

**BasketId:** to forskellige id'er – monolittens `BasketModel.Id` (CatalogDb.Baskets) bruges til `SetQuantities`/sletning; BasketService' id (fra broen) sendes til OrderService.

### Statussiden `CheckoutProcessing` (`src/Web/Pages/Basket/CheckoutProcessing.cshtml(.cs)`)
- Route: `@page "{checkoutId:guid}"` (`CheckoutProcessing.cshtml:1`) → URL `/Basket/CheckoutProcessing/{guid}`; `[Authorize]` (`CheckoutProcessing.cshtml.cs:14`).
- **Server-side `OnGet`** (`.cs:39-60`): henter status (:45). `HttpRequestException` → `LogWarning` og siden vises alligevel uden status (:47-52). Status `Completed` → `ClearMonolithBasketAsync()` (:54-57). Ukendt checkout (null) → 404 (:59).
- **Server-side `OnGetStatus`** (handler `Status`, `.cs:66-84`): kaldes af sidens JavaScript. Returnerer status som `JsonResult` (:77), 404 hvis ukendt, og **503** hvis OrderService ikke kan nås (`HttpRequestException`, :79-83). `Completed` → rydder monolit-kurven (:72-75).
- **Kompenserende oprydning** `ClearMonolithBasketAsync` (`.cs:91-113`): sletter den aktuelle brugers monolit-kurv (:102-107); fejl logges som warning og ignoreres (:109-112). Kommentar: først ved Completed, så en mislykket checkout lader kunden beholde kurven (:86-90).
- **Polling er i JavaScript (klient-side) mod Webs egen handler, som så kalder OrderService (server-side):**
  - Status-URL: `Url.Page("CheckoutProcessing", "Status", new { checkoutId })` (`CheckoutProcessing.cshtml:29`).
  - Startværdi fra serveren: `@Html.Raw(JsonSerializer.Serialize(Model.Checkout))` (:31).
  - Interval: **2 s de første 30 s, derefter 5 s** (`nextDelay`, :52-55). Første poll efter 2 s (:74).
  - **Ingen max-antal forsøg / ingen endelig timeout** – der polles så længe fanen er åben. Efter 30 s vises "This is taking longer than usual. Your order is still being processed." (:17, :65).
  - Ikke-OK svar (404/503/500) og netværksfejl behandles som "ikke færdig" → poll igen (:59, :66, :68).
  - Færdig (`Completed`/`Failed`): `finish()` (:39-50). Completed → "Thanks for your Order!" + "Your order number is X." (:42-44). Failed → "We could not complete your order" + "Your basket has not been changed. " + `failureReason` (:45-48) og "Back to basket"-link vises (:48). `textContent` bruges (ingen HTML-injektion).
  - Links "Continue Shopping…"/"Back to basket" (:19-23).
- `Success`-siden (`src/Web/Pages/Basket/Success.cshtml.cs:11-18`, `Success.cshtml:14`) er statisk "Thanks for your Order!" og bruges **kun af monolit-stien** (`Checkout.cshtml.cs:95`).

### Fundne fejl i flowet (detaljer i §11)
- `JsonSerializer.Serialize(Model.Checkout)` (`CheckoutProcessing.cshtml:31`) bruger standardindstillinger → **PascalCase** (`"Status"`), men scriptet læser `initial.status` (:71) → startværdien bruges aldrig; siden venter altid ≥2 s på første poll. (`OnGetStatus`' `JsonResult` er camelCase, så polling virker.)
- Timeout (`TaskCanceledException`, 10 s) fanges ikke i `OnGet`/`OnGetStatus` (kun `HttpRequestException`, `.cs:47`, :79) → 500. For polling er det harmløst (scriptet poller videre), men `OnGet` giver fejlside.

---

## 4. "My orders" og ordredetaljer

- `src/Web/Controllers/OrderController.cs`:
  - `MyOrders` (:35-57): hvis `UseOrderService` → `_orderApiClient.GetOrdersAsync(User.Identity.Name)` (:41-46) – **OrderService**. `HttpRequestException` → 503 "Your orders are temporarily unavailable…" (:47-51). Ellers MediatR `GetMyOrders` (:54) – **CatalogDb**.
  - `Detail(orderId)` (:59-87): flag → `GetOrderAsync(User.Identity.Name, orderId)` (:64-71), null → 400 "No such order found for this user." (:70); `HttpRequestException` → 503 (:72-76). Ellers MediatR `GetOrderDetails` (:79-86).
- `src/Web/Features/MyOrders/GetMyOrdersHandler.cs:18-31`: `IReadRepository<Order>` + `CustomerOrdersSpecification(UserName)` (`src/ApplicationCore/Specifications/CustomerOrdersSpecification.cs:8-12`) → CatalogDb.Orders. Status sættes ikke → standard "Pending" (`src/Web/ViewModels/OrderViewModel.cs:7`, :12).
- `src/Web/Features/OrderDetails/GetOrderDetailsHandler.cs:18-44`: `OrderWithItemsByIdSpec(OrderId)` (:21) → CatalogDb. **Spec'en filtrerer kun på id, ikke på køber** (`src/ApplicationCore/Specifications/OrderWithItemsByIdSpec.cs:8-13`); `UserName` i requesten (`GetOrderDetails.cs:8`) bruges ikke → enhver indlogget bruger kan se enhver ordre i monolit-stien (arvet fra eShopOnWeb). OrderService-stien har ejerskabstjek (`OrderApiClient.cs:46-52`).
- Når flaget er tændt vises gamle ordrer fra CatalogDb ikke (bevidst, `docs/status.md:438`) → "to sandheder" for ordrer (`docs/status.md:170`).
- View: `src/Web/Views/Order/MyOrders.cshtml:29-32` viser "Cancel"-link når status er "submitted" til action `cancel`, som ikke findes i `OrderController` (dødt link; status bliver aldrig "submitted" – mapping `OrderApiClient.cs:90-97`).

---

## 5. Program.cs og Configuration/*

### 5.1 Web DI (`src/Web/Program.cs`)
- :23 `builder.Logging.AddConsole()`.
- :25-31 – Lokal/Docker/in-memory: `Infrastructure.Dependencies.ConfigureServices` (`src/Infrastructure/Dependencies.cs:11-39`: CatalogContext + AppIdentityDbContext på SQL Server, eller InMemory hvis `UseOnlyInMemoryDatabase`).
- :32-46 – "prod"-gren med Azure Key Vault + `EnableRetryOnFailure()` (:39, :44). Grenen bruges kun hvis `CatalogConnection` er tom, men `src/Web/appsettings.json:7` har den → grenen er reelt død medmindre connection string fjernes (infra-variablerne findes i `infra/main.bicep:60-62`).
- :48 cookie-settings; :50-56 `AddAuthentication(Cookies).AddCookie(HttpOnly, SecurePolicy.Always, SameSite.Lax)`; :58-61 `AddIdentity<ApplicationUser, IdentityRole>().AddDefaultUI().AddEntityFrameworkStores<AppIdentityDbContext>()`.
- :63 `ITokenClaimsService` → `IdentityTokenClaimService`; :65 `AddCoreServices` (`ConfigureCoreServices.cs:12-29`: EfRepository, monolittens `BasketService`, `OrderService`, `BasketQueryService`, `UriComposer`, `IAppLogger<>`→`LoggerAdapter<>`, `EmailSender`); :66 `AddWebServices` (`ConfigureWebServices.cs:9-46`: MediatR, view-model-services, `CheckoutServiceSettings`, tre typed HttpClients).
- :69 MemoryCache; :70-87 routing/MVC/RazorPages.
- :89-92 health checks; :93-97 `/allservices` (Ardalis.ListStartupServices).
- :100-115 Blazor: `baseUrls` (påkrævet sektion :100), en scoped `HttpClient` med BaseAddress = `WebBase` (:105-108), `ToastService`, `HttpService`, `AddBlazorServices` – kommentar "Required Services for Prerendering" (:104). Admin-siden prerenderes dog ikke (kun `<div id="admin">` + `blazor.webassembly.js`, `src/Web/Pages/Admin/Index.cshtml:69-71`), så disse registreringer er formentlig ubrugte (**Usikker**). `InventoryStockService` er ikke registreret i Web (kun i `src/BlazorAdmin/Program.cs:27`) – uden prerendering er det uden betydning.
- :125-142 seeding af CatalogDb og Identity ved opstart (`Migrate()` i `CatalogContextSeed.cs:19-22`, `AppIdentityDbContextSeed.cs:15-18`).
- :144-152 `CatalogBaseUrl` sættes som `PathBase` (arvet; tom i `appsettings.json:10`).
- :172-185 dev/Docker: developer exception page, `/allservices`, migrations-endpoint; ellers `UseExceptionHandler("/Error")` + HSTS.
- :187-202 pipeline: HTTPS-redirect, Blazor framework files, static files, routing, cookie policy, `UseAuthentication`, `UseAuthorization`, routes, `MapFallbackToFile("index.html")`.

### 5.2 HttpClient-registreringer – samlet
| Klient | Hvor | BaseAddress | Timeout | Resilience |
|---|---|---|---|---|
| `ICheckoutApiClient` (typed) | `ConfigureWebServices.cs:22-27` | `CheckoutService:BaseUrl` / `http://localhost:5233/` | 10 s | ingen |
| `IOrderApiClient` (typed) | `:30-35` | samme | 10 s | ingen |
| `IBasketApiClient` (typed) | `:38-43` | `CheckoutService:BasketBaseUrl` / `http://localhost:62002/` | 10 s | ingen |
| scoped `HttpClient` (Blazor-prerender) | `Program.cs:105-108` | `baseUrls:webBase` | standard | ingen |
| `new HttpClient()` i health checks | `ApiHealthCheck.cs:24`, `HomePageHealthCheck.cs:25` | – | standard (100 s) | ingen |
| BlazorAdmin scoped `HttpClient` | `src/BlazorAdmin/Program.cs:23` | host-adressen | standard | ingen |

### 5.3 Health checks (`src/Web/HealthChecks`)
- Registrering `Program.cs:89-92`; endpoints `/health` (alle checks, JSON-svar :154-171), `home_page_health_check` (:199) og `api_health_check` (:200).
- `ApiHealthCheck` (`ApiHealthCheck.cs:19-33`): `GET {ApiBase}catalog-items` og leder efter teksten ".NET Bot Black Sweatshirt" (:23-27) → **dyb (deep) check** af katalog-API'et gennem gatewayen (CatalogService eller PublicApi afhængigt af flag). `new HttpClient()` pr. kald, ingen timeout/try-catch (frameworket markerer exceptions som Unhealthy).
- `HomePageHealthCheck` (`HomePageHealthCheck.cs:18-34`): henter Webs egen forside og leder efter samme tekst → dyb check af Web + CatalogDb.
- **Ingen** checks for OrderService, BasketService, RabbitMQ eller Identity-db. Ingen opdeling i liveness/readiness.

### 5.4 Logging
- Console-provider (`Program.cs:23`); niveauer: `src/Web/appsettings.json:11-19` (Warning), `.Development.json:6-12` (Debug).
- Se §10.

### 5.5 Auth (cookie, Identity)
- Identity-cookie: `ConfigureCookieSettings.cs:22-34` – navn `EshopIdentifier` (:11, :31), 60 min (:10, :26), `LoginPath`/`LogoutPath` (:27-28), `IsEssential` (:32). `CookiePolicyOptions.MinimumSameSitePolicy = Strict` (:20).
- **Usikker (sandsynlig fejl, arvet):** `options.Cookie = new CookieBuilder { … }` (:29-33) erstatter hele cookie-builderen, så `HttpOnly = true` fra :25 nulstilles (en ny `CookieBuilder` har så vidt vides `HttpOnly = false` som standard). Desuden konfigurerer `Program.cs:50-56` skemaet "Cookies", mens Identity logger ind med sit eget "Identity.Application"-skema – de indstillinger rammer formentlig ikke login-cookien.
- Logout-revokering via `IMemoryCache` (`RevokeAuthenticationEvents.cs:23-34`, sat i `UserController.cs:47-54`) – kun én instans (TODO `RevokeAuthenticationEvents.cs:11`).

### 5.6 Data Protection og `src/Web/key-768c1632-cf7b-41a9-bb7a-bff228ae8fba.xml`
- Filen er en **ASP.NET Core Data Protection-nøgle** (key ring XML): `<key id="768c1632-…">` (:2), oprettet 2021-12-01 (:3), **udløbet 2022-03-01** (:5), AES-256-CBC + HMACSHA256 (:8-9), og `<masterKey>` med kommentaren "Warning: the key below is in an unencrypted form." (:10-13). Selve nøgleværdien (:12) står **i klartekst** (ikke kopieret her).
- Den er **tracked i git** (`git ls-files` viser den) og kom ind med upstream-eShopOnWeb-commit `13fed89` (2021-12-01, "update nuget package and adapt dockerfile to .net 6 (#639)") – altså arvet, ikke lavet af gruppen.
- Den **bruges ikke af koden**: grep efter `DataProtection|PersistKeys` i `src` giver ingen fund; den er ikke nævnt i `src/Web/Web.csproj`. Uden `AddDataProtection().PersistKeysTo…` bruger ASP.NET Core standardplacering (lokalt brugerprofil, i Azure App Service `%HOME%`) – **Usikker** om den kommer med i publish (XML-filer er normalt ikke Content i Web-SDK'et).
- Vurdering: det er en (udløbet, ubrugt) hemmelighed committet til repoet. `.gitignore` ignorerer `*.key` (:120) men ikke `key-*.xml`. Anbefaling: slet filen og tilføj mønster til `.gitignore`; nævn det som "secret hygiene" i rapporten.

---

## 6. appsettings*.json (Web, PublicApi, BlazorAdmin) + hemmeligheder

### Web
| Fil | baseUrls (apiBase / webBase) | Connection strings | Andet |
|---|---|---|---|
| `src/Web/appsettings.json` | :3 `https://localhost:7153/api/` (gateway) / :4 `https://localhost:44315/` (IIS Express SSL-port, `src/Web/Properties/launchSettings.json:7`) | :7 `CatalogConnection` LocalDB `Microsoft.eShopOnWeb.CatalogDb`, :8 `IdentityConnection` LocalDB `Microsoft.eShopOnWeb.Identity` (Integrated Security, intet password) | :10 `CatalogBaseUrl: ""`; :11-19 Logging (Warning). **`AllowedHosts` ligger inde i `Logging`** (:18) og virker derfor ikke som host-filter (arvet). |
| `src/Web/appsettings.Development.json` | :3-4 begge `https://localhost:7153/...` (gateway) | – | :6-12 Debug |
| `src/Web/appsettings.Docker.json` | :7 `http://localhost:5200/api/` (PublicApi-container) / :8 `http://host.docker.internal:5106/` | :3-4 SQL Server `sqlserver,1433` med `User Id=sa;Password=***` – **password i klartekst** | |
| `src/Web/appsettings.Production.json` | :3-4 Azure-gatewayen (`eshop-yarp-gateway-…azurewebsites.net`) | – (sættes i Azure) | |
- **Ingen `CheckoutService`-sektion** i nogen af filerne (se §1).
- Web kører på `https://localhost:5001` (`src/Web/Properties/launchSettings.json:18`, :27).

### PublicApi
| Fil | baseUrls | Connection strings |
|---|---|---|
| `src/PublicApi/appsettings.json` | :3 `https://localhost:5099/api/` / :4 `https://localhost:5001/` | :7-8 LocalDB (samme to databaser som Web) | 
| `src/PublicApi/appsettings.Development.json` | :3-4 `https://localhost:7001/...` – porten 7001 matcher ingen launchSettings i repoet (**Usikker** på formål). Bruges som CORS-origin (`src/PublicApi/Program.cs:76`). | – |
| `src/PublicApi/appsettings.Docker.json` | :7-8 som Web Docker | :3-4 `sa`-**password i klartekst** |
- `AllowedHosts` også inde i `Logging` (`src/PublicApi/appsettings.json:18`).

### BlazorAdmin (`src/BlazorAdmin/wwwroot/`)
- `appsettings.json:3-4` → `https://localhost:7153/api/` / `https://localhost:44315/`.
- `appsettings.Development.json:3-4` → begge 7153 (gateway).
- `appsettings.Docker.json:3-4` → `http://localhost:5200/api/` / `http://host.docker.internal:5106/`.
- `appsettings.Production.json:3-4` → Azure-gatewayen.
- Ingen hemmeligheder (filerne sendes til browseren).

### Andre klartekst-hemmeligheder fundet undervejs
- `docker-compose.yml:23` – `SA_PASSWORD=***` (klartekst).
- `src/ApplicationCore/Constants/AuthorizationConstants.cs:5` `AUTH_KEY` (ubrugt, grep), `:8` `DEFAULT_PASSWORD` (demo-password for seed-brugere, bruges i `AppIdentityDbContextSeed.cs:23`, :30 og `IdentityTokenClaimService.cs:36`), `:11` `JWT_SECRET_KEY` (legacy JWT-signeringsnøgle, bruges i `JwtSigningKey.cs:23`) – alle i klartekst i koden.
- `src/Web/key-…xml:12` – Data Protection-masterkey i klartekst (§5.6).
- Ingen `Authentication:JwtSigningKey` eller `Authentication:SeedAdminPassword` i nogen config-fil (grep) → legacy-nøglen bruges lokalt.

---

## 7. PublicApi

- **JWT-opsætning:** `src/PublicApi/Program.cs:52-68` – `AddJwtBearer` med `IssuerSigningKey = new SymmetricSecurityKey(JwtSigningKey.GetConfiguredKey(builder.Configuration) ?? JwtSigningKey.GetLegacyKey())` (:63-64), `RequireHttpsMetadata = false` (:58), `ValidateIssuer = false`, `ValidateAudience = false` (:65-66).
- **Signing key:** `src/Infrastructure/Identity/JwtSigningKey.cs:10-21` læser `Authentication:JwtSigningKey` (Base64, min. 32 bytes, ellers exception :17-18); fallback `GetLegacyKey()` = ASCII af den hardcodede `AuthorizationConstants.JWT_SECRET_KEY` (:23). Samme logik i token-udstederen `IdentityTokenClaimService.cs:28-29`; token udløber efter 7 dage (:48), HMAC-SHA256 (:49).
  - Hærdning: hvis en rigtig nøgle er konfigureret og admin stadig bruger demo-password, udelades admin-rollen i tokenet (`IdentityTokenClaimService.cs:34-42`), og admin seedes ikke uden `SeedAdminPassword` (`AppIdentityDbContextSeed.cs:25-31`).
- **Endpoints:**
  - `POST api/authenticate` – `AuthEndpoints/AuthenticateEndpoint.cs:29-58` (lockoutOnFailure = true :44).
  - `GET api/catalog-brands` – `CatalogBrandEndpoints/CatalogBrandListEndpoint.cs:27`.
  - `GET api/catalog-types` – `CatalogTypeEndpoints/CatalogTypeListEndpoint.cs:27`.
  - `GET api/catalog-items` – `CatalogItemEndpoints/CatalogItemListPagedEndpoint.cs:31`.
  - `GET api/catalog-items/{catalogItemId}` – `CatalogItemGetByIdEndpoint.cs:25`.
  - `POST api/catalog-items` – `CreateCatalogItemEndpoint.cs:29-30` (`[Authorize(Roles = Administrators, AuthenticationSchemes = JwtBearer)]`).
  - `PUT api/catalog-items` – `UpdateCatalogItemEndpoint.cs:27-28` (samme Authorize).
  - `DELETE api/catalog-items/{catalogItemId}` – `DeleteCatalogItemEndpoint.cs:20-21` (samme Authorize).
  - Swagger altid slået til (`Program.cs:164-171`).
- **ExceptionMiddleware** (`src/PublicApi/Middleware/ExceptionMiddleware.cs`): global try/catch (:22-32); `DuplicateException` → 409 + `ErrorDetails` (:38-46, logges ikke); alt andet → `LogError` med TraceId (:49) + 500 **med `exception.Message` i svaret** (:50-55) → mulig informationslækage.
- Pipeline: `UseMiddleware<ExceptionMiddleware>` (:153), CORS (:159), `UseAuthorization` (:161). Der kaldes ikke eksplicit `UseAuthentication()` – i .NET 7+ tilføjer `WebApplication` den automatisk når `AddAuthentication` er registreret (**Usikker**, ikke testet her).
- PublicApi bruger monolittens `CatalogContext` direkte (`Program.cs:32`, :38-39) og seeder CatalogDb + Identity ved opstart (:129-146).
- **Bruges PublicApi stadig?**
  - Lokalt: ja, som gatewayens **fallback for katalog** når `UseCatalogService=false` (`ServiceRoutingSelection.cs:9-10`), og for de umærkede ruter `api-login` (`/api/authenticate`), `public-api` (`/api/{**}`) og `public-api-swagger` (`src/ApiGateway/appsettings.json:24-36`, :124-139). Docker-compose bygger den stadig (`docker-compose.yml:11-17`).
  - Production: **nej** – `monolith-api` har tomme destinations (`src/ApiGateway/appsettings.Production.json:55-57`) og `UseCatalogService=true` (:4). Ingen workflow deployer PublicApi (`.github/workflows/`: basket, catalog, dotnet (Web), gateway, inventory, order; `dotnet.yml:12-15` deployer kun Web). `/api/authenticate` i Production peger derfor på et cluster uden destination (forventet 503 fra YARP – **Usikker**, ikke afprøvet).
  - Konklusion: CatalogService har erstattet PublicApi i Production; PublicApi lever kun som lokal fallback (Strangler-"rollback"-vej).

---

## 8. Databaser

### CatalogDb (`Microsoft.eShopOnWeb.CatalogDb`)
- Én DbContext med alle tre domæner: `src/Infrastructure/Data/CatalogContext.cs:14-20` – `Baskets`, `CatalogItems`, `CatalogBrands`, `CatalogTypes`, `Orders`, `OrderItems`, `BasketItems`.
- Én generisk repository-klasse bundet til den context: `src/Infrastructure/Data/EfRepository.cs:6-8` → alle aggregater (Basket, Order, CatalogItem) går gennem samme `CatalogContext`.
- Tabeller (fra `src/Infrastructure/Data/Migrations/CatalogContextModelSnapshot.cs`):
  - `Baskets` (:34-50), `BasketItems` (:52-77, kolonne `CatalogItemId` :63-64, FK → Baskets cascade :197-204).
  - `CatalogBrands` (:79-95, HiLo `catalog_brand_hilo`), `CatalogTypes` (:134-150, HiLo `catalog_type_hilo`).
  - `Catalog` (= CatalogItems, :97-132; tabelnavn sat i `src/Infrastructure/Data/Config/CatalogItemConfiguration.cs:11`; FK → CatalogBrands/CatalogTypes :206-223).
  - `Orders` (:152-171) med ejet `ShipToAddress` (kolonner i Orders, :225-266; config `OrderConfiguration.cs:19-43`).
  - `OrderItems` (:173-195, FK → Orders :268-272) med ejet snapshot `ItemOrdered` (`CatalogItemId`, `ProductName`, `PictureUri` i samme tabel, :274-296; config `OrderItemConfiguration.cs:11-18`).
- **Ingen database-FK fra kurv/ordre til katalog**: `BasketItems.CatalogItemId` og `OrderItems.ItemOrdered_CatalogItemId` er rene tal uden FK (snapshot :52-77, :274-296). Koblingen er derfor:
  1. samme database og samme DbContext/transaktion,
  2. kode der joiner på tværs: `BasketViewModelService.GetBasketItems` læser Catalog for navn/billede (`src/Web/Services/BasketViewModelService.cs:53-75`); `OrderService.CreateOrderAsync` læser kurv + katalog og skriver ordre (`src/ApplicationCore/Services/OrderService.cs:30-52`).
- **Deles den stadig i monolitten?** Ja:
  - Katalog: forsiden (§1) og PublicApi.
  - Kurv: alle kurv-operationer i Web (§1) – uanset flag.
  - Ordrer: monolit-checkout og "My orders" når `UseOrderService=false`; gamle ordrer ligger der stadig.
- De nye services har egne databaser: CatalogService `OrderService.api.CatalogDb` (`src/CatalogService.api/appsettings.json:3` – navnet ligner en kopi-fejl, men det er en separat db), BasketService `BasketService.api.BasketDb` (`src/BasketService.api/appsettings.json:3`), OrderService `OrderService.api.OrderDb` (`src/OrderService.api/appsettings.json:3`). Ingen af de nye services refererer monolittens projekter (ingen `ProjectReference` i `src/*Service.api/*.csproj` / `src/ApiGateway/*.csproj`; ingen `Microsoft.eShopWeb.ApplicationCore|Infrastructure`-using).

### Identity-db (`Microsoft.eShopOnWeb.Identity`)
- `AppIdentityDbContext : IdentityDbContext<ApplicationUser>` (`src/Infrastructure/Identity/AppIdentityDbContext.cs:7-21`), migration `src/Infrastructure/Identity/Migrations/20201202111612_InitialIdentityModel.cs`.
- Seed: demo-bruger + admin (`AppIdentityDbContextSeed.cs:20-38`).
- Bruges af Web (login) og PublicApi (authenticate). Ikke flyttet til en service.

---

## 9. ApplicationCore – bruges OrderService/BasketService stadig?

- `OrderService.CreateOrderAsync` (`src/ApplicationCore/Services/OrderService.cs:30-52`): eneste kald er `src/Web/Pages/Basket/Checkout.cshtml.cs:85` → **kun når `UseOrderService=false`** (standard!). Registreret `ConfigureCoreServices.cs:19`. Bygger ordren fra CatalogDb-kurv + CatalogDb-katalog og gemmer i CatalogDb.Orders.
- `BasketService` (`src/ApplicationCore/Services/BasketService.cs`) bruges **altid** (uafhængigt af flag):
  - `AddItemToBasket` – `src/Web/Pages/Basket/Index.cshtml.cs:47`.
  - `SetQuantities` – `Index.cshtml.cs:64`, `Checkout.cshtml.cs:76`.
  - `DeleteBasketAsync` – `Checkout.cshtml.cs:86` (monolit-sti), `CheckoutProcessing.cshtml.cs:106` (efter Completed).
  - `TransferBasketAsync` – `src/Web/Areas/Identity/Pages/Account/Login.cshtml.cs:114`.
- `BasketQueryService.CountTotalBasketItems` – altid (header-tæller, `Basket.cs:38`, :45).
- PublicApi bruger ikke `IBasketService`/`IOrderService` (grep).

---

## 10. Logging

- **Abstraktion:** `IAppLogger<T>` har kun `LogInformation` og `LogWarning` (`src/ApplicationCore/Interfaces/IAppLogger.cs:7-11`); implementering `LoggerAdapter<T>` videresender til `ILogger<T>` (`src/Infrastructure/Logging/LoggerAdapter.cs:6-23`). Registreret i Web (`ConfigureCoreServices.cs:25`) og PublicApi (`Program.cs:43`). Bruges i `BasketService` (`BasketService.cs:14`, :57).
- **Providers:** kun Console (`src/Web/Program.cs:23`, `src/PublicApi/Program.cs:30`) + ASP.NET-standardproviders. BlazorAdmin: `builder.Logging.AddConfiguration(...)` (`src/BlazorAdmin/Program.cs:37`) → browserkonsollen.
- **Struktureret?** Ny kode bruger message templates med navngivne felter (struktureret):
  - `CheckoutApiClient.cs:56-57` (`{StatusCode}`, `{CheckoutId}`), :64, :69;
  - `Checkout.cshtml.cs:80` (`{BasketId}`), :84, :91, :128 (`{CheckoutId}`), :148;
  - `CheckoutProcessing.cshtml.cs:50`, :81, :111; `OrderController.cs:49`, :74 (`{OrderId}`);
  - `ExceptionMiddleware.cs:49` (`{TraceId}`); `CatalogContextSeed.cs:54` (`{RetryAttempt}`).
  - Ældre kode bruger string-interpolation (ikke struktureret): `RevokeAuthenticationEvents.cs:30`, `BasketService.cs:57`, `src/BlazorAdmin/Services/CatalogLookupDataService.cs:38`.
- **Korrelation:** Web sender ingen correlation-/trace-header til services (eneste ekstra header er `Idempotency-Key`, `CheckoutApiClient.cs:34`). `CheckoutId` fungerer i praksis som korrelations-id i logs (Web logger `{CheckoutId}`).
- **Central logning (ELK m.m.): Ikke fundet i koden.** Søgt (case-insensitivt) i hele repoet (ekskl. bin/obj/lib) efter `Serilog`, `Elastic`, `Kibana`, `Logstash`, `OpenTelemetry`, `ApplicationInsights`, `Seq`, `Prometheus`, `Grafana`:
  - `README.md:34` – kun kravteksten (ELK/Prometheus nævnt som eksempel).
  - `infra/core/host/appservice.bicep:6`, :73, :95-96 – Bicep-parameter der *kan* sætte `APPLICATIONINSIGHTS_CONNECTION_STRING`; ingen App Insights-SDK i nogen csproj/`Directory.Packages.props` (grep). Om App Service-"codeless" instrumentering er slået til i Azure: **Usikker** (uden for repo).
  - `Elastic` i `appservice.bicep:31`, :52 er `minimumElasticInstanceCount` (skalering), ikke Elasticsearch.
  - Ingen Serilog/OpenTelemetry/Elastic-pakker i `Directory.Packages.props` (grep).

---

## 11. Fejl, risici og mangler (konkret)

### Strangler/integration
1. **Flaget står slået fra i alle config-filer** → uden miljøvariabel kører Web 100 % monolitisk (gammel checkout, ordrer i CatalogDb). `CheckoutServiceSettings.cs:14`, ingen sektion i `src/Web/appsettings*.json`.
2. **Web går uden om gatewayen som standard** for Order og Basket (`ConfigureWebServices.cs:25`, :33, :41 → porte 5233/62002). Dermed ingen circuit breaker/rate limit/timeout fra gatewayen på de kald, og Web har heller ingen selv (§2). XML-doc `CheckoutServiceSettings.cs:16` siger "gatewayen".
3. **BasketApiClient kan ikke gå via gatewayen** med nuværende stier (`BasketApiClient.cs:46`, :60 vs. gateway-rute `/api/baskets/**` i `src/ApiGateway/appsettings.json:117-121`).
4. **To kurve** (monolit-kurv + BasketService-kurv) synkroniseres kun ved checkout (bro). Hvis kunden lukker fanen før Completed, ryddes monolit-kurven ikke (`docs/status.md:430`). `ClearMonolithBasketAsync` sletter hele kurven – også varer lagt i under checkouten (`CheckoutProcessing.cshtml.cs:102-107`).
5. **To katalog-kilder:** butikken (Web) læser `Microsoft.eShopOnWeb.CatalogDb`; admin skriver til CatalogService' db når `UseCatalogService=true` (`src/CatalogService.api/appsettings.json:3`). Nye/ændrede varer i admin ses ikke i butikken (og omvendt). **Prisen kunden ser** (monolit, `Index.cshtml.cs:40-48`) kan afvige fra prisen Order bruger (CatalogService' pris, `CheckoutProcessManager.cs:244`, :501); `BasketLine.UnitPrice` ignoreres (`docs/status.md:431`).
6. **To ordre-kilder:** gamle ordrer i CatalogDb, nye i OrderService; "My orders" viser kun én af dem afhængigt af flaget (`OrderController.cs:41-56`).
7. **Hardcodet leveringsadresse** begge steder: `Checkout.cshtml.cs:85` og :114.

### Fejlhåndtering
8. Timeout (`TaskCanceledException`) fanges ikke i `CheckoutProcessing.cshtml.cs:47`/:79 og `OrderController.cs:47`/:72 → 500 i stedet for 503. `JsonException` fanges heller ikke.
9. **Polling uden øvre grænse** (`CheckoutProcessing.cshtml:52-68`); 404 (ukendt checkout) poller for evigt.
10. **Bug:** startstatus serialiseres i PascalCase men læses som camelCase (`CheckoutProcessing.cshtml:31` vs. :71) → startværdien ignoreres altid.
11. Bro-kald er ikke atomiske (N+1 kald, `BasketApiClient.cs:42-60`) og har ingen retry; ingen retry/Polly på nogen Web-klient.
12. `Checkout.cshtml.cs:76` ignorerer resultatet af `SetQuantities` og bruger derefter `BasketModel` læst *før* opdateringen (:68) til broen (:121-123). I praksis ens, fordi formularen sender de samme antal som skjulte felter (`Checkout.cshtml:39-40`).
13. `CatalogContextSeed.cs:48-57`: efter et vellykket genforsøg (:55) kastes den oprindelige exception alligevel (`throw;` :56) – arvet fejl.
14. `ExceptionMiddleware.cs:50-55` sender `exception.Message` til klienten.

### Sikkerhed
15. **Ingen ejerskabstjek på statussiden**: enhver indlogget bruger med checkoutId kan se status, og ved Completed ryddes *den aktuelle brugers* monolit-kurv (`CheckoutProcessing.cshtml.cs:39-60`, :95-107); nævnt i `docs/status.md:431`.
16. **IDOR i monolit-stien for ordredetaljer** (`GetOrderDetailsHandler.cs:21-27` + `OrderWithItemsByIdSpec.cs:10-13`).
17. OrderService' `GET api/orders?buyerId=` har ingen auth (`docs/status.md:439`); Web stoler på at sende brugernavnet (`OrderController.cs:45`). De nye services validerer ingen JWT (grep, §1) – CatalogService' skrivende endpoints er åbne, i modsætning til PublicApi (`CreateCatalogItemEndpoint.cs:30`).
18. Klartekst-hemmeligheder: `AuthorizationConstants.cs:5`, :8, :11; `appsettings.Docker.json:3-4` (Web og PublicApi); `docker-compose.yml:23`; Data Protection-nøgle `src/Web/key-…xml:12` (udløbet, ubrugt, men committet).
19. JWT: `ValidateIssuer/Audience = false`, `RequireHttpsMetadata = false` (`PublicApi/Program.cs:58`, :65-66), 7 dages levetid (`IdentityTokenClaimService.cs:48`), legacy-nøgle som fallback (`JwtSigningKey.cs:23`).
20. **Usikker:** Identity-cookien mister `HttpOnly` pga. `new CookieBuilder` (`ConfigureCookieSettings.cs:25` vs. :29-33).

### Drift/overvågning
21. Health checks dækker ikke Order/Basket/RabbitMQ; `new HttpClient()` pr. check (`ApiHealthCheck.cs:24`, `HomePageHealthCheck.cs:25`).
22. Ingen central logning/tracing (§10).
23. `AllowedHosts` placeret inde i `Logging` (`src/Web/appsettings.json:18`, `src/PublicApi/appsettings.json:18`).
24. Docker: Web-/PublicApi-Dockerfiles bygger med SDK 10 og kører på aspnet 8 (`src/Web/Dockerfile:10`, :20; `src/PublicApi/Dockerfile:3`, :8). Rodens `global.json:3` er nu `10.0.100` (`rollForward: latestFeature`) – det **modsiger CLAUDE.md**, der siger at global.json låser til 8.0. Projekterne er stadig `net8.0` (`Directory.Packages.props:4`). Docker-compose har hverken gateway, services eller RabbitMQ (`docker-compose.yml:3-24`).
25. Ingen tests af Razor-siderne `Checkout`/`CheckoutProcessing`; der er unit tests af klienterne: `tests/UnitTests/Web/Services/BasketApiClientTests.cs` (9 test-attributter), `CheckoutApiClientTests.cs` (7), `OrderApiClientTests.cs` (6) (antal `[Fact]/[Theory]`-attributter; Theory-cases kan give flere kørsler).

---

## 12. Bedste kodeuddrag til eksamensslides

1. **Strangler-kontakten på skrivesiden** – `src/Web/Pages/Basket/Checkout.cshtml.cs:78-86`
   Viser ny vej (OrderService) og gammel vej (monolittens `CreateOrderAsync` + `DeleteBasketAsync`) side om side bag ét flag. Kerneslide for Strangler Fig.
2. **Strangler-kontakten på læsesiden** – `src/Web/Controllers/OrderController.cs:36-57`
   Samme flag vælger mellem OrderService (HTTP) og CatalogDb (MediatR-handler); views genbruges. Viser at UI'et forbliver i monolitten mens data flyttes.
3. **Broen + start af checkout** – `src/Web/Pages/Basket/Checkout.cshtml.cs:106-156`
   Hardcodet adresse, BuyerId, idempotency-nøgle, kurven lægges over i BasketService, og 202/409/400/fejl mappes til brugerbeskeder. Viser "anti-corruption"/overgangsfasen ærligt.
4. **Idempotent HTTP-kald** – `src/Web/Services/CheckoutApiClient.cs:26-72`
   `Idempotency-Key`-header, 202 Accepted (asynkront request/reply-mønster over HTTP), fejltyper → `Unavailable` med struktureret logging.
5. **Idempotent kurv-erstatning** – `src/Web/Services/BasketApiClient.cs:38-67`
   "Læg alle linjer til, ret derefter antal" → gentagelser giver samme resultat. God til at forklare idempotens uden distribuerede transaktioner.
6. **Asynkron status-polling** – `src/Web/Pages/Basket/CheckoutProcessing.cshtml:52-75` + server-handler `CheckoutProcessing.cshtml.cs:66-84`
   Polling-interval 2 s → 5 s, 503 når OrderService er nede ("en fejl på statusopslaget er ikke bevis på, at checkouten fejlede", `.cs:63-64`). Viser eventual consistency set fra brugeren.
7. **Kompenserende oprydning** – `src/Web/Pages/Basket/CheckoutProcessing.cshtml.cs:86-113`
   Monolit-kurven slettes først når checkouten er Completed; fejl må ikke ødelægge succesvisningen.
8. **"Før"-billedet: delt database** – `src/Infrastructure/Data/CatalogContext.cs:14-20` + `src/Infrastructure/Data/EfRepository.cs:6-8` (+ evt. `src/ApplicationCore/Services/OrderService.cs:30-52`)
   Én DbContext for kurv, katalog og ordre; `CreateOrderAsync` læser tre domæner i én database. Begrunder database-per-service.
9. (Ekstra, uden for de seks projekter men vigtig for Strangler-fortællingen) **Gatewayens fallback** – `src/ApiGateway/ServiceRoutingSelection.cs:9-19` + `src/ApiGateway/appsettings.json:140-145`
   Catalog falder tilbage til monolittens API når flaget er slået fra; catch-all-ruten `web` sender alt andet til monolitten (Strangler-facaden).
10. (Ekstra) **Typed HttpClients med konfigurerbar adresse og timeout** – `src/Web/Configuration/ConfigureWebServices.cs:19-43`
   Viser hvordan monolitten kobles til services via konfiguration – og samtidig manglen på resilience-handlers (godt diskussionspunkt: circuit breaker kun i gatewayen).
