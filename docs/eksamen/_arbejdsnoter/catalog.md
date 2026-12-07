# Faktanoter: src/CatalogService.api

Kilde: arbejdskopien (working tree) pr. 2026-12-01, branch `main`. Alle stier er relative til repo-roden.
Kun læst, intet ændret. `bin/` og `obj/` (build-output) er ikke gennemgået.
Biblioteksversioner: RabbitMQ.Client 7.2.2 (Directory.Packages.props:53), EF Core SqlServer 8.0.2 (:44),
MinimalApi.Endpoint 1.3.0 (:50), AutoMapper 12.0.1 (:17), Ardalis.Specification 7.0.0 (:15), Swashbuckle 6.5.0 (:59).
TargetFramework `net8.0` (src/CatalogService.api/CatalogService.api.csproj:4).

Forkortelse: `CS/` = `src/CatalogService.api/`.

---

## 0. Filliste (alle filer i src/CatalogService.api, ekskl. bin/obj)

Rod
- CS/CatalogService.api.csproj: projektfil, net8.0, NuGet-referencer (EF, RabbitMQ.Client, AutoMapper, MinimalApi.Endpoint, Swashbuckle), 2 billeder markeret til publish, tom mappe `Application\`.
- CS/CatalogService.api.http: VS-skabelonrest; kalder `/weatherforecast` på port 5072, som ikke findes (:1-3).
- CS/Program.cs: komposition-rod: DI, DbContext, RabbitMQ-forbindelse, hosted consumer, seed, Swagger, statiske billeder, endpoints.
- CS/appsettings.json: connection string `CatalogConnection` + log-niveauer + AllowedHosts.
- CS/Properties/launchSettings.json: profil `CatalogService.api`, https://localhost:50064 / http://localhost:50065, Development.
- CS/CatalogSettings.cs: options-klasse med `CatalogBaseUrl` (bruges af UriComposer).
- CS/BaseMessage.cs: abstrakt base med `_correlationId = Guid.NewGuid()` og metoden `CorrelationId()` (kopi fra PublicApi).
- CS/BaseRequest.cs: tom base for HTTP-requests.
- CS/BaseResponse.cs: base for HTTP-responses, kan sætte correlationId.
- CS/MappingProfile.cs: AutoMapper-profil entity -> HTTP-DTO (CatalogItem, CatalogType, CatalogBrand).

DTOs/
- CS/DTOs/CatalogItemDTO.cs: beskeds-DTO til RabbitMQ-svaret (CatalogItemId, Name, price, PictureUri).

Data/
- CS/Data/CatalogContext.cs: egen DbContext med 3 DbSets (CatalogItems, CatalogBrands, CatalogTypes).
- CS/Data/CatalogContextSeed.cs: Migrate() + seed af 5 brands, 4 typer, 12 varer; retry-logik.
- CS/Data/EfRepository.cs: generisk Ardalis `RepositoryBase<T>` over CatalogContext.

EndPoints/ (HTTP, MinimalApi.Endpoint)
- CS/EndPoints/CatalogBrandEndpoints/CatalogBrandDto.cs: HTTP-DTO (Id, Name).
- CS/EndPoints/CatalogBrandEndpoints/CatalogBrandListEndpoint.ListCatalogBrandsResponse.cs: response med liste af brands.
- CS/EndPoints/CatalogBrandEndpoints/CatalogBrandListEndpoint.cs: GET api/catalog-brands.
- CS/EndPoints/CatalogItemEndpoints/CatalogItemDto.cs: HTTP-DTO for vare (7 felter).
- CS/EndPoints/CatalogItemEndpoints/CatalogItemGetByIdEndpoint.GetByIdCatalogItemRequest.cs: request med CatalogItemId.
- CS/EndPoints/CatalogItemEndpoints/CatalogItemGetByIdEndpoint.GetByIdCatalogItemResponse.cs: response med CatalogItem.
- CS/EndPoints/CatalogItemEndpoints/CatalogItemGetByIdEndpoint.cs: GET api/catalog-items/{catalogItemId}.
- CS/EndPoints/CatalogItemEndpoints/CatalogItemListPagedEndpoint.ListPagedCatalogItemRequest.cs: paging/filter-request.
- CS/EndPoints/CatalogItemEndpoints/CatalogItemListPagedEndpoint.ListPagedCatalogItemResponse.cs: response med CatalogItems + PageCount.
- CS/EndPoints/CatalogItemEndpoints/CatalogItemListPagedEndpoint.cs: GET api/catalog-items (paged, filtrering).
- CS/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.CreateCatalogItemRequest.cs: create-request (8 felter).
- CS/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.CreateCatalogItemResponse.cs: create-response.
- CS/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs: POST api/catalog-items.
- CS/EndPoints/CatalogItemEndpoints/DeleteCatalogItemEndpoint.DeleteCatalogItemRequest.cs: delete-request.
- CS/EndPoints/CatalogItemEndpoints/DeleteCatalogItemEndpoint.DeleteCatalogItemResponse.cs: response med `Status = "Deleted"`.
- CS/EndPoints/CatalogItemEndpoints/DeleteCatalogItemEndpoint.cs: DELETE api/catalog-items/{catalogItemId}.
- CS/EndPoints/CatalogItemEndpoints/UpdateCatalogItemEndpoint.UpdateCatalogItemRequest.cs: update-request med DataAnnotations.
- CS/EndPoints/CatalogItemEndpoints/UpdateCatalogItemEndpoint.UpdateCatalogItemResponse.cs: update-response.
- CS/EndPoints/CatalogItemEndpoints/UpdateCatalogItemEndpoint.cs: PUT api/catalog-items.
- CS/EndPoints/CatalogTypeEndpoints/CatalogTypeDto.cs: HTTP-DTO (Id, Name).
- CS/EndPoints/CatalogTypeEndpoints/CatalogTypeListEndpoint.ListCatalogTypesResponse.cs: response med liste af typer.
- CS/EndPoints/CatalogTypeEndpoints/CatalogTypeListEndpoint.cs: GET api/catalog-types.

Entities/
- CS/Entities/BaseEntity.cs: `int Id` (protected set).
- CS/Entities/CatalogBrand.cs: aggregate root, `Brand`.
- CS/Entities/CatalogItem.cs: aggregate root med Guard-validering i Update*-metoder.
- CS/Entities/CatalogType.cs: aggregate root, `Type`.

Exceptions/
- CS/Exceptions/DuplicateException.cs: kastes ved dublet-navn i Create.

Interfaces/
- CS/Interfaces/IAggregateRoot.cs: markør-interface.
- CS/Interfaces/IAppLogger.cs: logger-abstraktion (registreret, men ikke brugt).
- CS/Interfaces/ICatalogMessage.cs: markør for alle beskeder.
- CS/Interfaces/ICatalogMessageDeserializer.cs: `Deserialize(string payload, Type)`.
- CS/Interfaces/ICatalogMessageDeserializerResolver.cs: `Deserialize(CatalogMessageEnvelope)`.
- CS/Interfaces/ICatalogMessageDispatcher.cs: `DispatchRequestAsync(ICatalogMessage)` -> `ICatalogReply`.
- CS/Interfaces/ICatalogMessageHandler.cs: to varianter: one-way `<TMessage>` (ubrugt) og request/reply `<TMessage,TReply>`.
- CS/Interfaces/ICatalogMessageProcessor.cs: `ProcessRequestAsync(envelope, replyContext)`.
- CS/Interfaces/ICatalogMessageSerializer.cs: `Serialize(ICatalogMessage)`.
- CS/Interfaces/ICatalogRabbitMQReplyProducer.cs: `PublishAsync(payload, messageType, replyContext)`.
- CS/Interfaces/ICatalogReply.cs: `ICatalogReply : ICatalogMessage` + generisk `ICatalogReply<out TResult>`.
- CS/Interfaces/ICatalogReplyHandlerAdapter.cs: ikke-generisk adapter (MessageType + HandleAsync).
- CS/Interfaces/ICatalogService.cs: `GetCatalogItemsById(int[] ids)`.
- CS/Interfaces/IReadRepository.cs: Ardalis read-repo.
- CS/Interfaces/IRepository.cs: Ardalis repo.
- CS/Interfaces/IUriComposer.cs: `ComposePicUri(string)`.

Logging/
- CS/Logging/LoggerAdapter.cs: implementerer IAppLogger via ILoggerFactory (kopi fra Infrastructure).

Messaging/
- CS/Messaging/CatalogMessageProcessor.cs: orkestrerer: deserialisér -> dispatch -> serialisér -> evt. kuvert -> publish.
- CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs: BackgroundService; lytter på `catalog.requests`, manuel ack/nack.
- CS/Messaging/Context/CatalogReplyContext.cs: record(ReplyTo, CorrelationId) fra AMQP-properties.
- CS/Messaging/Deserialization/CatalogMessageDeserializer.cs: JSON-tekst -> konkret ICatalogMessage-type.
- CS/Messaging/Deserialization/Resolvers/CatalogMessageDeserializerResolver.cs: validerer kuvert, slår type op i registry, kalder deserializer.
- CS/Messaging/Dispatcher/CatalogMessageDispatcher.cs: finder adapter for beskedtypen i nyt DI-scope og kalder den.
- CS/Messaging/Envelopes/CatalogMessageEnvelope.cs: indgående kuvert (9 felter).
- CS/Messaging/Envelopes/CatalogReplyEnvelope.cs: bygger udgående svar-kuvert til checkout-requests.
- CS/Messaging/Envelopes/PayloadAsStringConverter.cs: JsonConverter der læser payload som tekst uanset om den er streng eller objekt.
- CS/Messaging/Handlers/Adapters/CatalogReplyHandlerAdapter.cs: generisk adapter, caster og kalder typed handler.
- CS/Messaging/Handlers/GetCatalogItemsByIdsHandler.cs: eneste handler; slår varer op via ICatalogService.
- CS/Messaging/Messages/GetCatalogItemsByIdsMessage.cs: record(int[] catalogItemIds).
- CS/Messaging/Producers/CatalogRabbitMQReplyProducer.cs: publicerer svar til ReplyTo-køen via default exchange.
- CS/Messaging/Registry/CatalogMessageRegistry.cs: ordbog type-streng -> .NET-type.
- CS/Messaging/Replies/CatalogItemsReturned.cs: record(List<CatalogItemDTO> items).
- CS/Messaging/Serialization/CatalogMessageSerializer.cs: serialiserer svar til JSON (Web-defaults/camelCase).

Migrations/
- CS/Migrations/20261019110559_InitialCreate.cs: opretter CatalogBrands, CatalogTypes, CatalogItems + FK + indeks.
- CS/Migrations/20261019110559_InitialCreate.Designer.cs: genereret model til migrationen.
- CS/Migrations/CatalogContextModelSnapshot.cs: genereret snapshot af modellen.

Services/
- CS/Services/CatalogService.cs: henter varer efter id'er og mapper til CatalogItemDTO (ny, findes ikke i monolitten).
- CS/Services/UriComposer.cs: sammensætter billed-URL (udvidet ift. monolitten).

Specification/
- CS/Specification/CatalogFilterPaginatedSpecification.cs: filter + OrderBy(Id) + Skip/Take.
- CS/Specification/CatalogFilterSpecification.cs: filter på brand/type (til Count).
- CS/Specification/CatalogItemNameSpecification.cs: varer med givet navn (dublet-tjek).
- CS/Specification/CatalogItemsSpecification.cs: `ids.Contains(c.Id)` (til RabbitMQ-opslag).

images/products/ (statiske produktbilleder, serveres på `/images`)
- CS/images/products/1.png, 2.png, 3.png, 4.png, 5.png, 6.png, 7.png, 8.png, 9.png, 10.png, 11.png, 12.png: billeder til de 12 seed-varer (én fil hver).
- CS/images/products/5.jpg: ekstra billede (står i csproj :10-13).
- CS/images/products/eCatalog-item-default.png: pladsholder til nye varer (csproj :14-17; bruges i CreateCatalogItemEndpoint.cs:57).
- Billedsættet er identisk med src/Web/wwwroot/images/products/ (sammenlignet med `ls` + `diff`).

Ikke fundet: Dockerfile, test-projekt for CatalogService (søgt i `tests/` efter "CatalogService.api": ingen træf), Controllers, health checks.

---

## 1. Ansvar, bounded context og udledning fra monolitten

### Ansvar
- Catalog-konteksten ejer varekataloget: varer (CatalogItem), mærker (CatalogBrand) og typer (CatalogType)
  (CS/Data/CatalogContext.cs:12-14).
- To roller:
  1. HTTP-API til admin (CRUD på varer + lister over brands/typer), se afsnit 3.
  2. RabbitMQ-responder i checkout-sagaen: svarer på `GetCatalogItemsByIds` fra OrderService med navn, pris og
     billede (CS/Messaging/Handlers/GetCatalogItemsByIdsHandler.cs:16-23). Det er Order der kalder:
     src/OrderService.api/Services/CheckoutProcessManager.cs:480-485 sender til `CheckoutQueues.Catalog` = `"catalog.requests"`
     (src/OrderService.api/Messages/CheckoutQueues.cs:10).
- Catalog publicerer ingen events (fx "PriceChanged"/"ItemDeleted"). Den eneste udgående besked er svaret til
  ReplyTo (CS/Messaging/Producers/CatalogRabbitMQReplyProducer.cs:40-46). Søgt efter `BasicPublishAsync` i CS/: kun ét sted.

### Bounded context-grænse
- Catalogs model er skåret ned til kun katalogdata: ingen Basket/Order-DbSets (sammenlign CS/Data/CatalogContext.cs:12-14
  med monolittens src/Infrastructure/Data/CatalogContext.cs:14-20, som har Baskets, CatalogItems, CatalogBrands,
  CatalogTypes, Orders, OrderItems, BasketItems).
- Over grænsen sendes en DTO, ikke entiteten: `CatalogItemsReturned(List<CatalogItemDTO> items)`
  (CS/Messaging/Replies/CatalogItemsReturned.cs:7). DTO'en har kun 4 felter (CS/DTOs/CatalogItemDTO.cs:7-10).
  Order har sin egen kopi af kontrakten (src/OrderService.api/Messages/Catalog/CatalogItemDto.cs:5-8,
  CatalogItemsReturnedPayload.cs:5). Dvs. ingen delt kontrakt-DLL; hver side har sine egne klasser (Published Language via JSON).
- Order gemmer et snapshot af navn/pris/billede (src/OrderService.api/Services/CheckoutProcessManager.cs:244), så Order
  ikke afhænger af Catalog efter checkout.

### Strangler-udledning (gateway)
- Gatewayen har feature-flag `UseCatalogService` (src/ApiGateway/appsettings.json:4 = false lokalt;
  src/ApiGateway/appsettings.Production.json:4 = true). Catalog er den eneste service med fallback til monolitten:
  `new(ServiceRouteMetadata.Catalog, "UseCatalogService", "catalog-service", "monolith-api")`
  (src/ApiGateway/ServiceRoutingSelection.cs:9-10). Basket/Order/Inventory har `null` som fallback (:12-19).
- Ruter til catalog-service: `/api/catalog-items/{**remainder}`, `/api/catalog-brands/{**remainder}`,
  `/api/catalog-types/{**remainder}` (src/ApiGateway/appsettings.json:50-82).
- Derfor er HTTP-kontrakten kopieret 1:1 fra PublicApi: samme ruter og samme DTO'er, så BlazorAdmin
  (src/BlazorAdmin/Services/CatalogItemService.cs:31-84) ikke kan mærke om den rammer monolitten eller servicen.

### Hvad er kopieret / ændret (verificeret med diff, uden using/namespace-linjer)
Identisk kopi (kun namespace/using ændret):
- Entities: CS/Entities/CatalogItem.cs = src/ApplicationCore/Entities/CatalogItem.cs; CatalogBrand.cs, CatalogType.cs, BaseEntity.cs ligeså.
- Specifications: CatalogFilterSpecification.cs, CatalogItemNameSpecification.cs, CatalogItemsSpecification.cs = src/ApplicationCore/Specifications/*.
- CS/Data/EfRepository.cs = src/Infrastructure/Data/EfRepository.cs.
- CS/Logging/LoggerAdapter.cs ~ src/Infrastructure/Logging/LoggerAdapter.cs (felt `ILogger` i stedet for `ILogger<T>`, CS/Logging/LoggerAdapter.cs:7).
- CS/MappingProfile.cs = src/PublicApi/MappingProfile.cs.
- CS/BaseMessage.cs = src/PublicApi/BaseMessage.cs (BaseRequest/BaseResponse ligeså).
- CS/Exceptions/DuplicateException.cs = src/ApplicationCore/Exceptions/DuplicateException.cs.
- Endpoints: GetById, ListPaged, request/response-klasser er identiske med src/PublicApi/CatalogItemEndpoints/*.
- Seed: CS/Data/CatalogContextSeed.cs er samme kode som src/Infrastructure/Data/CatalogContextSeed.cs:12-58 (kun logtekst ændret).

Ændret:
- `[Authorize(Roles = ADMINISTRATORS, AuthenticationSchemes = JwtBearer)]` er fjernet fra Create/Update/Delete.
  Monolitten: src/PublicApi/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:30, DeleteCatalogItemEndpoint.cs:21,
  UpdateCatalogItemEndpoint.cs:28. Catalog: CS/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:27-28 (ingen attribut).
  Git-historik: JWT + policy "CatalogAdministrators" blev tilføjet i commit d954206 ("...secure catalog writes")
  og fjernet igen i commit aa56676 ("testing gateway"), som slettede AddJwtBearer/AddAuthorization/UseAuthentication fra Program.cs.
- `CatalogFilterPaginatedSpecification` har fået `.OrderBy(i => i.Id)` før Skip/Take (CS/Specification/CatalogFilterPaginatedSpecification.cs:17);
  monolittens version har ingen OrderBy (src/ApplicationCore/Specifications/CatalogFilterPaginatedSpecification.cs).
- `UriComposer` er udvidet: monolitten laver kun `Replace` (src/ApplicationCore/Services/UriComposer.cs:13); Catalog
  erstatter også `\` med `/` og sætter base-URL foran relative `images/`-stier (CS/Services/UriComposer.cs:13-23).
- `Results.Created("/api/catalog-items/{id}")` har fået foranstillet `/` (CS/.../CreateCatalogItemEndpoint.cs:72 vs
  src/PublicApi/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:74).
- Egen DbContext uden EF-konfigurationsklasser (se afsnit 8).

Ikke kopieret fra PublicApi (src/PublicApi/Program.cs):
- ExceptionMiddleware (:153; src/PublicApi/Middleware/ExceptionMiddleware.cs:38-45 mapper DuplicateException -> 409).
- CORS-policy (:70-80, :159), JWT (:52-68), Identity (:34-36), AuthenticateEndpoint (src/PublicApi/AuthEndpoints/),
  MemoryCache (:50), Swagger med Bearer-definition (:87-121).

Nyt (findes ikke i monolitten):
- Hele `Messaging/`-mappen, `ICatalogService`/`Services/CatalogService.cs` (src/ApplicationCore/Services har kun
  BasketService.cs, OrderService.cs, UriComposer.cs), `DTOs/CatalogItemDTO.cs`, egne migrations.

---

## 2. Program.cs i detaljer (CS/Program.cs)

### DI-registreringer (i rækkefølge)
| Linje | Registrering | Levetid |
|---|---|---|
| :25 | `AddEndpoints()` (MinimalApi.Endpoint, scanner IEndpoint-klasser) | (bibliotek) |
| :27 | `AddControllers()` – der findes ingen controllers i projektet | – |
| :29-30 | `AddEndpointsApiExplorer()`, `AddSwaggerGen()` (uden konfiguration) | – |
| :31 | `AddAutoMapper(typeof(MappingProfile).Assembly)` | – |
| :32-33 | `CatalogSettings` bindes fra rod-config; `IUriComposer` som instans | Singleton |
| :35-39 | `AddDbContext<CatalogContext>`: `GetConnectionString("CatalogConnection")`, `UseSqlServer(..., EnableRetryOnFailure())` | Scoped |
| :42-54 | `IConnection` (RabbitMQ) via factory | Singleton |
| :57-58 | `IRepository<>`, `IReadRepository<>` -> `EfRepository<>` | Scoped |
| :59 | `ICatalogService` -> `Services.CatalogService` | Scoped |
| :60 | `IAppLogger<>` -> `LoggerAdapter<>` (ingen bruger den; grep efter IAppLogger finder kun Program/Interfaces/Logging) | Scoped |
| :63 | `CatalogMessageRegistry` | Singleton |
| :66 | `ICatalogMessageHandler<GetCatalogItemsByIdsMessage, CatalogItemsReturned>` -> `GetCatalogItemsByIdsHandler` | Scoped |
| :67 | `ICatalogReplyHandlerAdapter` -> `CatalogReplyHandlerAdapter<GetCatalogItemsByIdsMessage, CatalogItemsReturned>` | Scoped |
| :70 | `ICatalogMessageDispatcher` -> `CatalogMessageDispatcher` | Singleton (bruger IServiceScopeFactory, så ingen captive dependency) |
| :73 | `ICatalogMessageProcessor` -> `CatalogMessageProcessor` | Scoped |
| :76 | `ICatalogMessageDeserializer` -> `CatalogMessageDeserializer` | Singleton |
| :77 | `ICatalogMessageDeserializerResolver` -> `CatalogMessageDeserializerResolver` | Singleton |
| :80 | `ICatalogMessageSerializer` -> `CatalogMessageSerializer` | Scoped |
| :83 | `AddHostedService<CatalogRabbitMQRequestConsumer>()` | Hosted (singleton) |
| :84 | `ICatalogRabbitMQReplyProducer` -> `CatalogRabbitMQReplyProducer` | Singleton |

### Hosted services / BackgroundServices
- Kun én: `CatalogRabbitMQRequestConsumer : BackgroundService` (CS/Program.cs:83; CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:11).

### Database
- Connection string-navn: `CatalogConnection` (CS/Program.cs:37).
- Værdi lokalt: `Server=(localdb)\\mssqllocaldb;Integrated Security=true;Initial Catalog=OrderService.api.CatalogDb;`
  (CS/appsettings.json:3). Ingen password (Integrated Security). Bemærk det misvisende databasenavn med prefix "OrderService.api".
- Provider: SQL Server (`UseSqlServer`, :38) med `EnableRetryOnFailure()` (EF's indbyggede retry ved transiente SQL-fejl).
- Migrate/seed: i et scope før `app.Run()` (CS/Program.cs:92-104) kaldes `CatalogContextSeed.SeedAsync`, som kører
  `catalogContext.Database.Migrate()` når provideren er SQL Server (CS/Data/CatalogContextSeed.cs:15-18) og derefter seeder
  hvis tabellerne er tomme (:20-42). Ingen `EnsureCreated` (grep: ikke fundet).
- Fejl i seed logges og ignoreres – appen starter alligevel (CS/Program.cs:100-103).

### RabbitMQ-forbindelse (CS/Program.cs:42-54)
```csharp
42 builder.Services.AddSingleton<IConnection>(_ =>
44     var factory = new ConnectionFactory
46         Uri = new Uri(
47         builder.Configuration["RabbitMq:Uri"]
48         ??
49         "amqp://guest:****@localhost:5672/"),      // fallback, password maskeret her
50         ClientProvidedName = "CatalogService"
53     return factory.CreateConnectionAsync().GetAwaiter().GetResult();
```
- URI fra config-nøglen `RabbitMq:Uri` (env-var `RabbitMq__Uri`). Nøglen findes ikke i CS/appsettings.json (filen har kun
  ConnectionStrings/Logging/AllowedHosts, :1-12). Lokalt bruges derfor fallback'en (RabbitMQ's velkendte standard-dev-konto
  på localhost:5672; credentials står i CS/Program.cs:49 – ikke gentaget her). I Azure skal den komme fra App Settings (ikke i repoet).
- `ClientProvidedName = "CatalogService"` (:50): navnet ses i RabbitMQ Management UI.
- AutomaticRecovery/TopologyRecovery: Ikke sat i koden (:44-51). Usikker: RabbitMQ.Client har efter min viden
  `AutomaticRecoveryEnabled = true` som standard; det er i så fald bibliotekets default, ikke et bevidst valg i projektet.
- Ingen retry ved første forbindelse. Forbindelsen oprettes synkront (`GetAwaiter().GetResult()`, :53) første gang
  `IConnection` resolves. Det sker når hosten resolver hosted services (consumerens ctor tager `IConnection`,
  CatalogRabbitMQRequestConsumer.cs:18). Udledt konsekvens: er RabbitMQ nede ved opstart, fejler hele appen, også HTTP-delen.
  (Udledt af DI-livscyklus, ikke testet.)
- Broker lokalt: docker-compose.rabbitmq.yml:3 `rabbitmq:4.3-management-alpine`, porte 5672/15672 (:6-7), healthcheck (:10-14).

### Logging
- Standard ASP.NET Core-logging (ingen Serilog/AppInsights; grep: ikke fundet). Niveauer: Default=Information,
  Microsoft.AspNetCore=Warning (CS/appsettings.json:5-10).
- Logkald i Program: "App created..." (:88), "Seeding Database..." (:90), LogError ved seed-fejl (:102). Se afsnit 9.

### Health checks
- Ikke fundet (grep efter `HealthCheck`/`MapHealthChecks` i CS/: ingen træf).

### Swagger
- Kun i Development: `UseSwagger()` + `UseSwaggerUI()` (CS/Program.cs:107-110). Udkommenteret variant med RoutePrefix (:111-115).
  launchSettings sætter Development (CS/Properties/launchSettings.json:7).

### CORS
- Ikke fundet (ingen `AddCors`/`UseCors`). PublicApi havde en (src/PublicApi/Program.cs:70-80).

### Autentificering / autorisation
- Ingen. Ingen `AddAuthentication`, `AddAuthorization`, `UseAuthentication`, `UseAuthorization` eller `[Authorize]` i CS/ (grep).
  Pipeline: `UseHttpsRedirection` (:118) -> `UseStaticFiles` (:120-125) -> `UseRouting` (:127) -> `MapControllers` (:128) -> `MapEndpoints` (:129).
- Gatewayen tilføjer heller ingen auth (grep efter `Authoriz|jwt` i src/ApiGateway/Program.cs og appsettings*.json: ingen træf).

### Billeder / statiske filer
```csharp
120 app.UseStaticFiles(new StaticFileOptions
122     FileProvider = new PhysicalFileProvider(
123         Path.Combine(app.Environment.ContentRootPath, "images")),
124     RequestPath = "/images"
```
- Serverer CS/images/... på `/images/...` (fx `/images/products/1.png`).
- Gatewayen har ingen `/images`-rute til catalog-service; `/images/...` rammer catch-all `/{**remainder}` -> monolith-web
  (src/ApiGateway/appsettings.json:141-143). Monolitten har samme billeder (src/Web/wwwroot/images/products/).
- Usikker: csproj markerer kun 5.jpg og eCatalog-item-default.png til publish (CS/CatalogService.api.csproj:10-17). Efter min
  viden publicerer Web-SDK'en ikke .png uden for wwwroot automatisk, så 1.png-12.png mangler muligvis i Azure-publish.
  Ikke verificeret (ingen publish-mappe i repoet).

---

## 3. HTTP-endpoints (alle uden auth-krav)

| Metode | Rute | Fil:linje (route) | Hvad sker der |
|---|---|---|---|
| GET | `api/catalog-brands` | CS/EndPoints/CatalogBrandEndpoints/CatalogBrandListEndpoint.cs:27-33 | `ListAsync()` på alle brands, AutoMapper -> `{catalogBrands:[{id,name}]}` (:36-45). |
| GET | `api/catalog-types` | CS/EndPoints/CatalogTypeEndpoints/CatalogTypeListEndpoint.cs:27-33 | Som ovenfor for typer (:36-45). |
| GET | `api/catalog-items/{catalogItemId}` | CS/EndPoints/CatalogItemEndpoints/CatalogItemGetByIdEndpoint.cs:25-31 | `GetByIdAsync`; 404 hvis null (:39-40); ellers 200 med CatalogItemDto og sammensat PictureUri (:42-52). |
| GET | `api/catalog-items?pageSize&pageIndex&catalogBrandId&catalogTypeId` | CS/EndPoints/CatalogItemEndpoints/CatalogItemListPagedEndpoint.cs:31-37 | `await Task.Delay(1000)` (:42); Count med filter (:45-46); side via Skip/Take (:48-54); PictureUri sammensættes (:57-60); PageCount (:62-69). |
| POST | `api/catalog-items` | CS/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:27-33 | Dublet-tjek på navn -> `DuplicateException` (:41-46); opret (:48-49); sæt pladsholder-billede (:51-59); 201 Created med Location `/api/catalog-items/{id}` (:61-72). |
| PUT | `api/catalog-items` | CS/EndPoints/CatalogItemEndpoints/UpdateCatalogItemEndpoint.cs:25-31 | 404 hvis id ukendt (:39-43); `UpdateDetails/UpdateBrand/UpdateType` (:45-48); `UpdateAsync` (:50); 200 med DTO (:52-63). Billedfelter i requesten ignoreres. |
| DELETE | `api/catalog-items/{catalogItemId}` | CS/EndPoints/CatalogItemEndpoints/DeleteCatalogItemEndpoint.cs:18-24 | 404 hvis ukendt (:33-34); `DeleteAsync` (:36); 200 `{status:"Deleted"}` (Response-fil :16). |
| GET | `/images/{**path}` | CS/Program.cs:120-125 | Statiske filer. |
| GET | `/swagger`, `/swagger/v1/swagger.json` | CS/Program.cs:107-110 | Kun Development. |

- `AddControllers()`/`MapControllers()` (CS/Program.cs:27, :128) er tomme: ingen controllers i projektet.
- Ingen health-endpoint.

---

## 4. RabbitMQ i detaljer

### Køer og exchanges der erklæres i CatalogService
Kun én kø erklæres, i consumeren:
```csharp
35 await _channel.QueueDeclareAsync(
36     queue: "catalog.requests",
37     durable: true,
38     exclusive: false,
39     autoDelete: false,
40     arguments: null,
```
(CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:35-41)
- durable=true, exclusive=false, autoDelete=false, arguments=null -> ingen `x-dead-letter-exchange`, ingen `x-message-ttl`,
  ingen `x-max-length`.
- Ingen `ExchangeDeclareAsync` og ingen `QueueBindAsync` i CS/ (grep: ikke fundet). Køen nås via default exchange (`""`)
  med routing key = kønavnet (implicit binding).
- OrderService erklærer samme kø med identiske argumenter (src/OrderService.api/Producers/CheckoutRequestProducer.cs:49-55,
  durable=true, arguments=null). Det skal holdes ens; forskellige argumenter giver PRECONDITION_FAILED (406) ved redeklarering.
- Reply-køen erklæres IKKE af Catalog. Den erklæres af Order: `order.checkout.replies` (src/OrderService.api/Messages/CheckoutQueues.cs:14)
  med DLX `eshop.checkout.dead` (src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:31-62, args :58-59).

### QoS / prefetch
```csharp
29 await _channel.BasicQosAsync(prefetchCount: 1, prefetchSize: 0, global: false, ...);
```
(CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:29-33) -> højst én ikke-ack'et besked ad gangen pr. consumer.
`ConsumerDispatchConcurrency` sættes ikke (Program.cs:44-51), så bibliotekets default gælder (Usikker: 1 efter min viden).

### autoAck
- `autoAck: false` (CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:84-88) -> manuel ack.

### ALLE ack/nack/reject-kald i CatalogService (grep `BasicAck|BasicNack|BasicReject` i CS/)
1. `BasicAckAsync(eventArgs.DeliveryTag, multiple: false, ...)` – CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:65-68.
   Kaldes EFTER at processor har publiceret svaret (:63) -> ack først når svaret er sendt.
2. `BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false, ...)` – samme fil :75-79, i `catch (Exception ex)` (:70).
- Ingen `BasicReject` (ikke fundet).
- Da køen ikke har DLX (:40 arguments: null), betyder Nack uden requeue at beskeden SLETTES af brokeren.

### Hvad sker der ved fejl (alle fanges af samme catch, :70-80)
| Situation | Hvor kastes | Resultat |
|---|---|---|
| Ugyldig JSON (kan ikke parses) | `JsonSerializer.Deserialize<CatalogMessageEnvelope>` (Consumer :51) kaster JsonException | LogError (:72-73) + Nack requeue=false -> besked tabt, intet svar |
| JSON = `null` | `?? throw new JsonException(...)` (Consumer :52-53) | samme |
| Tom/manglende `messageType` | Resolver :22-25 `InvalidOperationException` | samme |
| Tom/manglende `payload` | Resolver :27-30 | samme |
| Ukendt beskedtype | Registry :20-23 `InvalidOperationException("Unkown Catalog Message Type: ...")` | samme |
| Payload kan ikke deserialiseres til typen | Deserializer :25-29 (JsonException) | samme |
| Ingen handler/adapter for typen | Dispatcher :24-27 | samme |
| Handler returnerer null | Dispatcher :34 / Processor :33-35 | samme |
| DB-fejl | EF (efter `EnableRetryOnFailure`, Program :38) | samme |
| ReplyTo mangler i AMQP-properties | Producer :23-26 | samme |
- Catalog sender aldrig et negativt svar. Order venter så til deadline: `DefaultTimeout = TimeSpan.FromMinutes(2)`
  (src/OrderService.api/Entities/OrderAggregate/CheckoutProcess.cs:23) håndteret af `CheckoutDeadlineWorker`
  (src/OrderService.api/Workers/CheckoutDeadlineWorker.cs:15, :70-81).
- Transiente fejl (fx DB nede) behandles ens med poison messages: ingen requeue, ingen retry i messaging-laget.

### Publishing (svar) – CS/Messaging/Producers/CatalogRabbitMQReplyProducer.cs
```csharp
28 await using var channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);
30 var properties = new BasicProperties
32     ContentType = "application/json",
33     Type = messageType,
34     CorrelationId = replyContext.CorrelationId,
35     DeliveryMode = DeliveryModes.Persistent
40 await channel.BasicPublishAsync(
41     exchange: string.Empty,
42     routingKey: replyContext.ReplyTo,
43     mandatory: false,
```
- Exchange: default (`string.Empty`, :41). Routing key: ReplyTo fra requesten (:42).
- BasicProperties: ContentType=application/json (:32), Type=reply-typenavn fx "CatalogItemsReturned" (:33),
  CorrelationId kopieret fra requestens AMQP-property (:34), DeliveryMode=Persistent (:35).
- Sættes IKKE: MessageId, ReplyTo, Expiration, Timestamp, Headers (ikke fundet i :30-36).
- Publisher confirms: nej. `CreateChannelAsync` kaldes uden `CreateChannelOptions` (:28). Til sammenligning slår Order dem
  til (src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-46).
- mandatory: false (:43) -> hvis ReplyTo-køen ikke findes, kasseres svaret uden fejl.
- Ny kanal for hvert svar, lukkes via `await using` (:28).

### Hvor kommer reply-køen fra?
- Fra AMQP-propertyen `ReplyTo` på den indkommende besked: `new CatalogReplyContext(eventArgs.BasicProperties.ReplyTo,
  eventArgs.BasicProperties.CorrelationId)` (CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:55-57).
- Order sætter den til `CheckoutQueues.Replies` = `"order.checkout.replies"` (src/OrderService.api/Producers/CheckoutRequestProducer.cs:65;
  CheckoutQueues.cs:14).
- Kuvertens eget `ReplyTo`-felt (CS/Messaging/Envelopes/CatalogMessageEnvelope.cs:17) bliver læst ind, men aldrig brugt
  (grep efter `.ReplyTo` i CS/: kun Consumer :56 og Producer :23/:42, begge AMQP-varianten).

---

## 5. Beskeder

### Ind (kø `catalog.requests`)
Kuvert: `CatalogMessageEnvelope` (CS/Messaging/Envelopes/CatalogMessageEnvelope.cs:9-18)
| Felt | Type | Bruges? |
|---|---|---|
| MessageId | Guid | Ja, som `causationId` i svaret (CatalogReplyEnvelope.cs:30) |
| CheckoutId | Guid | Ja, afgør kuvert-svar vs. rå payload (CatalogReplyEnvelope.cs:15) og kopieres (:28) |
| CorrelationId | Guid | Ja, i svar-kuverten (CatalogReplyEnvelope.cs:19-21) |
| CausationId | Guid? | Nej (grep: kun i recorden) |
| MessageType | string | Ja, opslag i registry (Resolver :32) |
| SchemaVersion | int | Nej (aldrig læst/tjekket) |
| SentAtUtc | DateTime | Nej |
| ReplyTo | string? | Nej (AMQP-property bruges i stedet) |
| Payload | string, `[JsonConverter(typeof(PayloadAsStringConverter))]` | Ja |

Type-strenge der accepteres (CS/Messaging/Registry/CatalogMessageRegistry.cs:8-14):
```csharp
11 ["GetCatalogItemsByIds"] = typeof (GetCatalogItemsByIdsMessage),
12 [nameof(GetCatalogItemsByIdsMessage)] = typeof (GetCatalogItemsByIdsMessage),
13 [nameof(CatalogItemsReturned)] = typeof (CatalogItemsReturned)
```
- `StringComparer.Ordinal` (:8) -> case-sensitiv.
- "GetCatalogItemsByIds" er det navn Order sender (src/OrderService.api/Services/CheckoutProcessManager.cs:482). "GetCatalogItemsByIdsMessage" er et alias.
- "CatalogItemsReturned" er registreret som indgående type, men der er ingen handler for den -> Dispatcher kaster (:24-27). Overflødig post.

Payload: `GetCatalogItemsByIdsMessage(int[] catalogItemIds)` (CS/Messaging/Messages/GetCatalogItemsByIdsMessage.cs:5-6).
JSON-felt `catalogItemIds` (Web-defaults er case-insensitive, Deserializer :12). Order sender
`GetCatalogItemsByIdsPayload { List<int> CatalogItemIds }` (src/OrderService.api/Messages/Catalog/GetCatalogItemsByIdsPayload.cs:5).

Eksempel (udledt af koden, ikke observeret):
```json
{ "messageId":"...", "checkoutId":"...", "correlationId":"...", "messageType":"GetCatalogItemsByIds",
  "schemaVersion":1, "sentAtUtc":"...", "replyTo":"order.checkout.replies",
  "payload": { "catalogItemIds":[1,2] } }
```

### Ud (svar)
- Eneste svartype: `CatalogItemsReturned(List<CatalogItemDTO> items)` (CS/Messaging/Replies/CatalogItemsReturned.cs:7).
  Felter i hver vare: `CatalogItemId`, `Name`, `price` (lille p!), `PictureUri` (CS/DTOs/CatalogItemDTO.cs:7-10). Serialiseres
  med `JsonSerializerDefaults.Web` (CS/Messaging/Serialization/CatalogMessageSerializer.cs:12) -> camelCase:
  `{"items":[{"catalogItemId":1,"name":"...","price":19.5,"pictureUri":"..."}]}`.
- `CatalogLookupRejected`: findes IKKE i CatalogService (grep i CS/: ingen træf). Den findes kun hos Order:
  src/OrderService.api/Messages/Catalog/CatalogLookupRejectedPayload.cs:3-6 (`Reason`) og håndteres i
  src/OrderService.api/Services/CheckoutProcessManager.cs:374-384. Order er altså forberedt på en besked Catalog aldrig sender.

Svar-kuvert (kun hvis `CheckoutId != Guid.Empty`, CS/Messaging/Envelopes/CatalogReplyEnvelope.cs:15; valgt i
CS/Messaging/CatalogMessageProcessor.cs:41-43):
```csharp
25 var reply = new
27     messageId = Guid.NewGuid(),
28     checkoutId = request.CheckoutId,
29     correlationId,                                   // fra request-kuverten, ellers fra AMQP-property (:19-21)
30     causationId = request.MessageId == Guid.Empty ? (Guid?)null : request.MessageId,
31     messageType = replyMessageType,                  // "CatalogItemsReturned"
32     schemaVersion = 1,
33     sentAtUtc = DateTimeOffset.UtcNow,
34     replyTo = (string?)null,
35     payload = payload.RootElement                    // payload som JSON-objekt, ikke streng
```
- Er `CheckoutId` tom ("gammelt format"), sendes kun den rå payload-JSON (Processor :43).

### PayloadAsStringConverter (CS/Messaging/Envelopes/PayloadAsStringConverter.cs)
```csharp
15 if (reader.TokenType == JsonTokenType.String)
17     return reader.GetString();
20 using var document = JsonDocument.ParseValue(ref reader);
21 return document.RootElement.GetRawText();
```
- Hvorfor: Order sender payload som JSON-objekt (`JsonElement Payload`, src/OrderService.api/Messages/CheckoutMessageEnvelope.cs:15;
  `SerializeToElement`, CheckoutRequestProducer.cs:36), mens det gamle format havde payload som JSON-tekst. Converteren gør begge
  til en streng, så resolver/deserializer (der tager `string payload`) ikke skulle ændres (kommentar :6-10).
- `Write` skriver værdien som streng (:24-27) – bruges ikke i praksis, da kuverten kun læses.

### Kontraktforskelle Catalog <-> Order (verificeret)
- Order's kuvert har `DateTimeOffset SentAtUtc` (CheckoutMessageEnvelope.cs:13), Catalog læser `DateTime` (CatalogMessageEnvelope.cs:16). Ikke brugt, så uden betydning.
- Order læser svaret case-insensitivt (`JsonOptions` Web) i `CatalogItemsReturnedPayload { List<CatalogItemDto> Items }`
  (CatalogItemsReturnedPayload.cs:5; CheckoutProcessManager.cs:226). Felterne matcher: CatalogItemId, Name, Price, PictureUri
  (src/OrderService.api/Messages/Catalog/CatalogItemDto.cs:5-8).

---

## 6. Pipelinen og EIP-patterns

Flow pr. besked:
```
RabbitMQ "catalog.requests"
 -> CatalogRabbitMQRequestConsumer (parse kuvert, byg CatalogReplyContext, nyt scope)        Consumer :45-63
 -> CatalogMessageProcessor.ProcessRequestAsync                                                Processor :26-50
     -> CatalogMessageDeserializerResolver.Deserialize(envelope)                               Resolver :18-35
         -> CatalogMessageRegistry.GetMessageType(messageType)                                 Registry :16-26
         -> CatalogMessageDeserializer.Deserialize(payload, type)                              Deserializer :15-30
     -> CatalogMessageDispatcher.DispatchRequestAsync(message)                                 Dispatcher :14-35
         -> CatalogReplyHandlerAdapter<TMsg,TReply>.HandleAsync                                Adapter :11-16
             -> GetCatalogItemsByIdsHandler.HandleAsync                                        Handler :16-23
                 -> CatalogService.GetCatalogItemsById -> EfRepository.ListAsync(spec)         CatalogService.cs :19-31
     -> CatalogMessageSerializer.Serialize(reply)                                              Serializer :15-20
     -> CatalogReplyEnvelope.Build (hvis checkout)                                             ReplyEnvelope :17-39
     -> CatalogRabbitMQReplyProducer.PublishAsync                                              Producer :17-47
 -> BasicAck (eller BasicNack requeue=false ved exception)                                     Consumer :65-79
```

| Klasse | Rolle | Fil:linje | EIP-pattern og begrundelse |
|---|---|---|---|
| CatalogRabbitMQRequestConsumer | Lytter på køen, push-baseret (`AsyncEventingBasicConsumer`), manuel ack | CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:43-88 | **Event-Driven Consumer** (broker pusher via `ReceivedAsync`, :45). **Point-to-Point Channel** (én kø, én modtager pr. besked). **Competing Consumers** muligt: flere instanser på samme durable kø + prefetch 1 (:29-41) – men kun én instans er sat op i repoet. **Guaranteed Delivery** delvist: durable kø (:37) + ack efter behandling (:65). |
| CatalogReplyContext | Bærer ReplyTo + CorrelationId fra AMQP-properties | CS/Messaging/Context/CatalogReplyContext.cs:3-5 | **Return Address** (ReplyTo) og **Correlation Identifier** (CorrelationId). |
| CatalogMessageEnvelope | Indgående kuvert med metadata + payload | CS/Messaging/Envelopes/CatalogMessageEnvelope.cs:9-18 | **Envelope Wrapper**: metadata (id'er, type, version) adskilt fra forretningsdata. `MessageType`/`SchemaVersion` er **Format Indicator** (fortæller hvilken type/version payload har) – men kun MessageType bruges; SchemaVersion læses aldrig. |
| PayloadAsStringConverter | Accepterer payload som streng eller objekt | CS/Messaging/Envelopes/PayloadAsStringConverter.cs:13-22 | Bagudkompatibilitet / "Tolerant Reader" (Fowler, ikke EIP). |
| CatalogMessageProcessor | Orkestrerer hele request->reply | CS/Messaging/CatalogMessageProcessor.cs:26-50 | **Service Activator** (sammen med handler): forbinder kanalen med en almindelig service-metode og sender svaret tilbage (Request-Reply). Processor er "messaging-siden", handler/ICatalogService er "service-siden". |
| CatalogMessageRegistry | Streng -> .NET-type | CS/Messaging/Registry/CatalogMessageRegistry.cs:8-26 | Opslagstabel for **Format Indicator**; del af **Messaging Mapper**. |
| CatalogMessageDeserializerResolver | Validerer kuvert, vælger type, kalder deserializer | CS/Messaging/Deserialization/Resolvers/CatalogMessageDeserializerResolver.cs:18-35 | **Messaging Mapper** (besked -> domæneobjekt) + simpel validering. |
| CatalogMessageDeserializer | JSON -> typed message | CS/Messaging/Deserialization/CatalogMessageDeserializer.cs:15-30 | **Messaging Mapper** (selve oversættelsen). Tjekker at typen implementerer ICatalogMessage (:20-23). |
| CatalogMessageDispatcher | Finder rette performer ud fra beskedens .NET-type, i nyt DI-scope | CS/Messaging/Dispatcher/CatalogMessageDispatcher.cs:14-35 | **Message Dispatcher**: én kanal, flere mulige "performers", valgt pr. besked (`SingleOrDefault(x => x.MessageType == message.GetType())`, :20-22). Ligner også en in-process **Content-Based Router** (valg ud fra type). |
| CatalogReplyHandlerAdapter<TMessage,TReply> | Ikke-generisk facade over generisk handler; caster og resolver handler | CS/Messaging/Handlers/Adapters/CatalogReplyHandlerAdapter.cs:5-16 | GoF **Adapter** (ikke EIP). Løser at dispatcheren kun kender `ICatalogMessage` (runtime-type), mens handlere er generiske. |
| GetCatalogItemsByIdsHandler | Kalder domæneservicen og bygger svaret | CS/Messaging/Handlers/GetCatalogItemsByIdsHandler.cs:16-23 | **Service Activator** (service-siden). |
| CatalogService | Henter varer, mapper entity -> DTO, sammensætter billed-URL | CS/Services/CatalogService.cs:19-31 | **Messaging Mapper / Message Translator**: intern entity oversættes til kontrakt-DTO, så domænemodellen ikke lækker. |
| CatalogMessageSerializer | Reply -> JSON | CS/Messaging/Serialization/CatalogMessageSerializer.cs:15-20 | **Messaging Mapper** (udgående retning). |
| CatalogReplyEnvelope | Bygger svar-kuvert | CS/Messaging/Envelopes/CatalogReplyEnvelope.cs:17-39 | **Envelope Wrapper** + **Correlation Identifier** (correlationId/checkoutId kopieres) + causationId (sporing af årsag). |
| CatalogRabbitMQReplyProducer | Sender svar til ReplyTo | CS/Messaging/Producers/CatalogRabbitMQReplyProducer.cs:17-47 | **Request-Reply** (svar-delen) via **Return Address**; **Guaranteed Delivery** delvist (Persistent, :35, men uden publisher confirms). |

Patterns der IKKE er implementeret i Catalog (relevant at kunne forklare):
- **Dead Letter Channel / Invalid Message Channel**: nej – Nack requeue=false uden DLX (Consumer :40, :75-79) -> beskeden forsvinder.
  Order har det på sin reply-kø (src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:58-59).
- **Message Expiration**: ingen TTL/Expiration (Producer :30-36; Consumer :40).
- **Idempotent Receiver**: ingen dublet-detektion; men operationen er en ren læsning, så en dublet giver bare et ekstra identisk svar.
  Order ignorerer svar i forkert tilstand (`case "CatalogItemsReturned" when checkout.State == CheckoutState.AwaitingCatalog`,
  src/OrderService.api/Services/CheckoutProcessManager.cs:225).

DI-scopes pr. besked: consumeren laver ét scope (Consumer :59) til processor/serializer, og dispatcheren laver et nyt
scope (Dispatcher :18) til adapter/handler/CatalogService/repository/DbContext. To nestede scopes; ikke en fejl, men værd at vide.

---

## 7. GetCatalogItemsByIdsHandler linje for linje

CS/Messaging/Handlers/GetCatalogItemsByIdsHandler.cs
```csharp
 7 public class GetCatalogItemsByIdsHandler : ICatalogMessageHandler<GetCatalogItemsByIdsMessage, CatalogItemsReturned>
11 public GetCatalogItemsByIdsHandler(ICatalogService catalogService)   // DI, scoped
16 public async Task<CatalogItemsReturned> HandleAsync(GetCatalogItemsByIdsMessage message, CancellationToken ct = default)
18     cancellationToken.ThrowIfCancellationRequested();               // tjekker kun én gang, før DB-kald
20     var catalogItems = await _catalogService.GetCatalogItemsById(message.catalogItemIds);  // token sendes IKKE videre
22     return new CatalogItemsReturned(catalogItems);
```
CS/Services/CatalogService.cs
```csharp
21 CatalogItemsSpecification itemsSpecification = new CatalogItemsSpecification(catalogItemIds);
22 List<CatalogItem> items = await _catalogRepository.ListAsync(itemsSpecification);   // WHERE Id IN (...)
24 foreach (CatalogItem item in items)
27     CatalogItemDTO dto = new CatalogItemDTO(item.Id, item.Name, item.Price, _uriComposer.ComposePicUri(item.PictureUri));
30 return dTOs;
```
CS/Specification/CatalogItemsSpecification.cs:8-11: `Query.Where(c => ids.Contains(c.Id));` (ingen OrderBy).

- Manglende id'er: de springes bare over. Svaret indeholder kun de varer der findes; der er ingen liste over manglende id'er
  og ingen fejl/afvisning. Svaret er altid `CatalogItemsReturned` (også med tom liste).
- Order opdager det selv: for hver kurvlinje søges varen i svaret; mangler en, kaldes
  `FailAsync(checkout, $"Catalog does not know item {line.CatalogItemId}.", CheckoutState.ReleasingBasket)`
  (src/OrderService.api/Services/CheckoutProcessManager.cs:233-242).
- Tom liste ind -> tom liste ud (udledt: `Contains` på tomt array matcher intet).
- `catalogItemIds` = null (feltet mangler i JSON): ingen validering i handler/service. Usikker på præcis opførsel: EF skal oversætte
  `Contains` på et null-array; jeg forventer en exception (-> Nack, intet svar), men det er ikke testet.
- Rækkefølge i svaret: udefineret (ingen OrderBy). Order matcher på id, så det betyder ikke noget.
- Dubletter: Order sender `Distinct()` (CheckoutProcessManager.cs:476); SQL IN giver højst én række pr. id.
- Pris og navn er de aktuelle værdier i Catalog-DB'en på svartidspunktet. PictureUri er sammensat (CatalogService.cs:26-27),
  så modtageren ikke skal kende pladsholderen `http://catalogbaseurltobereplaced`.

---

## 8. Database

### CatalogService
- DbContext: CS/Data/CatalogContext.cs:7-21, DbSets `CatalogItems`, `CatalogBrands`, `CatalogTypes` (:12-14).
  `ApplyConfigurationsFromAssembly` (:19) – men der findes ingen `IEntityTypeConfiguration`-klasser i CS/ (grep: ikke fundet),
  så alt er EF-konventioner.
- Database: `OrderService.api.CatalogDb` på LocalDB (CS/appsettings.json:3).
- Tabeller/kolonner (CS/Migrations/20261019110559_InitialCreate.cs):
  - `CatalogBrands`: Id int IDENTITY(1,1) PK, Brand nvarchar(max) NOT NULL (:13-24).
  - `CatalogTypes`: Id int IDENTITY(1,1) PK, Type nvarchar(max) NOT NULL (:26-37).
  - `CatalogItems`: Id int IDENTITY(1,1) PK, Name nvarchar(max) NOT NULL, Description nvarchar(max) NOT NULL,
    Price decimal(18,2) NOT NULL, PictureUri nvarchar(max) NOT NULL, CatalogTypeId int, CatalogBrandId int (:39-51).
  - FK CatalogItems -> CatalogBrands og -> CatalogTypes, begge `ReferentialAction.Cascade` (:55-66).
  - Indeks: IX_CatalogItems_CatalogBrandId, IX_CatalogItems_CatalogTypeId (:69-77).
- Én migration: `20261019110559_InitialCreate` (ProductVersion 8.0.2, Designer :22). Snapshot svarer til den (CatalogContextModelSnapshot.cs).
- Seed (CS/Data/CatalogContextSeed.cs): 5 brands (:56-66), 4 typer (:68-77), 12 varer med PictureUri
  `http://catalogbaseurltobereplaced/images/products/N.png` (:78-95). Seed-varerne bruger brand/type-id 1-5/1-4, hvilket
  forudsætter at IDENTITY starter på 1 (frisk DB).

### Sammenligning med monolitten (src/Infrastructure/Data/CatalogContext.cs)
| | Monolit | CatalogService |
|---|---|---|
| DbSets | 7: Baskets, CatalogItems, CatalogBrands, CatalogTypes, Orders, OrderItems, BasketItems (:14-20) | 3 (CS/Data/CatalogContext.cs:12-14) |
| Database | `Microsoft.eShopOnWeb.CatalogDb` (src/Web/appsettings.json:7, src/PublicApi/appsettings.json:7) | `OrderService.api.CatalogDb` (CS/appsettings.json:3) |
| Varetabel | `Catalog` (src/Infrastructure/Data/Config/CatalogItemConfiguration.cs:11) | `CatalogItems` (migration :40) |
| Id-generering | HiLo-sekvenser `catalog_hilo`, `catalog_brand_hilo`, `catalog_type_hilo` (CatalogItemConfiguration.cs:14, CatalogBrandConfiguration.cs:14, CatalogTypeConfiguration.cs:14) | IDENTITY(1,1) (migration :17-18, :30-31, :43-44) |
| Name | max 50 (CatalogItemConfiguration.cs:19) | nvarchar(max) |
| Brand/Type | max 100 (CatalogBrandConfiguration.cs:19, CatalogTypeConfiguration.cs:19) | nvarchar(max) |
| PictureUri | `IsRequired(false)` (CatalogItemConfiguration.cs:25-26) | NOT NULL (migration :48) – følge af `<Nullable>enable</Nullable>` (csproj :5) uden config |

- Deles databasen? Nej, ikke med monolitten eller andre services: eget databasenavn, egen DbContext, egne migrations.
  Ingen andre services har `CatalogConnection` mod `OrderService.api.CatalogDb` (grep i src/*/appsettings*.json).
- Men data er duplikeret: monolittens Web læser stadig sit eget katalog (src/Infrastructure/Dependencies.cs:32-33 bruger
  `CatalogConnection` -> `Microsoft.eShopOnWeb.CatalogDb`; src/Web/Services/CatalogItemViewModelService.cs:11 bruger
  `IRepository<CatalogItem>`). Ingen synkronisering mellem de to kataloger (ingen events fra Catalog). To sandheder.
- Usikker: at vare-id 1-12 er ens i begge databaser hviler på at begge seeder i samme rækkefølge og at HiLo og IDENTITY
  begge starter på 1. Ikke verificeret mod en kørende DB.

---

## 9. Logging

Alle logkald i CS/ (grep):
| Fil:linje | Niveau | Tekst | Struktureret? |
|---|---|---|---|
| CS/Program.cs:88 | Info | "App created..." | ingen parametre |
| CS/Program.cs:90 | Info | "Seeding Database..." | ingen parametre |
| CS/Program.cs:102 | Error | "An error occurred seeding the DB." + exception | ingen parametre |
| CS/Data/CatalogContextSeed.cs:50 | Error | "Catalog database initialization failed. Retrying attempt {RetryAttempt}" | ja |
| CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:72-73 | Error | "Failed to process catalog request {MessageId} with correlation {CorrelationId}" + exception | ja (MessageId + CorrelationId fra AMQP-properties) |
| CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:90 | Info | "Catalog Rabbitmq request consumer started." | nej |
| CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:97 | Info | "Stopping Catalog RabbitMQ request consumer." | nej |

- Struktureret: ja, i de to fejl-logs med message templates (`{MessageId}`, `{CorrelationId}`, `{RetryAttempt}`).
- CorrelationId: kun logget i fejlstien (Consumer :72-73). Succesfulde beskeder logges slet ikke (ingen log i processor,
  dispatcher, handler eller producer). Ingen `BeginScope` med correlationId (grep: ikke fundet), så EF-logs m.m. kan ikke
  kobles til en besked.
- HTTP: `BaseMessage` laver et nyt `Guid` pr. request (CS/BaseMessage.cs:13), men det er en metode `CorrelationId()` (:14),
  ikke en property, så det kommer ikke med i JSON og logges ingen steder. Reelt ubrugt. Ingen læsning af en correlation-header.
- `IAppLogger<T>`/`LoggerAdapter<T>` registreres (CS/Program.cs:60) men injiceres ingen steder.
- Følsomme data: payload logges ikke; kun MessageId/CorrelationId og exception. Katalogdata er ikke personfølsomme.
  Exception-beskeder kan indeholde beskedtypen (Registry :22) – ufarligt. Connection string/RabbitMQ-URI logges ikke.

---

## 10. Validering

### Indkommende beskeder
- Kuvert ikke null (Consumer :52-53), MessageType og Payload ikke tomme (Resolver :22-30), kendt type (Registry :18-23),
  typen implementerer ICatalogMessage (Deserializer :20-23), payload kan deserialiseres (Deserializer :25-29).
- ReplyTo skal være sat, ellers exception (Producer :23-26) – men først EFTER DB-opslaget er lavet.
- Ingen validering af: `catalogItemIds` (null/tom/negative/meget lang liste), `SchemaVersion`, `CheckoutId`, `CorrelationId`,
  ContentType/Type-properties, beskedens alder (`SentAtUtc`).

### HTTP-requests
- `UpdateCatalogItemRequest` har DataAnnotations: `[Range(1,10000)]` på Id/CatalogBrandId/CatalogTypeId, `[Required]` på
  Description/Name, `[Range(0.01,10000)]` på Price (CS/EndPoints/CatalogItemEndpoints/UpdateCatalogItemEndpoint.UpdateCatalogItemRequest.cs:8-22).
  Minimal APIs i .NET 8 kører ikke DataAnnotations-validering automatisk, og der er ingen filter/validator i Program.cs, så
  attributterne har efter min viden ingen effekt (samme situation i monolitten).
- Domænevalidering via Guard clauses ved update: Name/Description ikke tomme, Price > 0, BrandId/TypeId != 0
  (CS/Entities/CatalogItem.cs:35-37, :46, :52). Fejl -> ArgumentException -> HTTP 500 (ingen exception-middleware).
- Create: ingen validering. `CatalogItem`-ctor har ingen guards (CS/Entities/CatalogItem.cs:18-31). Kun dublet-navn tjekkes
  (CreateCatalogItemEndpoint.cs:41-46). Ugyldig brand/type-id -> FK-fejl i DB -> 500. Null Name/PictureUri -> NOT NULL-fejl -> 500.
  (BlazorAdmin sender `PictureUri = string.Empty` som default, src/BlazorShared/Models/CreateCatalogItemRequest.cs:23.)
- `DuplicateException` (CreateCatalogItemEndpoint.cs:45) bliver til 500, ikke 409, fordi der ikke er en ExceptionMiddleware
  (monolitten: src/PublicApi/Middleware/ExceptionMiddleware.cs:38-45).
- Route-parametre er `int`, så ikke-tal giver 404/400 fra routing/binding (framework-adfærd).

---

## 11. Fejl, risici og mangler (konkret)

Sikkerhed
1. Skrive-endpoints (POST/PUT/DELETE) er helt uden auth (CS/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:27-28,
   UpdateCatalogItemEndpoint.cs:25-26, DeleteCatalogItemEndpoint.cs:18-19; ingen auth i CS/Program.cs). Monolitten krævede
   rollen Administrators. Gatewayen har heller ingen auth, og i Production routes catalog til servicen
   (src/ApiGateway/appsettings.Production.json:4). Auth blev fjernet i commit aa56676 ("testing gateway").
2. RabbitMQ-fallback med standard-credentials hardcodet (CS/Program.cs:49; værdi ikke gentaget).

Messaging-robusthed
3. Ingen Dead Letter: Nack requeue=false + ingen DLX (Consumer :40, :75-79) -> fejlede beskeder forsvinder; kun en log-linje.
4. Ingen negativt svar (`CatalogLookupRejected` findes ikke i Catalog). Order venter op til 2 min. på deadline
   (src/OrderService.api/Entities/OrderAggregate/CheckoutProcess.cs:23) i stedet for at fejle hurtigt.
5. Transiente fejl behandles som poison: DB-timeout -> Nack uden requeue -> tabt (Consumer :70-80).
6. Ingen publisher confirms og mandatory=false på svaret (Producer :28, :43): requesten ack'es (Consumer :65) selv om svaret
   ikke er bekræftet af brokeren. Svaret kan tabes uden at Catalog opdager det.
7. Opstart afhænger af RabbitMQ: synkron forbindelse uden retry (CS/Program.cs:53). Broker nede -> hele servicen (også HTTP) starter ikke (udledt).
8. Ack/Nack bruger `stoppingToken` (Consumer :68, :79). Usikker: ved nedlukning midt i en besked kan ack blive annulleret og
   beskeden redelivered -> dobbelt svar (Order ignorerer via state-guard, CheckoutProcessManager.cs:225).
9. Exceptions i selve `BasicNackAsync` (fx lukket kanal) fanges ikke (Consumer :75-79 ligger i catch uden egen try).
10. `SchemaVersion` læses aldrig (CatalogMessageEnvelope.cs:15) -> ingen versionering i praksis.
11. Registry har "CatalogItemsReturned" som indgående type uden handler (Registry :13) – dødt/forvirrende.
12. `new JsonSerializerOptions(...)` oprettes for hver besked (Consumer :51) – kendt ydelses-anti-pattern i System.Text.Json (lille betydning her).
13. CancellationToken sendes ikke videre til DB (Handler :20; ICatalogService.cs:7 har ingen token-parameter).

Data
14. Duplikeret katalog: monolittens `Microsoft.eShopOnWeb.CatalogDb` og servicens `OrderService.api.CatalogDb` lever side om side
    uden synkronisering. Admin-ændringer via servicen ses ikke i storefronten, som læser monolittens DB
    (src/Infrastructure/Dependencies.cs:32-33; src/Web/Services/CatalogItemViewModelService.cs:11).
15. Misvisende DB-navn "OrderService.api.CatalogDb" (CS/appsettings.json:3).
16. Schema-drift ift. monolitten: ingen max-længder, PictureUri NOT NULL, IDENTITY i stedet for HiLo, tabelnavn `CatalogItems`
    i stedet for `Catalog` (se afsnit 8).
17. Cascade delete fra Brand/Type til Items (migration :60, :66) – ingen endpoint sletter brands/typer i dag, men en manuel sletning rammer varer.
18. Sletning/prisændring af en vare udsendes ikke som event -> Basket/Inventory kender ikke ændringen (ingen publish i CS/ ud over svaret).
19. Seed-retry-bug (kopieret fra monolitten): efter en vellykket rekursiv retry kastes den oprindelige exception alligevel (`throw;` på
    CS/Data/CatalogContextSeed.cs:52, efter `await SeedAsync(...)` :51). Retry sker også uden pause (:44-53). Fejlen sluges af
    Program.cs:100-103, så appen kører videre, evt. uden seed-data.

HTTP / drift
20. Kunstig forsinkelse `await Task.Delay(1000)` i listen (CatalogItemListPagedEndpoint.cs:42), kopieret fra monolitten.
21. DuplicateException -> 500 i stedet for 409 (ingen ExceptionMiddleware).
22. DataAnnotations på UpdateCatalogItemRequest håndhæves ikke (se afsnit 10).
23. Port-mismatch lokalt: gatewayen forventer catalog på `https://localhost:7101/` (src/ApiGateway/appsettings.Development.json:16),
    men launchSettings bruger `https://localhost:50064` (CS/Properties/launchSettings.json:9). `.http`-filen peger på port 5072
    og `/weatherforecast` (CS/CatalogService.api.http:1-3).
24. `CatalogBaseUrl` er ikke sat i CS/appsettings.json -> null -> billed-URL'er bliver relative (`/images/products/1.png`) via
    `Replace(..., null)` (CS/Services/UriComposer.cs:14). Usikker om Azure App Settings sætter den (ikke i repoet).
25. Billeder 1-12.png er muligvis ikke med i publish (csproj :10-17, se afsnit 2, Usikker).
26. Ingen health checks, ingen Dockerfile i CS/ (kravspec nævner Docker). CI (.github/workflows/catalog.yml:15-43) bygger/publisher og
    deployer til Azure App Service; ingen tests og ingen Docker-build. CI bruger `dotnet-version: 10.0.x` (:22), og global.json:3
    angiver SDK 10.0.100 – det modsiger CLAUDE.md's ".NET 8 SDK"-krav (TargetFramework er stadig net8.0, csproj :4).
27. Død kode: `AddControllers`/`MapControllers` uden controllers (Program :27, :128); `IAppLogger` (Program :60); one-way
    `ICatalogMessageHandler<TMessage>` (ICatalogMessageHandler.cs:3-7); tom `Folder Include="Application\"` (csproj :39);
    ubrugt `using CatalogService.api.Entities` (CatalogItemsReturned.cs:2).
28. Navngivning/typos: `price` med lille p (CS/DTOs/CatalogItemDTO.cs:9); to næsten ens DTO-navne `DTOs/CatalogItemDTO` (messaging) og
    `EndPoints/.../CatalogItemDto` (HTTP); "Unkown" (Registry :22), "cannont" (Resolver :24, :29; Producer :25), "replay handler"
    (Dispatcher :26), "returend"/"hander" (Dispatcher :34), variabel `proccessor` (Consumer :61).
29. Ingen tests for CatalogService (søgt i tests/).

---

## 12. Bedste kodeuddrag til eksamensslides

1. **Consumer: durable kø, prefetch og manuel ack/nack** – CS/Messaging/Consumers/CatalogRabbitMQRequestConsumer.cs:29-88
   (evt. forkortet til :29-41 + :63-79 + :84-88). Viser Point-to-Point, prefetch=1, autoAck=false, ack efter svar, nack uden requeue.
   God til at diskutere "at-least-once" og manglende DLX.
2. **Processor: hele request/reply i ét overblik** – CS/Messaging/CatalogMessageProcessor.cs:26-50. Deserialisér -> dispatch ->
   serialisér -> kuvert -> publish. Viser Service Activator-ideen og bagudkompatibiliteten (kuvert vs. rå payload, :41-43).
3. **Registry som Format Indicator-opslag** – CS/Messaging/Registry/CatalogMessageRegistry.cs:8-26. Kort og konkret: type-streng
   -> .NET-type, ukendt type -> exception. Viser hvordan nye beskedtyper tilføjes.
4. **Dispatcher + Adapter** – CS/Messaging/Dispatcher/CatalogMessageDispatcher.cs:14-35 sammen med
   CS/Messaging/Handlers/Adapters/CatalogReplyHandlerAdapter.cs:5-16 (og registreringen CS/Program.cs:66-67). Viser Message
   Dispatcher, nyt DI-scope pr. besked (singleton -> scoped DbContext) og generics/type-erasure-løsningen.
5. **Svar-kuvert med correlation/causation** – CS/Messaging/Envelopes/CatalogReplyEnvelope.cs:17-39. Viser Envelope Wrapper,
   Correlation Identifier og causationId (sporing af hvilken besked der udløste svaret).
6. **Reply producer: Return Address** – CS/Messaging/Producers/CatalogRabbitMQReplyProducer.cs:23-46. Default exchange,
   routingKey=ReplyTo, CorrelationId, Persistent. God til at nævne at publisher confirms mangler (sammenlign Order
   src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-46).
7. **Database-per-service** – CS/Data/CatalogContext.cs:12-14 side om side med src/Infrastructure/Data/CatalogContext.cs:14-20
   (+ CS/appsettings.json:3). Viser at Catalog kun ejer sine 3 tabeller, mens monolitten blandede katalog, kurv og ordrer.
8. **DTO over grænsen, ikke entity** – CS/Services/CatalogService.cs:19-31 + CS/Messaging/Replies/CatalogItemsReturned.cs:7.
   Viser Messaging Mapper/Published Language og at billed-URL sammensættes hos ejeren.
(Ekstra) **PayloadAsStringConverter** – CS/Messaging/Envelopes/PayloadAsStringConverter.cs:13-22: tolerant læsning af payload som
   streng eller objekt; god til et spørgsmål om kontraktudvikling/versionering.
