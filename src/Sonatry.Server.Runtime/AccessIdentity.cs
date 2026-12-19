namespace Sonatry.Server;

public sealed record AccessIdentity(string Name, IReadOnlyList<string> Permissions)
{
    public void Require(string permission)
    {
        if (!Permissions.Contains(permission, StringComparer.Ordinal)) throw new ServerException("forbidden", "This client lacks permission: " + permission, 403);
    }
}
