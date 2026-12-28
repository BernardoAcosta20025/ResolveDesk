using System.Data.Common;

namespace ResolveDesk.Infrastructure.Persistence;

public interface IPostgresConnectionFactory
{
    ValueTask<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);
}
