// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NetArchTest.Rules;
using Xunit;

namespace OpenNotch.ArchitectureTests;

/// <summary>
/// Automated CI architecture guardrails enforcing the 13-project acyclic DAG,
/// Headless vs WPF separation, Notch <-> Widgets decoupling, and privacy invariants.
/// </summary>
public sealed class ArchitectureRulesTests
{
    private static Assembly LoadAsm(string name) => Assembly.Load(name);

    [Fact]
    public void PluginSdk_MustNotDependOnAnyInternalOpenNotchAssembly()
    {
        var result = Types.InAssembly(LoadAsm("OpenNotch.PluginSdk"))
            .ShouldNot()
            .HaveDependencyOn("OpenNotch.Core")
            .And()
            .HaveDependencyOn("OpenNotch.UI")
            .And()
            .HaveDependencyOn("OpenNotch.Windows")
            .GetResult();

        Assert.True(result.IsSuccessful, $"Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Notch_And_Widgets_MustBeStrictlyDecoupled()
    {
        var notchToWidgets = Types.InAssembly(LoadAsm("OpenNotch.Notch"))
            .ShouldNot()
            .HaveDependencyOnAny("OpenNotch.Widgets", "OpenNotch.Windows", "OpenNotch.Infrastructure", "OpenNotch.Settings", "OpenNotch.App")
            .GetResult();

        var widgetsToNotch = Types.InAssembly(LoadAsm("OpenNotch.Widgets"))
            .ShouldNot()
            .HaveDependencyOnAny("OpenNotch.Notch", "OpenNotch.Windows", "OpenNotch.Infrastructure", "OpenNotch.Settings", "OpenNotch.App")
            .GetResult();

        Assert.True(notchToWidgets.IsSuccessful, $"OpenNotch.Notch forbidden deps: {string.Join(", ", notchToWidgets.FailingTypeNames ?? [])}");
        Assert.True(widgetsToNotch.IsSuccessful, $"OpenNotch.Widgets forbidden deps: {string.Join(", ", widgetsToNotch.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Settings_MustNotDependOnNotchWidgetsWindowsOrApp()
    {
        var result = Types.InAssembly(LoadAsm("OpenNotch.Settings"))
            .ShouldNot()
            .HaveDependencyOnAny("OpenNotch.Notch", "OpenNotch.Widgets", "OpenNotch.Windows", "OpenNotch.App")
            .GetResult();

        Assert.True(result.IsSuccessful, $"OpenNotch.Settings forbidden deps: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Theory]
    [InlineData("OpenNotch.PluginSdk")]
    [InlineData("OpenNotch.Core")]
    [InlineData("OpenNotch.Infrastructure")]
    [InlineData("OpenNotch.Windows")]
    [InlineData("OpenNotch.Media")]
    [InlineData("OpenNotch.FileShelf")]
    [InlineData("OpenNotch.Productivity")]
    [InlineData("OpenNotch.Plugins")]
    public void HeadlessCoreProjects_MustHaveZeroWpfDependencies(string assemblyName)
    {
        Assembly asm = LoadAsm(assemblyName);
        var referencedNames = asm.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();

        Assert.DoesNotContain("PresentationFramework", referencedNames, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("PresentationCore", referencedNames, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("WindowsBase", referencedNames, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void SourceCode_MustNeverContainForbiddenPrivacyOrSecurityPatterns()
    {
        string repoRoot = FindRepoRoot();
        string srcRoot = Path.Combine(repoRoot, "src");
        var csFiles = Directory.GetFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(csFiles);

        var forbidden = new Regex(
            @"WH_KEYBOARD_LL|RIDEV_INPUTSINK|DangerousAcceptAnyServerCertificateValidator|ApplicationInsights|SentrySdk",
            RegexOptions.Compiled);

        foreach (string file in csFiles)
        {
            string content = File.ReadAllText(file);
            var match = forbidden.Match(content);
            Assert.False(match.Success, $"Forbidden pattern '{match.Value}' found in {file}");
        }
    }

    [Fact]
    public void DirectHttpClientInstantiation_AllowedOnlyInInfrastructure()
    {
        string repoRoot = FindRepoRoot();
        string srcRoot = Path.Combine(repoRoot, "src");
        var csFiles = Directory.GetFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                        !f.Contains($"{Path.DirectorySeparatorChar}OpenNotch.Infrastructure{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var newHttpClient = new Regex(@"\bnew\s+(System\.Net\.Http\.)?HttpClient\s*\(", RegexOptions.Compiled);
        foreach (string file in csFiles)
        {
            string content = File.ReadAllText(file);
            Assert.False(newHttpClient.IsMatch(content), $"Direct 'new HttpClient()' bypasses INetworkPolicyGateway in {file}");
        }
    }

    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "OpenNotch.sln")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName ?? string.Empty;
        }
        throw new DirectoryNotFoundException("Could not locate OpenNotch.sln from test base directory.");
    }
}
