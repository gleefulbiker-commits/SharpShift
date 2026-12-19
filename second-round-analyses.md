# Second-Round Analyses and Modernization Planning

## Goal

Add an optional planning phase that builds on SharpShift Inventory's existing project and dependency analysis. The phase will use standard and user-defined prompts with Copilot to assess modernization opportunities and produce evidence-backed recommendations for human review. It will not automatically change application code or infrastructure.

The existing inventory discovers solutions and projects, evaluates frameworks, extracts dependencies, and checks explicitly versioned NuGet packages for deprecations and known vulnerabilities. Existing Markdown and PDF reports provide inventory, analysis, and risk information. The new phase should reuse these capabilities rather than duplicate them. Existing per-solution reports currently include estate-wide dependency and risk analysis; new planning findings must identify their actual scope and must not imply that estate-wide findings are solution-specific.

## Proposed workflow

1. Run or load an inventory and existing analysis.
2. Select the estate, solutions, or projects to assess, the target platform if known, and the analysis tracks to run.
3. Gather relevant inventory data, project relationships, configuration, selected source files, and other available evidence. Record what could not be collected.
4. Review the intended context and explicitly authorize any information sent to Copilot.
5. Run selected standard prompts and, optionally, ad hoc or saved prompts against the selected evidence.
6. Validate and store structured findings, recommendations, assumptions, and limitations.
7. Review and annotate the results, then generate combined and per-solution reports with clearly identified scope.

## Core analysis tracks

| Track | Questions and expected outcomes |
|---|---|
| Architecture | Describe major components and relationships; identify evidence of coupling, layering concerns, and modernization barriers; suggest changes that should be coordinated. |
| Code quality | Identify evidence-backed maintainability, testability, and consistency concerns; recommend improvements that reduce modernization risk. |
| Legacy dependency modernization | Identify old, deprecated, or unsupported dependencies; assess upgrade and replacement options, compatibility, migration work, licensing considerations, and verification needed. |

For dependencies, distinguish confirmed deprecation and vulnerability data from Copilot-generated recommendations. A package's age alone does not establish that it is unsupported or requires replacement. Where reliable information is unavailable, state that explicitly rather than presenting a proposed replacement as verified.

## Additional high-value analyses

| Priority | Analysis | Planning value |
|---|---|---|
| High | Target-platform compatibility | Identify APIs, project types, configuration, and platform-specific dependencies that may block a move to a chosen .NET version or operating system. Produce a blocker list and possible migration paths. |
| High | Test readiness and characterization | Identify apparent gaps in automated tests around critical or difficult-to-change areas. Recommend characterization tests and a validation strategy before modernization. |
| High | Migration sequencing and impact | Map project and solution dependencies, identify shared components and likely change ripple effects, and propose migration waves and prerequisites. |
| High | Build and deployment readiness | Assess build scripts, CI/CD definitions, installers, and environment assumptions for obstacles to repeatable builds and deployment on the target platform. |
| High | Configuration and operational dependencies | Identify external services, configuration sources, scheduled tasks, file paths, and infrastructure assumptions that a code-focused migration could miss. Flag details requiring confirmation. |
| High, when selected | Optional on-premises-to-cloud readiness | Assess hosting options, infrastructure dependencies, network connectivity, identity, data residency, operational responsibilities, migration approaches, and indicative cost drivers. Compare practical options and identify prerequisites, risks, and rollback considerations. |
| Medium | Security modernization | Identify potential use of obsolete cryptography, authentication patterns, insecure protocols, or risky configuration and recommend focused follow-up reviews. This complements existing dependency vulnerability checks and is not a substitute for a security assessment. |
| Medium | Data and integration compatibility | Identify apparent database access, schemas, serialization formats, and external API contracts. Flag changes that might break consumers or require data migration and rollback planning. |
| Medium | Performance and scalability risks | Identify evidence of potentially expensive operations or scaling constraints and propose benchmarks and profiling targets. Do not claim performance problems without measurement. |
| Medium | Observability and supportability | Review logging, diagnostics, health checks, and error handling; recommend improvements needed to operate and troubleshoot the modernized application. |
| Medium | Licensing and third-party constraints | Flag dependencies and components whose licenses, distribution terms, or commercial support need review before replacement or redistribution. Treat conclusions as review items, not legal determinations. |

Prioritize the first five additional analyses for an initial planning release: they help establish whether migration is feasible, what must happen first, and how to verify behavior. Include cloud readiness when selected. Move security or data-contract analysis into the initial release when the assessed application's risks warrant it.

## Optional cloud migration assessment

Cloud migration is an explicit choice, not a default outcome. When selected, allow users to specify a target provider if known, business and technical constraints, and relevant deployment and operating requirements. Consider remaining on premises and hybrid deployment alongside cloud options; do not assume cloud is necessarily the best choice.

Recommendations should distinguish observed facts from assumptions and identify missing infrastructure or operational information. Cost estimates should be labeled as indicative and include their assumptions and the need for provider-specific validation. Data residency, connectivity, identity, security, migration sequencing, testing, cutover, and rollback require explicit consideration.

## Copilot integration and safeguards

- First verify the supported Copilot integration mechanisms, authentication, licensing, deployment options, and applicable data-handling constraints for SharpShift. Select an approach only after that discovery.
- Define an integration boundary so the planning workflow is not unnecessarily coupled to one mechanism.
- Send bounded, relevant context rather than an entire repository by default. Allow users to inspect the scope and explicitly authorize external transmission.
- Treat repository contents and user-supplied prompts as untrusted input. Protect instructions, handle sensitive data according to the selected integration's capabilities and policy, and avoid sending secrets.
- Validate the shape of generated results. Clearly surface missing evidence, incomplete analysis, service failures, and output-validation errors; do not report an unsuccessful analysis as a clean result.
- Record enough provenance to reproduce or explain results, including the selected scope, evidence references, prompt and version, and analysis time. Distinguish deterministic findings from Copilot-generated hypotheses.

## Standard and ad hoc prompts

Provide versioned standard prompts for each analysis track. Users should also be able to run ad hoc prompts against a selected solution, project, or evidence set and save useful prompts for later use.

The prompt library should support naming, editing, reusing, and deleting saved prompts. Record which prompt and version produced each result. Keep prompts separate from results; do not silently send saved prompts or repository contents. Define and document where prompts are stored, who can access them, and whether prompts are personal, shared, or both.

## Structured results and reports

Define a structured, versioned result format suitable for storage and for existing Markdown and PDF report generation. Findings and recommendations should include, where applicable:

- Analysis track, scope, title, description, and status.
- Supporting evidence and references to relevant files, projects, or other sources.
- Recommended actions, rationale, prerequisites, and relative priority.
- Estimated effort and risk, explicitly labeled as estimates.
- Confidence, assumptions, limitations, and items requiring human verification.
- Provenance, including prompt identity and version.

Reports should provide an executive summary, a prioritized modernization backlog, detailed evidence, and analysis limitations. Combined and per-solution reports must clearly identify each finding's scope and avoid attributing estate-wide findings to a specific solution without evidence.

Allow users to review, accept, dismiss, or annotate recommendations. Retain those decisions across regenerated results where findings can be matched reliably; otherwise surface the uncertainty rather than attaching a decision to the wrong finding.

## Delivery phases

1. **Discovery and design:** Confirm Copilot integration options, data-handling constraints, prompt-sharing requirements, target users, and the structured result format. Define the initial evidence and analysis scope.
2. **Planning foundation:** Add the optional workflow, bounded evidence selection and authorization, standard prompt mechanism, integration boundary, structured results, and explicit error reporting.
3. **Analysis and reporting:** Implement the core tracks and prioritized additional analyses. Extend Markdown and PDF reporting with scoped findings, evidence, limitations, and a modernization backlog. Include optional cloud readiness when selected.
4. **Prompt library and review:** Add saved ad hoc prompts, documented storage and sharing, and recommendation review and annotation.
5. **Validation and rollout:** Test with representative legacy solutions and missing-evidence or service-failure scenarios. Assess whether findings are evidence-backed and actionable, document limitations, and introduce the feature behind explicit opt-in.

## Open decisions

- Which supported Copilot integration and authentication model meet SharpShift's deployment, licensing, and privacy requirements?
- Should saved prompts be personal, repository-shared, or support both, and what storage and access controls are appropriate?
- Which target platforms and analysis tracks are required in the first release?
- What evidence can be collected and transmitted, and how will users review and authorize it?
- Where should structured results and review decisions be stored, and how long should they be retained?
- What criteria will be used to match findings across runs and to evaluate the quality and usefulness of recommendations?
