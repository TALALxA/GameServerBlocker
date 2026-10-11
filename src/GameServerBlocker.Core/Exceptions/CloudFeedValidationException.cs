namespace GameServerBlocker.Core.Exceptions;

/// <summary>
/// Thrown when Google Cloud server range data fails schema or security validation.
/// </summary>
public class CloudFeedValidationException : Exception
{
    public CloudFeedValidationException(string message) : base(message) { }
    public CloudFeedValidationException(string message, Exception innerException) : base(message, innerException) { }
}
