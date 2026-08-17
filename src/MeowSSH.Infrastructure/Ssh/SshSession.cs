using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading.Channels;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace MeowSSH.Infrastructure.Ssh;

/// <summary>
/// An owned SSH.NET client and interactive PTY channel.
/// </summary>
internal sealed class SshSession : ISshSession
{
    private const int InitialColumns = 80;
    private const int InitialRows = 24;
    private const int ShellBufferSize = 64 * 1024;
    private const int OutputChunkSize = 16 * 1024;

    private readonly object _stateGate = new();
    private readonly SshClient _client;
    private readonly Encoding _encoding;
    private readonly IReadOnlyList<IDisposable> _ownedAuthenticationResources;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly SemaphoreSlim _disconnectGate = new(1, 1);
    private readonly Channel<byte[]> _output = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(256)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false
        });

    private ShellStream? _shell;
    private Task? _readerTask;
    private SessionConnectionState _state = SessionConnectionState.Disconnected;
    private Exception? _hostKeyDecisionException;
    private int _outputReaderClaimed;
    private int _terminalSignaled;
    private int _disposeStarted;
    private int _resourcesDisposed;

    public SshSession(
        ConnectionProfile profile,
        SshClient client,
        Encoding encoding,
        IReadOnlyList<IDisposable> ownedAuthenticationResources)
    {
        Profile = profile;
        _client = client;
        _encoding = encoding;
        _ownedAuthenticationResources = ownedAuthenticationResources;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public ConnectionProfile Profile { get; }

    public SessionConnectionState State
    {
        get
        {
            lock (_stateGate)
            {
                return _state;
            }
        }
    }

    public event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    internal async Task ConnectAsync(
        HostKeyDecisionCallback hostKeyDecisionCallback,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposing();
        ChangeState(SessionConnectionState.Connecting);

        EventHandler<HostKeyEventArgs> hostKeyHandler = (_, args) =>
            HandleHostKey(args, hostKeyDecisionCallback, cancellationToken);
        _client.HostKeyReceived += hostKeyHandler;
        _client.ErrorOccurred += ClientOnErrorOccurred;

        try
        {
            await _client.ConnectAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (_hostKeyDecisionException is not null)
            {
                ExceptionDispatchInfo.Capture(_hostKeyDecisionException).Throw();
            }

            var terminalType = string.IsNullOrWhiteSpace(Profile.TerminalType)
                ? "xterm-256color"
                : Profile.TerminalType;

            var shell = _client.CreateShellStream(
                terminalType,
                InitialColumns,
                InitialRows,
                width: 0,
                height: 0,
                bufferSize: ShellBufferSize);

            shell.Closed += ShellOnClosed;
            shell.ErrorOccurred += ShellOnErrorOccurred;
            _shell = shell;

            _readerTask = Task.Factory.StartNew(
                () => ReadLoop(shell, _lifetime.Token),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);

            ChangeState(SessionConnectionState.Connected);

            if (!string.IsNullOrWhiteSpace(Profile.StartupCommand))
            {
                var command = _encoding.GetBytes(Profile.StartupCommand + "\r");
                await SendAsync(command, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            var effectiveException = _hostKeyDecisionException ?? exception;
            SignalTerminal(SessionConnectionState.Faulted, effectiveException);

            if (!ReferenceEquals(effectiveException, exception))
            {
                ExceptionDispatchInfo.Capture(effectiveException).Throw();
            }

            throw;
        }
        finally
        {
            _client.HostKeyReceived -= hostKeyHandler;
        }
    }

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadOutputAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _outputReaderClaimed, 1) != 0)
        {
            throw new InvalidOperationException("An SSH session output stream can only be consumed once.");
        }

        await foreach (var chunk in _output.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return chunk;
        }
    }

    public async ValueTask SendAsync(
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken = default)
    {
        if (data.IsEmpty)
        {
            return;
        }

        var shell = GetConnectedShell();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetime.Token);

        await _writeGate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            shell = GetConnectedShell();
            await shell.WriteAsync(data, linked.Token).ConfigureAwait(false);
            await shell.FlushAsync(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async ValueTask ResizeAsync(
        TerminalSize size,
        CancellationToken cancellationToken = default)
    {
        if (size.Columns <= 0 || size.Rows <= 0 || size.PixelWidth < 0 || size.PixelHeight < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), "Terminal dimensions must be positive.");
        }

        var shell = GetConnectedShell();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetime.Token);

        await _writeGate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            shell = GetConnectedShell();
            shell.ChangeWindowSize(
                checked((uint)size.Columns),
                checked((uint)size.Rows),
                checked((uint)size.PixelWidth),
                checked((uint)size.PixelHeight));
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _disconnectGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = State;
            if (state == SessionConnectionState.Disconnected
                && _shell is null
                && !_client.IsConnected)
            {
                return;
            }

            if (state is not (SessionConnectionState.Disconnecting or SessionConnectionState.Disconnected))
            {
                ChangeState(SessionConnectionState.Disconnecting);
            }

            _lifetime.Cancel();

            var shell = Interlocked.Exchange(ref _shell, null);
            if (shell is not null)
            {
                shell.Closed -= ShellOnClosed;
                shell.ErrorOccurred -= ShellOnErrorOccurred;
                shell.Dispose();
            }

            _output.Writer.TryComplete();

            if (_readerTask is not null)
            {
                try
                {
                    await _readerTask.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    // The stream has already been disposed; do not hold shutdown forever.
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                }
            }

            if (_client.IsConnected)
            {
                await Task.Run(_client.Disconnect, CancellationToken.None)
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            ChangeState(SessionConnectionState.Disconnected);
        }
        finally
        {
            _disconnectGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
        {
            return;
        }

        try
        {
            await DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // Disposal is best-effort; all owned resources are released below.
        }
        finally
        {
            _lifetime.Cancel();
            _output.Writer.TryComplete();
            _client.ErrorOccurred -= ClientOnErrorOccurred;
            _client.Dispose();
            DisposeAuthenticationResourcesOnce();
            _writeGate.Dispose();
            _disconnectGate.Dispose();
            _lifetime.Dispose();
        }
    }

    private void HandleHostKey(
        HostKeyEventArgs args,
        HostKeyDecisionCallback callback,
        CancellationToken cancellationToken)
    {
        try
        {
            ChangeState(SessionConnectionState.AwaitingHostKeyDecision);
            var hostKey = new HostKeyInfo
            {
                Host = Profile.Host,
                Port = Profile.Port,
                KeyAlgorithm = args.HostKeyName,
                PublicKeyBase64 = Convert.ToBase64String(args.HostKey),
                FingerprintSha256 = "SHA256:" + args.FingerPrintSHA256
            };

            var decision = callback(hostKey, cancellationToken)
                .AsTask()
                .WaitAsync(cancellationToken)
                .GetAwaiter()
                .GetResult();

            args.CanTrust = decision is HostKeyDecision.TrustOnce or HostKeyDecision.TrustAndStore;
            if (args.CanTrust)
            {
                ChangeState(SessionConnectionState.Authenticating);
            }
        }
        catch (Exception exception)
        {
            _hostKeyDecisionException = exception;
            args.CanTrust = false;
        }
    }

    private void ReadLoop(ShellStream shell, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(OutputChunkSize);

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var count = shell.Read(buffer, 0, buffer.Length);
                if (count == 0)
                {
                    SignalTerminal(SessionConnectionState.Disconnected, null, "Remote shell closed.");
                    return;
                }

                var owned = buffer.AsSpan(0, count).ToArray();
                _output.Writer.WriteAsync(owned, cancellationToken)
                    .AsTask()
                    .GetAwaiter()
                    .GetResult();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            SignalTerminal(SessionConnectionState.Faulted, exception);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            _output.Writer.TryComplete();
        }
    }

    private void ShellOnClosed(object? sender, EventArgs args) =>
        SignalTerminal(SessionConnectionState.Disconnected, null, "Remote shell closed.");

    private void ShellOnErrorOccurred(object? sender, ExceptionEventArgs args) =>
        SignalTerminal(SessionConnectionState.Faulted, args.Exception);

    private void ClientOnErrorOccurred(object? sender, ExceptionEventArgs args) =>
        SignalTerminal(SessionConnectionState.Faulted, args.Exception);

    private void SignalTerminal(
        SessionConnectionState terminalState,
        Exception? exception,
        string? reason = null)
    {
        if (State is SessionConnectionState.Disconnecting or SessionConnectionState.Disconnected)
        {
            return;
        }

        if (Interlocked.Exchange(ref _terminalSignaled, 1) != 0)
        {
            return;
        }

        _lifetime.Cancel();
        _output.Writer.TryComplete(exception);
        ChangeState(terminalState, reason ?? exception?.Message);
    }

    private ShellStream GetConnectedShell()
    {
        ThrowIfDisposing();

        if (State != SessionConnectionState.Connected || _shell is not { } shell)
        {
            throw new InvalidOperationException("The SSH session is not connected.");
        }

        return shell;
    }

    private void ThrowIfDisposing()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeStarted) != 0, this);
    }

    private void ChangeState(SessionConnectionState newState, string? reason = null)
    {
        SessionConnectionState previousState;
        EventHandler<SessionStateChangedEventArgs>? handler;

        lock (_stateGate)
        {
            previousState = _state;
            if (previousState == newState)
            {
                return;
            }

            _state = newState;
            handler = StateChanged;
        }

        handler?.Invoke(this, new SessionStateChangedEventArgs(previousState, newState, reason));
    }

    private void DisposeAuthenticationResourcesOnce()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
        {
            return;
        }

        foreach (var resource in _ownedAuthenticationResources)
        {
            resource.Dispose();
        }
    }
}
