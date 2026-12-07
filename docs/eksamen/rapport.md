# Eksamensrapport – eShopOnWeb som microservices med RabbitMQ

> Store Systemer (SS) og Systemintegration (SI), mundtlig eksamen 8. december 2026.
> Rapporten beskriver repoet `Semesterprojekt2PBA` som det står på `main` (commit `9762388`, 17. nov. 2026)
> plus arbejdskopien (to Order-filer med ucommittede kommentarændringer). **Alle fil:linje-henvisninger
> gælder arbejdskopien.** "Ikke fundet i koden" betyder, at der er ledt (typisk med grep) uden fund;
> "Usikker" betyder, at noget ikke kan afgøres fra repoet alene.

## Indholdsfortegnelse

| Fil | Afsnit | Indhold |
|---|---|---|
| [00_indhold.md](00_indhold.md) | 0 · Indhold af repoet | Alle projekter, mapper og vigtige filer + dækningstjek |
| [01_overblik.md](01_overblik.md) | 1 · Overblik | Hvad systemet gør, services, **arkitekturdiagram**, teknologier og versioner, repo-struktur, monolit vs. udtrukket |
| [02_services.md](02_services.md) | 2 · Hver service for sig | 2.1 OrderService · 2.2 BasketService · 2.3 CatalogService · 2.4 InventoryService · 2.5 ApiGateway · 2.6 Monolitten |
| [03_flows.md](03_flows.md) | 3 · Flows trin for trin | Tilstandsmaskine, **sekvensdiagram for checkout** (33 trin med fil:linje), **fejlscenarier** (Basket/Catalog/Inventory nede, svarer forkert/for sent, crash, RabbitMQ nede), andre flows |
| [04_rabbitmq.md](04_rabbitmq.md) | 4 · RabbitMQ-opsætningen | Topologi, exchanges, køer, bindings, durable/persistent/confirms, ack/nack, prefetch, DLX, invalid vs. dead letter, TTL, idempotens, forbindelser, beskedformater |
| [05_patterns.md](05_patterns.md) | 5 · Pattern-kort | EIP (kanaler, beskeder, routing, transformation, endpoints, øvrigt) og microservice-patterns; kodeuddrag; "ikke brugt, men relevant"; "brugt under et andet navn" |
| [06_eksamensspoergsmaal.md](06_eksamensspoergsmaal.md) | 6 · Pr. eksamensspørgsmål | De 6 spørgsmål: del A/B, 2–3 slide-uddrag og 10 sandsynlige spørgsmål med svar hver |
| [07_build_deploy.md](07_build_deploy.md) | 7 · Build og deployment | Workflows, build once, Azure-deploy, Docker, SDK, branch-strategi |
| [08_test.md](08_test.md) | 8 · Test | Alle testprojekter, testpyramiden, hvad der mangler |
| [09_sikkerhed.md](09_sikkerhed.md) | 9 · Sikkerhed | RabbitMQ-brugere/TLS, secrets, auth, følsomme data i logs, validering af beskeder |
| [10_observability.md](10_observability.md) | 10 · Observability | Logging, correlation, health checks, metrics/tracing (ELK findes ikke) |
| [11_fejl_og_forbedringer.md](11_fejl_og_forbedringer.md) | 11 · Fejl, mangler og forbedringer | Prioriteret liste med pensumbegreber og "hvad svarer jeg" |
| [12_hvem.md](12_hvem.md) | 12 · Hvem har lavet hvad | git shortlog/blame pr. mappe, største commits, tidslinje, arbejdsgang |
| [13_opsummering.md](13_opsummering.md) | 13 · Opsummering til eksamen | Top 10 i koden, tjekliste over filer, rettelser til dine antagelser |
| [14_andet_vigtigt.md](14_andet_vigtigt.md) | 14 · Andet vigtigt, du ikke spurgte om | Async Request-Reply over HTTP, Idempotency-Key, tombstone, RowVersion, Azure F1 og sovende consumers, orkestrering vs. koreografi, ADR, ER-diagram m.m. |
| [_arbejdsnoter/](_arbejdsnoter/) | Bilag | Subagenternes detaljerede faktanoter pr. område (basket, catalog, inventory, gateway, monolith, tests, cicd, git) |

## Sådan bruger du rapporten

1. **Dagen før:** læs 13 (opsummering) og 06 (dit trukne spørgsmål), og åbn filerne i tjeklisten 13.2.
2. **Til forståelse:** 03 (flows og fejlscenarier) er det afsnit, der bedst forklarer *hvorfor* koden
   ser ud, som den gør. Diagrammerne i 01 og 03 kan bruges direkte på slides (Mermaid).
3. **Til "hvor er X implementeret?":** 05 (pattern-kortet) har fil:linje for hvert pattern.
4. **Til ærlighed:** 11 lister kendte svagheder med et kort svar til hver – det er bedre selv at nævne
   dem end at blive overrasket.

## De fem vigtigste pointer i én sætning hver

1. **Checkout er en orkestreret saga**: OrderService' `CheckoutProcessManager` gemmer tilstand og
   `ExpectedCorrelationId` i databasen og flytter sig ved replies fra Basket, Catalog og Inventory over RabbitMQ.
2. **Robustheden kommer fra fire ting**: Guaranteed Delivery (Order/Inventory), ack-efter-succes,
   correlation-tjek mod dubletter og forsinkede replies, og en deadline-worker, der kompenserer.
3. **Strangler Fig** er implementeret to steder: gatewayens catch-all + feature-flags og Webs
   `CheckoutService:UseOrderService`.
4. **Database-per-service** er gennemført for de nye services, men data findes stadig i to kopier
   (katalog, kurv, ordrer) – migreringen af data er ikke færdig.
5. **De største huller** er checkouts, der kan hænge for evigt i oprydningstilstandene (og så blokere
   køberen), manglende outbox, manglende DLX på Basket/Catalog, ingen contract tests, ingen auth mellem
   services og ingen central logging (ELK findes ikke).

---

## Rettelser efter uafhængig gennemgang

En subagent, der ikke skrev rapporten, gennemgik den mod koden (fuld liste: `_arbejdsnoter/review.md`).
Konklusion: næsten alle fil:linje-henvisninger var korrekte; fejlene lå i for generelle forklaringer og
selvmodsigelser. Desuden er alle 287 fulde filhenvisninger tjekket mekanisk (filen findes, linjenummeret
ligger inden for filen). Rettet:

**Påstande, der ikke passede med koden**
1. *(Høj)* "Deadline-workeren redder et tabt reply" var for generelt. Rettet i 03 (3.3.8, 3.3.9), 04 (4.4)
   og 11 (svar i §1, §2, §10): deadlinen dækker kun de fire ventetilstande; tabes
   `CompleteBasketCheckout`/`ReleaseBasketCheckout` eller deres replies, hænger checkouten.
2. Forklaringen af, hvorfor dubletter ignoreres (02 §2.1.6, 03 §3.3.4, 04 §4.10): normalt fanges de af
   CorrelationId-tjekket, fordi næste request allerede har fået et nyt id; tilstandsvagten er afgørende
   ved slut-overgangene og efter crash.
3. Service Activator-begrundelsen (02 §2.2.5, 05 §5.5): checkout-metoderne kaldes kun fra handlers; kun
   de ubrugte `basket.messages`-handlers deler metode med HTTP.
4. Inventory "låser" ikke varer (03 trin 24): læsningen er uden lås; beskyttelsen er optimistisk (RowVersion + 5 forsøg).
5. Selvmodsigelse om Messaging Bridge (03 trin 4 vs. 05): Web→Basket er en HTTP-bro/ACL, ikke en Messaging Bridge.
6. Manglende `Idempotency-Key` giver 400 ved parameter-binding, ikke `Guid.Empty` (02 §2.1.3).
7. "Præcis én request pr. kald" → "højst én" (02 §2.1.6).
8. Inventory-retry er 4 forsøg (1 + 3 retries), og koden bruger `if (reply is null)`, ikke `reply ??=` (03, 04).
9. Fejlteksten "We could not start your checkout" kommer fra `Checkout.cshtml.cs:150` (03 §3.3.9).
10. Testtal: 13 reply-typer (i 12 case-grene); UnitTests ≈ 59–60 metoder (08).
11. "RabbitMQ smider beskeden væk" gælder kun uden `mandatory` (04 §4.3).
12. Ensrettet, om Web kalder Order direkte i Azure (09 §9.3 = "Usikker", som 02).
13. Forkortede kodeuddrag i 05 er markeret "(forkortet)"; overflødige forbehold ("ifølge …-noterne") fjernet; 01 §1.4 rettet om endpoint-biblioteker.

**Vigtige ting, der manglede**
14. En hængende checkout blokerer køberen permanent (409 på samme `basketId`) – tilføjet i 03 §3.3.1 og 11 §3.
15. Kontraktbrud Catalog→Order (varenavn > 50 tegn / tom `PictureUri`) – tilføjet i 03 §3.3.5 og 11 §16.
16. Timeout i `AwaitingStockConfirmation`, og at Inventory også frigiver en bekræftet reservation – 02 §2.4.4, 03 §3.3.6.
17. Circuit breakeren dækker kun service-routes, ikke monolitten – 02 §2.5.5, 05 §5.7.
18. `CatalogReplyEnvelope`, opstart trods fejlet migration, lokale port-mismatch, AllowedHosts/forwarded
    headers, routen `public-api-swagger`, `ConsumerDispatchConcurrency`, blandet `Now`/`UtcNow` – tilføjet
    i 02, 04 §4.6 og 11 §16.

**For overfladiske afsnit**
19. 02: felter på Basket-beskeder og HTTP-bodies; tabeller med "vigtigste klasser" for Catalog, Inventory
    og Gateway; Inventorys reply-felter; Catalogs database; "beskeder: ingen / database: ingen" for gatewayen.
20. 03: nye fejlscenarier (Inventory nede under Confirm, Basket nede ved Complete/Release, Order nede i
    længere tid, Catalog-data der bryder Orders regler) og fil:linje i tabelrækkerne; to manglende
    overgange i tilstandsdiagrammet.
21. 05: kodeuddrag tilføjet for Channel Adapter, Message Bus, Message Broker, Messaging Mapper,
    Transactional Client, Canonical Data Model, Message History, Information hiding, Bounded contexts,
    API Gateway og Correlation id i logging; "hvor der er ledt" for Aggregator, Composed Message
    Processor, Routing Slip, Selective Consumer og Durable Subscriber; nye rækker for Rate Limiting,
    Anti-Corruption Layer, Asynchronous Request-Reply, Service Discovery, Outbox/Inbox, Semantic Lock og
    Log aggregation/tracing.
22. rapport.md "De største huller" nævner nu hængende checkouts; 13.2 har en note om de ucommittede
    ændringer, som linjenumrene afhænger af.
