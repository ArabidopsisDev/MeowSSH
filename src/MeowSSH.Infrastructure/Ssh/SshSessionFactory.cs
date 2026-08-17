using System.Text;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using Renci.SshNet;
using CoreAuthenticationMethod = MeowSSH.Core.Models.AuthenticationMethod;
using SshAuthenticationMethod = Renci.SshNet.AuthenticationMethod;

namespace MeowSSH.Infrastructure.Ssh;

/// <summary>
/// Creates interactive SSH.NET shell sessions. The supplied credential is retained
/// only by SSH.NET authentication objects for the lifetime of the session.
/// </summary>
public sealed class SshSessionFactory : ISshSessionFactory
{
    static SshSessionFactory()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public async Task<ISshSession> ConnectAsync(
        ConnectionProfile profile,
        string? credentialSecret,
        HostKeyDecisionCallback hostKeyDecisionCallback,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(hostKeyDecisionCallback);
        ValidateProfile(profile);

        var ownedResources = new List<IDisposable>();
        SshClient? client = null;
        SshSession? session = null;

        try
        {
            var authentication = CreateAuthentication(profile, credentialSecret, ownedResources);
            var encoding = ResolveEncoding(profile.EncodingName);
            var connectionInfo = new ConnectionInfo(
                profile.Host,
                profile.Port,
                profile.Username,
                authentication)
            {
                Encoding = encoding,
                Timeout = TimeSpan.FromSeconds(Math.Clamp(profile.ConnectTimeoutSeconds, 1, 300)),
                ChannelCloseTimeout = TimeSpan.FromSeconds(2)
            };

            client = new SshClient(connectionInfo)
            {
                KeepAliveInterval = profile.KeepAliveSeconds <= 0
                    ? Timeout.InfiniteTimeSpan
                    : TimeSpan.FromSeconds(Math.Clamp(profile.KeepAliveSeconds, 1, 3600))
            };

            session = new SshSession(
                profile,
                client,
                encoding,
                ownedResources);

            await session.ConnectAsync(hostKeyDecisionCallback, cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch
        {
            if (session is not null)
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                client?.Dispose();

                foreach (var resource in ownedResources)
                {
                    resource.Dispose();
                }
            }

            throw;
        }
    }

    private static SshAuthenticationMethod[] CreateAuthentication(
        ConnectionProfile profile,
        string? credentialSecret,
        ICollection<IDisposable> ownedResources)
    {
        switch (profile.AuthenticationMethod)
        {
            case CoreAuthenticationMethod.Password:
                {
                    var method = new PasswordAuthenticationMethod(
                        profile.Username,
                        credentialSecret ?? string.Empty);
                    ownedResources.Add(method);
                    return new SshAuthenticationMethod[] { method };
                }

            case CoreAuthenticationMethod.PrivateKey:
                {
                    if (string.IsNullOrWhiteSpace(profile.PrivateKeyPath))
                    {
                        throw new ArgumentException(
                            "A private key path is required for private-key authentication.",
                            nameof(profile));
                    }

                    var keyFile = string.IsNullOrEmpty(credentialSecret)
                        ? new PrivateKeyFile(profile.PrivateKeyPath)
                        : new PrivateKeyFile(profile.PrivateKeyPath, credentialSecret);
                    var method = new PrivateKeyAuthenticationMethod(profile.Username, keyFile);
                    ownedResources.Add(method);
                    return new SshAuthenticationMethod[] { method };
                }

            case CoreAuthenticationMethod.KeyboardInteractive:
                {
                    var method = new KeyboardInteractiveAuthenticationMethod(profile.Username);
                    method.AuthenticationPrompt += (_, args) =>
                    {
                        foreach (var prompt in args.Prompts)
                        {
                            prompt.Response = credentialSecret ?? string.Empty;
                        }
                    };
                    ownedResources.Add(method);
                    return new SshAuthenticationMethod[] { method };
                }

            case CoreAuthenticationMethod.Agent:
                throw new NotSupportedException(
                    "SSH agent authentication is not provided by SSH.NET. Use a private-key profile instead.");

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(profile),
                    profile.AuthenticationMethod,
                    "Unsupported SSH authentication method.");
        }
    }

    private static Encoding ResolveEncoding(string? encodingName)
    {
        try
        {
            return Encoding.GetEncoding(
                string.IsNullOrWhiteSpace(encodingName) ? "utf-8" : encodingName,
                EncoderFallback.ReplacementFallback,
                DecoderFallback.ReplacementFallback);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException(
                $"Unsupported terminal encoding '{encodingName}'.",
                nameof(encodingName),
                exception);
        }
    }

    private static void ValidateProfile(ConnectionProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Host))
        {
            throw new ArgumentException("SSH host is required.", nameof(profile));
        }

        if (profile.Port is < 1 or > 65_535)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "SSH port must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(profile.Username))
        {
            throw new ArgumentException("SSH username is required.", nameof(profile));
        }
    }
}
