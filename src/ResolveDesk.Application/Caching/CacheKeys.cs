namespace ResolveDesk.Application.Caching;

public static class CacheKeys
{
    public const string CategoriesActive = "categories:active";
    public const string CategoriesAll = "categories:all";
    public const string SlaPoliciesAll = "sla-policies:all";

    public static string CategoryById(int id) => $"categories:id:{id}";

    public static string SlaPolicyById(int id) => $"sla-policies:id:{id}";
}
