using Sonatry.Net.Host;
namespace Sonatry.Server;
public static class ServerStateFile
{
    public static void Write<T>(string path, T value) => HostStateFile.Write(path, value);
    public static T? Read<T>(string path) => HostStateFile.Read<T>(path);
}
