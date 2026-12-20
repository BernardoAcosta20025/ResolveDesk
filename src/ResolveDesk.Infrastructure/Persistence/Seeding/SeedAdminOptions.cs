namespace ResolveDesk.Infrastructure.Persistence.Seeding;

public sealed class SeedAdminOptions
{
    public const string SectionName = "SeedAdmin";

    public string FullName { get; set; } = "Administrador ResolveDesk";
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}
