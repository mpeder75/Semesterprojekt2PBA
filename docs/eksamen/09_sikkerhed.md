# 09 · Sikkerhed

> Hemmelige værdier er **aldrig** kopieret ind i rapporten – kun placering og type (maskeret `****`).

## 9.1 RabbitMQ

| Spørgsmål | Svar | Kode |
|---|---|---|
| Egne brugere pr. service eller guest? | **Lokalt: `guest`** (RabbitMQ-imagets standard; `docker-compose.rabbitmq.yml` sætter ingen `RABBITMQ_DEFAULT_USER`). Fallback-URI'en med guest-kontoen er hardcodet i Order, Basket og Catalog. **Azure:** én CloudAMQP-URI (`RabbitMQ__Uri`) – om alle services deler samme bruger, kan ikke ses i repoet (**Usikker**; `docs/status.md` nævner kun én URI og én vhost) | `src/OrderService.api/Program.cs:32-34`, `src/BasketService.api/Program.cs:42-44`, `src/CatalogService.api/Program.cs:47-49`; Inventory har ingen fallback (`src/InventoryService.api/Program.cs:19`) |
| TLS? | **Lokalt nej** (`amqp://`, port 5672). **Azure ja**, hvis URI'en er `amqps://` (`docs/status.md`: "starter med `amqps://`"). Koden sætter ikke selv `Ssl`-indstillinger – TLS følger af URI-skemaet | `Program.cs`-filerne ovenfor |
| vhosts? | Ikke konfigureret i koden (standard `/` lokalt). CloudAMQP giver en egen vhost (`docs/status.md`) | – |
| Rettigheder (configure/write/read pr. bruger)? | **Ikke fundet** – ingen definitions-fil, ingen policy-fil, ingen brugeropsætning i repoet | grep `definitions.json`, `rabbitmqctl`, `set_permissions` |
| Identificeres afsenderen? | Kun `ClientProvidedName` ("OrderService" osv.), som er et visningsnavn, ikke autentificering. Beskeder er ikke signeret, og `AppId`/`UserId`-properties sættes ikke | `src/OrderService.api/Program.cs:35` |

**Konsekvens:** Alle services kan i princippet skrive til alle køer. En kompromitteret Basket-service
kunne sende falske `StockReservationConfirmed`-replies til `order.checkout.replies`. Det begrænses kun
af, at Order kræver det rigtige `CheckoutId` + `ExpectedCorrelationId` (`CheckoutProcessManager.cs:194-204`)
– to GUID'er, som en angriber skulle kende. Det er *tilfældig* beskyttelse, ikke designet sikkerhed.

**Hvad pensum anbefaler** (og hvad man ville tilføje): én RabbitMQ-bruger pr. service med
mindste-rettigheder (fx må Basket kun læse `basket.requests` og skrive til default exchange/
`order.checkout.replies`), TLS overalt, egen vhost pr. miljø, og evt. signerede beskeder eller
validering af `UserId`-property (RabbitMQ validerer `user_id` mod den forbundne bruger).

## 9.2 Hvor ligger connection strings, passwords og secrets?

| Hvad | Hvor | Committet? |
|---|---|---|
| Lokale connection strings (LocalDB, `Integrated Security`, **intet password**) | `src/*/appsettings.json` (fx `src/OrderService.api/appsettings.json:3`) | Ja, men ufarligt |
| Azure SQL-connection strings med password | Azure App Service (Connection strings/App Settings) – ifølge `docs/status.md` | **Nej** (grep: ingen Azure SQL-password i repoet) |
| CloudAMQP-URI (`RabbitMQ__Uri`) | Azure App Settings | **Nej** |
| Publish profiles til Azure | GitHub Secrets: `AZURE_WEBAPP_PUBLISH_PROFILE`, `AZURE_ORDER_…`, `AZURE_BASKET_…`, `AZURE_CATALOG_…`, `AZURE_INVENTORY_…`, `YARP_PUBLISH_PROFILE` | **Nej** (kun navne i workflows) |
| RabbitMQ guest-fallback | `src/OrderService.api/Program.cs:34`, `src/BasketService.api/Program.cs:44`, `src/CatalogService.api/Program.cs:49` | Ja – standard dev-konto, kun gyldig på localhost |
| SQL `sa`-password (Docker) | `docker-compose.yml:23`, `src/Web/appsettings.Docker.json:3-4`, `src/PublicApi/appsettings.Docker.json:3-4` | **Ja, i klartekst** (arvet fra eShopOnWeb) |
| JWT-signeringsnøgle (legacy fallback), `AUTH_KEY`, demo-password | `src/ApplicationCore/Constants/AuthorizationConstants.cs:5`, `:8`, `:11`; brugt i `src/Infrastructure/Identity/JwtSigningKey.cs:23` | **Ja, i klartekst** (arvet) |
| Data Protection-nøgle (XML, `masterKey` ukrypteret) | `src/Web/key-768c1632-cf7b-41a9-bb7a-bff228ae8fba.xml` | **Ja** – arvet (commit `13fed89`, 2021), udløbet 2022, ikke brugt af koden |
| Key Vault | `infra/` (Bicep) + `src/Web/Program.cs:32-46` | Kun i ubrugt original IaC/kodesti |

**Vurdering:** Gruppen har **ikke** committet sine egne produktions-hemmeligheder (Azure SQL,
CloudAMQP, publish profiles) – de ligger i App Settings og GitHub Secrets. Men repoet indeholder
**arvede** klartekst-hemmeligheder fra eShopOnWeb, som burde fjernes og roteres ("secret hygiene").
Repoet er **offentligt** (`visibility: public` ifølge `gh api`), så alt committet er reelt publiceret.

## 9.3 Autentificering og autorisation

| Komponent | Auth | Kode |
|---|---|---|
| Web (monolit) | Cookie-auth + ASP.NET Identity; `[Authorize]` på checkout-siderne | `src/Web/Program.cs:48-61`; `src/Web/Pages/Basket/Checkout.cshtml.cs:17`; `CheckoutProcessing.cshtml.cs:14` |
| PublicApi (monolit) | JWT Bearer; `[Authorize(Roles = Administrators)]` på skrive-endpoints; `ValidateIssuer/Audience = false` | `src/PublicApi/Program.cs:52-68`; `src/PublicApi/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:29-30` |
| **ApiGateway** | **Ingen** – videresender `Authorization`-headeren uændret; kun rate limiting (login 10/min/IP) | `src/ApiGateway/README.md:329-330`; `Extensions/GatewayRateLimitingExtensions.cs:29-53` |
| **OrderService** | **Ingen** – `GET api/orders?buyerId=` returnerer enhver købers ordrer | `src/OrderService.api/Program.cs` (ingen `AddAuthentication`) |
| **BasketService** | **Ingen** (`UseAuthorization()` uden `AddAuthentication`) – alle kan slette en kurv via fortløbende int-id | `src/BasketService.api/Program.cs:127`; `Endpoints/BasketEndpoints.cs:18` |
| **CatalogService** | **Ingen** – POST/PUT/DELETE er åbne (auth fjernet i commit `aa56676` "testing gateway") | `src/CatalogService.api/EndPoints/CatalogItemEndpoints/CreateCatalogItemEndpoint.cs:27-28` |
| **InventoryService** | **Ingen** – "accepts stock and reservation requests directly without credentials" | `src/InventoryService.api/README.md:67` |

**Begrundelsen** (gruppens "Opsætning A", `docs/status.md`): HTTP udefra via gatewayen, ingen
identity/tokens i kald mellem services – for at holde fokus på integration. Det er et bevidst valg,
men det betyder, at **alle nye services er åbne for alle, der kan nå dem** (de har offentlige
`*.azurewebsites.net`-adresser). Web kalder Basket direkte (stien `basket/…` passer ikke til gatewayen)
og Order direkte i standardkonfigurationen; om Web i Azure kalder Order via gatewayen, afhænger af App
Settings uden for repoet (**Usikker**).

Kompenserende kontroller i koden:

- `OrderApiClient.GetOrderAsync` laver et ejerskabstjek, før en ordre vises (`src/Web/Services/OrderApiClient.cs:44-61`).
- Basket tjekker, at `buyerId` ejer kurven ved Prepare/Complete (`src/BasketService.api/Services/BasketService.cs:108-112`, `:141-145`).
- Ordrens pris kommer fra Catalog, ikke fra klienten (`CheckoutProcessManager.cs:244`), så en manipuleret kurvpris får ingen effekt.

## 9.4 Logges der følsomme data?

| Hvad | Fund |
|---|---|
| Passwords/connection strings | Nej (ingen logkald med konfigurationsværdier fundet) |
| Beskedpayloads | Nej – kun id'er og type (fx `OrderCheckoutReplyConsumer.cs:87`, `:94-95`) |
| `BuyerId` (brugernavn/e-mail eller cookie-id) | Indirekte: Basket-exceptions indeholder buyerId i teksten (`BasketService.cs:110-111`, `:143-144`) og logges med exception-objektet (`BasketRabbitMqRequestConsumer.cs:73`). `PrepareBasketForCheckoutHandler` sender `ex.Message` (med buyerId) til Order som `reason` (`:31`, `:36`), og Order viser `FailureReason` i statusendpointet (`GetCheckoutStatusEndpoint.cs:33`) |
| Exception-tekster til klient | PublicApi sender `exception.Message` i 500-svar (`src/PublicApi/Middleware/ExceptionMiddleware.cs:50-55`); Order eksponerer `FailureReason` (kan indeholde interne fejltekster fra Basket) |

## 9.5 Valideres indkommende beskeder? Hvad sker der med ugyldige?

| Service | Validering | Ugyldig besked → |
|---|---|---|
| **Inventory** | Grundigst: `SchemaVersion == 1`, ikke-tomme `MessageId`/`CheckoutId`/`CorrelationId`, `ReplyTo == "order.checkout.replies"`, payload er et JSON-objekt (`InventoryCheckoutHandler.cs:14-19`); ukendt type kaster (`:27`); payload-felter valideres (fx positive id'er/antal, ingen dubletter, `:46-58`) | `JsonException` → nack uden requeue → DLQ (hvis policy) (`InventoryCheckoutRequestConsumer.cs:79-84`). Forretningsmæssigt ugyldige reservationer får et `StockReservationRejected`-reply i stedet |
| **Order** | Kuverten skal kunne deserialiseres; `CheckoutId` skal findes; `CorrelationId` skal matche; typen skal passe til tilstanden (`CheckoutProcessManager.cs:194-208`). `SchemaVersion` tjekkes ikke | Parse-fejl → nack → `order.checkout.replies.dead`. Forkert correlation/tilstand/type → **ack og ignoreret** (ikke DLQ) |
| **Basket** | `MessageType` og `Payload` ikke tomme, kendt type, kan deserialiseres (`Deserialization/Resolver/BasketMessageDeserializerResolver.cs:24-34`, `Registry/BasketMessageRegistry.cs:32-35`) | Nack uden requeue → **tabt** (ingen DLX) |
| **Catalog** | Som Basket | Nack uden requeue → **tabt** |

Sikkerhedsmæssigt er det vigtigt, at **ingen service deserialiserer til vilkårlige typer**: Basket og
Catalog slår typen op i et fast register (whitelist), Order og Inventory bruger `switch` på kendte
strenge. Der er altså ingen "type name handling"-sårbarhed.

## 9.6 Identificér og beskyt mod sikkerhedsproblemer i messaging (til eksamensspørgsmål 2B)

| Trussel | Status i projektet | Modforanstaltning (pensum) |
|---|---|---|
| Uautoriseret adgang til broker | Guest lokalt; én URI i Azure | Egne brugere pr. service, mindste rettigheder, vhosts |
| Aflytning på netværket | `amqps://` i Azure (TLS), `amqp://` lokalt | TLS overalt |
| Falske/forfalskede beskeder | Ingen signatur; kun GUID-korrelation beskytter | Signering (HMAC), `user_id`-validering, separate kø-rettigheder |
| Poison messages / DoS | `requeue: false` (ingen uendelige løkker); prefetch 1; DLQ på Order | DLQ alle steder, rate limiting, `x-max-length` |
| Replay af beskeder | Idempotente handlers + correlation (se 4.10) | Idempotent Receiver, `MessageId`-inbox, `Expiration` |
| Ugyldige beskeder | Validering + whitelist af typer (9.5) | Invalid Message Channel, schema-validering |
| Følsomme data i beskeder | Kun id'er, antal, priser – ingen persondata ud over `buyerId` | Content Filter, kryptering af felter, Claim Check |
| Hemmeligheder i kode | Ingen egne prod-secrets committet; arvede demo-secrets findes | Secret scanning, Key Vault, rotation |
