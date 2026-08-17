namespace MeowSSH.Core.Models;

public sealed class SessionStateChangedEventArgs : EventArgs
{
    public SessionStateChangedEventArgs(
        SessionConnectionState previousState,
        SessionConnectionState currentState,
        string? reason = null)
    {
        PreviousState = previousState;
        CurrentState = currentState;
        Reason = reason;
    }

    public SessionConnectionState PreviousState { get; }

    public SessionConnectionState CurrentState { get; }

    public string? Reason { get; }
}
