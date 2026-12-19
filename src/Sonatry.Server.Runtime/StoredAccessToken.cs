namespace Sonatry.Server;

public sealed record StoredAccessToken(string Name, string CredentialName, IReadOnlyList<string> Permissions);
