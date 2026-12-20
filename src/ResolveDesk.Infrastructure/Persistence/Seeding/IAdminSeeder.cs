namespace ResolveDesk.Infrastructure.Persistence.Seeding;

public interface IAdminSeeder
{
    Task SeedAsync(CancellationToken cancellationToken = default);
}
