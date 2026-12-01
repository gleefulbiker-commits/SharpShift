# License handling plan

## Policy

- An independent contractor's first SharpShift client migration initiative receives a no-charge license.
- All licenses must be renewed after 90 days. Renewals are at no cost, including renewals for later initiatives.
- Define an initiative as a client migration engagement, not a single scan or Visual Studio project. Repeated scans and multiple solutions within the approved initiative are permitted during the license term.
- Whether the initial license for a later initiative is charged, and its pricing, remain to be decided.

## Current implementation

The existing issuer creates a signed inventory license containing a customer ID, contractor ID, issue and expiration times, and scope. No price field is needed for a no-charge license. Scans require a valid license, fresh active signed status, and an online run token. Run tokens are per run, so a valid license permits repeated scans.

The license and run-token request do not identify a migration initiative. The customer ID is a signed claim, not proof of what was scanned; therefore, the current implementation cannot technically restrict use to the approved client or initiative. The Redis replay store provides temporary nonce protection, not a durable issuance or eligibility history.

## Rollout plan

1. **Register and approve the initiative.** Assign stable internal IDs to the contractor, client, and initiative. Verify independent-contractor eligibility and check available historical records to determine the contractor's first SharpShift initiative. Record that initiative in a durable, restricted administrative ledger. A license expiration, renewal, or replacement must not reset the entitlement.
2. **Issue the initial license.** Use the existing issuer to create a signed license with the client and contractor IDs, the inventory scope, and an expiration 90 days after issuance. Record the initiative, license ID, term, and whether the initial license was free in the ledger. Add the license ID as active to the status source, publish fresh signed status documents to both origins, and make the current document available to the verification service. Confirm propagation before delivery.
3. **Renew every license at no charge.** Before expiration, issue a new signed license for the same contractor, client, and initiative, with a new 90-day term. Link it to the original initiative in the ledger; renewal must not create or consume another first-initiative entitlement. Publish and verify the new license's active status before the old license expires. Because early issuance starts the new term early, schedule renewal close to expiration while allowing time for status propagation.
4. **Operate the offer.** Deliver the license and configuration instructions, provide written terms limiting use to the approved initiative, and handle revocation, replacements, and support through the existing status and issuance processes. Establish a correction and appeal process for duplicate or mistaken records. Refresh signed status documents as described in the README.
5. **Automate when warranted.** Add authenticated enrollment and an authoritative entitlement and renewal store with atomic first-initiative assignment, safe retries, renewal reminders, and auditable issuance. Replacement licenses should refer to the existing entitlement. Keep commercial eligibility separate from scan authorization and preserve existing license compatibility unless a versioned change is required.
6. **Validate before rollout.** Test first-initiative assignment, historical and duplicate cases, concurrent requests, replacement licenses, no-charge renewals for first and later initiatives, status propagation, expiration, revocation, and repeated scans. Confirm that existing licenses and fail-closed authorization continue to work.

The initial approach relies on administrative and contractual controls rather than technical enforcement of the initiative boundary.
