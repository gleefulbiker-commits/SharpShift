# Licensing web service change plan

## Current state

The license issuer is a command-line application, but it does not have to run on the contractor's machine. It should run in an environment controlled by SharpShift because it requires the private signing key. Today, the contractor receives a signed license file.

The run token is already delivered through a web API: the CLI calls `POST /run-tokens` on `SharpShift.Inventory.Licensing.Server` before scanning. It also calls `POST /output-signatures` afterward. The missing piece is a web-based process for requesting, issuing, renewing, and delivering licenses.

## Proposed change plan

### 1. Add a licensing service and durable records

Extend the existing licensing server or add a separate issuance service. Keep the signing key exclusively in the service's protected environment.

Add a durable database for contractors, clients, initiatives, entitlements, licenses, and renewal history. Redis should remain the short-lived run-token replay store, not the eligibility ledger.

The service should:

- Identify the contractor's first SharpShift initiative and grant its initial license at no charge.
- Enforce a 90-day expiration on every issued license.
- Renew licenses for the same initiative at no charge, without granting another free initiative.
- Make first-initiative assignment and issuance safe against concurrent requests and retries.
- Leave pricing for initial licenses on later initiatives as a configurable business decision.

### 2. Add authenticated license APIs

Provide endpoints for a contractor to request or retrieve a license for an approved initiative and request or receive a renewal. Provide separately authorized administrative operations for approvals, corrections, and revocations.

Authenticate users, derive the contractor identity from their authenticated account, and verify authorization for the selected initiative. Do not trust a caller-supplied contractor ID or allow callers to choose their own expiry or entitlement.

Extract the existing signing logic from `src\SharpShift.Inventory.Licensing.Issuer\Program.cs` into reusable service code. Preserve the current signed license format initially so existing clients can continue to validate licenses. The issuer CLI can remain an operator-only tool during migration, or be retired later.

### 3. Automate status publication

Generate signed status documents from the authoritative license records rather than a manually maintained input file. Publish them to the two status origins and the verification service, with retries and monitoring.

A newly issued or renewed license should not be presented as ready until it is active at the verification service and usable through the documented status flow. Plan for partial publication failures, CDN caching, revocation, and overlap between the old and renewed licenses.

### 4. Update the contractor experience

Add a sign-in and initiative-selection flow to SharpShift. The CLI should retrieve the signed license from the service, validate it using the existing embedded public key, and securely cache it if a local copy is needed. It should obtain or select a renewed license when available and give actionable errors if authentication, issuance, or renewal fails.

This removes the need for the contractor to run the issuer or handle the private key. The existing license-file workflow can remain temporarily for compatibility.

### 5. Retain and harden the run-token API

Continue using `POST /run-tokens`; it already returns a signed token bound to the license and a random run nonce. Preserve the five-minute maximum lifetime, one-time nonce reservation, output-signature API, and fail-closed behavior.

As part of the service design, decide whether to require an authenticated contractor session for token issuance in addition to the signed license. If so, bind authorization to the license's contractor and initiative while retaining the existing token and receipt checks. Inventory contents should remain local; only the existing output hash needs to be sent for signing.

### 6. Test and roll out

Test the complete path: first-initiative eligibility, 90-day issuance, free renewal, duplicate and concurrent requests, authorization failures, status propagation, revocation, expired licenses, replay rejection, and existing-client compatibility. Deploy the service and its database, protected signing key, Redis, and status publishing infrastructure before transitioning contractors.

## Remaining limitation

Recording an initiative in the service does not prove that the repositories scanned belong to it. Stronger technical project binding would require a separate design and privacy decision; the initial plan relies on contractual and administrative controls.
