using System.Text.Json.Serialization;

namespace MeowSSH.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<ThemePreference>))]
public enum ThemePreference
{
    System,
    Light,
    Dark
}
