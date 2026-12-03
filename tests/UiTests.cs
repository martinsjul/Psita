using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using GFile = Godot.FileAccess;

namespace Psita.Tests;

/// <summary>Verifica as telas acionando os sinais dos controles reais.</summary>
public sealed class UiTests
{
    // Mantém as referências usadas pelos fluxos e pelas verificações de layout.
    private readonly Main _main;
    private readonly GameManager _game;
    private readonly TestContext _context;
    private GameData _grownChickState = GameManager.InitialData();
    private string _layoutContext = "";
    private static readonly string[] StatKeys = { "fome", "higiene", "energia", "felicidade" };

    // Reutiliza a cena e o estado isolado preparados pelo executor.
    public UiTests(Main main, GameManager game, TestContext context)
    {
        _main = main;
        _game = game;
        _context = context;
    }

    // Executa os fluxos na ordem em que a partida libera cada função.
    public async Task Run()
    {
        var firstCheck = _context.Checks;
        var header = Find("Header");
        Expect(header != null && header.FindChildren("*", "Label", true, false).OfType<Label>()
            .Any(label => label.IsVisibleInTree() && label.Text == "PSITA"), "cabeçalho exibe a marca PSITA");
        Expect(Catalog.StageOrder.SequenceEqual(new[] { "ovo", "filhote" }), "somente ovo e filhote estão ativos");
        Expect(Catalog.Rewards.Count == 6 && !Catalog.Rewards.ContainsKey("grownUp"), "seis conquistas ativas sem prêmio de adulta");
        await Resize(new Vector2I(480, 900));
        await OnboardingAndHatching();
        await ChickArtAndAccessories();
        await CareAndEvolution();
        await ShopAndAccessories();
        await RewardsAndHelp();
        await BackupControls();
        await ToastFeedback();
        await RealTimeBathReaction();
        await FloatingArt();
        await AnimatedFrames();
        _grownChickState = _game.Data.Clone();
        await LayoutsAndCaptures();
        await ResetConfirmation();
        GD.Print($"PSITA interface C#: {_context.Checks - firstCheck} verificações.");
    }

    // Agrupa asserções, busca de controles e espera de atualização.
    private void Expect(bool condition, string description) => _context.Expect(condition, description);
    private Task Settle() => _context.AwaitFrames();
    private Node? Find(string id) => _main.FindChild(id, true, false);
    private T? Find<T>(string id) where T : Node => Find(id) as T;

    // Registra a falta de um botão antes de tentar acioná-lo.
    private Button? Button(string id)
    {
        var button = Find<Button>(id);
        Expect(button != null, "controle existe: " + id);
        return button;
    }

    // Aciona o botão por sinal, sem usar tela ou mouse.
    private async Task Press(string id)
    {
        var button = Button(id);
        if (button != null)
        {
            Expect(button.IsVisibleInTree(), "controle ativo: " + id);
            Expect(!button.Disabled, "controle habilitado: " + id);
            if (!button.Disabled)
                button.EmitSignal(Godot.Button.SignalName.Pressed);
        }
        await Settle();
        if (Find("ConfirmationModal") != null)
            CheckModalFocus();
    }

    // O teclado deve circular só entre confirmar e cancelar enquanto o modal estiver aberto.
    private void CheckModalFocus()
    {
        var modal = Find<Control>("ConfirmationModal");
        var confirm = Find<Button>("ConfirmButton");
        var cancel = Find<Button>("CancelButton");
        Expect(modal != null && confirm != null && cancel != null, "modal oferece confirmar e cancelar");
        if (modal == null || confirm == null || cancel == null)
            return;
        var focused = _context.Root.GuiGetFocusOwner();
        Expect(focused != null && modal.IsAncestorOf(focused), "foco permanece dentro da confirmação");
        Expect(confirm.GetNodeOrNull(confirm.FocusNext) == cancel, "Tab de confirmar aponta cancelar");
        Expect(confirm.GetNodeOrNull(confirm.FocusPrevious) == cancel, "Shift+Tab de confirmar aponta cancelar");
        Expect(cancel.GetNodeOrNull(cancel.FocusNext) == confirm, "Tab de cancelar aponta confirmar");
        Expect(cancel.GetNodeOrNull(cancel.FocusPrevious) == confirm, "Shift+Tab de cancelar aponta confirmar");
    }

    // Confere se a navegação terminou na tela solicitada.
    private async Task Navigate(string destination)
    {
        _main.Navigate(destination, false);
        await Settle();
        Expect(_main.Route == destination, "rota: " + destination);
    }

    // Ajusta a área lógica e a janela para testar o mesmo layout em outros tamanhos.
    private async Task Resize(Vector2I dimensions)
    {
        _context.Root.ContentScaleSize = dimensions;
        _context.Root.Size = dimensions;
        await Settle();
    }

    // Cada cuidado deve voltar ao início com o saldo atualizado.
    private void ExpectHome()
    {
        Expect(_main.Route == "home", "ação retorna ao início");
        var balance = Find<Label>("CoinBalance");
        Expect(balance != null && balance.Text == _game.Data.Coins.ToString(), "saldo da interface reflete o modelo");
    }

    // Percorre nome inválido, criação válida e nascimento após três aquecimentos.
    private async Task OnboardingAndHatching()
    {
        Expect(_main.Route == "welcome", "sem progresso inicia na apresentação");
        var resume = Button("ContinueButton");
        Expect(resume != null && resume.Disabled, "continuar bloqueado antes da criação");
        await Capture("welcome");
        await Press("StartButton");
        Expect(_main.Route == "create", "iniciar abre criação");
        var name = Find<LineEdit>("PetNameInput");
        Expect(name != null, "campo de nome disponível");
        if (name != null) name.Text = "   ";
        await Press("CreatePetButton");
        Expect(_main.Route == "create" && !_game.HasPet(), "nome vazio não cria pet");
        Expect(_game.LastError.Length > 0, "nome inválido produz feedback");
        if (name != null) name.Text = "Pipoca!";
        await Press("CreatePetButton");
        Expect(!_game.HasPet(), "caractere inválido não cria pet");
        if (name != null) name.Text = "  Pipoca  ";
        await Press("CreatePetButton");
        ExpectHome();
        Expect(_game.Data.Name == "Pipoca" && _game.Data.Stage == "ovo", "criação normaliza nome e recebe ovo");
        Expect(Find("Action_feed") == null, "ovo não mostra ações de filhote");
        await Capture("ovo");
        for (var index = 0; index < 3; index++)
        {
            await Press("WarmEggButton");
            Expect(_game.Data.Warmth == Math.Min(100, 34 * (index + 1)), $"aquecimento {index + 1} altera progresso");
        }
        Expect(_game.Data.Stage == "filhote", "terceiro aquecimento choca ovo");
        Expect(Find("WarmEggButton") == null && Find("Action_feed") != null, "nascimento troca controles do início");
        await Capture("filhote");
    }

    // Confere humores e acessórios do filhote usando a mesma arte da adulta.
    private async Task ChickArtAndAccessories()
    {
        var original = _game.Data.Clone();
        var moods = new Dictionary<string, string> { ["fome"] = "com_fome", ["higiene"] = "sujin", ["energia"] = "cansado", ["felicidade"] = "entediado" };
        foreach (var pair in moods)
        {
            _game.Data = original.Clone();
            foreach (var key in StatKeys) _game.Data.Stats[key] = 65;
            _game.Data.Stats[pair.Key] = 10;
            _game.AdvanceTime(0);
            await Settle();
            var sprite = Find<TextureRect>("PetSprite");
            Expect(_game.Data.Stage == "filhote", "humor mantém a fase de filhote");
            Expect(_main.CurrentPortrait?.AnimationKey == pair.Value, "retrato filhote anima o humor: " + pair.Value);
            Expect(sprite?.Texture is not null and not AtlasTexture, "filhote usa o PNG completo de humor");
            int lowAlerts = 0;
            if (_main.CurrentStats != null)
                foreach (var control in _main.CurrentStats.FindChildren("*", "Label", true, false))
                    if (control is Label { Text: "Baixa", Visible: true } alert)
                    {
                        lowAlerts++;
                        Expect(alert.GetLineCount() == 1, "aviso de necessidade baixa permanece em uma linha");
                    }
            Expect(lowAlerts == 1, "necessidade baixa exibe um aviso legível");
            await Capture("filhote-" + pair.Value);
        }

        // Confere o enquadramento dos acessórios na fase de filhote.
        _game.Data = original.Clone();
        _game.Data.Inventory["hat"] = 1;
        _game.Data.Inventory["bow"] = 1;
        foreach (var accessory in new[] { "hat", "bow" })
        {
            _game.Data.Stage = "filhote";
            _game.Data.Growth = 0;
            Expect(_game.Equip(accessory), "filhote equipa acessório: " + accessory);
            await Navigate("home");
            var chickSprite = Find<TextureRect>("PetSprite");
            var chickAccessory = Find<TextureRect>(accessory == "hat" ? "Hat" : "Bow");
            Expect(chickSprite != null && chickAccessory != null && chickAccessory.IsVisibleInTree(), "filhote exibe acessório: " + accessory);
            var chickPosition = chickAccessory?.Position ?? Vector2.Zero;
            var chickSize = chickAccessory?.Size ?? Vector2.Zero;
            var birdPosition = chickSprite?.Position ?? Vector2.Zero;
            var birdSize = chickSprite?.Size ?? Vector2.Zero;
            await Capture("filhote-" + accessory);
            // Comparação com a adulta reservada para uma fase futura.
            /*
            _game.Data.Stage = "adulto";
            _game.Data.Growth = 60;
            _game.AdvanceTime(0);
            await Settle();
            var adultSprite = Find<TextureRect>("PetSprite");
            var adultAccessory = Find<TextureRect>(accessory == "hat" ? "Hat" : "Bow");
            Expect(adultSprite != null && adultSprite.Size.IsEqualApprox(birdSize) && adultSprite.Position.IsEqualApprox(birdPosition), "filhote e adulta compartilham enquadramento do sprite");
            Expect(adultAccessory != null && adultAccessory.Position.IsEqualApprox(chickPosition) && adultAccessory.Size.IsEqualApprox(chickSize), "acessório alinha igual no filhote e adulta: " + accessory);
            */
            Expect(chickSprite != null && birdSize.X > 0 && birdSize.Y > 0, "filhote recebe área para o sprite");
            Expect(chickAccessory != null && chickSize.X > 0 && chickSize.Y > 0
                && chickPosition.IsFinite() && birdPosition.IsFinite(), "acessório fica enquadrado no filhote");
        }
        // Devolve o estado inicial para não alterar os seis cuidados do fluxo seguinte.
        _game.Data = original.Clone();
        _game.AdvanceTime(0);
        await Navigate("home");
        Expect(_game.Data.Stage == "filhote" && _game.Data.Growth == 0 && _game.Data.Counters["care"] == 0, "testes de arte preservam estado inicial dos seis cuidados");
    }

    // Exercita os cuidados e confere evolução, barras e bloqueio por falta de estoque.
    private async Task CareAndEvolution()
    {
        _game.AdvanceTime(600);
        await Settle();
        var foodCount = _game.Data.Inventory["fruta"];
        var hunger = _game.Data.Stats["fome"];
        await Press("Action_feed");
        Expect(_main.Route == "feed", "alimentação abre inventário");
        await Press("Use_fruta");
        ExpectHome();
        Expect(_game.Data.Inventory["fruta"] == foodCount - 1 && _game.Data.Stats["fome"] == hunger + 18, "fruta consome unidade e aumenta saciedade");
        CheckToast("primeira alimentação");
        await CaptureToast("first-feed");
        await Press("Action_feed"); await Press("Use_sementes"); ExpectHome();
        await Press("Action_care");
        Expect(_main.Route == "care", "higiene é acessível pelos cuidados");
        await Press("Use_sabao"); ExpectHome();
        await Press("Action_care"); await Press("Use_lenco"); ExpectHome();
        var joy = _game.Data.Stats["felicidade"];
        await Press("Action_play"); await Press("Use_brinquedo"); ExpectHome();
        Expect(_game.Data.Stats["felicidade"] == joy + 15, "brinquedo produz ganho próprio");
        Expect(_game.Data.Stage == "filhote" && _game.Data.Growth == 50, "filhote continua filhote após cinco cuidados");
        joy = _game.Data.Stats["felicidade"];
        await Press("Action_play"); await Press("MusicButton"); ExpectHome();
        Expect(_game.Data.Stats["felicidade"] == joy + 8, "música gratuita tem ganho distinto");
        // Transição e captura da adulta reservadas para uma fase futura.
        // Expect(_game.Data.Stage == "adulto" && _game.Data.Counters["care"] == 6, "seis cuidados fazem filhote crescer");
        // await Capture("adulto");
        Expect(_game.Data.Stage == "filhote" && _game.Data.Growth == 60 && _game.Data.Counters["care"] == 6,
            "seis cuidados completam o crescimento sem criar uma fase adulta");
        await Capture("filhote-crescimento");
        await SleepingControls();
        // Barras e percentuais precisam acompanhar o desgaste sem reabrir a tela.
        _game.AdvanceTime(60);
        await Settle();
        foreach (var key in StatKeys)
        {
            var name = char.ToUpperInvariant(key[0]) + key[1..] + "Bar";
            var bar = Find<ProgressBar>(name);
            Expect(bar != null && Math.Abs(bar.Value - _game.Data.Stats[key]) <= 0.51, "barra acompanha decaimento: " + key);
            var stats = _main.CurrentStats;
            Expect(stats != null && stats.ValueLabels.TryGetValue(key, out var amount) && amount.Text == $"{Math.Round(_game.Data.Stats[key], MidpointRounding.AwayFromZero):0}%", "percentual acompanha decaimento: " + key);
        }
        // Verifica as mensagens tanto de sucesso quanto de falha ao salvar.
        _game.EmitSignal(GameManager.SignalName.Saved, true);
        await Settle();
        Expect(Find<Label>("SaveStatus")?.Text == "Progresso salvo", "sucesso de salvamento tem indicador");
        _game.EmitSignal(GameManager.SignalName.Saved, false);
        await Settle();
        Expect(Find<Label>("SaveStatus")?.Text == "Não foi possível salvar", "falha de salvamento tem indicador");
        await Press("EvolutionButton");
        Expect(_main.Route == "evolution", "evolução abre tela própria");
        CheckActiveEvolution();
        await Capture("evolution");
        await Navigate("home");
        _game.Data.Inventory["fruta"] = 0;
        await Press("Action_feed");
        var empty = Button("Use_fruta");
        Expect(empty != null && empty.Disabled, "estoque vazio desabilita uso");
        _game.Data.Inventory["fruta"] = 3;
        await Navigate("home");
    }

    // Confere o sono contínuo, a navegação e os dois caminhos para acordar.
    private async Task SleepingControls()
    {
        double energy = _game.Data.Stats["energia"];
        int care = _game.Data.Counters["care"];
        int rests = _game.Data.Counters["rests"];
        int coins = _game.Data.Coins;
        await Press("Action_rest");
        Expect(_main.Route == "rest", "descansar abre os controles de sono");
        await Press("SleepButton");
        ExpectHome();
        Expect(TestContext.Nearly(_game.Data.Stats["energia"], energy), "começar a dormir não recupera energia imediatamente");
        Expect(_game.Data.Counters["care"] == care && _game.Data.Counters["rests"] == rests,
            "começar a dormir não conta como cuidado concluído");
        CheckSleepingHome();
        double remaining = _game.GetSleepSecondsRemaining();
        Expect(TestContext.Nearly(remaining, (100 - energy) * 12), "tempo restante corresponde à recuperação de cinco pontos por minuto");

        // Avança o relógio sem esperar minutos reais nem contar o cuidado antes de acordar.
        _game.AdvanceTime(6);
        await Settle();
        Expect(TestContext.Nearly(_game.Data.Stats["energia"], energy + 0.5), "energia aumenta progressivamente durante o sono");
        Expect(TestContext.Nearly(_game.GetSleepSecondsRemaining(), remaining - 6), "tempo restante diminui durante o sono");
        Expect(_game.Data.Counters["care"] == care && _game.Data.Counters["rests"] == rests,
            "recuperação parcial ainda não conclui o cuidado");
        CheckSleepingHome();

        // Loja e ajuda continuam acessíveis sem acordar a calopsita.
        await Press("Nav_shop");
        await Press("Category_comida");
        await Press("Buy_fruta");
        await Press("CancelButton");
        Expect(_game.Data.IsSleeping, "visitar a loja mantém o sono");
        await Press("OptionsButton");
        await Press("HelpButton");
        Expect(_main.Route == "help" && _game.Data.IsSleeping, "ajuda funciona durante o sono");
        await Press("HelpDoneButton");
        ExpectHome();
        CheckSleepingHome();

        _game.AdvanceTime(6);
        await Settle();
        Expect(TestContext.Nearly(_game.Data.Stats["energia"], energy + 1), "doze segundos de sono recuperam um ponto de energia");
        await Press("Action_rest");
        Expect(_main.Route == "rest" && Find("SleepButton") == null, "descanso aberto durante o sono oferece acordar");
        await Press("WakeUpButton");
        ExpectHome();
        Expect(!_game.Data.IsSleeping && _game.Data.Counters["care"] == care + 1
            && _game.Data.Counters["rests"] == rests + 1, "acordar após recuperar energia conclui um cuidado de descanso");
        Expect(TestContext.Nearly(_game.Data.Stats["energia"], energy + 1), "acordar mantém somente a energia recuperada");

        // Isola a energia no cenário longo e mantém os objetivos do restante do fluxo.
        foreach (string key in new[] { "fome", "higiene", "felicidade" }) _game.Data.Stats[key] = 100;
        _game.AdvanceTime(0);
        await Press("Action_rest");
        await Press("SleepButton");
        ExpectHome();
        _game.AdvanceTime(_game.GetSleepSecondsRemaining());
        await Settle();
        Expect(_game.Data.Stats["energia"] == 100 && _game.Data.IsSleeping, "energia cheia mantém o sono até o clique em acordar");
        Expect(_game.GetSleepSecondsRemaining() == 0, "energia cheia zera o tempo restante");
        CheckSleepingHome();
        _game.AdvanceTime(60);
        await Settle();
        Expect(_game.Data.Stats["energia"] == 100 && _game.Data.IsSleeping, "sono continua mesmo depois de alcançar energia máxima");
        Expect(_game.Data.Counters["care"] == care + 1 && _game.Data.Counters["rests"] == rests + 1,
            "energia cheia não conclui o cuidado antes de acordar");
        await Press("WakeUpButton");
        ExpectHome();
        Expect(!_game.Data.IsSleeping && _game.Data.Counters["care"] == care + 2
            && _game.Data.Counters["rests"] == rests + 2, "botão do início acorda e conclui o segundo descanso");
        Expect(_game.Data.Coins == coins, "dormir e acordar não geram moedas");
        foreach (string id in new[] { "Action_feed", "Action_care", "Action_play", "Action_rest" })
            Expect(Button(id) is { Disabled: false }, "acordar libera o controle: " + id);
    }

    // O início precisa mostrar o estado de sono e bloquear apenas os cuidados incompatíveis.
    private void CheckSleepingHome()
    {
        Expect(_main.Route == "home" && _game.Data.IsSleeping, "início mantém a calopsita dormindo");
        Expect(_game.GetMood() == "cansado" && _main.CurrentPortrait != null
            && _main.CurrentPortrait.AnimationKey == "dormindo",
            "sono mostra a animação dormindo no retrato");
        Expect(_main.FindChildren("*", "Label", true, false).OfType<Label>()
            .Any(label => label.IsVisibleInTree() && label.Text == "Dormindo"), "interface identifica o humor Dormindo");
        var status = Find<Label>("SleepStatusText");
        var remaining = Find<Label>("SleepRemainingText");
        Expect(status != null && status.IsVisibleInTree() && !string.IsNullOrWhiteSpace(status.Text), "estado do sono está visível");
        Expect(remaining != null && remaining.IsVisibleInTree() && !string.IsNullOrWhiteSpace(remaining.Text), "tempo restante do sono está visível");
        foreach (string id in new[] { "Action_feed", "Action_care", "Action_play" })
            Expect(Button(id) is { Disabled: true }, "sono bloqueia o controle: " + id);
        Expect(Button("Action_rest") is { Disabled: false }, "descanso permanece disponível durante o sono");
        Expect(Button("WakeUpButton") is { Disabled: false }, "início permite acordar a calopsita");
    }

    // Confere compra cancelada, compra confirmada e aplicação dos acessórios.
    private async Task ShopAndAccessories()
    {
        await Press("Nav_shop");
        Expect(_main.Route == "shop", "navegação inferior abre loja");
        var balance = _game.Data.Coins;
        var count = _game.Data.Inventory["fruta"];
        await Press("Buy_fruta");
        Expect(Find("ConfirmationModal") != null, "compra abre modal");
        Expect(_game.Data.Coins == balance && _game.Data.Inventory["fruta"] == count, "abrir confirmação não efetua compra");
        await Press("CancelButton");
        Expect(Find("ConfirmationModal") == null, "cancelar fecha confirmação");
        Expect(_game.Data.Coins == balance && _game.Data.Inventory["fruta"] == count, "cancelar mantém saldo e inventário");
        await Press("Buy_fruta"); await Press("ConfirmButton");
        Expect(Find("ConfirmationModal") == null, "confirmar fecha modal");
        Expect(_game.Data.Coins == balance - 10 && _game.Data.Inventory["fruta"] == count + 1, "confirmar compra aplica preço e unidade");
        await Press("Category_higiene");
        Expect(Find("Buy_sabao") != null && Find("Buy_fruta") == null, "categoria higiene exibe itens corretos");
        await Press("Category_brinquedos");
        Expect(Find("Buy_brinquedo") != null, "categoria brinquedos disponível");
        await Press("Category_cosmeticos");
        foreach (var key in new[] { "hat", "bow" })
        {
            await Press("Buy_" + key); await Press("ConfirmButton");
            Expect(_game.Data.Inventory[key] == 1, "compra acessório: " + key);
            var owned = Button("Buy_" + key);
            Expect(owned != null && owned.Disabled, "acessório único desabilita nova compra: " + key);
        }
        await Capture("shop");
        await Press("Nav_customize");
        foreach (var key in new[] { "hat", "bow" })
        {
            await Press("Equip_" + key);
            Expect(_game.Data.Accessory == key, "equipa pelo controle: " + key);
            var art = Find<CanvasItem>(key == "hat" ? "Hat" : "Bow");
            Expect(art != null && art.IsVisibleInTree(), "acessório equipado aparece no retrato: " + key);
        }
        await Capture("customize");
        await Press("RemoveAccessoryButton");
        Expect(_game.Data.Accessory.Length == 0, "remove acessório pelo controle");
        var remove = Button("RemoveAccessoryButton");
        Expect(remove != null && remove.Disabled, "remover desabilita quando não há acessório");
        // Sem saldo, o botão de compra precisa ficar bloqueado.
        await Press("Nav_shop"); await Press("Category_comida");
        balance = _game.Data.Coins;
        _game.Data.Coins = 0;
        await Navigate("shop");
        var unavailable = Button("Buy_fruta");
        Expect(unavailable != null && unavailable.Disabled, "saldo insuficiente desabilita compra");
        _game.Data.Coins = balance;
        await Navigate("home");
    }

    // Resgata os objetivos uma vez e percorre o acesso à ajuda.
    private async Task RewardsAndHelp()
    {
        // Completa dez cuidados úteis antes de resgatar os seis objetivos ativos.
        await Press("Action_feed"); await Press("Use_fruta"); ExpectHome();
        await Press("Action_care"); await Press("Use_sabao"); ExpectHome();
        Expect(_game.Data.Stage == "filhote" && _game.Data.Growth == 60 && _game.Data.Counters["care"] == 10,
            "dez cuidados mantêm filhote com crescimento completo");
        await Press("Nav_rewards");
        Expect(_main.Route == "rewards", "navegação abre conquistas");
        Expect(Find("Claim_grownUp") == null, "conquista da adulta não aparece para resgate");
        // Resgate da adulta reservado para uma fase futura.
        // var rewards = new Dictionary<string, int> { ["firstHatch"] = 15, ["firstFeeding"] = 20, ["firstBath"] = 15, ["firstPlay"] = 15, ["grownUp"] = 40 };
        var rewards = new Dictionary<string, int>
        {
            ["firstHatch"] = 15, ["firstFeeding"] = 20, ["firstBath"] = 15,
            ["firstPlay"] = 15, ["goodCare"] = 25, ["tenCare"] = 30
        };
        foreach (var pair in rewards)
        {
            var balance = _game.Data.Coins;
            await Press("Claim_" + pair.Key);
            Expect(_game.Data.Rewards[pair.Key].Claimed, "resgata conquista: " + pair.Key);
            Expect(_game.Data.Coins == balance + pair.Value, "conquista paga valor correto: " + pair.Key);
            Expect(Find("Claim_" + pair.Key) == null, "conquista resgatada não oferece segundo resgate: " + pair.Key);
        }
        await Capture("rewards");
        await Press("OptionsButton");
        Expect(_main.Route == "options", "ajuda e progresso abre pelo cabeçalho");
        await Capture("options");
        await Press("HelpButton");
        Expect(_main.Route == "help", "ajuda abre instruções");
        await Press("HelpDoneButton");
        ExpectHome();
    }

    // Selecionar um backup fecha o seletor e abre a confirmação da restauração.
    private async Task SelectImport(string path)
    {
        await Press("ImportBackupButton");
        var dialog = Find<FileDialog>("BackupFileDialog");
        Expect(dialog != null, "restaurar abre seletor de backup");
        dialog?.EmitSignal(FileDialog.SignalName.FileSelected, path);
        await Settle();
        Expect(Find("BackupFileDialog") == null, "selecionar arquivo fecha seletor");
        Expect(Find("ConfirmationModal") != null, "restauração exige confirmação");
        if (Find("ConfirmationModal") != null)
            CheckModalFocus();
    }

    // Exporta pela interface e compara cancelar com confirmar a restauração.
    private async Task BackupControls()
    {
        await Press("OptionsButton");
        var path = _context.WorkPath("ui-export-csharp.json");
        var originalBalance = _game.Data.Coins;
        await Press("ExportBackupButton");
        var dialog = Find<FileDialog>("BackupFileDialog");
        Expect(dialog != null, "exportar abre seletor de destino");
        dialog?.EmitSignal(FileDialog.SignalName.FileSelected, path);
        await Settle();
        Expect(GFile.FileExists(path), "selecionar destino grava backup");
        Expect(Find("BackupFileDialog") == null, "exportar fecha seletor");
        _game.Data.Coins += 41;
        await SelectImport(path); await Press("CancelButton");
        Expect(_game.Data.Coins == originalBalance + 41 && _main.Route == "options", "cancelar importação preserva progresso atual");
        await SelectImport(path); await Press("ConfirmButton");
        Expect(_main.Route == "home" && _game.Data.Coins == originalBalance, "confirmar importação restaura backup e abre início");
        // Estado da adulta reservado para uma fase futura.
        // Expect(_game.Data.Name == "Pipoca" && _game.Data.Stage == "adulto", "backup da interface preserva pet e evolução");
        Expect(_game.Data.Name == "Pipoca" && _game.Data.Stage == "filhote" && _game.Data.Growth == 60,
            "backup da interface preserva filhote e crescimento");
    }

    // Confere tamanho, texto e troca dos avisos, inclusive durante redimensionamento.
    private async Task ToastFeedback()
    {
        const string shortMessage = "Fruta utilizada! +3 moedas.";
        string longMessage = string.Join(" ", Enumerable.Repeat(
            "Primeira alimentação concluída. Abra Conquistas para resgatar suas moedas e continuar cuidando da calopsita.", 4));
        await Navigate("home");
        foreach (var dimensions in new[] { new Vector2I(320, 640), new Vector2I(480, 900), new Vector2I(900, 600) })
        {
            _main.ShowToast(longMessage);
            await Resize(dimensions);
            CheckToast("aviso longo após redimensionar");
            if (dimensions == new Vector2I(320, 640))
                await CaptureToast("long");
            _main.ShowToast(shortMessage);
            await Settle();
            CheckToast("aviso curto substitui o longo");
            Expect(Find<Label>("FeedbackText")?.Text == shortMessage, "mensagem curta substitui a anterior");
            _main.ShowToast(longMessage);
            _main.ShowToast(shortMessage);
            await Settle();
            CheckToast("avisos consecutivos");
            Expect(Find<Label>("FeedbackText")?.Text == shortMessage, "último aviso prevalece na mesma atualização");
        }

        // Um aviso novo recebe seu próprio prazo, sem herdar o término do anterior.
        _main.ShowToast("Primeiro aviso.");
        await _main.ToSignal(_context.Root.GetTree().CreateTimer(2.7), SceneTreeTimer.SignalName.Timeout);
        _main.ShowToast(shortMessage);
        await _main.ToSignal(_context.Root.GetTree().CreateTimer(0.7), SceneTreeTimer.SignalName.Timeout);
        Expect(Find<Control>("Feedback")?.IsVisibleInTree() == true, "novo aviso permanece após o prazo do anterior");
        var timer = Find<Godot.Timer>("ToastTimer");
        Expect(timer != null && timer.TimeLeft > 0, "aviso reinicia o temporizador");
        if (timer != null && timer.TimeLeft > 0)
            await _main.ToSignal(timer, Godot.Timer.SignalName.Timeout);
        await Settle();
        Expect(Find<Control>("Feedback")?.Visible == false, "aviso desaparece ao terminar o temporizador");
        await Resize(new Vector2I(480, 900));
        await Navigate("home");
    }

    // Mede o banho pelo relógio real, inclusive com jogo lento e poucos frames.
    private async Task RealTimeBathReaction()
    {
        var original = _game.Data.Clone();
        string originalJson = JsonSerializer.Serialize(original);
        var originalRoute = _main.Route;
        var originalProcessing = _game.IsProcessing();
        var originalAutosave = _game.AutosaveEnabled;
        var originalTimeScale = Engine.TimeScale;
        var originalMaxFps = Engine.MaxFps;
        try
        {
            _game.SetProcess(false);
            _game.AutosaveEnabled = false;
            foreach (var scenario in new[] { (Scale: 1.0, Fps: 60), (Scale: 0.5, Fps: 5) })
            {
                // Isola o banho das necessidades e reações dos outros fluxos.
                _game.SetProcess(false);
                _game.AdvanceTime(Catalog.CareReactionSeconds);
                _game.Data = GameManager.InitialData();
                _game.Data.Name = "Pipoca";
                _game.Data.Stage = "filhote";
                _game.Data.Warmth = 100;
                _game.Data.Stats["energia"] = 10;
                _game.Data.Stats["higiene"] = 40;
                Engine.TimeScale = scenario.Scale;
                Engine.MaxFps = scenario.Fps;
                _game.SetProcess(true);
                await Navigate("home");
                await Press("Action_care");
                var bath = Button("Use_sabao");
                Expect(bath != null && bath.IsVisibleInTree() && !bath.Disabled, "banho disponível no caso de tempo real");
                if (bath == null || bath.Disabled) continue;

                // Não espera três frames antes de conferir a resposta imediata.
                ulong started = Time.GetTicksUsec();
                bath.EmitSignal(Godot.Button.SignalName.Pressed);
                string description = $"banho em escala {scenario.Scale} e {scenario.Fps} FPS";
                ExpectHome();
                Expect(_game.GetMood() == "banhado" && HasRenderedMood("banhado"), description + ": reação imediata no sprite e no texto");
                double elapsed = 0;
                bool returned = false;
                while (elapsed <= 2.25)
                {
                    if (HasRenderedMood("cansado"))
                    {
                        returned = true;
                        break;
                    }
                    await _context.AwaitFrames(1);
                    // Lê a interface depois dos nós, sem depender da escala do jogo.
                    await _main.ToSignal(_context.Root.GetTree().CreateTimer(0, true, false, true), SceneTreeTimer.SignalName.Timeout);
                    elapsed = (Time.GetTicksUsec() - started) / 1_000_000.0;
                }
                Expect(returned && elapsed >= 1.9 && elapsed <= 2.25,
                    $"{description}: sprite e texto voltam ao sono em dois segundos reais ({elapsed:0.000}s)");
                GD.Print($"PSITA banho: retorno em {elapsed:0.000}s (escala {scenario.Scale}; limite {scenario.Fps} FPS).");
                Expect(_game.GetMood() == "cansado", description + ": estado atual continua com energia baixa");
            }
        }
        finally
        {
            // Devolve dados e configuração mesmo se o fluxo for interrompido.
            _game.SetProcess(false);
            _game.AdvanceTime(Catalog.CareReactionSeconds);
            _game.Data = original;
            Engine.TimeScale = originalTimeScale;
            Engine.MaxFps = originalMaxFps;
            _game.AutosaveEnabled = originalAutosave;
            _game.SetProcess(originalProcessing);
            await Navigate(originalRoute);
        }
        Expect(JsonSerializer.Serialize(_game.Data) == originalJson, "teste de banho preserva o progresso dos fluxos");
    }

    // Confere a arte e o texto sem provocar uma atualização manual de estado.
    private bool HasRenderedMood(string mood)
    {
        var sprite = Find<TextureRect>("PetSprite");
        var content = Find("PageContent");
        return _main.CurrentPortrait?.AnimationKey == mood
            && sprite?.Texture?.ResourcePath == _main.CurrentPortrait.SpritePath
            && content != null && content.FindChildren("*", "Label", true, false).OfType<Label>()
                .Any(label => label.IsVisibleInTree() && label.Text == Catalog.Moods[mood].Title);
    }

    // A flutuação move o conjunto sem arredondar a arte ou separar os acessórios.
    private async Task FloatingArt()
    {
        await Navigate("home");
        var motion = Find<Node2D>("FloatMotion");
        var artwork = Find<Control>("Artwork");
        Expect(motion != null && motion.GetParent() == _main.CurrentPortrait, "flutuação pertence ao retrato");
        Expect(artwork != null && artwork.GetParent() == motion, "flutuação envolve a arte");
        if (motion == null || artwork == null) return;
        foreach (var id in new[] { "PetSprite", "Hat", "Bow" })
            Expect(Find(id)?.GetParent() == artwork, "flutuação mantém o conjunto: " + id);
        Expect(motion.TextureFilter == CanvasItem.TextureFilterEnum.Linear, "arte usa filtro linear na flutuação");
        bool fractionalPosition = false;
        bool bounded = true;
        bool artworkStayedStill = true;
        for (var frame = 0; frame < 30; frame++)
        {
            await _context.AwaitFrames(1);
            var position = motion.Position;
            bounded &= position.IsFinite() && Math.Abs(position.X) < 0.001f && Math.Abs(position.Y) <= 3.001f;
            fractionalPosition |= Math.Abs(position.Y - Math.Round(position.Y)) > 0.0001;
            artworkStayedStill &= artwork.Position.IsEqualApprox(Vector2.Zero);
        }
        Expect(bounded, "flutuação permanece no limite de três pixels");
        Expect(fractionalPosition, "flutuação mantém posições fracionárias entre os pixels");
        Expect(artworkStayedStill, "arte conserva sua posição dentro da camada de movimento");
        if (_context.CaptureEnabled)
            await FloatingRender(motion);
    }

    // Confere no render se passos menores que um pixel geram imagens diferentes.
    private async Task FloatingRender(Node2D motion)
    {
        var portrait = _main.CurrentPortrait;
        if (portrait == null) return;
        bool originalProcessing = portrait.IsProcessing();
        var originalPosition = motion.Position;
        var bounds = portrait.GetGlobalRect();
        var region = new Rect2I((int)Math.Round(bounds.Position.X), (int)Math.Round(bounds.Position.Y),
            (int)Math.Round(bounds.Size.X), (int)Math.Round(bounds.Size.Y));
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            portrait.SetProcess(false);
            Find<Control>("Feedback")?.Hide();
            for (var step = 0; step <= 16; step++)
            {
                motion.Position = new Vector2(originalPosition.X, -1 + step * 0.125f);
                await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = _context.Root.GetTexture().GetImage();
                using var crop = image.GetRegion(region);
                hashes.Add(Convert.ToHexString(SHA256.HashData(crop.GetData())));
            }
        }
        finally
        {
            motion.Position = originalPosition;
            portrait.SetProcess(originalProcessing);
        }
        Expect(hashes.Count >= 12, "flutuação renderiza pelo menos doze posições distintas em dezessete passos");
        GD.Print($"PSITA flutuação: {hashes.Count} imagens distintas em 17 passos de 0,125 pixel.");
    }

    // As sequências continuam avançando com o HUD ativo e com o tempo do jogo reduzido.
    private async Task AnimatedFrames()
    {
        var portrait = new PetPortrait { Name = "AnimationProbe", Position = new Vector2(32, 170), Size = new Vector2(416, 230) };
        double originalScale = Engine.TimeScale;
        int originalFps = Engine.MaxFps;
        _main.AddChild(portrait);
        try
        {
            Engine.TimeScale = .25;
            Engine.MaxFps = 60;
            foreach (string mood in new[] { "padrao", "com_fome", "sujin", "cansado", "entediado", "contente", "alimentado", "banhado", "dormindo" })
            {
                bool sleeping = mood == "dormindo";
                var animation = PetAnimations.Resolve("filhote", mood, sleeping);
                portrait.Configure("filhote", mood, "hat", sleeping);
                var sprite = portrait.FindChild("PetSprite", true, false) as TextureRect;
                var material = sprite?.Material as ShaderMaterial;
                var visited = new HashSet<int>();
                bool consistent = sprite != null && material != null;
                bool transition = false;
                bool equippedDuringPose = false;
                ulong started = Time.GetTicksUsec();
                while ((Time.GetTicksUsec() - started) / 1_000_000.0 < animation.Duration + .15)
                {
                    visited.Add(portrait.CurrentFrame);
                    consistent &= portrait.AnimationKey == mood && animation.Frames.Contains(portrait.SpritePath)
                        && sprite?.Texture?.ResourcePath == portrait.SpritePath;
                    if (material != null)
                    {
                        float blend = material.GetShaderParameter("frame_blend").AsSingle();
                        transition |= blend is > .01f and < .99f;
                    }
                    // Equipar e atualizar os mesmos dados não pode voltar à primeira pose.
                    int frame = portrait.CurrentFrame;
                    string accessory = frame == 1 ? "bow" : "hat";
                    portrait.Configure("filhote", mood, accessory, sleeping);
                    consistent &= portrait.CurrentFrame == frame;
                    equippedDuringPose |= frame == 1;
                    await _context.AwaitFrames(1);
                }
                Expect(consistent && equippedDuringPose, "animação mantém textura e fase ao atualizar HUD e acessórios: " + mood);
                Expect(visited.Count == animation.Frames.Count, "interface percorre todas as poses em tempo real: " + mood);
                Expect(transition, "interface suaviza a troca entre poses: " + mood);
            }
            if (_context.CaptureEnabled)
                await AnimationRender(portrait);
        }
        finally
        {
            Engine.TimeScale = originalScale;
            Engine.MaxFps = originalFps;
            portrait.QueueFree();
            await Settle();
        }
    }

    // Confere no render as cores, a transparência e as poses intermediárias da mistura.
    private async Task AnimationRender(PetPortrait portrait)
    {
        portrait.Configure("filhote", "padrao");
        portrait.SetProcess(false);
        var originalSprite = portrait.FindChild("PetSprite", true, false) as TextureRect;
        var material = originalSprite?.Material?.Duplicate() as ShaderMaterial;
        Expect(material != null, "retrato disponibiliza a mistura de frames para o render");
        if (material == null) return;
        var animation = PetAnimations.Resolve("filhote", "padrao");
        var first = GD.Load<Texture2D>(animation.Frames[0]);
        var last = GD.Load<Texture2D>(animation.Frames[2]);
        var background = new ColorRect
        {
            Position = new Vector2(90, 200), Size = new Vector2(300, 300), Color = new Color(.17f, .21f, .27f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _main.AddChild(background);
        var sprite = new TextureRect { Texture = last, Material = material, Size = new Vector2(300, 300) };
        background.AddChild(sprite);
        material.SetShaderParameter("previous_frame", first);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            for (int step = 0; step <= 4; step++)
            {
                material.SetShaderParameter("frame_blend", step / 4f);
                await Settle();
                await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var screen = _context.Root.GetTexture().GetImage();
                using var rendered = screen.GetRegion(new Rect2I(90, 200, 300, 300));
                hashes.Add(Convert.ToHexString(SHA256.HashData(rendered.GetData())));
                Color corner = rendered.GetPixel(0, 0);
                Expect(Math.Abs(corner.R - background.Color.R) < .01f && Math.Abs(corner.G - background.Color.G) < .01f
                    && Math.Abs(corner.B - background.Color.B) < .01f && rendered.GetPixel(145, 180).A > .99f,
                    "mistura mantém fundo transparente e corpo opaco: " + step);
                if (step is 0 or 4)
                {
                    using var source = (step == 0 ? first : last).GetImage();
                    bool colors = true;
                    int checkedPixels = 0;
                    for (int y = 30; y < 250; y += 10)
                        for (int x = 50; x < 220; x += 10)
                        {
                            Color expected = source.GetPixel(x, y);
                            if (expected.A < .999f) continue;
                            Color actual = rendered.GetPixel(x, y);
                            colors &= Math.Abs(actual.R - expected.R) < .02f && Math.Abs(actual.G - expected.G) < .02f
                                && Math.Abs(actual.B - expected.B) < .02f && actual.A > .99f;
                            checkedPixels++;
                        }
                    Expect(colors && checkedPixels > 100, "render preserva as cores originais da pose: " + step);
                }
                Expect(rendered.SavePng(_context.WorkPath($"animation-blend-{step}.png")) == Error.Ok, "captura da transição gravada: " + step);
            }
            Expect(hashes.Count == 5, "render produz cinco poses distintas entre dois frames recebidos");
        }
        finally
        {
            background.QueueFree();
            await Settle();
            material.Dispose();
        }
    }

    // O aviso deve permanecer entre cabeçalho e menu, com texto dentro do painel.
    private void CheckToast(string description)
    {
        var panel = Find<Control>("Feedback");
        var text = Find<Label>("FeedbackText");
        var header = Find<Control>("Header");
        var navigation = Find<Control>("Navigation");
        Expect(panel != null && panel.IsVisibleInTree(), description + ": painel visível");
        Expect(text != null && !string.IsNullOrWhiteSpace(text.Text), description + ": texto presente");
        if (panel == null || text == null) return;
        var rect = panel.GetGlobalRect();
        var textRect = text.GetGlobalRect();
        var dimensions = _context.Root.ContentScaleSize;
        Expect(rect.Size.X > 0 && rect.Position.X >= -1 && rect.End.X <= dimensions.X + 1,
            description + ": painel cabe na largura");
        Expect(rect.Size.Y > 0 && rect.Size.Y <= dimensions.Y * 0.30f,
            description + ": altura limitada");
        Expect(rect.Position.Y >= (header?.GetGlobalRect().End.Y ?? 0) - 1
            && rect.End.Y <= (navigation?.GetGlobalRect().Position.Y ?? dimensions.Y) + 1,
            description + ": painel cabe entre cabeçalho e navegação");
        Expect(textRect.Size.X > 0 && textRect.Size.Y > 0, description + ": texto recebe área visível");
        Expect(textRect.Position.X >= rect.Position.X + 1 && textRect.End.X <= rect.End.X - 1,
            description + ": texto respeita margens laterais");
        Expect(textRect.Position.Y >= rect.Position.Y + 1 && textRect.End.Y <= rect.End.Y - 1,
            description + ": texto respeita margens verticais");
    }

    // Captura o aviso sem escondê-lo, ao contrário das imagens gerais das telas.
    private async Task CaptureToast(string label)
    {
        if (!_context.CaptureEnabled) return;
        await Settle();
        await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = _context.Root.GetTexture().GetImage();
        var dimensions = _context.Root.ContentScaleSize;
        var path = _context.WorkPath($"ui-toast-{label}-{dimensions.X}x{dimensions.Y}.png");
        Expect(image != null && !image.IsEmpty(), "captura do aviso produz imagem: " + label);
        if (image != null && !image.IsEmpty())
            Expect(image.SavePng(path) == Error.Ok, "captura do aviso gravada: " + path);
    }

    // Percorre telas e fases em quatro tamanhos sem mudar o progresso base.
    private async Task LayoutsAndCaptures()
    {
        foreach (var dimensions in new[] { new Vector2I(480, 900), new Vector2I(320, 640), new Vector2I(720, 1280), new Vector2I(900, 600) })
        {
            await Resize(dimensions);
            _game.Data = _grownChickState.Clone();
            foreach (var destination in new[] { "home", "feed", "care", "rest", "play", "shop", "customize", "rewards", "evolution", "options", "help" })
            {
                await Navigate(destination);
                CheckLayout(dimensions, destination);
                if (CaptureSize(dimensions) && new[] { "home", "shop", "customize", "rewards", "evolution", "options" }.Contains(destination))
                    await Capture(destination);
            }
            await Navigate("shop"); await Press("Category_comida"); await Press("Buy_fruta");
            CheckLayout(dimensions, "confirmation");
            if (CaptureSize(dimensions)) await Capture("confirmation");
            await Press("CancelButton");
            // Verifica o sono nos mesmos tamanhos usados para as outras telas.
            _game.Data = _grownChickState.Clone();
            _game.Data.Stats["energia"] = 40;
            Expect(_game.StartSleeping(), "prepara sono para verificar o layout");
            await Navigate("home");
            CheckSleepingHome();
            CheckLayout(dimensions, "home");
            if (CaptureSize(dimensions))
            {
                var wake = Find<Control>("WakeUpButton");
                var page = Find<Control>("PageScroll");
                Expect(wake != null && page != null
                    && wake.GetGlobalRect().Position.Y >= page.GetGlobalRect().Position.Y
                    && wake.GetGlobalRect().End.Y <= page.GetGlobalRect().End.Y + 1,
                    "acordar fica acessível sem rolar nos tamanhos de celular verificados");
                await Capture("sleep");
            }
            await Press("Action_rest");
            CheckLayout(dimensions, "rest");
            Expect(Button("WakeUpButton") is { Disabled: false }, "descanso mantém o botão de acordar em cada tamanho");
            await Press("WakeUpButton");
            ExpectHome();
            foreach (var stage in new[] { "ovo", "filhote" })
            {
                _game.Data.Stage = stage;
                _game.Data.Growth = 0;
                _game.Data.Warmth = stage == "ovo" ? 34 : 100;
                await Navigate("home");
                CheckLayout(dimensions, stage);
                if (CaptureSize(dimensions)) await Capture(stage);
            }
            _game.Data = GameManager.InitialData();
            await Navigate("welcome");
            CheckLayout(dimensions, "welcome");
            if (CaptureSize(dimensions)) await Capture("welcome");
            await Navigate("create");
            CheckLayout(dimensions, "create");
        }
        _game.Data = _grownChickState.Clone();
        await Resize(new Vector2I(480, 900));
        await Navigate("home");
    }

    // Salva imagens só dos dois tamanhos usados na revisão visual.
    private static bool CaptureSize(Vector2I size) => size == new Vector2I(480, 900) || size == new Vector2I(320, 640);

    // A evolução deve exibir somente as duas fases ativas.
    private void CheckActiveEvolution()
    {
        var content = Find("PageContent");
        Expect(content != null, "evolução possui conteúdo");
        if (content == null) return;
        var labels = content.FindChildren("*", "Label", true, false).OfType<Label>()
            .Select(label => label.Text).ToArray();
        Expect(labels.Contains("Ovo") && labels.Contains("Filhote"), "evolução mostra ovo e filhote");
        Expect(labels.Count(text => text is "Ovo" or "Filhote") == 2, "evolução contém duas fases");
        Expect(!labels.Any(text => text.Contains("adulta", StringComparison.OrdinalIgnoreCase)),
            "evolução não mostra a fase adulta");
    }

    // Confere largura, legibilidade da fase e tamanho mínimo dos botões.
    private void CheckLayout(Vector2I dimensions, string destination)
    {
        _layoutContext = $"{dimensions.X}x{dimensions.Y}/{destination}";
        Expect(Math.Abs(_main.Size.X - dimensions.X) <= 1, _layoutContext + ": largura da cena acompanha viewport");
        if (destination is "home" or "ovo" or "filhote")
        {
            var stageLabels = 0;
            var content = Find("PageContent");
            if (content != null)
            {
                foreach (var label in content.FindChildren("*", "Label", true, false).OfType<Label>())
                {
                    // if (label.Text is not ("Ovo" or "Filhote" or "Adulta")) continue;
                    if (label.Text is not ("Ovo" or "Filhote")) continue;
                    stageLabels++;
                    Expect(label.GetLineCount() == 1, _layoutContext + ": fase aparece numa linha legível");
                }
            }
            Expect(stageLabels == 1, _layoutContext + ": fase atual é exibida");
        }
        if (destination == "evolution") CheckActiveEvolution();
        if (destination == "rewards") Expect(Find("Claim_grownUp") == null, "layout de conquistas não inclui adulta");
        foreach (var id in new[] { "AppShell", "PageContent", "Navigation" })
        {
            var control = Find<Control>(id);
            Expect(control != null, _layoutContext + ": estrutura " + id);
            if (control != null && control.IsVisibleInTree())
            {
                var rect = control.GetGlobalRect();
                Expect(rect.Position.X >= -1 && rect.End.X <= dimensions.X + 1, $"{_layoutContext}: {id} sem transbordamento horizontal ({rect})");
            }
        }
        foreach (var button in _main.FindChildren("*", "Button", true, false).OfType<Button>())
        {
            if (!button.IsVisibleInTree()) continue;
            var minimum = button.Name.ToString() is "OptionsButton" or "BackButton" ? 42 : 44;
            Expect(button.Size.Y + 0.1 >= minimum, _layoutContext + ": área de toque de " + button.Name);
            var rect = button.GetGlobalRect();
            Expect(rect.Position.X >= -1 && rect.End.X <= dimensions.X + 1, _layoutContext + ": botão sem transbordamento: " + button.Name);
        }
    }

    // Espera o frame terminar e grava a tela sem mensagens temporárias sobrepostas.
    private async Task Capture(string label)
    {
        if (!_context.CaptureEnabled) return;
        Find<Control>("Feedback")?.Hide();
        var saveStatus = Find<Label>("SaveStatus");
        if (saveStatus != null) saveStatus.Text = "";
        await Settle();
        await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = _context.Root.GetTexture().GetImage();
        var dimensions = _context.Root.ContentScaleSize;
        var path = _context.WorkPath($"ui-{label}-{dimensions.X}x{dimensions.Y}.png");
        Expect(image != null && !image.IsEmpty(), "captura produz imagem: " + label);
        if (image == null || image.IsEmpty()) return;
        Expect(image.SavePng(path) == Error.Ok, "captura gravada: " + path);
        if (label == "home" && dimensions == new Vector2I(480, 900))
            image.SavePng(_context.WorkPath("ui-home.png"));
        // Alias da adulta reservado para uma fase futura.
        // if (label == "home")
        //     image.SavePng(_context.WorkPath($"ui-adulto-{dimensions.X}x{dimensions.Y}.png"));
        if (label == "home")
            image.SavePng(_context.WorkPath($"ui-filhote-crescimento-{dimensions.X}x{dimensions.Y}.png"));
    }

    // Cancelar preserva a partida; confirmar limpa o estado e mantém a restauração disponível.
    private async Task ResetConfirmation()
    {
        await Press("OptionsButton");
        var previous = JsonSerializer.Serialize(_game.Data);
        await Press("ResetGameButton");
        Expect(Find("ConfirmationModal") != null, "reiniciar pede confirmação");
        await Press("CancelButton");
        Expect(JsonSerializer.Serialize(_game.Data) == previous && Find("ConfirmationModal") == null, "cancelar reinício preserva progresso");
        await Press("ResetGameButton"); await Press("ConfirmButton");
        Expect(!_game.HasPet() && _main.Route == "create", "confirmar reinício abre criação sem pet");
        Expect(_game.Data.Coins == 120 && _game.Data.Inventory["hat"] == 0 && _game.Data.Inventory["bow"] == 0, "reinício repõe estado inicial");
        await Navigate("options");
        var restore = Button("ImportBackupButton");
        var export = Button("ExportBackupButton");
        Expect(restore != null && !restore.Disabled, "restaurar disponível mesmo sem pet");
        Expect(export != null && export.Disabled, "exportar desabilitado sem pet");
        Expect(Find("ResetGameButton") == null, "sem pet não oferece reinício desnecessário");
        await SelectImport(_context.WorkPath("ui-export-csharp.json")); await Press("ConfirmButton");
        Expect(_game.HasPet() && _game.Data.Name == "Pipoca" && _main.Route == "home", "backup restaura sessão mesmo após reinício");
    }
}
