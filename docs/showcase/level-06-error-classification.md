# Level 06: Error Handling — Deterministic Classifiers & Exception Hierarchy

## 1. `ResultRetryClassifier` & Error Invariants (`Level6ErrorHandling.cs`)
`ResultRetryClassifier` is the central deterministic classifier evaluated by retry and circuit breaker strategies:

```csharp
using System;
using System.Net.Sockets;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Result;

var classifier = ResultRetryClassifier.Instance;

// Runtime Exceptions:
classifier.ClassifyException(new SocketException(10054));     // -> RetryabilityDecision.Retry
classifier.ClassifyException(new TimeoutException());           // -> RetryabilityDecision.Retry
classifier.ClassifyException(new OperationCanceledException()); // -> RetryabilityDecision.DoNotRetry
classifier.ClassifyException(new ArgumentNullException());      // -> RetryabilityDecision.DoNotRetry

// Domain Error Objects:
classifier.ClassifyError(Error.Infrastructure("Db.Unavailable", "Connection failed")); // -> RetryabilityDecision.Retry
classifier.ClassifyError(Error.Domain("User.Inactive", "Account suspended"));          // -> RetryabilityDecision.DoNotRetry
classifier.ClassifyError(Error.Validation("Email.Invalid", "Invalid email format"));   // -> RetryabilityDecision.DoNotRetry
```

---

## 2. Framework Exception Hierarchy
All resilience exceptions derive cleanly from `ResilienceException`:

```mermaid
flowchart TD
    ResilienceException["ResilienceException (Base)"]
    ResilienceException --> CircuitBrokenException["CircuitBrokenException (Circuit Open)"]
    ResilienceException --> RateLimitRejectedException["RateLimitRejectedException (Quota Exceeded)"]
    ResilienceException --> ResilienceTimeoutException["ResilienceTimeoutException (Execution Timeout)"]
    ResilienceException --> ResiliencePolicyNotFoundException["ResiliencePolicyNotFoundException (Unregistered Policy)"]
    ResilienceException --> ResilienceConfigurationException["ResilienceConfigurationException (Invalid Strategy Options)"]
```

### Interception & Constructor Metadata
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Exceptions;

try
{
    await executor.ExecuteAsync("billing-policy", ct => ValueTask.CompletedTask);
}
catch (CircuitBrokenException ex)
{
    Console.WriteLine($"Circuit '{ex.PolicyName}' open; retry after {ex.RetryAfter?.TotalSeconds}s");
}
catch (RateLimitRejectedException ex)
{
    Console.WriteLine($"Rate limit exceeded for '{ex.PolicyName}'; retry after {ex.RetryAfter?.TotalSeconds}s");
}
catch (ResilienceTimeoutException ex)
{
    Console.WriteLine($"Timed out after {ex.Timeout.TotalMilliseconds}ms in '{ex.PolicyName}'");
}
catch (ResiliencePolicyNotFoundException ex)
{
    Console.WriteLine($"Policy '{ex.PolicyName}' was not registered");
}
catch (ResilienceConfigurationException ex)
{
    Console.WriteLine($"Invalid strategy configuration: {ex.Message}");
}
```
