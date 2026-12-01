using SolusAgent.Api.Usage;
using SolusAgent.Tools.Api;

namespace SolusAgent.Runtime.Api.Providers;

/// <summary>Accepted or content-free unsuccessful exchange outcomes.</summary>
public enum ProviderOutcome
{
    /// <summary>Associated bounded response accepted.</summary>
    Succeeded,
    /// <summary>Admission or candidate response rejected.</summary>
    Rejected,
    /// <summary>Requested cancellation observed before acceptance.</summary>
    Cancelled,
    /// <summary>Provider failed.</summary>
    Failed,
}

/// <summary>Ordinary diagnostics containing only correlations and closed numeric/classification metadata.</summary>
public sealed record ProviderDiagnostic(Guid ExecutionId, Guid LogicalCallId, Guid PhysicalAttemptId, int AttemptNumber,
    ProviderOutcome Outcome, ProviderError Error, DispatchExposure Exposure, UsageCompleteness UsageCompleteness, int AcceptedToolCalls,
    ProviderRetryKind? RetryKind = null, TimeSpan? RetryAfter = null)
{
    /// <summary>Preserves the original positional constructor and Deconstruct signature.</summary>
    public ProviderDiagnostic(Guid executionId, Guid logicalCallId, Guid physicalAttemptId, int attemptNumber,
        ProviderOutcome outcome, ProviderError error, DispatchExposure exposure, UsageCompleteness usageCompleteness,
        int acceptedToolCalls, ProviderRetryKind? retryKind, TimeSpan? retryAfter, ProviderLimitKind limitKind)
        : this(executionId, logicalCallId, physicalAttemptId, attemptNumber, outcome, error, exposure, usageCompleteness,
            acceptedToolCalls, retryKind, retryAfter, limitKind, ProviderResponseRejectionKind.Unknown) { }

    /// <summary>Constructs ordinary diagnostics with an optional closed invalid response origin.</summary>
    [System.Text.Json.Serialization.JsonConstructor]
    public ProviderDiagnostic(Guid executionId, Guid logicalCallId, Guid physicalAttemptId, int attemptNumber,
        ProviderOutcome outcome, ProviderError error, DispatchExposure exposure, UsageCompleteness usageCompleteness,
        int acceptedToolCalls, ProviderRetryKind? retryKind, TimeSpan? retryAfter, ProviderLimitKind limitKind,
        ProviderResponseRejectionKind responseRejectionKind)
        : this(executionId, logicalCallId, physicalAttemptId, attemptNumber, outcome, error, exposure, usageCompleteness,
            acceptedToolCalls, retryKind, retryAfter)
    {
        if (!Enum.IsDefined(limitKind) || (limitKind != ProviderLimitKind.Unknown && error != ProviderError.LimitExceeded))
            throw new ArgumentOutOfRangeException(nameof(limitKind));
        if (!Enum.IsDefined(responseRejectionKind) ||
            (responseRejectionKind != ProviderResponseRejectionKind.Unknown &&
                (error != ProviderError.InvalidResponse || outcome != ProviderOutcome.Rejected)))
            throw new ArgumentOutOfRangeException(nameof(responseRejectionKind));
        LimitKind = limitKind;
        ResponseRejectionKind = responseRejectionKind;
    }
    /// <summary>Gets an authored closed limit kind, or Unknown when absent.</summary>
    public ProviderLimitKind LimitKind { get; }
    /// <summary>Gets the closed invalid response origin, if established.</summary>
    public ProviderResponseRejectionKind ResponseRejectionKind { get; }
}

/// <summary>Exchange result retaining usage independently of payload acceptance.</summary>
public sealed class ProviderExchangeResult
{
    internal ProviderExchangeResult(ProviderScope scope, ProviderOutcome outcome, ProviderError error, UsageAttemptObservation observation, ProviderResponse? response = null,
        ProviderRetry? retry = null) : this(scope, outcome, error, observation, response, retry, ProviderLimitKind.Unknown) { }
    internal ProviderExchangeResult(ProviderScope scope, ProviderOutcome outcome, ProviderError error,
        UsageAttemptObservation observation, ProviderResponse? response, ProviderRetry? retry, ProviderLimitKind limitKind,
        ProviderResponseRejectionKind responseRejectionKind = ProviderResponseRejectionKind.Unknown)
    {
        ProviderBoundary.Require(Enum.IsDefined(outcome) && Enum.IsDefined(error)
            && (outcome == ProviderOutcome.Succeeded ? error == ProviderError.None && response is { Accepted: true }
                : error != ProviderError.None && response is null)
            && (outcome != ProviderOutcome.Failed || error == ProviderError.ProviderFailed)
            && (outcome != ProviderOutcome.Cancelled || error == ProviderError.Cancelled)
            && (retry is null || outcome == ProviderOutcome.Failed && error == ProviderError.ProviderFailed), ProviderError.InvalidResponse);
        ProviderBoundary.Require(Enum.IsDefined(limitKind) && (limitKind == ProviderLimitKind.Unknown || error == ProviderError.LimitExceeded), ProviderError.InvalidResponse);
        Scope = scope; Outcome = outcome; Error = error; Observation = observation; Response = response; Retry = retry; LimitKind = limitKind;
        Diagnostic = new(observation.ExecutionId, observation.LogicalCallId, observation.PhysicalAttemptId, observation.AttemptNumber,
            outcome, error, observation.Exposure, observation.Usage.Completeness, response?.Calls.Count ?? 0, retry?.Kind, retry?.RetryAfter, limitKind,
            responseRejectionKind);
    }
    /// <summary>Gets restricted request provider/model association, including for payload-free failures.</summary>
    public ProviderScope Scope { get; }
    /// <summary>Gets the normalized outcome.</summary>
    public ProviderOutcome Outcome { get; }
    /// <summary>Gets content-free error classification.</summary>
    public ProviderError Error { get; }
    /// <summary>Gets an authored closed limit kind, or Unknown when absent.</summary>
    public ProviderLimitKind LimitKind { get; }
    /// <summary>Gets the closed invalid response origin, if established.</summary>
    public ProviderResponseRejectionKind ResponseRejectionKind => Diagnostic.ResponseRejectionKind;
    /// <summary>Gets captured usage/exposure even after later failure.</summary>
    public UsageAttemptObservation Observation { get; }
    /// <summary>Gets restricted accepted data only on success.</summary>
    public ProviderResponse? Response { get; }
    /// <summary>Gets positive classified failure evidence, never automatic retry or replay authority.</summary>
    public ProviderRetry? Retry { get; }
    /// <summary>Gets the explicitly ordinary diagnostic surface.</summary>
    public ProviderDiagnostic Diagnostic { get; }
    /// <summary>Validates forwarded observation association and accepted payload against the actual consumer request.</summary>
    public void ValidateFor(ProviderRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var attempt = request.Attempt;
        ProviderBoundary.Require(Scope.Matches(request.Scope) && Observation.ExecutionId == attempt.ExecutionId && Observation.LogicalCallId == attempt.LogicalCallId
            && Observation.PhysicalAttemptId == attempt.PhysicalAttemptId && Observation.AttemptNumber == attempt.AttemptNumber,
            ProviderError.InvalidAssociation);
        Response?.ValidateFor(request);
    }
    /// <summary>Returns only the type name.</summary>
    public override string ToString() => nameof(ProviderExchangeResult);
}

/// <summary>Per-exchange capture closed on every return/throw; never carries text or replay material.</summary>
public sealed class ProviderObservation
{
    private readonly object gate = new();
    private DispatchExposure exposure = DispatchExposure.Unknown;
    private UsageObservation usage = new();
    private UsageAccounting? accounting;
    private bool captured;
    private bool closed;
    private bool started;
    private UsageAttemptObservation? sealedObservation;
    internal ProviderObservation(ProviderAttempt attempt) => Attempt = attempt;
    /// <summary>Gets immutable request-owned correlation.</summary>
    public ProviderAttempt Attempt { get; }
    /// <summary>Gets whether a valid usage/accounting capture was made, including an explicitly unavailable capture.</summary>
    public bool HasCapturedUsage { get { lock (gate) return captured; } }
    /// <summary>Reports dispatch knowledge without regressing known dispatch or altering captured evidence.</summary>
    public void ObserveDispatch(DispatchExposure value)
    {
        lock (gate)
        {
            Open();
            ProviderBoundary.Require(Enum.IsDefined(value) && (!captured || value == exposure)
                && (exposure != DispatchExposure.Dispatched || value == exposure)
                && (exposure != DispatchExposure.NotDispatched || value != DispatchExposure.Unknown), ProviderError.ObservationConflict);
            exposure = value;
        }
    }
    /// <summary>Captures normalized usage once before payload acceptance; contradictions retain prior evidence.</summary>
    public void CaptureUsage(UsageObservation value, UsageAccounting? claims = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (gate)
        {
            Open();
            ProviderBoundary.Require(!captured, ProviderError.ObservationConflict);
            try { _ = Attempt.Observe(exposure, value, claims); }
            catch (ArgumentException) { throw new ProviderContractException(ProviderError.ObservationConflict); }
            usage = value; accounting = claims; captured = true;
        }
    }
    /// <summary>Returns a point-in-time immutable snapshot without closing the channel.</summary>
    public UsageAttemptObservation Snapshot()
    { lock (gate) return sealedObservation ?? Attempt.Observe(exposure, usage, accounting); }
    /// <summary>Atomically freezes all preceding facts and rejects later writers. Repeated sealing returns the same snapshot.</summary>
    public UsageAttemptObservation Seal()
    {
        lock (gate)
        {
            closed = true;
            return sealedObservation ??= Attempt.Observe(exposure, usage, accounting);
        }
    }
    internal bool TryBegin()
    { lock (gate) { if (started || closed) return false; started = true; return true; } }
    private void Open() => ProviderBoundary.Require(!closed, ProviderError.ObservationClosed);
    /// <summary>Returns only the type name.</summary>
    public override string ToString() => nameof(ProviderObservation);
}

/// <summary>Self-owned provider seam; implementers must preserve classified inputs and observation semantics.</summary>
public interface IModelProvider
{
    /// <summary>Gets host-installed scope without selecting transport.</summary>
    ProviderScope Scope { get; }
    /// <summary>Gets complete supported draft semantics.</summary>
    ProviderCapabilities Capabilities { get; }
    /// <summary>Exchanges one bounded attempt; cancellation never promises remote stop.</summary>
    ValueTask<ProviderExchangeResult> ExchangeAsync(ProviderRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Guarded provider extension, not a transport, scheduler, loop or hostile-code sandbox.</summary>
public abstract class ModelProvider : IModelProvider, IProviderRequestValidation
{
    /// <summary>Installs an exact host scope and supported capabilities.</summary>
    protected ModelProvider(ProviderScope scope, ProviderCapabilities capabilities)
    {
        Scope = scope ?? throw new ArgumentNullException(nameof(scope));
        ProviderRequest.ValidateCapabilities(capabilities); Capabilities = capabilities;
    }
    /// <inheritdoc />
    public ProviderScope Scope { get; }
    /// <inheritdoc />
    public ProviderCapabilities Capabilities { get; }
    /// <inheritdoc />
    public ProviderError ValidateRequest(ProviderRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Scope.Matches(request.Scope)) return ProviderError.InvalidAssociation;
        if ((request.RequiredCapabilities & ~Capabilities) != 0) return ProviderError.UnsupportedCapability;
        try { var error = ValidateRequestCore(request); return Enum.IsDefined(error) ? error : ProviderError.InvalidInput; }
        catch (ProviderContractException exception) { return exception.Error; }
        catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
        { return ProviderError.InvalidInput; }
    }
    /// <summary>Checks the actual provider-owned projection without effects; logical-only providers have no additional wire format.</summary>
    protected virtual ProviderError ValidateRequestCore(ProviderRequest request) => ProviderError.None;

    /// <inheritdoc />
    public async ValueTask<ProviderExchangeResult> ExchangeAsync(ProviderRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var capture = request.Observation;
        if (!capture.TryBegin()) return new(request.Scope, ProviderOutcome.Rejected, ProviderError.ObservationClosed, capture.Seal());
        if (!Scope.Matches(request.Scope)) return BeforeCore(ProviderOutcome.Rejected, ProviderError.InvalidAssociation);
        if ((request.RequiredCapabilities & ~Capabilities) != 0) return BeforeCore(ProviderOutcome.Rejected, ProviderError.UnsupportedCapability);
        if (cancellationToken.IsCancellationRequested) return BeforeCore(ProviderOutcome.Cancelled, ProviderError.Cancelled);
        ProviderResponse? candidate = null;
        UsageAttemptObservation observation;
        var outcome = ProviderOutcome.Succeeded;
        var error = ProviderError.None;
        var limitKind = ProviderLimitKind.Unknown;
        var responseRejectionKind = ProviderResponseRejectionKind.Unknown;
        ProviderRetry? retry = null;
        try { candidate = await ExchangeCoreAsync(request, capture, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested && exception.CancellationToken == cancellationToken)
        { outcome = ProviderOutcome.Cancelled; error = ProviderError.Cancelled; }
        catch (ProviderContractException exception)
        {
            outcome = ProviderOutcome.Rejected;
            error = exception.Error;
            limitKind = exception.LimitKind;
            responseRejectionKind = exception.ResponseRejectionKind;
        }
        catch (ToolContractException)
        {
            outcome = ProviderOutcome.Rejected;
            error = ProviderError.InvalidResponse;
            responseRejectionKind = ProviderResponseRejectionKind.ToolCall;
        }
        catch (ProviderFailureException exception)
        { outcome = ProviderOutcome.Failed; error = ProviderError.ProviderFailed; retry = exception.Retry; }
        catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
        { outcome = ProviderOutcome.Failed; error = ProviderError.ProviderFailed; }
        finally { observation = capture.Seal(); }
        if (error != ProviderError.None)
            return new(request.Scope, outcome, error, observation, null, cancellationToken.IsCancellationRequested ? null : retry,
                limitKind, responseRejectionKind);
        if (cancellationToken.IsCancellationRequested) return new(request.Scope, ProviderOutcome.Cancelled, ProviderError.Cancelled, observation);
        try
        {
            ProviderBoundary.Require(candidate is not null, ProviderError.InvalidResponse);
            candidate = candidate!.AdmitFor(request);
        }
        catch (ProviderContractException exception)
        {
            var rejection = exception.Error == ProviderError.InvalidResponse &&
                exception.ResponseRejectionKind == ProviderResponseRejectionKind.Unknown
                ? ProviderResponseRejectionKind.ResponseAdmission : exception.ResponseRejectionKind;
            return new(request.Scope, ProviderOutcome.Rejected, exception.Error, observation, null, null,
                exception.LimitKind, rejection);
        }
        // This final check is the acceptance cut; later cancellation cannot rewrite this immutable result.
        if (cancellationToken.IsCancellationRequested) return new(request.Scope, ProviderOutcome.Cancelled, ProviderError.Cancelled, observation);
        return new(request.Scope, ProviderOutcome.Succeeded, ProviderError.None, observation, candidate);

        ProviderExchangeResult BeforeCore(ProviderOutcome result, ProviderError failure)
        {
            try { capture.ObserveDispatch(DispatchExposure.NotDispatched); }
            // A forwarding extension may already have supplied valid facts. Pre-core rejection cannot erase them.
            catch (ProviderContractException) { }
            return new(request.Scope, result, failure, capture.Seal());
        }
    }
    /// <summary>Report known dispatch and normalized usage before constructing/validating output; bound own allocations and pass cancellation to effects.</summary>
    protected abstract ValueTask<ProviderResponse> ExchangeCoreAsync(ProviderRequest request, ProviderObservation observation, CancellationToken cancellationToken);
}
