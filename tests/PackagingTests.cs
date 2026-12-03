using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace Psita.Tests;

/// <summary>Confere o conteúdo do APK informado, sem instalar no aparelho.</summary>
public static class PackagingTests
{
    // Ativa a auditoria apenas quando um APK é informado para esta execução.
    public static void Run(TestContext context)
    {
        string path = OS.GetEnvironment("PSITA_APK_PATH");
        if (string.IsNullOrWhiteSpace(path)) return;
        using var archive = ZipFile.OpenRead(path);
        var entries = archive.Entries.ToDictionary(entry => entry.FullName, StringComparer.Ordinal);
        context.Expect(!entries.Keys.Any(name => name.EndsWith(".a", StringComparison.OrdinalIgnoreCase)),
            "APK não contém arquivos de linkedição estática");
        foreach (string library in new[] { "godot_android", "monosgen-2.0", "System.Native", "System.Globalization.Native",
            "System.IO.Compression.Native", "System.Security.Cryptography.Native.Android" })
            context.Expect(entries.ContainsKey($"lib/arm64-v8a/lib{library}.so"), "APK mantém biblioteca de execução: " + library);

        // Confere o assembly real para impedir a inclusão acidental das suítes no app.
        const string assemblyPath = "assets/.godot/mono/publish/arm64/Psita.dll";
        context.Expect(entries.ContainsKey(assemblyPath), "APK inclui o assembly do jogo");
        if (entries.TryGetValue(assemblyPath, out var assembly))
        {
            using var stream = assembly.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            bytes.Position = 0;
            using var reader = new PEReader(bytes);
            var metadata = reader.GetMetadataReader();
            var types = metadata.TypeDefinitions.Select(handle => metadata.GetTypeDefinition(handle)).ToArray();
            context.Expect(!types.Any(type => metadata.GetString(type.Namespace).StartsWith("Psita.Tests", StringComparison.Ordinal)),
                "assembly exportado não contém classes de teste");
            foreach (string name in new[] { "GameManager", "Main", "PetPortrait" })
                context.Expect(types.Any(type => metadata.GetString(type.Namespace) == "Psita" && metadata.GetString(type.Name) == name),
                    "assembly exportado mantém classe do jogo: " + name);
        }

        // Valida cada textura ativa e recusa imagens extras das versões antigas.
        string root = ProjectSettings.GlobalizePath("res://");
        var expectedTextures = new HashSet<string>(StringComparer.Ordinal);
        foreach (string image in Directory.EnumerateFiles(Path.Combine(root, "assets"), "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".png" or ".svg"))
        {
            string relative = Path.GetRelativePath(root, image).Replace('\\', '/');
            string remap = Regex.Match(File.ReadAllText(image + ".import"), "(?m)^path=\"([^\"]+)\"").Groups[1].Value;
            string texture = remap.Replace("res://", "assets/", StringComparison.Ordinal);
            expectedTextures.Add(texture);
            context.Expect(remap.Length > 0 && entries.ContainsKey("assets/" + relative + ".import") && entries.ContainsKey(texture),
                "APK inclui a textura ativa: " + relative);
        }
        var textures = entries.Keys.Where(name => name.StartsWith("assets/.godot/imported/", StringComparison.Ordinal)
            && name.EndsWith(".ctex", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        context.Expect(textures.SetEquals(expectedTextures), "APK contém somente as imagens ativas");
        context.Expect(!entries.Keys.Any(name => name.StartsWith("assets/art/", StringComparison.Ordinal)
            || name.StartsWith("assets/tests/", StringComparison.Ordinal) || name.StartsWith("assets/tools/", StringComparison.Ordinal)),
            "APK exclui arquivos de arte-fonte, testes e ferramentas");
        GD.Print($"PSITA APK: {new FileInfo(path).Length:N0} bytes; {textures.Count} texturas ativas; sem arquivos .a.");
    }
}
