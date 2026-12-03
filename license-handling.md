# License handling plan

## Policy

- An independent contractor's first SharpShift client migration initiative receives a no-charge license.
- All licenses must be renewed after 90 days. Renewals are at no cost, including renewals for later initiatives.
- Define an initiative as a client migration engagement, not a single scan or Visual Studio project. Repeated scans and multiple solutions within the approved initiative are permitted during the license term.
- Whether the initial license for a later initiative is charged, and its pricing, remain to be decided.

## Current implementation

The existing issuer creates a signed inventory license containing a customer ID, contractor ID, issue and expiration times, and scope. No price field is needed for a no-charge license. Scans require a valid license, fresh active signed status, and an online run token. Run tokens are per run, so a valid license permits repeated scans.

The license and run-token request do not identify a migration initiative. The customer ID is a signed claim, not proof of what was scanned; therefore, the current implementation cannot technically restrict use to the approved client or initiative. The Redis replay store provides temporary nonce protection, not a durable issuance or eligibility history.

## Request and approval process

Start with a manual, approval-based process backed by a durable, access-restricted administrative ledger.

1. **Collect the request.** Provide a request form or support email address. Ask for the requester's name, business email and organization; whether they are an independent contractor acting for a client or a direct client; the client organization and an authorized contact where appropriate; a brief initiative description and intended start date; and whether this is an initial license, renewal, replacement or correction. Do not request source code, repositories or scan results. Explain that repeated scans and multiple solutions within the approved initiative are permitted during the term.
2. **Verify and register.** Verify the requester's identity and authority and assess independent-contractor eligibility against a documented definition. Match the contractor and client to existing records, resolve aliases and duplicates, reuse or assign stable contractor and client IDs, and assign an initiative ID. Review available history to determine whether this is the contractor's first SharpShift client migration initiative. Record the evidence and decision in the ledger. Route uncertain history for review and provide a correction and appeal contact. Expiration, renewal and replacement must not reset the first-initiative entitlement.
3. **Decide and communicate.** The first eligible contractor initiative receives an initial license at no charge; renewals for all approved initiatives are also free. Refer initial licenses for later initiatives for a commercial decision because pricing remains undecided. Route direct client requests for a policy decision rather than assuming the contractor offer applies. The issuer supports direct-purchase licenses with no contractor ID, but issuance does not itself determine eligibility or pricing. Send the approved client and initiative description, term, applicable price or no-charge decision, and written terms to the requester, and obtain acceptance before issuance. Explain that the initiative restriction is contractual and administrative, not technically enforced.

## Generate and activate the license

An authorized operator generates the purchaser's signed license JSON using the issuer in this repository; there is no separate license file to download. Before issuance, reserve the approval in the ledger and prevent concurrent operators from consuming the same first-initiative entitlement. Record the issuance attempt and retain the same initiative association when retrying failures.

The issuer needs an ECDSA P-256 private key matching the public key embedded in the purchaser's SharpShift build and configured for the verification service. Keep the private key in a managed key vault or protected issuer environment; never commit or distribute it. The [README](README.md) describes key generation, build-time trust configuration and the required online infrastructure. If these are not established, they must be set up before a working production license can be issued.

From the repository root in PowerShell, replace the example paths and IDs with the approved values:

```powershell
$expires = (Get-Date).ToUniversalTime().AddDays(90).ToString("o")

dotnet run --project .\SharpShift.Inventory.Licensing.Issuer -- license `
  "C:\secure\issuer-private.pem" `
  "client-123" `
  "contractor-456" `
  $expires `
  "C:\secure\client-123-license.json"
```

For an approved direct purchase, use `license-direct`; its signed license contains `contractorId: null`:

```powershell
dotnet run --project .\SharpShift.Inventory.Licensing.Issuer -- license-direct `
  "C:\secure\issuer-private.pem" `
  "client-123" `
  $expires `
  "C:\secure\client-123-direct-license.json"
```

The last argument is the license file to send. The issuer assigns a new license ID and issue time, uses the `inventory` scope, and signs the JSON. Because the example calculates expiration immediately before the issuer records the issue time, the term will be slightly less than 90 days; inspect the resulting timestamps when exact term requirements matter. Record the license ID, initiative, issue and expiration times, commercial decision, operator and outcome in the ledger. Treat the signed IDs and license file as customer-associated information.

The JSON alone does not enable scanning. Before delivery:

1. Add the new license ID as an active entry (`"revoked": false`) to the authoritative status input, preserving all existing entries.
2. Run the issuer's `status` command with the protected private key, the complete status input JSON and paths for both origins, as described in the README. Make the current signed document available to the verification service as well.
3. Confirm propagation, active status and run-token issuance before marking the license ready for delivery. Record and resolve publication failures rather than treating an undelivered license as complete. Continue the scheduled status refresh: signed status documents expire after one hour, so a one-time publication is insufficient.

## Delivery and ongoing operation

Deliver the JSON over an appropriate authenticated channel, together with the approved client and initiative, expiration date, written use terms, renewal instructions and support contact. Include instructions to set `SHARPSHIFT_LICENSE_FILE` to the file path and configure `SHARPSHIFT_LICENSE_STATUS_PRIMARY_URL`, `SHARPSHIFT_LICENSE_STATUS_SECONDARY_URL` and `SHARPSHIFT_LICENSE_VERIFICATION_URL`. Explain that scans require network access and provide a short validation procedure. Record delivery and, where possible, confirmation that the recipient can scan. Never send the private key.

Send renewal reminders before expiration, confirm the engagement and issue a new 90-day license at no charge. Link it to the same initiative and activate it before the old license expires; schedule close enough to expiration to limit lost time while allowing for propagation and troubleshooting. Verify replacement requests, link replacements to the existing initiative, and consider revoking the old license when appropriate, such as after delivery to the wrong recipient. For revocation, update the authoritative status, republish and verify propagation, record the reason, and notify the affected parties while allowing for status freshness and caching.

Assign owners for the ledger, approvals, signing-key access, status publishing, monitoring and support. Keep the first-initiative decision separate from scan authorization and preserve existing license compatibility.

## Rollout plan

1. **Register and approve the initiative.** Assign stable internal IDs to the contractor, client, and initiative. Verify independent-contractor eligibility and check available historical records to determine the contractor's first SharpShift initiative. Record that initiative in a durable, restricted administrative ledger. A license expiration, renewal, or replacement must not reset the entitlement.
2. **Issue the initial license.** Use the existing issuer to create a signed license with the client and contractor IDs, the inventory scope, and an expiration 90 days after issuance. Record the initiative, license ID, term, and whether the initial license was free in the ledger. Add the license ID as active to the status source, publish fresh signed status documents to both origins, and make the current document available to the verification service. Confirm propagation before delivery.
3. **Renew every license at no charge.** Before expiration, issue a new signed license for the same contractor, client, and initiative, with a new 90-day term. Link it to the original initiative in the ledger; renewal must not create or consume another first-initiative entitlement. Publish and verify the new license's active status before the old license expires. Because early issuance starts the new term early, schedule renewal close to expiration while allowing time for status propagation.
4. **Operate the offer.** Deliver the license and configuration instructions, provide written terms limiting use to the approved initiative, and handle revocation, replacements, and support through the existing status and issuance processes. Establish a correction and appeal process for duplicate or mistaken records. Refresh signed status documents as described in the README.
5. **Automate when warranted.** Add authenticated enrollment and an authoritative entitlement and renewal store with atomic first-initiative assignment, safe retries, renewal reminders, and auditable issuance. Replacement licenses should refer to the existing entitlement. Keep commercial eligibility separate from scan authorization and preserve existing license compatibility unless a versioned change is required.
6. **Validate before rollout.** Test first-initiative assignment, historical and duplicate cases, concurrent requests, replacement licenses, no-charge renewals for first and later initiatives, status propagation, expiration, revocation, and repeated scans. Confirm that existing licenses and fail-closed authorization continue to work.

The initial approach relies on administrative and contractual controls rather than technical enforcement of the initiative boundary.
