namespace ResolveDesk.Domain.Exceptions;

public sealed class PayloadTooLargeException : DomainException
{
    public PayloadTooLargeException(string message) : base(message)
    {
    }
}
