using System.Text.Json.Serialization;

namespace MeowSSH.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<AuthenticationMethod>))]
public enum AuthenticationMethod
{
    Password,
    PrivateKey,
    KeyboardInteractive,
    Agent
}
