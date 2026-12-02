using System.Diagnostics;
using System.Text.Json;

namespace Psita.Development;

/// <summary>Compila e abre o projeto pelo CMD, sem depender do PowerShell.</summary>
internal static class Program
{
    // Preserva a identidade Android para atualizar o aplicativo sem perder dados.
    private const string AndroidPackage = "com.calopset.game";

    // Agrupa a ação, os executáveis escolhidos e os argumentos do Godot.
    private sealed record Options(string Action, string? Godot, string? Dotnet, string? Device, string[] EngineArguments);
    private sealed record AndroidTools(string Adb);

    // Prepara o ambiente, compila o jogo e executa a ação solicitada.
    public static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0] is "--help" or "-h" or "help")
            {
                Console.WriteLine("project.cmd [run|editor|build|test|capture|export-android|install-android] [--godot caminho] [--dotnet caminho] [--device serial] [-- argumentos do Godot]");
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
            AddAndroidEnvironment(root, environment);
            PreparePackageFeed(work, godot);
            // Interrompe a execução se a compilação falhar.
            Console.WriteLine("Compilando PSITA (C#)...");
            int build = await RunProcess(dotnet,
                ["build", "Psita.csproj", "--nologo", "--ignore-failed-sources", "--disable-build-servers"],
                root, environment);
            if (build != 0 || options.Action == "build") return build;
            if (godot == null)
                throw new InvalidOperationException("Godot .NET não encontrado. Use --godot \"caminho do executável\" ou configure GODOT4.");

            if (options.Action is "export-android" or "install-android")
            {
                AndroidTools android = RequireAndroidTools(environment);
                string apk = Path.Combine(root, "build", "android", "psita-debug.apk");
                Directory.CreateDirectory(Path.GetDirectoryName(apk)!);
                // Mantém os arquivos exportados fora da importação de recursos.
                File.WriteAllText(Path.Combine(root, "build", ".gdignore"), "");
                var export = new List<string> { "--headless", "--path", root, "--export-debug", "Android", apk };
                export.AddRange(options.EngineArguments);
                Console.WriteLine("Exportando APK Android de teste...");
                int result = await RunProcess(godot, export, root, environment);
                if (result != 0) return result;
                if (!File.Exists(apk) || new FileInfo(apk).Length == 0)
                    throw new InvalidOperationException("O Godot terminou sem produzir o APK. Confira as mensagens de exportação.");
                Console.WriteLine("APK gerado: " + apk);
                return options.Action == "install-android"
                    ? await InstallAndroid(android.Adb, options.Device, apk, root, environment)
                    : 0;
            }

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
                environment["PSITA_SAVE_PATH"] = Path.Combine(work, "cmd-test-bootstrap.json");
                engine.AddRange(["res://tests/TestRunner.tscn", "--", options.Action == "test" ? "--suite=all" : "--suite=ui"]);
            }
            return await RunProcess(godot, engine, root, environment);
        }
        // Devolve a falha ao CMD com uma mensagem curta.
        catch (Exception error)
        {
            Console.Error.WriteLine("PSITA: " + error.Message);
            return 1;
        }
    }

    // Lê a ação e separa as opções do launcher dos argumentos do Godot.
    private static Options Parse(string[] args)
    {
        string action = args.Length == 0 ? "run" : args[0].ToLowerInvariant();
        if (action is not ("run" or "editor" or "build" or "test" or "capture" or "export-android" or "install-android"))
            throw new ArgumentException("Ação inválida. Use run, editor, build, test, capture, export-android ou install-android.");
        string? godot = null, dotnet = null, device = null;
        var engine = new List<string>();
        for (int index = 1; index < args.Length; index++)
        {
            string argument = args[index];
            if (argument == "--")
            {
                engine.AddRange(args[(index + 1)..]);
                break;
            }
            if (argument is not ("--godot" or "--dotnet" or "--device") || index + 1 == args.Length)
                throw new ArgumentException("Opção inválida: " + argument + ". Use -- antes dos argumentos do Godot.");
            string value = args[++index];
            if (argument == "--godot") godot = value;
            else if (argument == "--dotnet") dotnet = value;
            else device = value;
        }
        return new Options(action, godot, dotnet, device, engine.ToArray());
    }

    // Usa a pasta informada pelo CMD ou procura o projeto nas pastas acima.
    private static string FindProjectRoot()
    {
        string? configured = Environment.GetEnvironmentVariable("PSITA_ROOT");
        // Aceita a variável antiga de quem executa o launcher diretamente.
        if (string.IsNullOrWhiteSpace(configured)) configured = Environment.GetEnvironmentVariable("CALOPSET_ROOT");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(Path.Combine(configured, "Psita.csproj")))
            return Path.GetFullPath(configured);
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Psita.csproj"))) return directory.FullName;
        throw new DirectoryNotFoundException("Não foi possível localizar Psita.csproj.");
    }

    // Prioriza o SDK informado, depois o local e por último o PATH.
    private static string ResolveDotnet(string root, string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath)) return RequireExecutable(explicitPath, root);
        string? configured = Environment.GetEnvironmentVariable("PSITA_DOTNET");
        if (string.IsNullOrWhiteSpace(configured)) configured = Environment.GetEnvironmentVariable("CALOPSET_DOTNET");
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

    // Mantém as ferramentas Android no ambiente dos processos deste projeto.
    private static void AddAndroidEnvironment(string root, Dictionary<string, string> environment)
    {
        string sdk = ConfiguredDirectory(root, "androidSdk", "ANDROID_HOME", ".work/android-sdk");
        string java = ConfiguredDirectory(root, "javaSdk", "JAVA_HOME", ".work/jdk17");
        var paths = new List<string>();
        if (Directory.Exists(sdk))
        {
            environment["ANDROID_HOME"] = sdk;
            environment["ANDROID_SDK_ROOT"] = sdk;
            paths.Add(Path.Combine(sdk, "platform-tools"));
        }
        if (Directory.Exists(java))
        {
            environment["JAVA_HOME"] = java;
            paths.Add(Path.Combine(java, "bin"));
        }
        paths.Add(environment["PATH"]);
        environment["PATH"] = string.Join(Path.PathSeparator, paths);
    }

    // Prioriza a configuração local, depois o ambiente e as ferramentas da pasta de trabalho.
    private static string ConfiguredDirectory(string root, string key, string variable, string fallback)
    {
        string file = Path.Combine(root, ".work", "development.json");
        if (File.Exists(file))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            if (document.RootElement.TryGetProperty(key, out JsonElement property)
                && property.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(property.GetString()))
                return Path.GetFullPath(property.GetString()!, root);
        }
        string? configured = Environment.GetEnvironmentVariable(variable);
        return Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? fallback : configured, root);
    }

    // Recusa a exportação antes de chamar ferramentas que ainda não foram preparadas.
    private static AndroidTools RequireAndroidTools(IReadOnlyDictionary<string, string> environment)
    {
        string sdk = environment.GetValueOrDefault("ANDROID_HOME") ?? "";
        string java = environment.GetValueOrDefault("JAVA_HOME") ?? "";
        string adb = Path.Combine(sdk, "platform-tools", OperatingSystem.IsWindows() ? "adb.exe" : "adb");
        string javaExecutable = Path.Combine(java, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        string buildTools = Path.Combine(sdk, "build-tools");
        bool hasSigner = Directory.Exists(buildTools) && Directory.EnumerateDirectories(buildTools)
            .Any(directory => File.Exists(Path.Combine(directory, OperatingSystem.IsWindows() ? "apksigner.bat" : "apksigner")));
        if (!File.Exists(adb) || !hasSigner)
            throw new InvalidOperationException("Android SDK incompleto. Configure androidSdk em .work/development.json; consulte docs/ANDROID.md.");
        if (!File.Exists(javaExecutable))
            throw new InvalidOperationException("JDK não encontrado. Configure javaSdk em .work/development.json; consulte docs/ANDROID.md.");
        return new AndroidTools(adb);
    }

    // Instala sem apagar os dados e abre o aplicativo no aparelho autorizado.
    private static async Task<int> InstallAndroid(string adb, string? requestedDevice, string apk, string root,
        IReadOnlyDictionary<string, string> environment)
    {
        var devices = await RunCapturedProcess(adb, ["devices"], root, environment);
        if (devices.ExitCode != 0)
            throw new InvalidOperationException("Não foi possível listar os aparelhos Android. " + devices.Output.Trim());
        var states = devices.Output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length >= 2 && parts[0] != "List" && !parts[0].StartsWith('*'))
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);
        string[] authorized = states.Where(pair => pair.Value == "device").Select(pair => pair.Key).ToArray();
        string device;
        if (!string.IsNullOrWhiteSpace(requestedDevice))
        {
            if (!states.TryGetValue(requestedDevice, out string? state) || state != "device")
                throw new InvalidOperationException("O aparelho informado não está autorizado. Ative a depuração USB e aceite a autorização no celular.");
            device = requestedDevice;
        }
        else if (authorized.Length == 1) device = authorized[0];
        else if (authorized.Length > 1)
            throw new InvalidOperationException("Há mais de um aparelho conectado. Use install-android --device SERIAL. Aparelhos: " + string.Join(", ", authorized));
        else if (states.Values.Contains("unauthorized"))
            throw new InvalidOperationException("Desbloqueie o celular e aceite a autorização de depuração USB. O APK já foi gerado.");
        else
            throw new InvalidOperationException("Nenhum aparelho Android autorizado. Conecte por USB, ative a depuração USB e tente novamente. O APK já foi gerado.");

        Console.WriteLine("Instalando no aparelho " + device + "...");
        int install = await RunProcess(adb, ["-s", device, "install", "-r", "-t", apk], root, environment);
        if (install != 0) return install;
        return await RunProcess(adb,
            ["-s", device, "shell", "monkey", "-p", AndroidPackage, "-c", "android.intent.category.LAUNCHER", "1"], root, environment);
    }

    // Lê a saída do adb sem bloquear os seus canais de texto.
    private static async Task<(int ExitCode, string Output)> RunCapturedProcess(string executable, IEnumerable<string> arguments,
        string root, IReadOnlyDictionary<string, string> environment)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        foreach (var (key, value) in environment) start.Environment[key] = value;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Não foi possível iniciar " + executable);
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output + Environment.NewLine + await error);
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
