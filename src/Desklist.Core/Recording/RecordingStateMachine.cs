namespace Desklist.Core.Recording;

public enum RecordingState { Idle, Initializing, Recording, Paused, Finalizing, Completed, Failed }

public sealed class InvalidRecordingTransitionException(RecordingState from, RecordingState to)
    : InvalidOperationException($"Cannot go from {from} to {to}.")
{
    public RecordingState From { get; } = from;
    public RecordingState To { get; } = to;
}

/// <summary>
/// Idle → Initializing → Recording ⇄ Paused → Finalizing → Completed → Idle, plus Failed.
/// Every change goes through <see cref="TransitionTo"/>; illegal moves throw, which is what stops a
/// double-click on Record from starting two sessions. Thread-safe.
/// </summary>
public sealed class RecordingStateMachine
{
    private static readonly Dictionary<RecordingState, RecordingState[]> Allowed = new()
    {
        [RecordingState.Idle] = [RecordingState.Initializing],
        [RecordingState.Initializing] = [RecordingState.Recording, RecordingState.Failed],
        [RecordingState.Recording] = [RecordingState.Paused, RecordingState.Finalizing, RecordingState.Failed],
        [RecordingState.Paused] = [RecordingState.Recording, RecordingState.Finalizing, RecordingState.Failed],
        [RecordingState.Finalizing] = [RecordingState.Completed, RecordingState.Failed],
        [RecordingState.Completed] = [RecordingState.Idle],
        [RecordingState.Failed] = [RecordingState.Idle],
    };

    private readonly Lock _gate = new();

    public RecordingState State { get; private set; } = RecordingState.Idle;

    public event Action<RecordingState, RecordingState>? Changed;

    public static bool CanTransition(RecordingState from, RecordingState to) => Allowed[from].Contains(to);

    public void TransitionTo(RecordingState next)
    {
        RecordingState prev;
        lock (_gate)
        {
            prev = State;
            if (!CanTransition(prev, next)) throw new InvalidRecordingTransitionException(prev, next);
            State = next;
        }
        Changed?.Invoke(prev, next);
    }

    /// <summary>Like <see cref="TransitionTo"/> but returns false instead of throwing.</summary>
    public bool TryTransitionTo(RecordingState next)
    {
        try { TransitionTo(next); return true; }
        catch (InvalidRecordingTransitionException) { return false; }
    }
}
