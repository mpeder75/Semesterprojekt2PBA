# 04 · RabbitMQ-opsætningen

> Klientbibliotek: `RabbitMQ.Client` **7.2.2** (AMQP 0-9-1), version styret centralt i
> `Directory.Packages.props` (`<PackageVersion Include="RabbitMQ.Client" Version="7.2.2" />`). Version 7
> har et rent asynkront API (`CreateChannelAsync`, `BasicPublishAsync`, `AsyncEventingBasicConsumer`),
> og publisher confirms slås til pr. kanal med `CreateChannelOptions`.
>
> Grundlag: en komplet grep efter `QueueDeclareAsync`, `ExchangeDeclareAsync`, `QueueBindAsync`,
> `BasicPublishAsync`, `BasicConsumeAsync`, `BasicAckAsync`, `BasicNackAsync`, `BasicRejectAsync` og
> `BasicQosAsync` i `src/`. Kun fire projekter bruger RabbitMQ: OrderService, BasketService,
> CatalogService og InventoryService. **Web, Gateway, PublicApi og BlazorAdmin bruger ikke RabbitMQ**
> (ingen reference til `RabbitMQ.Client` i deres csproj).

---

## 4.1 Topologi

```mermaid
flowchart LR
    subgraph Order[OrderService]
        OP[CheckoutRequestProducer]
        OC[OrderCheckoutReplyConsumer]
    end
    subgraph Basket[BasketService]
        BRC[BasketRabbitMqRequestConsumer]
        BMC[BasketRabbitMqMessageConsumer]
        BRP[BasketRabbitMQReplyProducer]
    end
    subgraph Catalog[CatalogService]
        CRC[CatalogRabbitMQRequestConsumer]
        CRP[CatalogRabbitMQReplyProducer]
    end
    subgraph Inventory[InventoryService]
        IRC[InventoryCheckoutRequestConsumer]
        IRP[InventoryCheckoutReplyProducer]
    end

    DEF(("default exchange ''<br/>(direct, routing key = kønavn)"))
    DLX(("eshop.checkout.dead<br/>(direct, durable)"))

    QB[[basket.requests]]
    QBM[[basket.messages]]
    QC[[catalog.requests]]
    QI[[inventory.requests]]
    QR[[order.checkout.replies<br/>x-dead-letter-exchange]]
    QRD[[order.checkout.replies.dead]]
    QID[[inventory.requests.dead]]

    OP --> DEF
    DEF --> QB --> BRC
    DEF --> QC --> CRC
    DEF --> QI --> IRC
    BRP --> DEF
    CRP --> DEF
    IRP --> DEF
    DEF --> QR --> OC
    QBM --> BMC
    QR -. nack uden requeue .-> DLX
    QI -. kun via broker-policy .-> DLX
    DLX -- "rk: order.checkout.replies" --> QRD
    DLX -- "rk: inventory.requests" --> QID
```

**Designvalg:** Alle beskeder sendes via **default exchange** (`exchange: string.Empty`) med kønavnet som
routing key (`CheckoutRequestProducer.cs:70-72`, `BasketRabbitMQReplyProducer.cs:41-43`,
`CatalogRabbitMQReplyProducer.cs:40-42`, `InventoryCheckoutReplyProducer.cs:26-28`). Det betyder:

- Hver kø er en **Point-to-Point Channel**: én besked → én modtager.
- Der er **ingen Publish-Subscribe**: ingen fanout/topic-exchanges, ingen events, som flere services
  abonnerer på (grep efter `ExchangeType.Fanout`/`ExchangeType.Topic`: **Ikke fundet i koden**).
- Afsenderen skal kende modtagerens kønavn. Det er en bevidst kobling, der passer til en
  orkestreret saga (Order *kommanderer* bestemte services), men den ville være forkert for events.

---

## 4.2 Exchanges

| Exchange | Type | Durable | Deklareret | Brug |
|---|---|---|---|---|
| `""` (default) | direct (implicit) | – | Findes altid i RabbitMQ | Alle requests og replies |
| `eshop.checkout.dead` | `ExchangeType.Direct` | `true`, `autoDelete: false` | `src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:31-37` og `src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:26-27` | Dead letter exchange (DLX) |

Navnet står i `CheckoutQueues.DeadLetterExchange` i både Order (`src/OrderService.api/Messages/CheckoutQueues.cs:17`)
og Inventory (`src/InventoryService.api/Messages/CheckoutQueues.cs:7`) – to kopier, fordi gruppen har
valgt **ingen fælles kontraktprojekt**.

---

## 4.3 Køer

| Kø | Durable | Exclusive | AutoDelete | Arguments | Deklareret af (fil:linje) | Consumer | Producer(e) |
|---|---|---|---|---|---|---|---|
| `basket.requests` | ja | nej | nej | ingen | Basket: `BasketRabbitMqRequestConsumer.cs:36-42`; Order: `CheckoutRequestProducer.cs:49-55` | `BasketRabbitMqRequestConsumer` | Order |
| `basket.messages` | ja | nej | nej | ingen | Basket: `BasketRabbitMqMessageConsumer.cs:41-47` | `BasketRabbitMqMessageConsumer` | **Ingen i repoet** (grep efter `basket.messages` i producer-kode: **Ikke fundet i koden**) |
| `catalog.requests` | ja | nej | nej | ingen | Catalog: `CatalogRabbitMQRequestConsumer.cs:35-41`; Order: `CheckoutRequestProducer.cs:49-55` | `CatalogRabbitMQRequestConsumer` | Order |
| `inventory.requests` | ja | nej | nej | ingen i koden (DLX kun via broker-policy, se 4.7) | Inventory: `InventoryCheckoutRequestConsumer.cs:34-35`; Order: `CheckoutRequestProducer.cs:49-55` | `InventoryCheckoutRequestConsumer` | Order |
| `order.checkout.replies` | ja | nej | nej | `x-dead-letter-exchange = eshop.checkout.dead`, `x-dead-letter-routing-key = order.checkout.replies` | Order: `OrderCheckoutReplyConsumer.cs:56-68` | `OrderCheckoutReplyConsumer` | Basket, Catalog, Inventory |
| `order.checkout.replies.dead` | ja | nej | nej | ingen | Order: `OrderCheckoutReplyConsumer.cs:40-46` | **Ingen** | DLX |
| `inventory.requests.dead` | ja | nej | nej | ingen | Inventory: `InventoryCheckoutRequestConsumer.cs:28-29` | **Ingen** | DLX (hvis policy) |

**Bindings** (ud over default exchanges implicitte bindings):

| Kø | Exchange | Routing key | Kode |
|---|---|---|---|
| `order.checkout.replies.dead` | `eshop.checkout.dead` | `order.checkout.replies` | `OrderCheckoutReplyConsumer.cs:48-53` |
| `inventory.requests.dead` | `eshop.checkout.dead` | `inventory.requests` | `InventoryCheckoutRequestConsumer.cs:30-31` |

**Hvorfor deklarerer både producer og consumer køen?** Sendes en besked via default exchange til en
kø, der ikke findes, smider RabbitMQ den væk – medmindre den er publiceret med `mandatory: true`, så
returneres den til afsenderen (Order og Inventory bruger `mandatory: true` + confirm-tracking, og
`BasicPublishAsync` kaster; Basket og Catalog bruger `mandatory: false`, så deres replies forsvinder stille). Order deklarerer derfor målkøen før hver publish
(kommentar `CheckoutRequestProducer.cs:48`: "Sørg for at køen findes (durable), så beskeden bliver
liggende, selv hvis modtageren er nede"). Deklarationen er idempotent, **så længe argumenterne er
ens**. Det er grunden til, at Inventory ikke sætter DLX-argumenter på `inventory.requests` i koden:
Order deklarerer køen uden argumenter, og forskellige argumenter giver `PRECONDITION_FAILED`.
Kommentaren `InventoryCheckoutRequestConsumer.cs:33`: "Order also declares this queue. The broker
policy adds dead-lettering to both declarations."

Bemærk den modsatte vej: **Ingen af reply-producerne deklarerer `order.checkout.replies`**
(`BasketRabbitMQReplyProducer.cs:28-47`, `CatalogRabbitMQReplyProducer.cs:28-46`,
`InventoryCheckoutReplyProducer.cs:9-33`). Køen findes kun, hvis OrderService har været startet.

---

## 4.4 Durable køer, persistente beskeder og publisher confirms

| Producer | Persistent | Publisher confirms | `mandatory` | Kode |
|---|---|---|---|---|
| Order → requests | ja (`DeliveryModes.Persistent`) | **ja** (`publisherConfirmationsEnabled` + `TrackingEnabled`) | `true` | `src/OrderService.api/Producers/CheckoutRequestProducer.cs:42-46`, `:59-67`, `:70-76` |
| Inventory → replies | ja | **ja** + 10 s timeout | `true` | `src/InventoryService.api/Producers/InventoryCheckoutReplyProducer.cs:11-15`, `:17-24`, `:26-32` |
| Basket → replies | ja | **nej** | `false` | `src/BasketService.api/Messaging/Producers/BasketRabbitMQReplyProducer.cs:28-36`, `:41-47` |
| Catalog → replies | ja | **nej** | `false` | `src/CatalogService.api/Messaging/Producers/CatalogRabbitMQReplyProducer.cs:28-36`, `:40-46` |

**Guaranteed Delivery** kræver alle tre: durable kø (overlever broker-genstart), persistent besked
(skrives til disk) og publisher confirm (afsenderen ved, at brokeren har modtaget den). Det er
opfyldt for Order og Inventory. Basket og Catalog sender replies "fire-and-forget": går forbindelsen
tabt lige efter publish, ved de det ikke, og de acker alligevel requestet (`BasketRabbitMqRequestConsumer.cs:64-69`).
Konsekvensen afhænger af, hvilket reply der tabes: For `BasketPrepared`/`BasketPreparationRejected` og
`CatalogItemsReturned` (de fire ventetilstande) annullerer Orders deadline-worker checkouten efter 2 min.
For `BasketCheckoutCompleted` og `BasketCheckoutReleased` er der **ingen** deadline – checkouten
hænger i `OrderConfirmedCleanupPending`/`ReleasingBasket` (se 3.3.4 og 11 §3).

Hvordan publisher confirms ser ud i koden:

```csharp
// src/OrderService.api/Producers/CheckoutRequestProducer.cs:41-46
// 2. Åbn kanal med publisher confirms: RabbitMQ bekræfter, at beskeden er modtaget
var channelOptions = new CreateChannelOptions(
    publisherConfirmationsEnabled: true,
    publisherConfirmationTrackingEnabled: true);

await using var channel = await _connection.CreateChannelAsync(channelOptions, cancellationToken);
```

Med tracking slået til venter `BasicPublishAsync` på brokerens `basic.ack` og kaster, hvis brokeren
svarer `basic.nack` eller (med `mandatory: true`) returnerer beskeden. (**Usikker** på den præcise
exception-type i 7.2.2 – det er klientbibliotekets adfærd, ikke kode i repoet.)

**Kanal pr. publish:** Alle producere åbner en ny kanal for hver besked (`await using var channel = …`).
Det er trådsikkert (en `IChannel` må ikke deles mellem tråde), men dyrere end en kanal-pool.

---

## 4.5 Manuel ack eller autoAck?

Alle consumers bruger **`autoAck: false`** (manuel ack):

| Consumer | `BasicConsumeAsync` | `BasicAckAsync` | `BasicNackAsync` | requeue |
|---|---|---|---|---|
| `OrderCheckoutReplyConsumer` | `OrderCheckoutReplyConsumer.cs:103-107` | `:90` (efter `HandleReplyAsync`) | `:98` (i `catch (Exception)`) | **false** |
| `BasketRabbitMqRequestConsumer` | `BasketRabbitMqRequestConsumer.cs:84-88` | `:66-69` (efter reply er publiceret) | `:76-80` | **false** |
| `BasketRabbitMqMessageConsumer` | `BasketRabbitMqMessageConsumer.cs:93-97` | `:74-77` | `:85-89` | **false** |
| `CatalogRabbitMQRequestConsumer` | `CatalogRabbitMQRequestConsumer.cs:84-88` | `:65-68` | `:75-79` | **false** |
| `InventoryCheckoutRequestConsumer` | `InventoryCheckoutRequestConsumer.cs:49-50` | `:43` (når `ProcessAsync` returnerer true, dvs. reply er bekræftet) | `:45-46` (når `ProcessAsync` returnerer false) | **false** |

`BasicRejectAsync` bruges ingen steder (grep: **Ikke fundet i koden**).

**Hvorfor aldrig requeue?** En besked, der fejler deterministisk (fx ugyldig JSON), ville blive
leveret igen og igen i en uendelig løkke ("poison message"). Med `requeue: false` går den enten til
DLX (Order; Inventory hvis policy) eller forsvinder (Basket, Catalog). Inventory løser
"forbigående fejl" med retry **inden** nack i stedet for requeue (`InventoryCheckoutRequestConsumer.cs:85-97`).

Mønstret i alle consumers er **ack efter succes** – det giver *at-least-once*-levering: en besked kan
blive behandlet mere end én gang (crash efter behandling, før ack), men går ikke tabt ved crash.
Derfor skal modtagerne være idempotente (4.8).

---

## 4.6 Prefetch – fair dispatch eller round robin?

| Consumer | `BasicQosAsync` | Kode |
|---|---|---|
| `BasketRabbitMqRequestConsumer` | `prefetchCount: 1` | `BasketRabbitMqRequestConsumer.cs:30-34` |
| `BasketRabbitMqMessageConsumer` | `prefetchCount: 1` | `BasketRabbitMqMessageConsumer.cs:35-39` |
| `CatalogRabbitMQRequestConsumer` | `prefetchCount: 1` | `CatalogRabbitMQRequestConsumer.cs:29-33` |
| `InventoryCheckoutRequestConsumer` | `prefetchCount: 1` | `InventoryCheckoutRequestConsumer.cs:36-37` |
| `OrderCheckoutReplyConsumer` | **ingen** (ubegrænset prefetch) | grep i `src/OrderService.api`: **Ikke fundet i koden** |

`prefetchCount: 1` betyder, at brokeren højst har én unacket besked ude pr. consumer. Med flere
instanser (**Competing Consumers**) giver det **fair dispatch**: den ledige instans får næste besked.
Uden prefetch (Order) skubber RabbitMQ alle ventende beskeder til consumeren med det samme
(round robin ved flere instanser, uanset hvor travl den enkelte er). Inden for én Order-instans
behandles replies alligevel én ad gangen, fordi `AsyncEventingBasicConsumer` som standard kører med
`ConsumerDispatchConcurrency = 1` (**Usikker**: klientbibliotekets standard, ikke sat i koden).

I praksis kører hver service med **én instans** (Azure App Service Free F1, `docs/status.md`; ingen
skaleringskonfiguration i `infra/` eller workflows), så Competing Consumers bruges ikke – men
opsætningen i Basket, Catalog og Inventory er forberedt til det.

En sideeffekt af prefetch 1 + retry i Inventory: mens én besked venter i `Task.Delay` (op til
2+5+15 = 22 s, `InventoryCheckoutRequestConsumer.cs:15-16`), behandles ingen andre beskeder i
`inventory.requests` (head-of-line blocking).

---

## 4.7 Dead letter-opsætning

| Kø | DLX | Hvad fanges | Kode |
|---|---|---|---|
| `order.checkout.replies` | `eshop.checkout.dead` → `order.checkout.replies.dead` | Alle replies, der kaster en exception i Order: ugyldig JSON, forkert payload-form, DB-fejl, concurrency-konflikt, fejl ved publish af næste request | Kø-argumenter `OrderCheckoutReplyConsumer.cs:56-68`; nack `:92-99` |
| `inventory.requests` | Kun hvis en **broker-policy** er sat manuelt (`^inventory\.requests$` → DLX `eshop.checkout.dead`, rk `inventory.requests`) | Ugyldige requests (`JsonException`/`ArgumentException`) og tekniske fejl efter 3 retries | `src/InventoryService.api/README.md:126`, `:129`; `InventoryCheckoutRequestConsumer.cs:79-92` |
| `basket.requests`, `basket.messages`, `catalog.requests` | **Ingen** | – nackede beskeder **forsvinder** | Deklarationer med `arguments: null` |

Policy'en er **ikke** i koden eller i `docker-compose.rabbitmq.yml` (grep efter `policy`/`policies`:
kun README'en). Om den er sat på CloudAMQP, kan ikke ses i repoet (**Usikker**).

Ingen consumer læser dead letter-køerne. De er beregnet til manuel inspektion i RabbitMQ Management
UI (en "parkeringsplads"). Der er ingen redrive/replay-mekanisme (**Ikke fundet i koden**).

Den centrale kodestump:

```csharp
// src/OrderService.api/Consumers/OrderCheckoutReplyConsumer.cs:55-68
// 3. Reply-køen (durable) peger på dead-letter exchangen, så nackede beskeder flyttes til den døde kø
var queueArguments = new Dictionary<string, object?>
{
    ["x-dead-letter-exchange"] = CheckoutQueues.DeadLetterExchange,
    ["x-dead-letter-routing-key"] = QueueName
};

await channel.QueueDeclareAsync(
    queue: QueueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: queueArguments,
    cancellationToken: stoppingToken);
```

---

## 4.8 Er Invalid Message og Dead Letter adskilt?

**Nej.** EIP skelner mellem:

- **Invalid Message Channel**: beskeden kan ikke forstås (forkert format/indhold) – en *afsenderfejl*.
- **Dead Letter Channel**: beskeden kunne ikke leveres/behandles (fx modtageren fejlede) – en
  *systemfejl*.

I koden havner begge typer i samme kø:

- Order: `catch (Exception ex)` fanger både `JsonException` (invalid) og fx `DbUpdateException`
  (systemfejl) og nacker dem ens (`OrderCheckoutReplyConsumer.cs:92-99`) → `order.checkout.replies.dead`.
- Inventory: skelner i **logningen og retry-beslutningen** – ugyldige beskeder logges som
  `"Malformed inventory request"` og retries ikke (`InventoryCheckoutRequestConsumer.cs:79-84`), mens
  tekniske fejl retries og logges som `"exhausted retries"` (`:87-92`) – men begge nackes til samme
  `inventory.requests.dead`.

Inventory er altså tættest på idéen (forskellig behandling), men kanalerne er ikke adskilt. En
forbedring ville være en separat `*.invalid`-kø (se afsnit 11).

---

## 4.9 TTL og expiration

| Mekanisme | Findes? | Hvor/hvordan |
|---|---|---|
| `x-message-ttl` på kø | **Nej** | grep: **Ikke fundet i koden** |
| `Expiration` på besked (`BasicProperties.Expiration`) | **Nej** | grep: **Ikke fundet i koden**; properties sat i `CheckoutRequestProducer.cs:59-67` uden `Expiration` |
| `x-expires` på kø | **Nej** | – |
| Applikations-deadline | **Ja** | `CheckoutProcess.DefaultTimeout = 2 min` (`src/OrderService.api/Entities/OrderAggregate/CheckoutProcess.cs:23`), `DeadlineAt` (`:29`, `:42`), håndhævet af `CheckoutDeadlineWorker` (`src/OrderService.api/Workers/CheckoutDeadlineWorker.cs:70-97`) |
| Forældede replies | **Ja (logisk)** | `ExpectedCorrelationId`-tjek (`CheckoutProcessManager.cs:201-204`) |
| Publish-timeout | **Ja (Inventory)** | `timeout.CancelAfter(TimeSpan.FromSeconds(10))` (`InventoryCheckoutReplyProducer.cs:11-12`) |

**Konsekvens:** Et request, der ligger i køen længere end 2 min (fx fordi Basket er nede), bliver
stadig behandlet, når modtageren kommer tilbage. Det er ufarligt for Basket/Catalog (læsning) og
håndteres for Inventory af kompensationen (3.3.6). Message Expiration på brokerniveau kunne have
fjernet forældede requests, men så skulle kompensationen stadig håndtere det tilfælde, hvor
beskeden *nåede* at blive behandlet.

---

## 4.10 Er consumerne idempotente? Hvordan håndteres dubletter?

Der er **ingen generel Idempotent Receiver** (ingen tabel med behandlede `MessageId`'er, ingen inbox –
grep efter `ProcessedMessages`/`Inbox`: **Ikke fundet i koden**). Idempotens er i stedet bygget ind i
forretningslogikken pr. besked:

| Modtager | Besked | Idempotent? | Hvordan (fil:linje) |
|---|---|---|---|
| Order | Alle replies | **Ja** | `ExpectedCorrelationId` (`CheckoutProcessManager.cs:201-204`): når første reply behandles, sendes næste request med et nyt id, så en dublet stoppes her. Ved slut-overgangene (intet nyt id) stopper `case … when State == …` dubletten (fx `:328`, `:351`, `:363`) |
| Order | `POST api/orders/checkouts` | **Ja** | `Idempotency-Key` = `CheckoutId`, `IsSameRequest` (`StartCheckoutEndpoint.cs:34-42`); unikt indeks (`CheckoutProcessConfiguration.cs:21`) |
| Order | `StockReservationConfirmed` | **Ja** | Ordren skal være `PendingInventory` (`CheckoutProcessManager.cs:277-280`) |
| Inventory | `ReserveStock` | **Ja** | Eksisterende reservation for `OrderId` returneres, hvis linjerne matcher (`StockService.cs:74-85`); ellers `ReservationItemsMismatch` |
| Inventory | `ConfirmStockReservation` | **Ja** | `Confirm()` accepterer både `Reserved` og `Confirmed` (`Entities/StockReservation.cs:50-53`) |
| Inventory | `ReleaseStockReservation` | **Ja** | Allerede frigivet → returneres uændret (`StockService.cs:161-162`); ingen reservation → tombstone (`:152-159`) |
| Inventory | Retry af samme besked | **Ja** | `if (reply is null) { … }` – handleren køres kun én gang pr. levering; kun afsendelsen gentages (`InventoryCheckoutRequestConsumer.cs:69-74`) |
| Basket | `CompleteBasketCheckout` | **Ja** | Findes kurven ikke, svares der ok (`BasketService.cs:135-139`) |
| Basket | `PrepareBasketForCheckout` | **Ja** (kun læsning) | `BasketService.cs:101-128` ændrer intet |
| Basket | `ReleaseBasketCheckout` | **Ja** (gør intet) | `ReleaseBasketCheckoutHandler.cs:10-15` |
| Catalog | `GetCatalogItemsByIds` | **Ja** (kun læsning) | `GetCatalogItemsByIdsHandler.cs:16-23` |

Konklusion til eksamen: "Vi har ikke en generisk Idempotent Receiver med en message-id-tabel, men
alle vores handlers er idempotente af natur: læsninger ændrer intet, og skrivninger er nøglet på
`OrderId`/`CheckoutId` med tilstandstjek. Order beskytter sig desuden med Correlation Identifier."

---

## 4.11 Forbindelser og kanaler

| Service | Forbindelse | Fallback | Kode |
|---|---|---|---|
| Order | Singleton `IConnection`, `ClientProvidedName = "OrderService"` | `amqp://guest:guest@localhost:5672/` | `src/OrderService.api/Program.cs:27-39` |
| Basket | Singleton, `"BasketService"` | `amqp://guest:guest@localhost:5672/` | `src/BasketService.api/Program.cs:39-48` |
| Catalog | Singleton, `"CatalogService"` | `amqp://guest:guest@localhost:5672/` | `src/CatalogService.api/Program.cs:44-53` |
| Inventory | Singleton, `"InventoryService"` | **Ingen** – `RabbitMQ:Uri!`; uden URI starter consumeren slet ikke (`InventoryCheckoutRequestConsumer.cs:20-21`) | `src/InventoryService.api/Program.cs:17-21` |

Konfigurationsnøglen er `RabbitMQ:Uri` (i Azure som App Setting `RabbitMQ__Uri`, `amqps://…` mod
CloudAMQP ifølge `docs/status.md`). Catalog staver den `RabbitMq:Uri` (`src/CatalogService.api/Program.cs:47`),
men .NET-konfiguration er case-insensitiv, så det er samme nøgle. Nøglen står ikke i nogen
`appsettings*.json` i repoet – lokalt bruges fallback-URI'en, i Azure en App Setting. Lokalt startes brokeren med `docker-compose.rabbitmq.yml` (se afsnit 7).

Hver consumer har én langlivet kanal (`CreateChannelAsync` i `ExecuteAsync`) og bruger
`AsyncEventingBasicConsumer`. Basket og Catalog gemmer kanalen i et felt og lukker den eksplicit i
`StopAsync` (`BasketRabbitMqRequestConsumer.cs:97-108`, `CatalogRabbitMQRequestConsumer.cs:95-106`);
Order og Inventory bruger `await using` i `ExecuteAsync` (`OrderCheckoutReplyConsumer.cs:28`,
`InventoryCheckoutRequestConsumer.cs:25`).

---

## 4.12 Beskedformater på tværs af services

Der findes **fire** separate kuvert-definitioner (ingen delt kontrakt):

| Service | Klasse | Payload-type | Kode |
|---|---|---|---|
| Order | `CheckoutMessageEnvelope` (record, `set`) | `JsonElement` | `src/OrderService.api/Messages/CheckoutMessageEnvelope.cs:5-16` |
| Inventory | `CheckoutMessageEnvelope` (record, `init`) | `JsonElement` | `src/InventoryService.api/Messages/CheckoutMessageEnvelope.cs:5-18` |
| Basket | `BasketMessageEnvelope` (positional record) | `string` via `PayloadAsStringConverter` | `src/BasketService.api/Messaging/Envelopes/BasketMessageEnvelope.cs:10-19` |
| Catalog | `CatalogMessageEnvelope` | `string` via `PayloadAsStringConverter` | `src/CatalogService.api/Messaging/Envelopes/CatalogMessageEnvelope.cs` |

Alle bruger `JsonSerializerDefaults.Web` (camelCase, case-insensitive ved læsning), fx
`CheckoutRequestProducer.cs:10` og `BasketRabbitMqRequestConsumer.cs:52`. Det er det, der får
`MessageId` i C# til at blive `messageId` på "tråden" – og det er den **fælles kontrakt**
(Canonical Data Model), selv om hver service har sin egen klasse.

Basket og Catalog havde oprindeligt `Payload` som en JSON-*streng*; Order sender et JSON-*objekt*.
`PayloadAsStringConverter` accepterer begge og gemmer det som tekst (kommentar
`BasketMessageEnvelope.cs:6-9`). Det er en lille **Message Translator** på modtagersiden, der gør
den gamle og den nye afsender kompatible.

Reply-typen i Basket er klassens navn: `var replyType = reply.GetType().Name;`
(`src/BasketService.api/Messaging/Processors/BasketMessageProcessor.cs:49`). Det betyder, at
C#-klassenavnet `BasketPrepared` *er* kontrakten – omdøbes klassen, brydes Order stille (svaret
ender i `default:` og ignoreres).
