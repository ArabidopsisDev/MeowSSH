using System.Text.Json.Serialization;

namespace MeowSSH.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<SessionConnectionState>))]
public enum SessionConnectionState
{
    Disconnected,
    Connecting,
    AwaitingHostKeyDecision,
    Authenticating,
    Connected,
    Reconnecting,
    Disconnecting,
    Faulted
}
