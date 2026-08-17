using MeowSSH.Core.Models;

namespace MeowSSH.App.ViewModels;

public sealed record ProfileEditorResult(
    ConnectionProfile Profile,
    string? Secret,
    bool SaveProfile,
    bool ConnectAfterSave,
    bool RememberForSession);

public sealed record CredentialPromptResult(
    string? Secret,
    bool RememberForSession);

public sealed record HostKeyPromptContext(
    HostKeyInfo PresentedKey,
    KnownHostRecord? ExistingKey,
    bool IsChangedKey);
