namespace Pagelet.Document;

internal sealed class PdfException(string message, bool passwordNeeded = false) : Exception(message)
{
    public bool PasswordNeeded { get; } = passwordNeeded;
}