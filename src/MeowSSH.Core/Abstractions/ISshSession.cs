using MeowSSH.Core.Models;

namespace MeowSSH.Core.Abstractions;

public interface ISshSession : IAsyncDisposable
{
    Guid Id { get; }

    ConnectionProfile Profile { get; }

    SessionConnectionState State { get; }

    event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    /// <summary>
    /// Reads ordered terminal output. Returned memory must remain valid after the
    /// enumerator advances; implementations should therefore publish owned buffers.
    /// </summary>
    IAsyncEnumerable<ReadOnlyMemory<byte>> ReadOutputAsync(
        CancellationToken cancellationToken = default);

    ValueTask SendAsync(
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken = default);

    ValueTask ResizeAsync(
        TerminalSize size,
        CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);
}
