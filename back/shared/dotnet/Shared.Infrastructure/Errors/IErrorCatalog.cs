namespace Shared.Infrastructure.Errors;

public interface IErrorCatalog
{
    Task<BackendError?> GetAsync(
        string code,
        string language,
        CancellationToken cancellationToken = default);
}