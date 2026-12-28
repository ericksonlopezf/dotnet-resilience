# Security Policy

## Supported Versions

We provide security updates and patches for the following versions of `EricksonLopez.Resilience`:

| Version | Supported | Target Frameworks | Notes |
|---|:---:|---|---|
| `3.0.x` | :white_check_mark: | `.NET 10.0 LTS` (`net10.0`) | Current active release line. |
| `2.0.x` | :warning: | `.NET 8.0` (`net8.0`), `.NET 9.0` (`net9.0`), `.NET 10.0` (`net10.0`) | Maintenance mode (critical security fixes only). |
| `< 2.0.0` | :x: | Legacy / Pre-release | Not supported. |

---

## Reporting a Vulnerability

If you discover a security vulnerability within `EricksonLopez.Resilience`, please follow these steps:

1. **Do NOT disclose the issue publicly** (do not open public GitHub issues or discussions).
2. Send a detailed report directly via email to: [ericksonlopezf@gmail.com](mailto:ericksonlopezf@gmail.com).
3. Include the following details in your report:
   - Package name and version.
   - Type of vulnerability (e.g. denial of service, resource exhaustion, sensitive data exposure).
   - Step-by-step instructions or minimal reproducible proof-of-concept.
   - Any proposed mitigations or workarounds.

### Response Timeline
- **Initial Acknowledgement**: Within 48 hours.
- **Vulnerability Assessment & Triage**: Within 5 business days.
- **Patch Release & Advisory Publication**: Coordinated with the reporter upon resolution.

---

## Supply Chain Security

1. **Strong Name Identity**: All published assemblies are strongly named using `EricksonLopez.snk` for assembly identity stability on .NET runtimes; cryptographic supply-chain provenance is enforced via Sigstore build attestations and NuGet OIDC Trusted Publishing.
2. **Deterministic Builds & SourceLink**: Builds use `ContinuousIntegrationBuild=true` in CI, `PublishRepositoryUrl=true`, `EmbedUntrackedSources=true`, and `IncludeSymbols=true` (`.snupkg` format) to embed source maps and emit symbol packages mapped to exact Git commit SHAs.
3. **NuGet OIDC Trusted Publishing**: Packages are published via `publish.yml` using OpenID Connect (OIDC) authentication (`NuGet/login` pinned by full commit SHA with `id-token: write` permission), eliminating static, long-lived API keys from CI secrets.
4. **Sigstore Provenance Attestation**: Published packages are attested with cryptographically verifiable build provenance generated via `actions/attest-build-provenance` (`attestations: write`), guaranteeing that packages originated from this official repository workflow run.
5. **NuGet Vulnerability Audit**: Direct and transitive dependency vulnerability scanning (`<NuGetAuditMode>all</NuGetAuditMode>`, `<NuGetAuditLevel>low</NuGetAuditLevel>`) flags known CVEs at restore and build time without suppressing `NU1901`–`NU1904`.

---

## Security Architecture & Boundaries

1. **Thread Safety**: All pipeline registries (`ResiliencePipelineRegistry`, `ResiliencePolicyRegistry`) and execution engines are thread-safe and safe for high-concurrency multi-threaded environments.
2. **Context & State Isolation**: `ResilienceContext` instances carry transient metadata and cancellation tokens. Pooled `Polly.ResilienceContext` instances clear properties upon return, preventing cross-tenant metadata bleed.
3. **Secret & PII Redaction**: `ResilienceActivitySource` defaults `EnrichWithPayload = false` and applies AOT-safe source-generated regex redaction (`SanitizeString` with bounded match timeouts) across exception messages, stack traces, and opt-in payloads. `ResilienceMeter` enforces bounded cardinality and never emits `CorrelationId` on metric dimensions.
4. **Denial of Service Prevention**:
   - `RateLimiterStrategy` provides deterministic request shedding under saturation.
   - `TimeoutStrategy` guarantees execution timeouts across distributed calls.
   - `CircuitBreakerStrategy` protects upstream and downstream services from cascading collapse.
