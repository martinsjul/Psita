using System.Diagnostics;
using System.Text.Json;

namespace Calopset.Development;

/// <summary>Compila e abre o projeto pelo CMD, sem depender do PowerShell.</summary>
internal static class Program
{
    // Agrupa a ação, os executáveis escolhidos e os argumentos do Godot.
    private sealed record Options(string Action, string? Godot, string? Dotnet, string[] EngineArguments);

    // Prepara o ambiente, compila o jogo e executa a ação solicitada.
    public static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0] is "--help" or "-h" or "help")
            {
                Console.WriteLine("project.cmd [run|editor|build|test|capture] [--godot caminho] [--dotnet caminho] [-- argumentos do Godot]");
                return 0;
            }
            // Localiza o projeto e as ferramentas antes de iniciar processos.
            Options options = Parse(args);
            string root = FindProjectRoot();
            string work = Path.Combine(root, ".work");
            Directory.CreateDirectory(work);
            string dotnet = ResolveDotnet(root, options.Dotnet);
            string? godot = ResolveGodot(root, options.Godot);
            var environment = DevelopmentEnvironment(root, dotnet);
            PreparePackageFeed(work, godot);
            // Interrompe a execução se a compilação falhar.
            Console.WriteLine("Compilando CALOPSET (C#)...");
            int build = await RunProcess(dotnet,
                ["build", "Calopset.csproj", "--nologo", "--ignore-failed-sources", "--disable-build-servers"],
                root, environment);
            if (build != 0 || options.Action == "build") return build;
            if (godot == null)
                throw new InvalidOperationException("Godot .NET não encontrado. Use --godot \"caminho do executável\" ou configure GODOT4.");

            // Escolhe os argumentos de execução, editor ou verificação visual.
            var engine = new List<string> { "--path", root };
            switch (options.Action)
            {
                case "editor": engine.Add("--editor"); break;
                case "test": engine.Add("--headless"); break;
                case "capture": engine.AddRange(["--audio-driver", "Dummy"]); break;
            }
            engine.AddRange(options.EngineArguments);
            // Os testes usam outro salvamento desde a inicialização do Godot.
            if (options.Action is "test" or "capture")
            {
                environment["CALOPSET_SAVE_PATH"] = Path.Combine(work, "cmd-test-bootstrap.json");
                engine.AddRange(["res://tests/TestRunner.tscn", "--", options.Action == "test" ? "--suite=all" : "--suite=ui"]);
            }
            return await RunProcess(godot, engine, root, environment);
        }
        // Devolve a falha ao CMD com uma mensagem curta.
        catch (Exception error)
        {
            Console.Error.WriteLine("CALOPSET: " + error.Message);
            return 1;
        }
    }

    // Lê a ação e separa as opções do launcher dos argumentos do Godot.
    private static Options Parse(string[] args)
    {
        string action = args.Length == 0 ? "run" : args[0].ToLowerInvariant();
        if (action is not ("run" or "editor" or "build" or "test" or "capture"))
            throw new ArgumentException("Ação inválida. Use run, editor, build, test ou capture.");
        string? godot = null, dotnet = null;
        var engine = new List<string>();
        for (int index = 1; index < args.Length; index++)
        {
            string argument = args[index];
            if (argument == "--")
            {
                engine.AddRange(args[(index + 1)..]);
                break;
            }
            if (argument is not ("--godot" or "--dotnet") || index + 1 == args.Length)
                throw new ArgumentException("Opção inválida: " + argument + ". Use -- antes dos argumentos do Godot.");
            string value = args[++index];
            if (argument == "--godot") godot = value;
            else dotnet = value;
        }
        return new Options(action, godot, dotnet, engine.ToArray());
    }

    // Usa a pasta informada pelo CMD ou procura o projeto nas pastas acima.
    private static string FindProjectRoot()
    {
        string? configured = Environment.GetEnvironmentVariable("CALOPSET_ROOT");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(Path.Combine(configured, "Calopset.csproj")))
            return Path.GetFullPath(configured);
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Calopset.csproj"))) return directory.FullName;
        throw new DirectoryNotFoundException("Não foi possível localizar Calopset.csproj.");
    }

    // Prioriza o SDK informado, depois o local e por último o PATH.
    private static string ResolveDotnet(string root, string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath)) return RequireExecutable(explicitPath, root);
        string? configured = Environment.GetEnvironmentVariable("CALOPSET_DOTNET");
        if (!string.IsNullOrWhiteSpace(configured)) return RequireExecutable(configured, root);
        string local = Path.Combine(root, ".work", "dotnet", "dotnet.exe");
        if (File.Exists(local)) return local;
        return OnPath("dotnet") ?? throw new FileNotFoundException("Instale o SDK .NET 10 ou informe --dotnet.");
    }

    // Procura o Godot no argumento, na variável de ambiente, no JSON ou no PATH.
    private static string? ResolveGodot(string root, string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath)) return RequireExecutable(explicitPath, root);
        string? configured = Environment.GetEnvironmentVariable("GODOT4");
        if (!string.IsNullOrWhiteSpace(configured)) return RequireExecutable(configured, root);
        string file = Path.Combine(root, ".work", "development.json");
        if (File.Exists(file))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            if (document.RootElement.TryGetProperty("godot", out JsonElement property)
                && property.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(property.GetString()))
                return RequireExecutable(property.GetString()!, root);
        }
        return OnPath("godot") ?? OnPath("godot4");
    }

    // Converte o caminho para absoluto e recusa um executável ausente.
    private static string RequireExecutable(string value, string root)
    {
        string path = Path.GetFullPath(value.Trim().Trim('"'), root);
        if (!File.Exists(path)) throw new FileNotFoundException("Executável não encontrado: " + path);
        return path;
    }

    // Procura o executável nas pastas do PATH.
    private static string? OnPath(string name)
    {
        foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            string candidate = Path.Combine(entry.Trim().Trim('"'), name + (OperatingSystem.IsWindows() ? ".exe" : ""));
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    // Define SDK e cache apenas para os processos abertos pelo launcher.
    private static Dictionary<string, string> DevelopmentEnvironment(string root, string dotnet)
    {
        string sdkDirectory = Path.GetDirectoryName(dotnet)!;
        return new()
        {
            ["DOTNET_ROOT"] = sdkDirectory,
            ["DOTNET_CLI_HOME"] = Path.Combine(root, ".work", "dotnet-home"),
            ["NUGET_PACKAGES"] = Path.Combine(root, ".work", "nuget-packages"),
            ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
            ["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false",
            ["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false",
            ["PATH"] = sdkDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
        };
    }

    // Copia os pacotes fornecidos pelo Godot para o cache local de compilação.
    private static void PreparePackageFeed(string work, string? godot)
    {
        string target = Path.Combine(work, "nuget");
        Directory.CreateDirectory(target);
        if (godot == null) return;
        string source = Path.Combine(Path.GetDirectoryName(godot)!, "GodotSharp", "Tools", "nupkgs");
        if (!Directory.Exists(source)) return;
        foreach (string package in Directory.EnumerateFiles(source, "*.nupkg"))
            File.Copy(package, Path.Combine(target, Path.GetFileName(package)), true);
    }

    // Passa argumentos separados para preservar caminhos com espaços e aspas.
    private static async Task<int> RunProcess(string executable, IEnumerable<string> arguments, string root,
        IReadOnlyDictionary<string, string> environment)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = root };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        foreach (var (key, value) in environment) start.Environment[key] = value;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Não foi possível iniciar " + executable);
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}
