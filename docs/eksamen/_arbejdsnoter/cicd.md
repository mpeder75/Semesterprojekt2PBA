# Arbejdsnoter: CI/CD, branch-strategi, Docker, infrastruktur, konfiguration, observability

Genereret 2026-12-01 ved læsning af repoet (working tree på `main`, HEAD `9762388`).
Alle stier er relative til repo-roden. Linjenumre er fra `cat -n`/Read.
Hemmelige værdier er ALDRIG kopieret ind – kun placering og type, maskeret som `****`.

Status: færdig (afsnit A–J). Rækkefølge i filen: A, B, F, C, D, E, G, H, I, J.

---

## A. CI/CD – GitHub Actions-workflows

Mappen `.github/` indeholder kun `workflows/` med 6 filer: `basket.yml`, `catalog.yml`,
`dotnet.yml`, `gateway.yml`, `inventory.yml`, `order.yml`. Der er ingen `dependabot.yml`
(slettet i commit `c1595c5` "Remove dependabot config from eShopOnWeb", 2026-09-02) og
eShopOnWeb-originalens `dotnetcore.yml` og `richnav.yml` er slettet (commits `1c3b849` og
`5cba2b7`, 2026-09-23).

Grep efter `environment|concurrency|slot|docker|container|cache|matrix|timeout|azure/login|id-token`
i alle 6 workflows giver kun træf på `permissions:` (dotnet.yml:9, gateway.yml:24,
inventory.yml:24). Dvs.:
- **Ingen** workflow bruger `environment:` (GitHub Environments / approval gates).
- **Ingen** workflow har `concurrency:`.
- **Ingen** workflow deployer til et deployment-slot (`slot-name` findes ikke) – der deployes
  direkte til produktions-slottet.
- **Ingen** workflow bygger eller pusher Docker-images.
- **Ingen** bruger `azure/login`/OIDC – al deploy sker med *publish profiles* gemt som
  GitHub secrets.
- Ingen NuGet-cache, ingen matrix, ingen timeouts.

Fælles mønster i alle 6: et `build`-job der laver `dotnet publish` → `actions/upload-artifact@v4`,
og et `deploy`-job (`needs: build`) der laver `actions/download-artifact@v4` →
`azure/webapps-deploy@v3`. **Der bygges altså én gang, og det samme artefakt deployes**
(build-once-deploy-once; der er kun ét miljø, så "pr. miljø" er ikke relevant).

### A.1 `basket.yml` (BasketService)

- Navn: `name: BasketService` (basket.yml:1)
- Triggers (basket.yml:3-9):
  ```yaml
  on:
    push:
      branches: [ "main" ]
      paths:
      - 'src/BasketService.api/**'
      - '.github/workflows/basket.yml'
    workflow_dispatch:
  ```
  Ingen `pull_request`-trigger → BasketService-workflowet kører aldrig på PR'er.
- env: `PROJECT: src/BasketService.api/BasketService.api.csproj`, `AZURE_WEBAPP_NAME: app-eshop-basket` (basket.yml:12-13)
- Job `build` (basket.yml:16-28): `ubuntu-latest`; `actions/checkout@v4`; `actions/setup-dotnet@v4` med
  `dotnet-version: 10.0.x` (basket.yml:22); `dotnet publish ... --configuration Release --output ./publish`
  (basket.yml:24); `upload-artifact@v4` navn `basket` (basket.yml:25-28).
- **Ingen `dotnet test`**. (Der findes heller ikke noget testprojekt for BasketService – se F.)
- Job `deploy` (basket.yml:30-43): `needs: build`; `download-artifact@v4` navn `basket`;
  `azure/webapps-deploy@v3` med `app-name: ${{ env.AZURE_WEBAPP_NAME }}` og
  `publish-profile: ${{ secrets.AZURE_BASKET_PUBLISH_PROFILE }}` (basket.yml:39-43).
- Intet `if:` på deploy-jobbet. Da triggers er `push` på main + `workflow_dispatch`, deployes der
  ved hver push til main med ændringer i stien. **Risiko:** `workflow_dispatch` kan køres fra en
  vilkårlig branch i GitHub-UI'et, og deploy-jobbet har ingen branch-guard → en manuel kørsel på en
  feature-branch ville deploye den til produktion.
- Ingen `permissions:`-blok (GITHUB_TOKEN får repoets default-rettigheder).

### A.2 `catalog.yml` (CatalogService)

Strukturelt identisk med basket.yml.
- Navn: `CatalogService` (catalog.yml:1)
- Triggers: `push` på `main` med paths `src/CatalogService.api/**`, `.github/workflows/catalog.yml`; `workflow_dispatch` (catalog.yml:3-9). Ingen PR-trigger.
- env: `PROJECT: src/CatalogService.api/CatalogService.api.csproj`, `AZURE_WEBAPP_NAME: app-eshop-catalog` (catalog.yml:12-13)
- build: `ubuntu-latest`, `dotnet-version: 10.0.x` (catalog.yml:22), `dotnet publish` (catalog.yml:24), artefakt `catalog` (catalog.yml:25-28).
- **Ingen `dotnet test`** (intet CatalogService-testprojekt findes).
- deploy: `needs: build` (catalog.yml:31), `azure/webapps-deploy@v3`, secret `AZURE_CATALOG_PUBLISH_PROFILE` (catalog.yml:42).
- Samme `workflow_dispatch`-uden-branch-guard-risiko som basket. Ingen `permissions:`.

### A.3 `dotnet.yml` (.NET – monolitten/Web + hele solution som CI-gate)

- Navn: `.NET` (dotnet.yml:1)
- Triggers (dotnet.yml:3-7): `push` og `pull_request` på `main`, **ingen path filters** → kører på
  alle pushes til main og alle PR'er mod main.
- `permissions: contents: read` (dotnet.yml:9-10) – indført af commit `a3a3de4` "Harden .NET workflow token permissions" (copilot-swe-agent, 2026-11-12).
- env (dotnet.yml:12-15): `SOLUTION: eShopOnWeb.sln`, `WEB_PROJECT: src/Web/Web.csproj`, `AZURE_WEBAPP_NAME: app-eshop-web`.
- Job `build` (dotnet.yml:19-45), `runs-on: windows-latest` (dotnet.yml:20; skiftet til Windows i commit `0f2fe8f` "Run .NET build job on Windows runner"):
  ```yaml
      with:
        dotnet-version: |
          8.0.x
          10.0.x
    - name: Restore dependencies
      run: dotnet restore ${{ env.SOLUTION }}
    - name: Build
      run: dotnet build ${{ env.SOLUTION }} --no-restore --configuration Release
    - name: Test
      run: dotnet test ${{ env.SOLUTION }} --no-build --configuration Release --verbosity normal
  ```
  (dotnet.yml:25-34)
- **`dotnet test` køres på hele `eShopOnWeb.sln`**. Solution'en indeholder (eShopOnWeb.sln:19-61) disse
  testprojekter: `UnitTests`, `IntegrationTests`, `FunctionalTests`, `PublicApiIntegrationTests`,
  `OrderService.Tests`, `ApiGateway.Tests`, `InventoryService.Tests`,
  `InventoryService.IntegrationTests`. Windows-runneren har SQL Server LocalDB, hvilket
  Inventory-integrationstestene kræver (jf. inventory.yml:61 "Test with SQL Server LocalDB").
- Publish + upload kun ved push (dotnet.yml:36-45):
  ```yaml
    - name: Publish
      if: github.event_name == 'push'
      run: dotnet publish ${{ env.WEB_PROJECT }} --no-restore --configuration Release --output ./publish
  ```
- Job `deploy` (dotnet.yml:47-62):
  ```yaml
  # CD: kører kun hvis build + tests lykkedes, og kun ved push til main
  deploy:
    needs: build
    if: github.event_name == 'push' && github.ref == 'refs/heads/main'
    runs-on: ubuntu-latest
  ```
  Deploy med `azure/webapps-deploy@v3`, `app-name: app-eshop-web`, secret `AZURE_WEBAPP_PUBLISH_PROFILE` (dotnet.yml:57-62).
- Bemærk: build sker på Windows, deploy-jobbet kører på `ubuntu-latest` (dotnet.yml:51); artefaktet
  er en framework-dependent publish-mappe (intet `--runtime`), så det er platformsneutralt.
- Bemærk: `dotnet.yml` er det eneste workflow der tester **alle** testprojekter, men det deployer
  kun Web. Service-workflows (basket/catalog/order/gateway/inventory) venter **ikke** på
  `dotnet.yml` – de er selvstændige workflows der starter parallelt på samme push (bekræftet af
  `gh run list`: alle 6 workflows startede 2026-11-17T09:29:14Z på merge af PR #106).
- Solution'en indeholder også `docker-compose.dcproj` (eShopOnWeb.sln:35) med `Release|Any CPU.Build.0`
  (eShopOnWeb.sln:150). **Usikker** på om `dotnet build` på Linux/Windows-runner reelt bygger
  dcproj'en; seneste kørsler af `.NET` er grønne (gh run list), så det fejler i hvert fald ikke.
- Solution-items peger på `.github\workflows\dotnetcore.yml` (eShopOnWeb.sln:31), som er slettet
  – en død reference fra originalen.

### A.4 `gateway.yml` (ApiGateway / YARP)

- Navn: `ApiGateway` (gateway.yml:1)
- Triggers (gateway.yml:3-22): `push` og `pull_request` på `main`, begge med paths:
  ```yaml
      paths:
        - 'src/ApiGateway/**'
        - 'tests/ApiGateway.Tests/**'
        - '.github/workflows/gateway.yml'
        - 'global.json'
        - 'Directory.Packages.props'
  ```
  + `workflow_dispatch` (gateway.yml:22).
- `permissions: contents: read` (gateway.yml:24-25)
- env (gateway.yml:28-30): `PROJECT: src/ApiGateway/ApiGateway.csproj`, `TEST_PROJECT: tests/ApiGateway.Tests/ApiGateway.Tests.csproj`, `AZURE_WEBAPP_NAME: eshop-yarp-gateway`.
- Job `build` (gateway.yml:33-65), `windows-latest` (gateway.yml:34); `.NET 8.0.x + 10.0.x`, `dotnet-quality: 'ga'` (gateway.yml:43-46).
  Trin: restore af testprojektet (gateway.yml:49) → build gateway (gateway.yml:52) →
  **`dotnet test ${{ env.TEST_PROJECT }}`** (gateway.yml:54-55) → `dotnet publish ... --no-build` (gateway.yml:57-58)
  → upload artefakt `gateway` med `if-no-files-found: error` (gateway.yml:60-65).
  Artefaktet uploades også ved PR-kørsler (ingen `if:` på upload-trinnet).
- Job `deploy` (gateway.yml:67-84):
  ```yaml
    deploy:
      needs: build
      if: github.ref == 'refs/heads/main' && (github.event_name == 'push' || github.event_name == 'workflow_dispatch')
      runs-on: windows-latest
  ```
  Deploy med `azure/webapps-deploy@v3`, `app-name: eshop-yarp-gateway`, secret `YARP_PUBLISH_PROFILE` (gateway.yml:79-84).
  Dette er det mest gennemarbejdede guard: deploy kun fra main, også ved manuel kørsel.

### A.5 `inventory.yml` (InventoryService)

- Navn: `InventoryService` (inventory.yml:1)
- Triggers (inventory.yml:3-22): `push` og `pull_request` på `main` med paths
  `src/InventoryService.api/**`, `tests/InventoryService.Tests/**`,
  `tests/IntegrationTests/InventoryService/**`, `.github/workflows/inventory.yml`,
  `Directory.Packages.props`, `global.json`; + `workflow_dispatch`.
- `permissions: contents: read` (inventory.yml:24-25)
- env: `AZURE_WEBAPP_NAME: app-eshop-inventory` (inventory.yml:28)
- `defaults.run.working-directory: src/InventoryService.api` (inventory.yml:30-32)
- Job `build` (inventory.yml:35-52): `ubuntu-latest`, `dotnet-version: 10.0.x` (inventory.yml:41);
  **`dotnet test ../../tests/InventoryService.Tests/InventoryService.Tests.csproj`** (inventory.yml:42-43);
  publish kun når `github.event_name != 'pull_request'` (inventory.yml:44-46) til `../../publish`
  (= repo-roden/publish); upload artefakt `inventory` (inventory.yml:47-52), også betinget.
- Job `integration-tests` (inventory.yml:54-62): **`windows-latest`** (pga. LocalDB):
  ```yaml
      - name: Test with SQL Server LocalDB
        run: dotnet test ../../tests/IntegrationTests/InventoryService/InventoryService.IntegrationTests.csproj --configuration Release
  ```
- Job `deploy` (inventory.yml:64-78):
  ```yaml
    deploy:
      needs: [build, integration-tests]
      if: github.ref == 'refs/heads/main'
  ```
  → deploy kræver at BÅDE unit- og integrationstests er grønne. `github.ref` er
  `refs/pull/N/merge` ved PR-events, så PR'er deployer ikke. Deploy med secret
  `AZURE_INVENTORY_PUBLISH_PROFILE` (inventory.yml:77).
- Det eneste workflow med to parallelle testjobs og fan-in (`needs: [build, integration-tests]`).

### A.6 `order.yml` (OrderService)

- Navn: `OrderService` (order.yml:1)
- Triggers (order.yml:3-10): kun `push` på `main` med paths `src/OrderService.api/**`,
  `tests/OrderService.Tests/**`, `.github/workflows/order.yml`; + `workflow_dispatch`. **Ingen PR-trigger**.
- env (order.yml:13-15): `PROJECT`, `TEST_PROJECT: tests/OrderService.Tests/OrderService.Tests.csproj`, `AZURE_WEBAPP_NAME: app-eshop-order`.
- build (order.yml:18-34): `ubuntu-latest`; `.NET 8.0.x + 10.0.x` (order.yml:24-26);
  **`dotnet test ${{ env.TEST_PROJECT }} --configuration Release`** (order.yml:27-28); publish (order.yml:29-30); artefakt `order`.
- deploy (order.yml:36-49): `needs: build`, **intet `if:`**; secret `AZURE_ORDER_PUBLISH_PROFILE` (order.yml:48).
  Samme `workflow_dispatch`-risiko som basket/catalog. Ingen `permissions:`.

### A.7 Sammenligningstabel

| Workflow | Navn | push main | PR main | dispatch | Path filter | Runner (build) | .NET i setup | dotnet test | Build-once + artefakt | Deploy-guard | App Service | Secret | permissions |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| basket.yml | BasketService | ja (:4-5) | **nej** | ja (:9) | ja (:6-8) | ubuntu | 10.0.x (:22) | **nej** | ja (:25 / :34) | ingen `if` | app-eshop-basket (:13) | AZURE_BASKET_PUBLISH_PROFILE (:42) | ingen |
| catalog.yml | CatalogService | ja (:4-5) | **nej** | ja (:9) | ja (:6-8) | ubuntu | 10.0.x (:22) | **nej** | ja (:25 / :34) | ingen `if` | app-eshop-catalog (:13) | AZURE_CATALOG_PUBLISH_PROFILE (:42) | ingen |
| dotnet.yml | .NET | ja (:4-5) | ja (:6-7) | **nej** | **nej** | windows | 8.0.x + 10.0.x (:26-28) | hele sln (:34) | ja, kun push (:40-45 / :53) | push && main (:50) | app-eshop-web (:15) | AZURE_WEBAPP_PUBLISH_PROFILE (:61) | contents: read (:9-10) |
| gateway.yml | ApiGateway | ja (:4-11) | ja (:13-20) | ja (:22) | ja | windows | 8.0.x + 10.0.x, ga (:43-46) | ApiGateway.Tests (:55) | ja (:60-65 / :73-77) | main && (push‖dispatch) (:69) | eshop-yarp-gateway (:30) | YARP_PUBLISH_PROFILE (:83) | contents: read (:24-25) |
| inventory.yml | InventoryService | ja (:4-12) | ja (:13-21) | ja (:22) | ja | ubuntu + windows (integration) | 10.0.x (:41, :60) | InventoryService.Tests (:43) + IntegrationTests (:62) | ja, ikke på PR (:47-52 / :69-72) | main (:66), needs begge testjobs (:65) | app-eshop-inventory (:28) | AZURE_INVENTORY_PUBLISH_PROFILE (:77) | contents: read (:24-25) |
| order.yml | OrderService | ja (:4-9) | **nej** | ja (:10) | ja (:6-9) | ubuntu | 8.0.x + 10.0.x (:24-26) | OrderService.Tests (:28) | ja (:31-34 / :40-43) | ingen `if` | app-eshop-order (:15) | AZURE_ORDER_PUBLISH_PROFILE (:48) | ingen |

Fælles for alle: `azure/webapps-deploy@v3`, `publish-profile`-auth, ingen slot, ingen `environment:`,
ingen `concurrency:`, ingen Docker.

Ikke dækket af noget workflow: `src/PublicApi` (admin-API) og `src/BlazorAdmin` deployes ikke
selvstændigt. PublicApi bygges/testes via `dotnet.yml` (hele sln), men publiceres ikke (og har ingen
Azure-destination, se E.7). BlazorAdmin indgår i Web-publish, fordi `src/Web/Web.csproj:44` har
`<ProjectReference Include="..\BlazorAdmin\BlazorAdmin.csproj" />` (Web hoster WASM-appen).

**Path filters vs. afhængigheder:** De fire microservices og gatewayen har **ingen**
`ProjectReference` til delte projekter (kun `PackageReference`, fx
src/BasketService.api/BasketService.api.csproj:10-19, src/OrderService.api/OrderService.api.csproj:10-20),
så `src/<Service>/**` dækker al deres kode. Men alle arver `Directory.Packages.props` og `global.json`;
kun gateway.yml (:10-11) og inventory.yml (:11-12) har dem i path-filteret – basket/catalog/order
redeployes **ikke** ved en pakke- eller SDK-opgradering. `dotnet.yml` har intet path filter og
redeployer derfor Web ved **hver** push til main, også når kun en service er ændret.

### A.8 GitHub-side (read-only via `gh`)

- `gh secret list` viser 6 repo-secrets (kun navne + oprettelsesdato):
  `AZURE_BASKET_PUBLISH_PROFILE` (2026-10-23), `AZURE_CATALOG_PUBLISH_PROFILE` (2026-09-30),
  `AZURE_INVENTORY_PUBLISH_PROFILE` (2026-11-12), `AZURE_ORDER_PUBLISH_PROFILE` (2026-10-21),
  `AZURE_WEBAPP_PUBLISH_PROFILE` (2026-09-24), `YARP_PUBLISH_PROFILE` (2026-10-26).
  Matcher præcis de 6 secrets workflows refererer.
- `gh api .../environments` viser kun et environment ved navn `copilot` (bruges af Copilot-agenten,
  ikke af vores workflows).
- `gh run list` (seneste 20): alle `success`. På PR'er kører kun `.NET`, `ApiGateway` og
  `InventoryService` (de eneste med `pull_request`-trigger); efter merge kører alle 6 workflows.
  Typiske varigheder: `.NET` ca. 4-6 min, InventoryService 2,5-4 min, ApiGateway 1,5-2 min,
  Basket/Catalog/Order under 1 min.

### A.9 Historik for workflows

`git log -- .github/workflows`:
- `888e0e7` / `0a381b9` / `e1ec8f4` (2026-09-23, Michael Pedersen): første .NET-workflow, solution-baseret, deploy af Web.
- `37bd0d3` (2026-09-24) "Update Azure Web App name".
- `2640a52` (2026-09-30) "Add CI/CD workflow for CatalogService" (merget som PR #15 `ci/catalog-deploy`).
- `9e00036` (2026-10-21) order-workflow; `b58f170` (2026-10-23, Mikkel Højer Jensen) "azure relevant yml."; `3747fc8` (2026-10-23) "Basket: migrate database on startup and fix workflow".
- `82769c6` (2026-10-26, xabur) "Add gateway deployment workflow ...".
- `fb691eb` (2026-11-09) inventory; `f2441d8` (2026-11-12) "Inventory upgraded to .net10"; `062504a` (2026-11-12) "fixed inventory" ændrede alle 6 workflows + global.json til SDK 10.
- `0f2fe8f` + `a3a3de4` (2026-11-12, copilot-swe-agent[bot]): .NET-build på Windows + `permissions: contents: read`.

---

## B. Branch-strategi

### B.1 Branches
`git branch -a` (lokalt, ikke fetchet):
```
  feature/web-basket-bridge
  feature/web-checkout-client
  fix/basket-catalog-checkout-contract
* main
  remotes/origin/HEAD -> origin/main
  remotes/origin/feature/web-basket-bridge
  remotes/origin/main
  remotes/origin/xzar/inventoryUI
```
`gh api repos/mpeder75/Semesterprojekt2PBA/branches` (remote, read-only): kun `main` (protected=true)
og `xzar/inventoryUI` (protected=false). Dvs. feature-branches slettes typisk efter merge
(manuelt – repoets `delete_branch_on_merge` er `false`).

### B.2 PR'er og merge-metode
- `gh pr list --state all`: 29 MERGED, 12 CLOSED (umerget).
- Branch-navne på mergede PR'er: `feature/...`, `fix/...`, `ci/...`, `chore/...`, personlige
  præfikser (`MHJ-...`, `xzar/...`), og GitHub-web-redigeringer (`mpeder75-patch-1/2`).
- Alle 29 mergede PR'er ligger som `Merge pull request #N from ...` merge-commits på mains
  first-parent-linje (`git log --first-parent main --merges --since=2026-09-01` → 30 merges, 29 af dem
  "Merge pull request"). **Ingen squash merges** og ingen rebase-merges i projektperioden (de
  `(#NNN)`-titler der findes er fra eShopOnWeb-originalen 2023 og ældre).
- Der er også mange "Merge branch 'main' into ..."/"Merge remote-tracking branch 'origin/main' into ..."
  (fx `a838248`, `c95cc17`, `37ec74f`, `ef7d064`, `164d2b0`) → feature-branches holdes ajour ved at
  merge main ind, ikke ved rebase.
- PR-nummereringen springer fra #15 til #80 – **Usikker** på hvorfor (issues deler nummerserie med PR'er;
  ikke undersøgt).

### B.3 Direkte commits på main
`git log --first-parent main --no-merges --since=2026-09-01` → 17 commits direkte på main, alle
fra 2026-09-02 til 2026-10-05 (fx `888e0e7` "Add GitHub Actions workflow for .NET project",
`db59b0f` "Added ASP.NET api to project CatalogService.api" 2026-09-29, sidste `19485e0`
2026-10-05 "Added docs/images/ER_diagram.png"). Efter 2026-10-05 er **alt** kommet ind via PR.

### B.4 Beskyttelse af main (read-only API)
- `gh api .../branches/main/protection` (klassisk branch protection):
  `required_pull_request_reviews.required_approving_review_count: 1`, `enforce_admins: false`,
  `allow_force_pushes: false`, `allow_deletions: false`, `required_linear_history: false`.
  **Ingen `required_status_checks`** i svaret → CI skal ikke være grøn for at merge.
- `gh api .../rulesets` → ét ruleset `PR rules` (id 24163381, `enforcement: active`, oprettet
  2026-09-29, opdateret 2026-10-06), target `refs/heads/main`, regler:
  `deletion`, `non_fast_forward`, `creation`, `pull_request` (1 approving review,
  `allowed_merge_methods: [merge, squash, rebase]`), `copilot_code_review` (`review_on_push: true`).
  `bypass_actors`: RepositoryRole id 5 (admin) med `bypass_mode: pull_request`.
  Heller ikke her er der en `required_status_checks`-regel.
- Repo-indstillinger: `allow_merge_commit/squash/rebase: true`, `delete_branch_on_merge: false`, `visibility: public`.

### B.5 Fortolkning (trunk-based?)
- Det ligner **kortlivede feature-branches + PR til én trunk (`main`)** – dvs. trunk-based-lignende
  "GitHub flow": én langlivet branch, alt deployes fra main, ingen develop/release-branches.
- Men: branches lever i dage (ikke timer), og main merges ind i feature-branches → ikke "ren"
  trunk-based development med daglig integration.
- Main er beskyttet (PR + 1 review + ingen force push/sletning), men **status checks er ikke
  påkrævet**. At `.NET`/`ApiGateway`/`InventoryService` kører på PR'er er altså information,
  ikke en blokerende gate.
- Repoet har en note om trunk-based/feature toggles: commit `9fbe49d` "CatalogueStarngler.md &
  TrinkiBasedDevelopmentAndFeatureToggleing.md". `Microsoft.FeatureManagement` 4.3.0 er i
  Directory.Packages.props:63 (brug ikke undersøgt i dette afsnit).

---

## F. global.json, Directory.Packages.props, TargetFramework

### F.1 global.json (global.json:1-7)
```json
{
  "sdk": {
    "version": "10.0.100",
    "rollForward": "latestFeature",
    "allowPrerelease": false
  }
}
```
- Ændret fra `8.0.100`/`latestMinor` til `10.0.100`/`latestFeature` i commit `062504a`
  ("fixed inventory", xabur, 2026-11-12). Samme commit slettede `src/InventoryService.api/global.json`.
- **Uoverensstemmelse:** `CLAUDE.md` siger ".NET 8 SDK ... ikke .NET 10. `global.json` låser til
  8.0-serien" – det er forældet. Repoet kræver nu .NET 10 SDK (≥ 10.0.100) for at bygge.
- Workflows matcher: alle installerer 10.0.x (basket.yml:22, catalog.yml:22, dotnet.yml:28,
  gateway.yml:45, inventory.yml:41/60, order.yml:26). 8.0.x installeres desuden i dotnet.yml,
  gateway.yml, order.yml (runtime til net8.0-tests).

### F.2 Directory.Packages.props
- `ManagePackageVersionsCentrally=true` (Directory.Packages.props:3) – central pakkestyring.
- `<TargetFramework>net8.0</TargetFramework>` (Directory.Packages.props:4) – sætter default-TFM for
  alle projekter der ikke selv angiver én (arv fra eShopOnWeb-originalen).
- Vigtige versioner:
  - ASP.NET/EF Core: `AspNetVersion 8.0.2` (:5), `EntityFramworkCoreVersion 8.0.2` (:7),
    `Microsoft.EntityFrameworkCore.SqlServer 8.0.2` (:44), `Microsoft.EntityFrameworkCore 8.0.2` (:36)
  - `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore 8.0.33` (:38)
  - `RabbitMQ.Client 7.2.2` (:53)
  - `Yarp.ReverseProxy 2.3.0` (:62)
  - `Polly.Core 8.9.0` (:64)
  - `Microsoft.FeatureManagement 4.3.0` (:63)
  - `Azure.Extensions.AspNetCore.Configuration.Secrets 1.3.1` (:18), `Azure.Identity 1.10.4` (:19) (Key Vault-integration fra originalen)
  - `Swashbuckle.AspNetCore 6.5.0` (:59), `MediatR 12.0.1` (:25), `AutoMapper 12.0.1` (:17), `Ardalis.Specification 7.0.0` (:15)
  - `Microsoft.VisualStudio.Azure.Containers.Tools.Targets 1.19.6` (:49) (VS Docker-tooling)
  - Test: `xunit 2.7.0` (:69), `xunit.runner.visualstudio 2.5.6` (:70), `Microsoft.NET.Test.Sdk 17.9.0` (:68),
    `NSubstitute 5.1.0` (:51), `Microsoft.AspNetCore.Mvc.Testing $(AspNetVersion)=8.0.2` (:67),
    `Microsoft.Extensions.TimeProvider.Testing 8.10.0` (:66), `MSTest 3.2.2` (:78-79), `coverlet.collector 6.0.2` (:80)
- **Ingen** Serilog-, OpenTelemetry-, ApplicationInsights- eller Elastic-pakker (se G).
- **Ingen** MassTransit/NServiceBus – rå `RabbitMQ.Client`.

### F.3 TargetFramework pr. csproj

| Projekt | TFM | Kilde |
|---|---|---|
| src/ApiGateway | net8.0 | src/ApiGateway/ApiGateway.csproj:4 |
| src/BasketService.api | net8.0 | src/BasketService.api/BasketService.api.csproj:4 |
| src/CatalogService.api | net8.0 | src/CatalogService.api/CatalogService.api.csproj:4 |
| src/OrderService.api | net8.0 | src/OrderService.api/OrderService.api.csproj:4 |
| src/InventoryService.api | **net10.0** | src/InventoryService.api/InventoryService.api.csproj:3 |
| src/Web, src/PublicApi, src/Infrastructure, src/ApplicationCore, src/BlazorAdmin, src/BlazorShared | net8.0 (arvet) | ingen TFM i csproj → Directory.Packages.props:4 |
| tests/ApiGateway.Tests | net8.0 | tests/ApiGateway.Tests/ApiGateway.Tests.csproj:4 |
| tests/OrderService.Tests | net8.0 | tests/OrderService.Tests/OrderService.Tests.csproj:4 |
| tests/InventoryService.Tests | **net10.0** | tests/InventoryService.Tests/InventoryService.Tests.csproj:3 |
| tests/IntegrationTests/InventoryService | **net10.0** | tests/IntegrationTests/InventoryService/InventoryService.IntegrationTests.csproj:3 |
| tests/UnitTests, IntegrationTests, FunctionalTests, PublicApiIntegrationTests | net8.0 (arvet) | Directory.Packages.props:4 |

- Der findes **ingen** testprojekter for BasketService og CatalogService (find `*.csproj` under tests/).
- InventoryService (net10.0) bruger stadig de centrale EF Core 8.0.2-pakker (InventoryService.api.csproj:8-9
  uden version → Directory.Packages.props:37,44). Integrationstestprojektet overstyrer
  `Microsoft.AspNetCore.Mvc.Testing` med `VersionOverride="10.0.12"`
  (tests/IntegrationTests/InventoryService/InventoryService.IntegrationTests.csproj:8) og refererer også
  ApiGateway med alias `GatewayApi` (:15) → net10-testprojekt refererer net8-gateway.
- `src/PublicApi/PublicApi.csproj:6-7`: `DockerDefaultTargetOS Linux`, `DockerfileContext ..\..` (VS Docker-tooling).

---

## C. Docker

### C.1 Fundne Docker-filer
`find . -iname "Dockerfile*" -o -iname "docker-compose*" -o -iname ".dockerignore" -o -iname "*.dcproj"` (uden bin/obj/.git):
```
./.dockerignore
./docker-compose.dcproj
./docker-compose.override.yml
./docker-compose.rabbitmq.yml
./docker-compose.yml
./src/ApiGateway/Dockerfile
./src/PublicApi/Dockerfile
./src/Web/Dockerfile
```
Kun **3 Dockerfiles**: ApiGateway, PublicApi, Web.

**Services UDEN Dockerfile:** `src/BasketService.api`, `src/CatalogService.api`, `src/OrderService.api`,
`src/InventoryService.api` (alle fire nye microservices) samt `src/BlazorAdmin` (WASM, hostes af Web).

### C.2 `src/ApiGateway/Dockerfile` (teamets egen) – multi-stage
```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["global.json", "Directory.Packages.props", "./"]
COPY ["src/ApiGateway/ApiGateway.csproj", "src/ApiGateway/"]

RUN dotnet restore "src/ApiGateway/ApiGateway.csproj"

COPY ["src/ApiGateway/", "src/ApiGateway/"]
...
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /out .
USER app
```
(src/ApiGateway/Dockerfile:1-9, 17-24)
- Multi-stage: build-stage `sdk:10.0` (:1), runtime-stage `aspnet:8.0` (:17). Gateway er net8.0
  (ApiGateway.csproj:4), så net8-runtime passer; SDK 10 kræves af global.json (10.0.100).
- God praksis: kopierer først `global.json` + `Directory.Packages.props` + csproj og laver
  `dotnet restore` (:4-7) **før** kildekoden kopieres (:9) → Docker layer caching af restore.
- `--no-restore`, `/p:UseAppHost=false` (:11-15); port 8080 (:20-21); kører som non-root `USER app` (:24).
- Build-stage var `sdk:8.0` indtil commit `062504a` (2026-11-12).

### C.3 `src/PublicApi/Dockerfile` (fra eShopOnWeb-originalen, VS-genereret) – multi-stage (4 stages)
- `FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base` (:3), `EXPOSE 80` / `EXPOSE 443` (:5-6)
- `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build` (:8), `COPY . .` (:10) – kopierer hele repoet (ingen restore-cache-lag), `dotnet restore` (:15), `dotnet build` (:17)
- `FROM build AS publish` (:19-20), `FROM base AS final` (:22-25), `ENTRYPOINT ["dotnet", "PublicApi.dll"]`.
- Bemærk: EXPOSE 80/443 er levn; .NET 8-images lytter på 8080 – compose-override sætter `ASPNETCORE_URLS=http://+:8080` (docker-compose.override.yml:15).

### C.4 `src/Web/Dockerfile` (fra originalen) – multi-stage (2 stages)
- Kommentarer om `docker-compose build/up` og `docker build --pull -t web -f src/Web/Dockerfile .` (:1-9)
- `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build` (:10), `COPY *.sln .` + `COPY . .` (:13-14), `dotnet restore` (:16), `dotnet publish -c Release -o out` (:18)
- `FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime` (:20), `ENTRYPOINT ["dotnet", "Web.dll"]` (:27)
- Ingen `USER` (kører som root), ingen `EXPOSE`.

### C.5 `docker-compose.yml` (fra originalen; uændret siden 2023)
- `version: '3.4'` (:1)
- Services: `eshopwebmvc` (build `src/Web/Dockerfile`, :4-10), `eshoppublicapi` (build `src/PublicApi/Dockerfile`, :11-17), begge `depends_on: sqlserver`.
- `sqlserver`: `image: mcr.microsoft.com/azure-sql-edge` (:19), port `1433:1433` (:21), env
  `SA_PASSWORD=****` (**committet SQL SA-password i klartekst**, docker-compose.yml:23) og `ACCEPT_EULA=Y` (:24).
- **Ingen** af de nye microservices (Basket/Catalog/Order/Inventory), ingen ApiGateway og ingen RabbitMQ er med i docker-compose.yml.

### C.6 `docker-compose.override.yml` (fra originalen)
- `eshopwebmvc`: `ASPNETCORE_ENVIRONMENT=Docker`, `ASPNETCORE_URLS=http://+:8080` (:4-6), port `5106:8080` (:8), volume-mounts af `~/.aspnet/https` og `~/.microsoft/usersecrets` read-only (:9-11).
- `eshoppublicapi`: samme env (:13-15), port `5200:8080` (:17), samme mounts (:18-20).

### C.7 `docker-compose.rabbitmq.yml` (teamets egen, commit `de82440` "Add docker-compose for RabbitMQ", 2026-10-22)
```yaml
services:
  rabbitmq:
    image: rabbitmq:4.3-management-alpine
    container_name: rabbitmqSemesterprojekt2
    ports:
      - "5672:5672"
      - "15672:15672"
    volumes:
      - rabbitmq_data:/var/lib/rabbitmq
    healthcheck:
      test: ["CMD", "rabbitmq-diagnostics", "-q", "ping"]
```
(docker-compose.rabbitmq.yml:1-11)
- Image `rabbitmq:4.3-management-alpine` (:3) → **management UI inkluderet** på port 15672 (:7); AMQP på 5672 (:6).
- Named volume `rabbitmq_data` (:9, :16-17) → beskeder/køer overlever container-genstart.
- Healthcheck med `rabbitmq-diagnostics -q ping`, interval 30s, timeout 5s, 5 retries (:10-14).
- **Ingen** `RABBITMQ_DEFAULT_USER`/`RABBITMQ_DEFAULT_PASS` → RabbitMQ-imagets default-bruger
  `guest`/`guest` bruges (guest må kun logge ind fra localhost, hvilket passer til lokal udvikling).
  Se E for hvordan services konfigurerer RabbitMQ.
- Separat compose-fil, ikke en del af `docker-compose.yml` → startes alene: `docker compose -f docker-compose.rabbitmq.yml up -d` (se README i H).

### C.8 `docker-compose.dcproj` (Visual Studio Docker Compose-projekt, originalen)
- `Sdk="Microsoft.Docker.Sdk"` (:2), `DockerTargetOS Linux` (:5), `DockerServiceName eshopwebmvc` (:9),
  inkluderer `docker-compose.yml`, `docker-compose.override.yml`, `.dockerignore` (:12-16) – ikke rabbitmq-filen.

### C.9 `.dockerignore` (:1-9)
Ekskluderer `.dockerignore`, `.env`, `.git`, `.gitignore`, `.vs`, `.vscode`, `**/bin`, `**/obj`, `**/.toolstarget`.

### C.10 Bruges Docker i CI/CD?
**Nej.** Ingen workflow indeholder `docker`, `container` eller image-push (grep i A). Deploy sker som
**kode-deploy (zip/publish-mappe) til App Service via publish profile**, ikke som container.
Docker bruges kun lokalt (RabbitMQ-compose) og som levn fra originalen (Web/PublicApi/sqlserver).
ApiGateway-Dockerfilen er teamets eneste egen applikations-Dockerfile, men den bruges ikke af
gateway.yml (der deployes med `dotnet publish` + `azure/webapps-deploy`).

---

## D. Infrastruktur (Bicep/azd), devcontainer, VS Code

### D.1 `azure.yaml` (azd) – uændret fra originalen
```yaml
name: eShopOnWeb
services:
  web:
    project: ./src/Web
    language: csharp
    host: appservice
```
(azure.yaml:3-8) – kun Web-servicen er beskrevet. Ingen af de nye services.

### D.2 `infra/main.bicep` – uændret fra originalen
Seneste commit på `infra/` + `azure.yaml`: `e213d99` "updated main bicep" (Srushti Pasari94, 2023-10-31).
**Ingen projekt-commits** → rester fra eShopOnWeb, ikke tilpasset microservice-arkitekturen.
Provisionerer (targetScope `subscription`, main.bicep:1):
- Resource group (main.bicep:41-45)
- Én App Service `web` via `./core/host/appservice.bicep`, `runtimeName: 'dotnetcore'`, `runtimeVersion: '8.0'` (main.bicep:48-65),
  appSettings med `AZURE_SQL_CATALOG_CONNECTION_STRING_KEY`, `AZURE_SQL_IDENTITY_CONNECTION_STRING_KEY`, `AZURE_KEY_VAULT_ENDPOINT` (main.bicep:59-63)
- Key Vault access policy for web-appens managed identity (main.bicep:67-74)
- To Azure SQL-servere + databaser: catalog (main.bicep:77-90) og identity (main.bicep:93-106)
- **Key Vault** (main.bicep:109-118) – ja, Key Vault er en del af originalens infra.
- App Service Plan SKU `B1` (main.bicep:121-132)
- `@secure()` params `sqlAdminPassword` og `appUserPassword` (main.bicep:28-34).
- Intet om: RabbitMQ, Basket/Catalog/Order/Inventory-apps, gateway, Application Insights.

### D.3 `infra/main.parameters.json`
- `environmentName`/`location`/`principalId` fra azd-variabler (:5-13).
- `sqlAdminPassword`/`appUserPassword` = `$(secretOrRandomPassword ${AZURE_KEY_VAULT_NAME} ...)` (:14-19) → ingen
  hardcodede passwords; azd genererer/henter dem fra Key Vault.

### D.4 `infra/core/**`
- `infra/core/database/sqlserver/sqlserver.bicep`: SQL Server v12, `minimalTlsVersion 1.2` (:21-22),
  `publicNetworkAccess: 'Enabled'` (:23), firewall-regel `0.0.0.1`–`255.255.255.254` ("allow all", :33-41),
  deploymentScript der opretter `appUser` med `db_owner` (:45-97), gemmer `sqlAdminPassword`,
  `appUserPassword` og connection string som Key Vault-secrets (:99-121).
- `infra/core/host/appservice.bicep`: Linux App Service (`kind: 'app,linux'`, :20), `httpsOnly: true` (:61),
  `alwaysOn` (:24), system-assigned managed identity når Key Vault er sat (:9, :64),
  understøtter `applicationInsightsName` (:6, :73, :95-97) men main.bicep sender ingen → **ingen App Insights**,
  `healthCheckPath` param (:36, :55) default tom, app-logs til filsystem `Verbose` + http-logs (:77-88).
- `infra/core/host/appserviceplan.bicep`: plan med `reserved: true` (Linux) (:6, :16).
- `infra/core/security/keyvault.bicep` + `keyvault-access.bicep`: Key Vault standard SKU med access policies `get`/`list` (:13-20 / :4, :7-17).

### D.5 Bruges Key Vault-stien i koden?
`src/Web/Program.cs:25-46`:
```csharp
if (builder.Environment.IsDevelopment()
    || builder.Environment.EnvironmentName == "Docker"
    || builder.Configuration.GetValue<bool>("UseOnlyInMemoryDatabase")
    || !string.IsNullOrEmpty(builder.Configuration.GetConnectionString("CatalogConnection"))){
    // Configure SQL Server (local)
    Microsoft.eShopWeb.Infrastructure.Dependencies.ConfigureServices(builder.Configuration, builder.Services);
}
else{
    // Configure SQL Server (prod)
    var credential = new ChainedTokenCredential(new AzureDeveloperCliCredential(), new DefaultAzureCredential());
    builder.Configuration.AddAzureKeyVault(new Uri(builder.Configuration["AZURE_KEY_VAULT_ENDPOINT"] ?? ""), credential);
```
- Linje 27-28 er tilføjet af teamet (git blame: `f7d4b5c` 2026-09-24 "Update database connection logic in Program.cs";
  linje 25-26 `938e5ce` 2026-09-23). Effekt: findes der en `ConnectionStrings:CatalogConnection`
  (fx sat i App Service eller appsettings), bruges den direkte – Key Vault-grenen springes over.
- **Usikker** på om Key Vault-grenen bruges i Azure i dag: appsettings.json indeholder en
  `CatalogConnection` (se E), så betingelsen på linje 28 er altid sand, medmindre den overskrives
  med tom værdi. Det tyder på at Key Vault/Bicep **ikke** er i brug i den faktiske Azure-opsætning,
  og at Azure-ressourcerne (app-eshop-*, eshop-yarp-gateway) er oprettet manuelt (portal/CLI) –
  ikke via `infra/`. Der findes ingen IaC for de nye services.

### D.6 `.devcontainer/` (originalen, uændret siden 2023 – commits `1b7e3b7`/`c794c86`)
- `devcontainer.json`: `image: mcr.microsoft.com/devcontainers/dotnet:8.0` (:5) – **.NET 8-image, men global.json kræver SDK 10.0.100** → vil formentlig ikke kunne bygge (Usikker; ikke afprøvet).
  Extensions (:11-18), `forwardPorts: [5000, 5001]` (:23), `postCreateCommand: dotnet dev-certs https --trust` (:26).
  Udkommenteret eksempel med placeholder-password `SecurePwdGoesHere` (:30-32, :41) – ikke en reel hemmelighed.
- `devcontainerreadme.md`: peger på `github.com/dotnet-architecture/eShopOnWeb` (:9, :17) og anbefaler
  `UseOnlyInMemoryDatabase` fordi LocalDB ikke findes på Linux (:33).

### D.7 `.vscode/` (originalen)
- `extensions.json` (:2-9): C#, test explorer, Azure pack, Kubernetes, YAML, `ms-azuretools.azure-dev`.
- `launch.json`: starter `src/Web/bin/Debug/net8.0/Web.dll` (:13) med `ASPNETCORE_ENVIRONMENT=Development` (:23).
- `tasks.json`: `build`/`publish`/`watch` af `src/Web/Web.csproj` (:5-40). Kun Web – ingen af de nye services.

---

## E. Konfiguration og secrets

### E.1 appsettings-filer (fundet med `find src tests -iname "appsettings*.json"`)
Trackede: ApiGateway (`appsettings.json`, `.Development.json`, `.Production.json`), BasketService.api,
CatalogService.api, InventoryService.api, OrderService.api (kun `appsettings.json`), PublicApi (base, Development, Docker),
Web (base, Development, Docker, Production), BlazorAdmin/wwwroot (base, Development, Docker, Production),
tests/PublicApiIntegrationTests/appsettings.test.json.
`src/OrderService.api/appsettings.Development.json` findes lokalt men er **gitignored** (`.gitignore:38`
`appsettings.Development.json`; undtagelse `!src/ApiGateway/appsettings.Development.json` på `.gitignore:39`).
Den lokale fil indeholder kun `Logging:LogLevel:Default`.
Bemærk: `.gitignore:38` og `.gitignore:42` (`**/Properties/launchSettings.json`) virker ikke på filer der
allerede var tracked fra originalen (Web/PublicApi/BlazorAdmin har stadig trackede `appsettings.Development.json` og `launchSettings.json`).

### E.2 Connection strings

| Service | Navn | Server | Database | Kilde |
|---|---|---|---|---|
| Web | `CatalogConnection` | `(localdb)\mssqllocaldb`, Integrated Security | `Microsoft.eShopOnWeb.CatalogDb` | src/Web/appsettings.json:7 |
| Web | `IdentityConnection` | LocalDB | `Microsoft.eShopOnWeb.Identity` | src/Web/appsettings.json:8 |
| Web (Docker) | `CatalogConnection`/`IdentityConnection` | `sqlserver,1433`, `User Id=sa;Password=****` | samme | src/Web/appsettings.Docker.json:3-4 |
| PublicApi | `CatalogConnection`/`IdentityConnection` | LocalDB | samme som Web | src/PublicApi/appsettings.json:7-8 |
| PublicApi (Docker) | samme | `sqlserver,1433`, `User Id=sa;Password=****` | samme | src/PublicApi/appsettings.Docker.json:3-4 |
| BasketService | `BasketConnection` | LocalDB | `BasketService.api.BasketDb` | src/BasketService.api/appsettings.json:3 |
| CatalogService | `CatalogConnection` | LocalDB | `OrderService.api.CatalogDb` (sic – navnet har "OrderService"-præfiks, formentlig copy-paste) | src/CatalogService.api/appsettings.json:3 |
| OrderService | `OrderConnection` | LocalDB | `OrderService.api.OrderDb` | src/OrderService.api/appsettings.json:3 |
| InventoryService | `InventoryConnection` | `(localdb)\MSSQLLocalDB` | `InventoryDb` | src/InventoryService.api/appsettings.json:3 |

- **Ingen Azure SQL connection strings er committet.** I Azure sættes de i App Service →
  "Environment variables → Connection strings" (README.md:128), og overskriver `ConnectionStrings:*`.
  README.md:97 nævner server `sql-eshop-server.database.windows.net` og databaserne
  `eshop-catalog`, `eshop-identity`, `eshop-order`, `eshop-catalog-service` (README.md:99-104) – listen
  mangler Basket- og Inventory-databaserne (forældet).
- Inventory kaster hvis connection string mangler: `?? throw new InvalidOperationException("Configure ConnectionStrings:InventoryConnection.")`
  (src/InventoryService.api/Repositories/RepositoryRegistration.cs:12).
- Inventory-integrationstests kan pege på anden server via env `INVENTORY_TEST_SQL` (src/InventoryService.api/README.md:150);
  testfactory sætter `ConnectionStrings:InventoryConnection` (tests/IntegrationTests/InventoryService/InventoryApiFactory.cs:40).
- `tests/PublicApiIntegrationTests/appsettings.test.json:2`: `"UseOnlyInMemoryDatabase": true`.
- Database-per-service ses i konfigurationen: hver ny service har sin egen connection string og database (lokalt på samme LocalDB-instans).

### E.3 RabbitMQ-konfiguration
**Ingen RabbitMQ-indstillinger i nogen appsettings-fil.** Konfiguration sker via nøglen `RabbitMQ:Uri`
(env: `RabbitMQ__Uri`) med hardcodet fallback i koden:

| Service | Kode | Fallback |
|---|---|---|
| Basket | `builder.Configuration["RabbitMQ:Uri"] ?? "amqp://guest:****@localhost:5672/"`, `ClientProvidedName = "BasketService"` (src/BasketService.api/Program.cs:39-45) | ja (:44) |
| Catalog | `builder.Configuration["RabbitMq:Uri"] ?? "amqp://guest:****@localhost:5672/"`, `ClientProvidedName = "CatalogService"` (src/CatalogService.api/Program.cs:44-50) | ja (:49). Bemærk stavemåden `RabbitMq` – .NET-config-nøgler er case-insensitive, så det virker |
| Order | samme mønster, `ClientProvidedName = "OrderService"` (src/OrderService.api/Program.cs:29-35) | ja (:34) |
| Inventory | `Uri = new Uri(...["RabbitMQ:Uri"]!)`, `ClientProvidedName = "InventoryService"` (src/InventoryService.api/Program.cs:17-21) | **nej** – men consumeren returnerer tidligt hvis nøglen er tom (src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:20-21) → Inventory kan køre som ren HTTP-service uden broker (src/InventoryService.api/README.md:118) |

- Fallback-brugeren er RabbitMQ's velkendte default-bruger `guest` (password maskeret her), som
  passer med docker-compose.rabbitmq.yml (ingen egne brugere, se C.7). Ikke en reel hemmelighed, men
  et hardcodet credential i kildekoden.
- Alle bruger `ConnectionFactory` + `CreateConnectionAsync().GetAwaiter().GetResult()` som singleton `IConnection`.
- Broker i Azure: **Ikke fundet i koden** (ingen URI, ingen IaC). De lokale, *ikke-trackede*
  noter `docs/status.md:139-142` siger: CloudAMQP gratis plan, URI sat som App Setting `RabbitMQ__Uri`
  (`amqps://...`) – ikke verificeret mod Azure.

### E.4 Logging-konfiguration
- Mikroservices (Basket/Catalog/Order/Inventory): `Default: Information`, `Microsoft.AspNetCore: Warning`
  (fx src/OrderService.api/appsettings.json:5-10, src/InventoryService.api/appsettings.json:5-10).
- ApiGateway: samme niveauer (src/ApiGateway/appsettings.json:16-21).
- Web/PublicApi base: `Default/Microsoft/System: Warning`, `IncludeScopes: false` (src/Web/appsettings.json:11-17,
  src/PublicApi/appsettings.json:11-17). Bemærk at `"AllowedHosts": "*"` ligger **inde i** `Logging`-sektionen
  (src/Web/appsettings.json:18, src/PublicApi/appsettings.json:18) – levn fra originalen, har ingen effekt som AllowedHosts.
- Web Development/Docker: `Default: Debug` (src/Web/appsettings.Development.json:8, src/Web/appsettings.Docker.json:12).
- Kun Web og PublicApi kalder eksplicit `builder.Logging.AddConsole()` (src/Web/Program.cs:23, src/PublicApi/Program.cs:30);
  de andre bruger ASP.NET Core's default-providers (Console, Debug, EventSource, og EventLog på Windows).

### E.5 Committede hemmeligheder (maskeret)

| # | Fil:linje | Type | Herkomst | Vurdering |
|---|---|---|---|---|
| 1 | docker-compose.yml:23 | SQL Server SA-password (`SA_PASSWORD=****`) | eShopOnWeb-original | Kun lokal Docker-SQL, men klartekst i public repo |
| 2 | src/Web/appsettings.Docker.json:3-4 | Connection strings med `User Id=sa;Password=****` (samme SA-password) | original | samme |
| 3 | src/PublicApi/appsettings.Docker.json:3-4 | samme som #2 | original | samme |
| 4 | src/ApplicationCore/Constants/AuthorizationConstants.cs:11 | JWT-signeringsnøgle `JWT_SECRET_KEY = "****"` (kommentar `// TODO: Change this to an environment variable`, :10) | original | Bruges stadig som **fallback** (se E.6) |
| 5 | src/ApplicationCore/Constants/AuthorizationConstants.cs:8 | `DEFAULT_PASSWORD = "****"` (demo-brugernes password, `// TODO: Don't use this in production`, :7) | original | Bruges ved seeding (src/Infrastructure/Identity/AppIdentityDbContextSeed.cs:23, :30) |
| 6 | src/ApplicationCore/Constants/AuthorizationConstants.cs:5 | `AUTH_KEY = "****"` | original | Brug ikke undersøgt |
| 7 | README.md:211-212 | Demo-brugernes password i tabel (`demouser@microsoft.com`, `admin@microsoft.com`) | teamet (commit `e5eb282`, 2026-10-21) | Samme som #5 |
| 8 | src/Web/key-768c1632-cf7b-41a9-bb7a-bff228ae8fba.xml:10-13 | ASP.NET Core **Data Protection**-nøgle, AES_256_CBC/HMACSHA256 (:8-9), `<!-- Warning: the key below is in an unencrypted form. -->` (:11), `<value>****</value>` (:12) | original, commit `13fed89` (2021-12-01) | Udløbet `expirationDate 2022-03-01` (:5); ingen kode refererer `DataProtection`/`PersistKeys` (grep i src) → ubrugt levn |
| 9 | src/BasketService.api/Program.cs:44, src/CatalogService.api/Program.cs:49, src/OrderService.api/Program.cs:34 | AMQP-URI med default `guest:****` | teamet | Velkendt RabbitMQ-default, kun localhost |
| 10 | tests/FunctionalTests/Web/Controllers/AccountControllerSignIn.cs:66, :86 | Testpassword `"Password", "****"` | original | Test |

- Søgt efter cloud-hemmeligheder i **hele git-historikken** (`git log --all -S "amqps://"`, `-S "userPWD"`,
  `-S "database.windows.net"`, `-G "Password="` siden 2026-09-01): **ingen** CloudAMQP-URI'er,
  publish profiles eller Azure SQL-passwords fundet committet. `database.windows.net` optræder kun som
  servernavn uden password (README.md:97) og i originalens azd-commits fra 2022.
- `infra/core/database/sqlserver/sqlserver.bicep:119` indeholder `Password=${appUserPassword}` – det er
  Bicep-interpolation af en `@secure()`-parameter, **ikke** en committet værdi.
- `.devcontainer/devcontainer.json:30-32, :41` – placeholder `SecurePwdGoesHere` i kommentarer, ikke en hemmelighed.
- UserSecrets er konfigureret for Web (`UserSecretsId`, src/Web/Web.csproj:7) og PublicApi (src/PublicApi/PublicApi.csproj:5); ingen af de nye services har `UserSecretsId`.

### E.6 JWT-signeringsnøgle: `src/Infrastructure/Identity/JwtSigningKey.cs`
Tilføjet af teamet i commit `19ab5c4` (xabur, 2026-11-09, "Stock UI added").
```csharp
    public static byte[]? GetConfiguredKey(IConfiguration configuration)
    {
        var value = configuration["Authentication:JwtSigningKey"];
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var key = Convert.FromBase64String(value);
        if (key.Length < 32)
            throw new InvalidOperationException("Authentication:JwtSigningKey must contain at least 32 bytes.");

        return key;
    }

    public static byte[] GetLegacyKey() => Encoding.ASCII.GetBytes(AuthorizationConstants.JWT_SECRET_KEY);
```
(src/Infrastructure/Identity/JwtSigningKey.cs:10-23)
- Nøglen læses fra config `Authentication:JwtSigningKey` (base64, ≥ 32 bytes); ellers falder både
  udsteder (src/Infrastructure/Identity/IdentityTokenClaimService.cs:28-29) og validator
  (src/PublicApi/Program.cs:62-64: `JwtSigningKey.GetConfiguredKey(builder.Configuration) ?? JwtSigningKey.GetLegacyKey()`)
  tilbage til den committede `JWT_SECRET_KEY`.
- `Authentication:JwtSigningKey` er **ikke** sat i nogen trackede fil (grep i *.json/*.yml/*.md) → forventes sat som
  App Setting/user secret. **Ikke fundet** om den er sat i Azure.
- Sikkerhedsdetalje: når en konfigureret nøgle findes og admin stadig bruger demo-passwordet, gives admin-rollen ikke
  i tokenet (src/Infrastructure/Identity/IdentityTokenClaimService.cs:35-40); seeding springer admin over hvis
  `Authentication:SeedAdminPassword` mangler men JwtSigningKey er sat (src/Infrastructure/Identity/AppIdentityDbContextSeed.cs:25-31).
- Testprojekterne signerer stadig med legacy-nøglen (tests/FunctionalTests/PublicApi/ApiTokenHelper.cs:38,
  tests/PublicApiIntegrationTests/ApiTokenHelper.cs:38).

### E.7 Øvrig konfiguration relevant for deploy
- ApiGateway: `AllowedHosts: "localhost"` (src/ApiGateway/appsettings.json:2), alle `FeatureManagement:Use*Service: false`
  (:3-8), `CircuitBreaker` FailureRatio 0.5 / MinimumThroughput 5 / SamplingDuration 30s / Break 15s (:9-14).
  Production: `AllowedHosts` = gateway-hostnavn, alle fire flags `true` (src/ApiGateway/appsettings.Production.json:2-8),
  Azure-destinationer for web/catalog/basket/inventory/order (:54-92), og `monolith-api` har **tomme** `Destinations` (:55-57)
  → PublicApi er ikke deployet i Azure (bekræftes af src/ApiGateway/README.md:17).
- Web/BlazorAdmin Production `baseUrls` peger på gateway-hostnavnet (src/Web/appsettings.Production.json:3-4,
  src/BlazorAdmin/wwwroot/appsettings.Production.json:3-4) → browseren går altid gennem gatewayen i prod.
- Web vælger DB-opsætning i src/Web/Program.cs:25-46 (se D.5); Key Vault-grenen er reelt død når `CatalogConnection` er sat.

---

## G. Observability

### G.1 Hvad der IKKE findes
`grep -r -i -l -E "serilog|opentelemetry|elasticsearch|kibana|logstash|applicationinsights|prometheus|grafana|BeginScope|ActivitySource|\bELK\b"`
over *.cs, *.csproj, *.json, *.yml, *.props, *.bicep, *.md (uden bin/obj/.git) giver kun træf i:
- `README.md:34` – kravspecifikationen ("centraliseret overvågning via f.eks. ELK stack (Elasticsearch, Logstash, Kibana) eller Prometheus/Grafana")
- `infra/core/host/appservice.bicep:6, :73, :95-96` – ubrugt `applicationInsightsName`-parameter fra originalen (main.bicep sender den ikke)
- arbejdsnoter under `docs/eksamen/`.

Dvs.:
- **ELK er ikke sat op nogen steder** (ingen Elasticsearch/Logstash/Kibana-services i compose, ingen sinks, ingen pakker).
- **Ingen Serilog**, **ingen OpenTelemetry**, **ingen Application Insights SDK**, **ingen Prometheus/Grafana**, ingen Seq.
- **Ingen `ILogger.BeginScope`** og ingen `ActivitySource`/egen distribueret tracing. Eneste `Activity`-brug er
  originalens `RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;` (src/Web/Pages/Error.cshtml.cs:16).
- Ingen metrics (ingen `Meter`/`IMeterFactory`).
- Ingen pakker til ovenstående i Directory.Packages.props (se F.2).
- Lokal, ikke-tracket note `docs/status.md:370-374` lister selv "central logning" under "Hvad der ikke er bygget".

### G.2 Hvad der findes
**Logging (Microsoft.Extensions.Logging, structured message templates):**
- Antal `Log{Information,Warning,Error,Debug,Critical}`-kald pr. projekt (git grep): ApiGateway 7, BasketService 15,
  CatalogService 9, OrderService 8, InventoryService 4, Web 33, PublicApi 5, Infrastructure 3.
- Gateway circuit breaker-overgange (src/ApiGateway/Resilience/GatewayCircuitBreakerRegistry.cs:53-74):
  ```csharp
            OnOpened = args =>
            {
                _logger.LogWarning(
                    "Circuit opened for {ClusterId}. Reason: {Reason}. Break: {BreakDuration}.",
                    clusterId, args.Outcome.Result.Reason, args.BreakDuration);
  ```
  Half-open og closed logges på Information (:64-66, :72).
- Korrelations-ID'er i beskeder: fx `_logger.LogError(ex, "Failed to process basket request {MessageId} with correlation {CorrelationId}", ...)`
  (src/BasketService.api/Messaging/Consumers/BasketRabbitMqRequestConsumer.cs:73-74); CorrelationId i Basket-envelopes
  (src/BasketService.api/Messaging/Envelopes/BasketMessageEnvelope.cs:13) og Catalog `BaseMessage` (src/CatalogService.api/BaseMessage.cs:13-14).
  Det er besked-korrelation, ikke log-scopes/tracing.
- Seneste logging-commit: `afbbb02` "Logging fixes" (xabur, 2026-11-17) – 16 filer (gateway-middleware, consumers, seeds, Web-klienter).
- Logs havner formentlig kun i App Service' egen logstream/filsystem; den eneste kode der konfigurerer
  App Service-logging er den ubrugte Bicep (infra/core/host/appservice.bicep:77-88). **Usikker** på
  hvad der er slået til i portalen. Ingen central log-aggregering.

**Health checks:**
| Service | Endpoint | Hvad tjekkes | Kilde |
|---|---|---|---|
| ApiGateway | `GET /health/gateway` → `{ status = "Running" }` | kun liveness, ingen downstream | src/ApiGateway/Program.cs:101; src/ApiGateway/README.md:504-506 |
| OrderService | `GET health` → 200/503 | `AddHealthChecks().AddDbContextCheck<OrderDbContext>()` (DB) | src/OrderService.api/Program.cs:54; src/OrderService.api/Endpoints/HealthEndpoints/HealthEndpoint.cs:22-33 (commit `60f529c` "Adde health endpoint for db") |
| Web (original) | `/health`, `home_page_health_check`, `api_health_check` | `ApiHealthCheck` + `HomePageHealthCheck` | src/Web/Program.cs:89-92, :154-171, :199-200 |
| Basket, Catalog, Inventory, PublicApi | **ingen** health endpoints | – | grep "health" i src |

- Ingen workflow kalder et health endpoint efter deploy (ingen smoke test), og `healthCheckPath` sættes ikke for App Service (D.4).
- Test: `tests/ApiGateway.Tests/BackendWarmupTests.cs:59` kalder `/health/gateway`.
- Fejlhåndtering/resiliens (kun nævnt for kontekst): Polly.Core circuit breaker i gatewayen (Directory.Packages.props:64),
  RabbitMQ dead-letter-køer og retries i Inventory (src/InventoryService.api/Consumers/InventoryCheckoutRequestConsumer.cs:15-16 `RetryDelays` 2/5/15 s).

---

## H. README-filer

### H.1 `README.md` (rod) – teamets egen
- Opgavebeskrivelse + kravspec (README.md:14-36), inkl. krav 7 (ELK/Prometheus, :34) og krav 8 (CI/CD + Docker, :35).
- Arkitektur: ER-diagram (:42), gateway/circuit breaker (:44-60, nævner "298 beståede tests den 4. november 2026", :53-54),
  Inventory Service (:62-79).
- **Azure (produktion)** (:83-130):
  - Resource group `rg-eshop-pba2` (Sweden Central), "Azure subscription 1" (:85).
  - App Services-tabel (:89-93): kun `app-eshop-web`, `app-eshop-order`, `app-eshop-catalog` med URL'er
    `https://app-eshop-web-esdbcdaaavgtbycw.swedencentral-01.azurewebsites.net`,
    `https://app-eshop-order-dfd9awhue9hqacdu.swedencentral-01.azurewebsites.net`,
    `https://app-eshop-catalog-cpfcatama7aqcpem.swedencentral-01.azurewebsites.net`.
    **Mangler** basket, inventory og gateway (de findes i src/ApiGateway/appsettings.Production.json:2, :75, :82).
  - Databaser på `sql-eshop-server.database.windows.net` (:97-104) – mangler Basket/Inventory.
  - CI/CD-tabel (:106-114) lister kun dotnet.yml, order.yml, catalog.yml – **forældet** (mangler basket/gateway/inventory).
  - "Tilføj en ny service"-opskrift (:123-130): opret App Service på eksisterende plan `ASP-rgeshoppba2-af44` (:125),
    database serverless 1 GB (:126), EF migrations lokalt med `--connection` mod Azure SQL (:127), connection string i
    App Service (:128), **download publish-profil og tilføj som GitHub secret** (:129), workflow med path filter (:130).
    → Dokumenterer at Azure-ressourcer oprettes manuelt (ikke IaC) og at migrations køres manuelt (ikke i pipeline).
- Lokal opsætning (:134-212): **.NET 10 SDK** påkrævet (:143), ASP.NET Core 8 runtime (:144), LocalDB (:145);
  `dotnet ef database update` for catalog/identity (:172-179); kør PublicApi + Web i to terminaler (:190-198);
  testbrugere (:207-212, password maskeret her).
- `.gitignore`-oversigt (:216-236); README.md:223 påstår `CLAUDE.md` er ignoreret – den er i hvert fald ikke tracked (`git ls-files CLAUDE.md` tom).

### H.2 `src/ApiGateway/README.md` (engelsk, detaljeret)
- .NET 8 + YARP; ruter til Web/Catalog/Basket/Order/Inventory, PublicApi som legacy fallback (:3-14).
- "PublicApi is not deployed in Azure" (:17).
- Konfigurationsfiler og Azure-backend-adresser for alle 5 backends (:24-47), override via App Settings med `__` (:33-34, :54-58).
- Kørsel lokalt (:353-430), Docker build/run af gateway-image lokalt (:432-454):
  `docker build -f src/ApiGateway/Dockerfile -t eshop-gateway:local .` (:441).
- Vigtigt: "The gateway CI workflow currently builds the .NET application, not the Docker image. Azure's existing
  **Windows** App Service deployment uses the published application rather than this Linux image." (:456-459)
- CI-beskrivelse (:478-488): PR + push + dispatch, deploy kun main push/dispatch, secret `YARP_PUBLISH_PROFILE`,
  "Pull requests do not deploy".
- Health/observability (:502-520): `/health/gateway` er kun liveness; circuit-overgange logges.

### H.3 `src/InventoryService.api/README.md`
- Inventory targeter .NET 10; "configure `app-eshop-inventory` to use the .NET 10 runtime stack before deployment" (:5).
- Lokal kørsel på `http://localhost:57967` (:28-39), via gateway på `https://localhost:7153` (:41-56).
- HTTP API uden credentials (:67) – "Inventory accepts stock and reservation requests directly without credentials".
- RabbitMQ: `RabbitMQ__Uri` aktiverer messaging; tom = ren HTTP (:118); kræver broker-policy for dead-lettering (:126).
- Tests og LocalDB (:133-152).

### H.4 `src/PublicApi/README.md`
- Kun 3 linjer fra originalen: "This folder demonstrates how to configure API endpoints as individual classes..." (:1-3).
  Ingen Azure- eller kørselsinfo.

---

## I. Fejl og risici

### I.1 Pipeline / CD
1. **Basket og Catalog deployes uden nogen test** – der er ingen `dotnet test` i basket.yml/catalog.yml
   (basket.yml:16-28, catalog.yml:16-28), og der findes ingen testprojekter for dem (`ls tests`).
2. **Service-deploys venter ikke på `dotnet.yml`** (som er det eneste workflow der bygger/tester hele solution'en,
   dotnet.yml:32-34). Fx kan order.yml deploye selvom en ændring brækker Web eller en anden test i sln'en.
3. **Status checks er ikke påkrævet på main** – hverken branch protection eller ruleset `PR rules` har
   `required_status_checks` (gh api, se B.4). En PR kan merges med rød CI.
4. **Basket/Catalog/Order har ingen `pull_request`-trigger** (basket.yml:3-9, catalog.yml:3-9, order.yml:3-10) →
   fejl i dem opdages først efter merge (Order-tests køres dog på PR via `dotnet.yml`s sln-test; Basket/Catalog
   har ingen tests at køre).
5. **`workflow_dispatch` uden branch-guard** i basket.yml:9, catalog.yml:9, order.yml:10 – deploy-jobbene har
   intet `if:` (basket.yml:30-31, catalog.yml:30-31, order.yml:36-37), så en manuel kørsel fra en feature-branch
   deployer til produktion. gateway.yml:69 og inventory.yml:66 har guard; dotnet.yml har ingen dispatch.
6. **Ingen `concurrency:`** i nogen workflow → to hurtige pushes kan deploye i forkert rækkefølge (ældre artefakt
   overskriver nyere).
7. **Ingen `environment:`, ingen staging-slot, ingen smoke-/health-test efter deploy, ingen rollback** – deploy går
   direkte til produktions-slottet (grep i A). OrderService har ellers et DB-health endpoint
   (src/OrderService.api/Endpoints/HealthEndpoints/HealthEndpoint.cs:29) og gatewayen `/health/gateway`
   (src/ApiGateway/Program.cs:101) som kunne bruges.
8. **Publish profiles i stedet for OIDC** (`publish-profile: ${{ secrets.* }}`, fx dotnet.yml:61) – langlivede
   credentials; README.md:129 beskriver at de downloades manuelt fra portalen.
9. **Path filters mangler `Directory.Packages.props`/`global.json`** for basket/catalog/order (A.7) → pakke-/SDK-ændringer
   redeployer ikke de services.
10. **`dotnet.yml` har intet path filter** (dotnet.yml:3-7) → Web redeployes ved hver push til main.
11. **Ingen `permissions:`** i basket.yml, catalog.yml, order.yml (GITHUB_TOKEN får repo-default); de andre tre har
    `contents: read` (dotnet.yml:9-10, gateway.yml:24-25, inventory.yml:24-25).
12. **DB-migrationer sker ved app-start, ikke i pipelinen**: `Database.Migrate()`/`MigrateAsync()` i
    src/BasketService.api/Data/BasketContextSeed.cs:16, src/CatalogService.api/Data/CatalogContextSeed.cs:17,
    src/OrderService.api/Data/OrderContextSeed.cs:17, src/InventoryService.api/Program.cs:29,
    src/Infrastructure/Data/CatalogContextSeed.cs:21, src/Infrastructure/Identity/AppIdentityDbContextSeed.cs:17.
    En fejlende migration opdages først når appen starter i Azure. README.md:127 beskriver desuden manuelle
    migrations mod Azure SQL.
13. **Ingen Docker i pipelinen** selvom kravspec punkt 8 nævner containerisering (README.md:35). Kun 3 Dockerfiles
    (gateway, PublicApi, Web), ingen for Basket/Catalog/Order/Inventory (C.1); gateway-Dockerfilen bygges ikke i CI
    (src/ApiGateway/README.md:456-459).
14. **Ingen IaC for den faktiske Azure-opsætning** – `infra/` og `azure.yaml` er originalens (kun Web, sidste commit 2023,
    D.2); de reelle App Services er oprettet manuelt (README.md:123-130).
15. Inventory kræver at App Service manuelt sættes til .NET 10-runtime (src/InventoryService.api/README.md:5) – ikke styret af kode.

### I.2 SDK/versions-uoverensstemmelser
16. `global.json:3` kræver SDK `10.0.100`, mens `CLAUDE.md` stadig siger ".NET 8 SDK ... ikke .NET 10" – forældet
    instruks (README.md:143 er opdateret til .NET 10).
17. Blandede TFM'er: Inventory + dets tests på `net10.0` (InventoryService.api.csproj:3), resten `net8.0`
    (Directory.Packages.props:4). Inventory bruger alligevel EF Core 8.0.2-pakker (Directory.Packages.props:44);
    integrationstests overstyrer `Microsoft.AspNetCore.Mvc.Testing` til 10.0.12
    (tests/IntegrationTests/InventoryService/InventoryService.IntegrationTests.csproj:8).
18. Workflows installerer flydende `10.0.x`/`8.0.x` (fx basket.yml:22) i stedet for at læse `global.json`
    (`global-json-file:` bruges ikke) – build kan ændre sig når nye patch-versioner udkommer.
19. `.devcontainer/devcontainer.json:5` bruger `mcr.microsoft.com/devcontainers/dotnet:8.0` – matcher ikke SDK 10-kravet.
    `.vscode/launch.json:13` peger kun på Web (net8.0).
20. Dockerfiles bygger med `sdk:10.0` men kører på `aspnet:8.0` (src/ApiGateway/Dockerfile:1/:17,
    src/Web/Dockerfile:10/:20, src/PublicApi/Dockerfile:3/:8) – OK for net8.0-projekter; ville fejle for Inventory (net10.0),
    som dog ikke har en Dockerfile.
21. `eShopOnWeb.sln:31` refererer den slettede `.github\workflows\dotnetcore.yml`.

### I.3 Hemmeligheder (se E.5 for fuld liste)
22. Committet SA-password i docker-compose.yml:23, src/Web/appsettings.Docker.json:3-4, src/PublicApi/appsettings.Docker.json:3-4 (original, lokal Docker).
23. Committet JWT-signeringsnøgle `JWT_SECRET_KEY` (src/ApplicationCore/Constants/AuthorizationConstants.cs:11) bruges som
    **fallback** når `Authentication:JwtSigningKey` ikke er sat (src/Infrastructure/Identity/JwtSigningKey.cs:23,
    src/PublicApi/Program.cs:64). Om nøglen er sat i Azure: **Ikke fundet**.
24. Demo-passwords i kode og README (AuthorizationConstants.cs:8, README.md:211-212).
25. Ukrypteret, udløbet Data Protection-nøgle committet (src/Web/key-768c1632-cf7b-41a9-bb7a-bff228ae8fba.xml:11-12), ubrugt.
26. Hardcodet RabbitMQ-fallback `amqp://guest:****@localhost:5672/` (Basket/Catalog/Order Program.cs, E.3) – hvis
    `RabbitMQ__Uri` mangler i Azure, forsøger servicen localhost og fejler ved første brug i stedet for ved opstart.
27. `.gitignore:38`/`:42` ignorerer `appsettings.Development.json`/`launchSettings.json`, men originalens filer er stadig tracked.
- Positivt: ingen Azure-, CloudAMQP- eller publish-profile-hemmeligheder fundet i git-historikken (E.5); secrets ligger i
  GitHub Secrets (6 stk., A.8) og App Service-indstillinger.

### I.4 Dokumentation
28. README.md:89-93 og :106-114 lister kun 3 App Services/3 workflows – mangler basket, inventory, gateway.
29. README.md:99-104 lister ikke Basket/Inventory-databaserne.
30. CatalogService' lokale DB hedder `OrderService.api.CatalogDb` (src/CatalogService.api/appsettings.json:3) – navnefejl.

---

## J. Bedste uddrag til eksamensslides (build/deploy)

1. **`.github/workflows/dotnet.yml:17-62` – CI vs. CD i ét workflow.** Viser build+test på både PR og push,
   publish/upload kun ved push (`if: github.event_name == 'push'`, :38/:41), og deploy-jobbet med
   `needs: build` + `if: github.event_name == 'push' && github.ref == 'refs/heads/main'` (:48-50). Kommentarerne
   "# CI: kører på både push og pull requests" (:18) og "# CD: kører kun hvis build + tests lykkedes, og kun ved push til main" (:47)
   er gode at vise direkte.
2. **`.github/workflows/inventory.yml:34-78` – test-gated deploy med fan-in.** Unit tests på ubuntu (:35-43) og
   integrationstests mod SQL Server LocalDB på windows (:54-62) kører parallelt; deploy kræver begge
   (`needs: [build, integration-tests]`, :65) og kun main (:66). Bedste eksempel på "test pyramide i pipelinen".
3. **`.github/workflows/gateway.yml:3-22` + `:67-84` – path filters (monorepo, én pipeline pr. service) og deploy-guard**
   `if: github.ref == 'refs/heads/main' && (github.event_name == 'push' || github.event_name == 'workflow_dispatch')` (:69).
   God til at forklare uafhængig deploy pr. microservice i et monorepo.
4. **`.github/workflows/basket.yml:15-43` – minimal build-once/deploy-once.** `upload-artifact` (:25-28) →
   `download-artifact` (:34-37) → `azure/webapps-deploy@v3` med publish profile (:39-43). Kort nok til én slide; kan
   samtidig bruges til at vise svaghederne (ingen test, intet `if:`).
5. **`src/ApiGateway/Dockerfile:1-26` – multi-stage Dockerfile.** SDK-stage med restore-cache-lag (:4-7 før :9),
   runtime-stage `aspnet:8.0` (:17), port 8080 (:20-21), non-root `USER app` (:24). Suppleres evt. med
   `docker-compose.rabbitmq.yml:1-17` (RabbitMQ med management-UI, volume og healthcheck).

Ekstra (til branch-strategi-slide): output fra `gh api .../rulesets/24163381` (B.4) – PR påkrævet med 1 review,
ingen force push/sletning, Copilot code review, men ingen required status checks.

---
Status: færdig (alle afsnit A–J udfyldt).
