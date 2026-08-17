using MeowSSH.Core.Models;

namespace MeowSSH.App.ViewModels;

/// <summary>
/// Safe UI projection of a known-host record. The full public key is deliberately
/// not retained, so it cannot accidentally be displayed or copied by this view.
/// </summary>
public sealed record KnownHostListItemViewModel
{
    public required string Host { get; init; }

    public required int Port { get; init; }

    public required string KeyAlgorithm { get; init; }

    public required string FingerprintSha256 { get; init; }

    public required DateTimeOffset FirstSeenAtUtc { get; init; }

    public required DateTimeOffset LastSeenAtUtc { get; init; }

    public string Endpoint => $"{Host}:{Port}";

    public string FirstSeenText => FirstSeenAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string LastSeenText => LastSeenAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public static KnownHostListItemViewModel FromRecord(KnownHostRecord record) =>
        new()
        {
            Host = record.Host,
            Port = record.Port,
            KeyAlgorithm = record.KeyAlgorithm,
            FingerprintSha256 = record.FingerprintSha256,
            FirstSeenAtUtc = record.FirstSeenAtUtc,
            LastSeenAtUtc = record.LastSeenAtUtc,
        };
}
