using System.Text.Json.Serialization;

namespace MeowSSH.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<HostKeyDecision>))]
public enum HostKeyDecision
{
    Reject,
    TrustOnce,
    TrustAndStore
}
