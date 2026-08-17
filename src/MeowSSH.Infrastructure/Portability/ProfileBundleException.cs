namespace MeowSSH.Infrastructure.Portability;

public enum ProfileBundleErrorCode
{
    InvalidFormat,
    UnsupportedVersion,
    InvalidProfile,
    BundleTooLarge,
}

public sealed class ProfileBundleException : IOException
{
    public ProfileBundleException(
        ProfileBundleErrorCode errorCode,
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    public ProfileBundleErrorCode ErrorCode { get; }
}
