using MeowSSH.Core.Models;

namespace MeowSSH.Core.Abstractions;

public delegate ValueTask<HostKeyDecision> HostKeyDecisionCallback(
    HostKeyInfo hostKey,
    CancellationToken cancellationToken);
