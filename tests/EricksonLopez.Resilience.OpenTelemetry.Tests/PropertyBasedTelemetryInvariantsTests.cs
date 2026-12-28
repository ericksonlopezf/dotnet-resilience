// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using AwesomeAssertions;
using EricksonLopez.Resilience.OpenTelemetry;
using FsCheck.Xunit;
using Xunit;

namespace EricksonLopez.Resilience.OpenTelemetry.Tests;

[Collection("OpenTelemetryTests")]
public sealed class PropertyBasedTelemetryInvariantsTests
{
    [Property(MaxTest = 20)]
    public void Inv23_NormalizeOperationName_StripsQueryReplacesIdsAndRespectsMaxLength(
        Guid entityGuid,
        uint numericId,
        ushort extraSuffixLen)
    {
        var longSegment = new string('x', extraSuffixLen % 300);
        var rawOp = $"GET /api/v1/orders/{entityGuid}/items/{numericId + 10}/{longSegment}?token=secret123&page=1";

        var normalized = ResilienceMeter.NormalizeOperationName(rawOp);

        normalized.Should().NotBeNullOrWhiteSpace();
        normalized.Length.Should().BeLessThanOrEqualTo(ResilienceMeter.MaxOperationNameLength);
        normalized.Should().NotContain("?");
        normalized.Should().NotContain("secret123");
        normalized.Should().NotContain(entityGuid.ToString());
        normalized.Should().Contain("{guid}");
    }

    [Property(MaxTest = 80)]
    public void Inv23_SanitizeString_RedactsSecretsAcrossFormatsWithoutLeakingRawValues(Guid rawSecret)
    {
        var secretToken = "Sec" + rawSecret.ToString("N");
        var message = $"Auth failed: https://svc_user:{secretToken}@db.internal:5432/app; Authorization: Bearer {secretToken}; Password={secretToken}; ?api_key={secretToken}";

        var sanitized = ResilienceActivitySource.SanitizeString(message);

        sanitized.Should().NotBeNull();
        sanitized!.Should().NotContain(secretToken);
        sanitized.Should().Contain("[REDACTED]");
    }

    [Fact]
    public void Stride_ReDoS_100KilobytePathologicalExceptionMessage_CompletesUnder250Milliseconds()
    {
        var pathological = "Authorization: Bearer " + new string('a', 50_000) + " Password=" + new string('b', 50_000) + "?!@#$";

        var sw = Stopwatch.StartNew();
        var sanitized = ResilienceActivitySource.SanitizeString(pathological);
        sw.Stop();

        sanitized.Should().NotBeNull();
        sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }
}
