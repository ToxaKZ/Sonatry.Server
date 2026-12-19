using Sonatry.Server.Verification;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: dotnet run --project tests/Sonatry.Server.Verification -c Release -- /absolute/Sonatry");
    return 2;
}
if (args.Length == 2 && args[1] == "--native") await NativeRuntimeChecks.RunAsync(Path.GetFullPath(args[0]));
else await ServerVerification.RunAsync(Path.GetFullPath(args[0]));
return 0;
