namespace Clyvo.AI.Api.Exceptions;

public enum AiProviderFailureKind
{
    Unavailable,
    Timeout,
    ProviderError,
    InvalidResponse
}

public sealed class AiProviderException : Exception
{
    public AiProviderException(
        AiProviderFailureKind kind,
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public AiProviderFailureKind Kind { get; }
}
