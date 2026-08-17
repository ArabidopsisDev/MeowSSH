using MeowSSH.Core.Models;

namespace MeowSSH.Core.Abstractions;

public interface ISshSessionFactory
{
    /// <summary>
    /// Connects a session. <paramref name="credentialSecret"/> is an ephemeral
    /// password or private-key passphrase and must never be retained or logged.
    /// </summary>
    Task<ISshSession> ConnectAsync(
        ConnectionProfile profile,
        string? credentialSecret,
        HostKeyDecisionCallback hostKeyDecisionCallback,
        CancellationToken cancellationToken = default);
}
