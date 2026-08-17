using System.Text.Json;
using MeowSSH.Core.Models;

namespace MeowSSH.Core.Tests;

public sealed class ConnectionProfileSerializationTests
{
    [Fact]
    public void ConnectionProfile_HasNoPlaintextSecretProperty()
    {
        var propertyNames = typeof(ConnectionProfile)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain(propertyNames, name =>
            name.Equals("Password", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Passphrase", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Secret", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(nameof(ConnectionProfile.CredentialKey), propertyNames);
    }

    [Fact]
    public void Serialize_PersistsOnlyOpaqueCredentialReference()
    {
        var profile = new ConnectionProfile
        {
            Id = Guid.Parse("dd8b65e1-0461-46c9-8f11-15bafaa33aef"),
            Name = "Production",
            Host = "ssh.example.test",
            Port = 2222,
            Username = "meow",
            AuthenticationMethod = AuthenticationMethod.Password,
            CredentialKey = "credential:dd8b65e1-0461-46c9-8f11-15bafaa33aef"
        };

        var json = JsonSerializer.Serialize(profile);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var serializedNames = root.EnumerateObject().Select(property => property.Name).ToArray();

        Assert.Equal(profile.CredentialKey, root.GetProperty(nameof(ConnectionProfile.CredentialKey)).GetString());
        Assert.DoesNotContain(serializedNames, name => name.Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(serializedNames, name => name.Contains("passphrase", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(serializedNames, name => name.Equals("Secret", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Serialize_RoundTripsProfileAndStringAuthenticationMethod()
    {
        var profile = new ConnectionProfile
        {
            Name = "Cat server",
            Host = "cat.example.test",
            Username = "neko",
            AuthenticationMethod = AuthenticationMethod.PrivateKey,
            CredentialKey = "credential:key-passphrase",
            PrivateKeyPath = "/home/neko/.ssh/id_ed25519",
            Tags = new List<string> { "prod", "tokyo" },
            StartupCommand = "tmux attach || tmux new"
        };

        var json = JsonSerializer.Serialize(profile);
        var restored = JsonSerializer.Deserialize<ConnectionProfile>(json);

        Assert.Contains("\"AuthenticationMethod\":\"PrivateKey\"", json, StringComparison.Ordinal);
        Assert.NotNull(restored);
        Assert.Equal(profile.Id, restored.Id);
        Assert.Equal(profile.Name, restored.Name);
        Assert.Equal(profile.Host, restored.Host);
        Assert.Equal(profile.Username, restored.Username);
        Assert.Equal(profile.AuthenticationMethod, restored.AuthenticationMethod);
        Assert.Equal(profile.CredentialKey, restored.CredentialKey);
        Assert.Equal(profile.PrivateKeyPath, restored.PrivateKeyPath);
        Assert.Equal(profile.StartupCommand, restored.StartupCommand);
        Assert.Equal(profile.Tags, restored.Tags);
    }

    [Fact]
    public void Deserialize_OlderProfile_DefaultsLibraryMetadata()
    {
        const string json = """
            {
              "name": "Legacy host",
              "host": "legacy.example.test",
              "username": "meow"
            }
            """;

        var restored = JsonSerializer.Deserialize<ConnectionProfile>(
            json,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        Assert.NotNull(restored);
        Assert.False(restored.IsFavorite);
        Assert.Null(restored.LastConnectedAtUtc);
        Assert.Equal(0, restored.ConnectionCount);
    }
}
