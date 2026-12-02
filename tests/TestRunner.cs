using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Psita.Tests;

/// <summary>Executa os testes de regras e de interface com dados isolados.</summary>
public partial class TestRunner : Node
{
    public override async void _Ready()
    {
        var context = new TestContext(this);
        try
        {
            // Escolhe a suíte pelo argumento recebido na linha de comando.
            var arguments = OS.GetCmdlineUserArgs();
            var suite = arguments.FirstOrDefault(value => value.StartsWith("--suite=", StringComparison.Ordinal))?[8..] ?? "all";
            if (suite is not ("state" or "ui" or "all"))
                throw new ArgumentException("Use --suite=state, --suite=ui ou --suite=all.");

            // Desliga o ciclo automático e aponta o progresso para a pasta de teste.
            var game = GetTree().Root.GetNodeOrNull<GameManager>("GameManager");
            context.Expect(game != null, "autoload C# GameManager disponível");
            if (game == null)
                throw new InvalidOperationException("O projeto precisa carregar o autoload C# GameManager.");
            game.AutosaveEnabled = false;
            game.AutoLoadEnabled = false;
            game.SetProcess(false);
            game.SavePath = context.WorkPath("ui-save.json");
            game.ResetGame();
            OS.SetEnvironment("PSITA_SAVE_PATH", game.SavePath);

            // Os testes de estado rodam sem montar as telas.
            if (suite is "state" or "all")
                StateTests.Run(context);
            if (suite is "ui" or "all")
            {
                // Espera o root terminar de iniciar antes de adicionar a cena.
                await context.AwaitFrames(1);
                var scene = GD.Load<PackedScene>("res://scenes/main.tscn");
                var main = scene.Instantiate<Main>();
                context.Expect(main.Name == "Psita", "cena principal mantém a identidade Psita");
                GetTree().Root.AddChild(main);
                await context.AwaitFrames();
                context.Expect(main.IsInsideTree(), "cena principal entrou na árvore");
                if (!main.IsInsideTree())
                {
                    main.Free();
                    throw new InvalidOperationException("A cena principal não entrou na árvore; fluxo UI interrompido.");
                }
                // Exercita os controles reais e remove a cena ao terminar.
                await new UiTests(main, game, context).Run();
                main.QueueFree();
                await context.AwaitFrames();
            }
        }
        catch (Exception error)
        {
            context.Expect(false, "exceção no runner: " + error);
        }
        // O código de saída permite detectar falhas pelo CMD ou por outro processo.
        GD.Print($"PSITA C#: {context.Checks} verificações; {context.Failures} falhas.");
        GetTree().Quit(context.Failures == 0 ? 0 : 1);
    }
}

/// <summary>Centraliza contagem de falhas, arquivos temporários e espera de frames.</summary>
public sealed class TestContext
{
    public Node Owner { get; }
    public int Checks { get; private set; }
    public int Failures { get; private set; }
    public Window Root => Owner.GetTree().Root;
    public bool CaptureEnabled => DisplayServer.GetName() != "headless";

    public TestContext(Node owner)
    {
        // Guarda os arquivos de teste fora dos dados do jogador.
        Owner = owner;
        Directory.CreateDirectory(ProjectSettings.GlobalizePath("res://.work"));
    }

    // Converte o nome do arquivo em um caminho absoluto da pasta de trabalho.
    public string WorkPath(string name) => ProjectSettings.GlobalizePath("res://.work/" + name);

    // Conta toda verificação e registra somente as que falharam.
    public void Expect(bool condition, string description)
    {
        Checks++;
        if (condition)
            return;
        Failures++;
        GD.PushError("FALHOU: " + description);
    }

    // Dá tempo para o Godot aplicar sinais, remoções e ajustes de layout.
    public async Task AwaitFrames(int count = 3)
    {
        for (var index = 0; index < count; index++)
            await Owner.ToSignal(Owner.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    // Evita falhas causadas por pequenas diferenças de ponto flutuante.
    public static bool Nearly(double left, double right, double tolerance = 0.0001) => Math.Abs(left - right) <= tolerance;
}
