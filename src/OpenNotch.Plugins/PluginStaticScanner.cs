// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace OpenNotch.Plugins;

/// <summary>
/// Static IL/metadata inspector using <see cref="MetadataReader"/> to audit plugin assemblies
/// BEFORE loading them into memory, flagging undeclared references to networking, sockets,
/// DPAPI <c>ProtectedData</c>, <c>Process</c>, and P/Invoke (<c>DllImportAttribute</c>).
/// </summary>
public static class PluginStaticScanner
{
    public static IReadOnlyList<string> ScanAssembly(
        string assemblyPath,
        IReadOnlyCollection<string>? declaredPermissions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);

        if (!File.Exists(assemblyPath))
        {
            return [$"Assembly file not found: '{Path.GetFileName(assemblyPath)}'."];
        }

        var permissions = declaredPermissions is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(declaredPermissions, StringComparer.OrdinalIgnoreCase);

        var hasNetworkPermission = permissions.Any(p => p.StartsWith("network.hosts:", StringComparison.OrdinalIgnoreCase));
        var hasSocketPermission = permissions.Contains("network.sockets");
        var hasProcessPermission = permissions.Contains("process.launch");
        var hasNativePermission = permissions.Contains("native.interop");

        var warnings = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            using var stream = new FileStream(assemblyPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var peReader = new PEReader(stream);

            if (!peReader.HasMetadata)
            {
                warnings.Add("Target binary does not contain .NET CLI metadata.");
                return warnings.ToList();
            }

            var reader = peReader.GetMetadataReader();

            // 1. Inspect assembly references
            foreach (var handle in reader.AssemblyReferences)
            {
                var asmRef = reader.GetAssemblyReference(handle);
                var name = reader.GetString(asmRef.Name);

                if (name.Equals("System.Net.Http", StringComparison.OrdinalIgnoreCase) && !hasNetworkPermission)
                {
                    warnings.Add("References assembly 'System.Net.Http' without declared 'network.hosts:*' permission.");
                }
                else if (name.Equals("System.Net.Sockets", StringComparison.OrdinalIgnoreCase) && !hasSocketPermission)
                {
                    warnings.Add("References assembly 'System.Net.Sockets' without declared 'network.sockets' permission.");
                }
                else if (name.Equals("System.Security.Cryptography.ProtectedData", StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add("References assembly 'System.Security.Cryptography.ProtectedData' (DPAPI credential access).");
                }
                else if (name.Equals("System.Diagnostics.Process", StringComparison.OrdinalIgnoreCase) && !hasProcessPermission)
                {
                    warnings.Add("References assembly 'System.Diagnostics.Process' without declared 'process.launch' permission.");
                }
            }

            // 2. Inspect type references
            foreach (var handle in reader.TypeReferences)
            {
                var typeRef = reader.GetTypeReference(handle);
                var ns = reader.GetString(typeRef.Namespace);
                var name = reader.GetString(typeRef.Name);
                var fullName = string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";

                if (fullName.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal) ||
                    fullName.Equals("System.Net.Http.SocketsHttpHandler", StringComparison.Ordinal))
                {
                    warnings.Add($"References direct HTTP type '{fullName}' instead of scoped IPluginNetworkClient.");
                }
                else if (ns.Equals("System.Net.Http", StringComparison.Ordinal) && !hasNetworkPermission)
                {
                    warnings.Add($"References '{fullName}' without declared 'network.hosts:*' permission.");
                }
                else if (ns.Equals("System.Net.Sockets", StringComparison.Ordinal) && !hasSocketPermission)
                {
                    warnings.Add($"References socket type '{fullName}' without declared 'network.sockets' permission.");
                }
                else if (fullName.Equals("System.Security.Cryptography.ProtectedData", StringComparison.Ordinal))
                {
                    warnings.Add("References 'System.Security.Cryptography.ProtectedData' (DPAPI secret access is forbidden for plugins).");
                }
                else if (fullName.Equals("System.Diagnostics.Process", StringComparison.Ordinal) && !hasProcessPermission)
                {
                    warnings.Add("References 'System.Diagnostics.Process' without declared 'process.launch' permission.");
                }
                else if ((fullName.Equals("System.Runtime.InteropServices.DllImportAttribute", StringComparison.Ordinal) ||
                          fullName.Equals("System.Runtime.InteropServices.LibraryImportAttribute", StringComparison.Ordinal)) &&
                         !hasNativePermission)
                {
                    warnings.Add($"References native P/Invoke attribute '{fullName}' without declared 'native.interop' permission.");
                }
            }

            // 3. Inspect MethodDefinitions directly for P/Invoke import entries
            if (!hasNativePermission)
            {
                foreach (var methodHandle in reader.MethodDefinitions)
                {
                    var methodDef = reader.GetMethodDefinition(methodHandle);
                    if ((methodDef.Attributes & MethodAttributes.PinvokeImpl) != 0)
                    {
                        var import = methodDef.GetImport();
                        var moduleName = import.Module.IsNil
                            ? "unknown"
                            : reader.GetString(reader.GetModuleReference(import.Module).Name);
                        var methodName = reader.GetString(methodDef.Name);
                        warnings.Add($"Declares native P/Invoke method '{methodName}' targeting '{moduleName}' without 'native.interop' permission.");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"Static metadata scan failed: {ex.Message}");
        }

        return warnings.OrderBy(w => w, StringComparer.Ordinal).ToList();
    }
}
