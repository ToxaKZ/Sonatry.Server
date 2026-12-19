using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Runtime.CompilerServices;
using Xunit;

namespace Sonatry.Tests;

public sealed class CodeLayoutTests
{
    [Fact]
    public void EveryNamedTypeHasItsOwnMatchingFile()
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(SourceFile())!);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Sonatry.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);

        var root = directory.FullName;
        var violations = new List<string>();
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar)
                .Any(part => part is "bin" or "obj" or ".git"));

        foreach (var file in files)
        {
            var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            var types = syntax.DescendantNodes().Where(node => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
                .Select(node => node is BaseTypeDeclarationSyntax type ? type.Identifier.ValueText : ((DelegateDeclarationSyntax)node).Identifier.ValueText)
                .ToArray();
            var relative = Path.GetRelativePath(root, file);

            if (types.Length > 1)
                violations.Add($"{relative}: multiple named types ({string.Join(", ", types)}).");
            else if (types.Length == 1 && Path.GetFileNameWithoutExtension(file) != types[0])
                violations.Add($"{relative}: file name must be {types[0]}.cs.");
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    private static string SourceFile([CallerFilePath] string path = "") => path;
}
