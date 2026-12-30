# SharpShift Inventory

SharpShift Inventory — small CLI to discover solutions/projects, evaluate frameworks, and produce a JSON inventory.

Features
- Discover solutions and projects under a folder.
- Normalize target frameworks (SDK and legacy).
- Evaluate projects using MSBuild when available (reflection-based) with XML fallback.
- Extract dependencies (PackageReference and Reference) including version, hint path, public key token, and additional metadata.
- Analyze NuGet package dependencies for deprecations and known vulnerabilities.

Recent changes (this commit)
- Dependency metadata is now preserved as structured fields:
  - `HintPath` (string) — captured for assembly references.
  - `PublicKeyToken` (string) — parsed from reference include when present.
  - `OtherMetadata` (Dictionary<string,string>) — key/value pairs for remaining metadata (e.g., `PrivateAssets`).
  - `Metadata` (string) remains for backward compatibility (concatenated `key=value` pairs).
- `ProjectInventory` now includes a `Dependencies` list so dependency details are serialized into `inventory.json`.
- Added a best-effort unit test (`ProjectEvaluatorTests`) that asserts MSBuild-evaluated item metadata keys when MSBuild is available; the test skips in environments without item entries.

How to run
- `dotnet build src/SharpShift.slnx`
- `dotnet test src/SharpShift.slnx`
- Run `dotnet run --project src/SharpShift -- scan <rootPath> [options]` to create an inventory. Scan requires a valid online license configuration; see Licensing below.

## Semantic code assessment

Run `dotnet run --project src/SharpShift -- assess-code <inventory-directory>` after creating `inventory.json`. The command writes `assessment-findings.json`; a nonzero exit code means assessment was incomplete, even if findings were written. `AssessForHttpWebRequestAsync` uses a text gate and Semantic Kernel to identify HTTP request APIs and emits file-level `AR001` findings.

For WCF, the command first lists C# projects whose project XML directly contains a `Reference` or `PackageReference` to `System.ServiceModel` or `System.ServiceModel.*`, including conditional references. It logs candidate paths, matching references, and associated solutions. It then uses source text clues to decide which candidate files to send to Semantic Kernel. A positive response emits one file-level `AR002` / `WCF` finding; shared files are assessed once and findings are not attributed to a particular project. `LineNumber` remains zero because the model does not supply a location. This rule does not assess VB or F#, CoreWCF, or WCF Data Services.

WCF source selection is a filesystem fallback, not MSBuild evaluation: it recursively includes C# files under the project directory, excluding `bin`, `obj`, reparse-point directories and nested project directories, and adds literal `Compile Include` paths (including linked files). It does not evaluate conditions, removes, imports, wildcards or properties. Unresolved explicit includes are logged as warnings and make the exit code nonzero; files can be over- or under-included. Missing literal includes and unreadable or malformed project files are errors. The project gate also misses references present only in imports, `packages.config`, transitive or implicit dependencies, and configuration-only WCF. The source gate can miss aliases, wrappers and other WCF APIs. A negative result is not proof of absence.

Both rules are model-based, not compiler-backed; responses can be inaccurate. Entire gated source files are sent to the configured `IChatCompletionService`; use only a provider authorized to receive the source and review its data-handling policies. The CLI uses `OpenAI:ModelId` (default `gpt-4o`) and retrieves the API key from Azure Key Vault using `KEY_VAULT_NAME` and `OpenAI:ApiKeySecretName` (default `openai-api-key`). Files must fit the model's context limit: provider failures, invalid responses and file errors are reported as assessment failures, not negative results; source is not silently truncated.

## Licensing

Inventory scans fail closed: without a valid license, active signed status, and a fresh server-issued token, discovery does not start. Offline scans are not supported. License failures return exit code `4`; invalid paths/options return `2`; unexpected scan failures return `3`.

### Signing keys

Use an ECDSA P-256 private key controlled by the issuer. Never commit or distribute the private key. The CLI trust anchor is embedded at build time in `src/SharpShift.Inventory.Core/Licensing/license-public-key.pem`; replace that template with the issuer's public PEM before producing a release build. This pins the key in the client binary rather than trusting a replaceable runtime setting. The server and issuer must use the matching private key.

For example, create a key pair outside the repository with OpenSSL, then produce the public PEM:

```powershell
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out issuer-private.pem
openssl pkey -in issuer-private.pem -pubout -out license-public-key.pem
```

Keep `issuer-private.pem` in a managed key vault or protected issuer environment. Configure the service to read it from a mounted secret file; do not copy it into the CLI or source tree. Replace the embedded public PEM and rebuild/release the CLI whenever the signing key rotates.

### License, status, and token flow

A license JSON document contains `licenseId`, `customerId`, `contractorId`, `issuedAt`, `expiresAt`, `scopes`, and a Base64 ECDSA signature. `contractorId` is a string for contractor-assisted purchases and JSON `null` for direct purchases. Both values are included in the signed payload. The current CLI requires the `inventory` scope. The issuer creates licenses and signed status files:

```powershell
dotnet run --project src/SharpShift.Inventory.Licensing.Issuer -- license <private-key.pem> <customer-id> <contractor-id> <expires-at-ISO-8601> <license.json>
dotnet run --project src/SharpShift.Inventory.Licensing.Issuer -- license-direct <private-key.pem> <customer-id> <expires-at-ISO-8601> <license.json>
dotnet run --project src/SharpShift.Inventory.Licensing.Issuer -- status <private-key.pem> <entries.json> <origin-one\status.json> <origin-two\status.json>
```

The status input is a JSON array of `{ "licenseId": "...", "revoked": false }` entries. The tool signs a status document that expires after one hour and writes the same signed document to each origin path. The verification endpoint returns `Cache-Control: public, max-age=3600`; configure the CDN origins/distribution to preserve the one-hour TTL. A scheduled publisher should publish to at least two CDN origins; clients try primary CDN, secondary CDN, then the verification endpoint, and accept only a fresh, correctly signed active status.

Before discovery the CLI requests a run token bound to the license ID and a fresh random run nonce. Tokens expire within five minutes. After scanning, the CLI hashes the inventory JSON and requests a detached server signature. The server returns a signed receipt binding the customer, license, nonce, and SHA-256 hash. The Redis-backed verification service atomically reserves each nonce and consumes its token on the first output-signature request, preventing token reuse across instances. Revocation is checked again before signing output. No repository contents or repository data are sent to the licensing service. The service receives signed license claims (including customer and contractor IDs) to validate eligibility and includes the customer ID in the signed output receipt; it logs only the license ID and outcome, and keeps the customer ID in Redis only until the run token is consumed or expires.

The inventory file is now an object containing `CustomerId`, `LicenseId`, `RunNonce`, `Inventory` (the solution array), and `Receipt`. The receipt signature covers the serialized `Inventory` array. SharpShift analysis/report readers accept both this signed format and legacy inventory arrays.

### Runtime configuration

Set these environment variables for the CLI:

- `Licensing__Enabled`: set to `false` to run the CLI without license validation or output signing. The setting defaults to `true`; the equivalent `appsettings.json` key is `Licensing:Enabled`.
- `SHARPSHIFT_LICENSE_FILE`: path to the customer license JSON.
- `SHARPSHIFT_LICENSE_STATUS_PRIMARY_URL`: HTTPS base URL for the primary CDN status origin.
- `SHARPSHIFT_LICENSE_STATUS_SECONDARY_URL`: HTTPS base URL for the secondary CDN status origin.
- `SHARPSHIFT_LICENSE_VERIFICATION_URL`: HTTPS base URL for the verification service.

When licensing is disabled, SharpShift does not read a license file, contact status or verification endpoints, authorize a run token, or sign inventory output. Scan results are written as the legacy plain inventory array instead of a `SignedInventoryDocument`. Analysis, reporting, and assessment continue to consume the same inventory data in either format. Disabled mode produces no licensing-backed authentication for the output and should only be used where that control is intentionally not required.

The client applies a three-second timeout to each request. URLs may use HTTP only for loopback development endpoints. The public verification key is not configurable at runtime; it is embedded in the binary.

Set these environment variables for each verification-service instance:

- `SHARPSHIFT_LICENSE_PUBLIC_KEY_PEM`: issuer public PEM.
- `SHARPSHIFT_LICENSE_SIGNING_KEY_PATH`: mounted path to the matching private PEM (use a managed secret mount in production).
- `SHARPSHIFT_LICENSE_STATUS_FILE`: path to the latest signed status document.
- `SHARPSHIFT_LICENSE_REDIS_CONNECTION`: shared Redis connection string used by all instances for atomic one-time nonce storage.
- `ASPNETCORE_URLS`: listener URL; terminate TLS at the service gateway/load balancer.

Run at least two service instances behind a redundant HTTPS gateway and use a highly available Redis deployment. Redis unavailability blocks token issuance/output signing rather than allowing offline use. The status-list publisher must refresh both CDN origins at least hourly. The self-hosted service, CDN, Redis, TLS gateway, and managed-key-vault deployment are operational resources and must be provisioned by the operator.

### Local development Redis

For local debugging, run Redis in Docker (Docker Desktop with Linux containers). The Debug build of the licensing server uses `localhost:6379`.

```powershell
docker run -d --name sharpshift-redis -p 127.0.0.1:6379:6379 redis:7
```

Verify that Redis responds (expected output: `PONG`) and that the port is reachable:

```powershell
docker exec sharpshift-redis redis-cli ping
Test-NetConnection 127.0.0.1 -Port 6379
```

After a restart of Docker or the machine, start the existing container with `docker start sharpshift-redis`.

This unauthenticated instance is bound to loopback for development only. Production requires a secured, highly available Redis deployment (for example, [Azure Managed Redis](https://learn.microsoft.com/en-us/azure/redis/quickstart-create-managed-redis)). In Debug builds, `Program.cs` overrides `SHARPSHIFT_LICENSE_REDIS_CONNECTION`; change that override to use a different endpoint.

This setup is for local testing, not production. Redis holds replay-protection state for your licensing service; losing that state can affect protection for outstanding tokens. Production needs an appropriately secured, highly available Redis deployment.
If you’d rather host it in Azure, Microsoft offers [Azure Managed Redis](https://learn.microsoft.com/en-us/azure/redis/quickstart-create-managed-redis). That requires networking and authentication configuration, and the Debug override in Program.cs would need to be removed or changed so the app can use its endpoint.

## Other notes
- MSBuild evaluation is best-effort; environments without MSBuild fall back to XML parsing.
- Dependency health checks are best-effort and non-fatal. Network/API failures are logged as warnings and do not stop analysis.
- Health checks currently target package dependencies with explicit versions. Dependencies without versions are not checked.
- External data sources include NuGet V3 and OSV; large scans may encounter external rate limits.
- Markdown and PDF reports contain a title, executive dashboard, action plan, estate analysis, and appendices for top findings, out-of-support frameworks, solutions, dependencies, and risks. Per-solution reports scope inventory and project metrics to that solution, but dependency and risk analysis remains estate-wide; the reports explicitly note this mixed scope.
- The report title currently uses the PDF's fixed placeholder client and author values (`My Client` and `Kerry Loynd`).
- Markdown replaces PDF charts with tables and does not reproduce page layout, page numbers, colors, or score bars. Table appearance depends on the Markdown renderer.
