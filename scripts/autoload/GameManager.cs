#nullable enable
using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Psita;

/// <summary>Controla as regras do jogo e o salvamento do progresso.</summary>
public partial class GameManager : Node
{
    // Notifica a interface sobre estado, mensagens e salvamento.
    [Signal] public delegate void StateChangedEventHandler();
    [Signal] public delegate void FeedbackEventHandler(string message);
    [Signal] public delegate void SavedEventHandler(bool success);

    // Mantém o caminho legado para abrir o progresso existente.
    private const string DefaultSavePath = "user://calopset/progress.json";
    // Define os limites aceitos nos arquivos salvos.
    private const int MaxSavedInteger = 1_000_000_000;
    private const int MaxSnapshotBytes = 1024 * 1024;
    private static readonly Regex RepeatedSpaces = new(" +", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions SaveJsonOptions = new() { WriteIndented = true };
    private static readonly JsonDocumentOptions ReadJsonOptions = new() { MaxDepth = 32 };

    // Guarda o estado atual e as opções de carregamento e salvamento.
    public static GameManager Instance { get; private set; } = null!;
    public GameData Data { get; set; } = InitialData();
    public string SavePath { get; set; } = DefaultSavePath;
    public bool AutosaveEnabled { get; set; } = true;
    public bool AutoLoadEnabled { get; set; } = true;
    public string LastError { get; private set; } = "";
    public string LoadNotice { get; private set; } = "";

    // Controla os humores temporários, os intervalos e os bloqueios da sessão.
    private string _temporaryMood = "";
    private double _temporaryRemaining;
    private ulong _temporaryClockUsec;
    private double _tickAccumulator;
    private double _saveAccumulator;
    private ulong _processClockUsec = Time.GetTicksUsec();
    private bool _readyFinished;
    // private bool _evolvedOnLastAction;
    private bool _saveBlockedAfterLoadFailure;

    // Disponibiliza este autoload para os outros scripts.
    public override void _EnterTree() => Instance = this;

    // Remove a referência global quando este nó sair da árvore.
    public override void _ExitTree()
    {
        if (ReferenceEquals(Instance, this))
            Instance = null!;
    }

    // Escolhe o caminho do save e carrega o progresso inicial.
    public override void _Ready()
    {
        string environmentPath = OS.GetEnvironment("PSITA_SAVE_PATH");
        // Aceita auxiliares antigos sem mudar o arquivo do jogador.
        if (string.IsNullOrEmpty(environmentPath))
            environmentPath = OS.GetEnvironment("CALOPSET_SAVE_PATH");
        if (!string.IsNullOrEmpty(environmentPath) && SavePath == DefaultSavePath)
            SavePath = environmentPath;
        if (AutoLoadEnabled)
            LoadGame();
        _processClockUsec = Time.GetTicksUsec();
        _readyFinished = true;
    }

    // Atualiza as necessidades por segundo e salva a cada dez segundos.
    public override void _Process(double delta)
    {
        // O relógio real evita alongar a reação com FPS baixo ou delta limitado.
        bool reactionEnded = AdvanceRealReaction();
        ulong currentUsec = Time.GetTicksUsec();
        double realSeconds = (currentUsec - _processClockUsec) / 1_000_000.0;
        _processClockUsec = currentUsec;
        _tickAccumulator += realSeconds;
        _saveAccumulator += realSeconds;
        bool refreshed = false;
        if (_tickAccumulator >= 1.0)
        {
            _tickAccumulator = 0.0;
            refreshed = SynchronizePendingTime(true);
        }
        if (reactionEnded && !refreshed)
            EmitSignal(SignalName.StateChanged);
        if (AutosaveEnabled && _saveAccumulator >= 10.0 && HasPet())
        {
            // Salva em silêncio para não repetir avisos na interface.
            _saveAccumulator = 0.0;
            SaveGame(true);
        }
    }

    // Salva ao pausar, fechar ou destruir o nó.
    public override void _Notification(int what)
    {
        // Atualiza o sono e as necessidades assim que o aplicativo voltar.
        if (_readyFinished && what == NotificationApplicationResumed)
        {
            bool reactionEnded = AdvanceRealReaction();
            bool refreshed = SynchronizePendingTime(true);
            _processClockUsec = Time.GetTicksUsec();
            if (reactionEnded && !refreshed)
                EmitSignal(SignalName.StateChanged);
            return;
        }
        if (!_readyFinished || !AutosaveEnabled || !HasPet())
            return;
        if (what == NotificationApplicationPaused || what == NotificationWMCloseRequest || what == NotificationPredelete)
            SaveGame(true);
    }

    // Monta uma partida nova com moedas, estoque e indicadores iniciais.
    public static GameData InitialData()
    {
        var snapshot = new GameData
        {
            Version = Catalog.SaveVersion,
            Name = "", Species = "Calopsita", Coins = 120,
            Stats = new() { ["fome"] = 70.0, ["higiene"] = 85.0, ["energia"] = 65.0, ["felicidade"] = 75.0 },
            Inventory = new() { ["fruta"] = 5, ["sementes"] = 3, ["sabao"] = 2, ["lenco"] = 2, ["brinquedo"] = 1, ["hat"] = 0, ["bow"] = 0 },
            Accessory = "", Stage = "ovo", Warmth = 0.0, Growth = 0,
            LastTick = Now(), PlayTime = 0.0,
            Counters = new()
            {
                ["hatched"] = 0, ["feeds"] = 0, ["cleans"] = 0, ["plays"] = 0,
                ["rests"] = 0, ["care"] = 0, ["balanced"] = 0, ["adulthood"] = 0, ["purchases"] = 0
            }
        };
        // Inicia todas as conquistas como pendentes e não resgatadas.
        foreach (string rewardId in Catalog.Rewards.Keys)
            snapshot.Rewards[rewardId] = new RewardState();
        return snapshot;
    }

    // Considera criada a calopsita que já recebeu um nome.
    public bool HasPet() => !string.IsNullOrEmpty(Data.Name);

    // Valida o nome antes de criar o ovo e substituir o estado inicial.
    public bool CreatePet(string petName)
    {
        petName ??= "";
        string cleaned = RepeatedSpaces.Replace(petName.Trim(), " ");
        if (cleaned.Length == 0)
            return Reject("Digite um nome para sua calopsita.");
        if (!HasValidNameCharacters(petName))
            return Reject("Use apenas letras, números, espaços, hífen e apóstrofo no nome.");
        if (RuneCount(cleaned) > Catalog.MaxNameLength)
            return Reject($"O nome pode ter até {Catalog.MaxNameLength} caracteres.");
        if (HasPet())
            return Reject("Você já tem uma calopsita. Use Recomeçar nas configurações para iniciar outra.");
        // A criação explícita libera a gravação de um progresso novo.
        Data = InitialData();
        Data.Name = cleaned;
        _saveBlockedAfterLoadFailure = false;
        LoadNotice = "";
        return Commit($"O ovo de {cleaned} chegou. Vamos aquecê-lo!");
    }

    // Aquece o ovo até o nascimento e libera a fase de filhote.
    public bool WarmEgg()
    {
        SynchronizePendingTime();
        if (!HasPet() || Data.Stage != "ovo")
            return Reject("Apenas o ovo precisa ser aquecido.");
        Data.Warmth = Math.Min(100.0, Data.Warmth + 34.0);
        if (Data.Warmth >= 100.0)
        {
            Data.Stage = "filhote";
            Data.Growth = 0;
            Data.Counters["hatched"] = 1;
            return Commit($"O ovo chocou! {Data.Name} nasceu e já espera seus cuidados.");
        }
        return Commit("Você aqueceu o ovo. Continue assim!");
    }

    // Consome um item disponível e aplica o cuidado definido no catálogo.
    public bool UseItem(string key)
    {
        if (!CanCare())
            return false;
        if (string.IsNullOrEmpty(key) || !Catalog.Items.TryGetValue(key, out ItemDefinition? item) || item.Unique)
            return Reject("Escolha um alimento, item de higiene ou brinquedo válido.");
        if (Data.Inventory.GetValueOrDefault(key) <= 0)
            return Reject($"Seu estoque de {item.Name} acabou. Visite a loja.");
        if (!item.Effects.Any(effect => Data.Stats[effect.Key] < 100.0))
            return Reject("Esse cuidado já está completo. Guarde o item para depois.");
        // Só consome o item depois de confirmar que o cuidado tem efeito.
        Data.Inventory[key]--;
        foreach ((string statKey, double effect) in item.Effects)
            Data.Stats[statKey] = Math.Clamp(Data.Stats[statKey] + effect, 0.0, 100.0);
        AddCoins(item.Coins);
        // Registra a atividade e escolhe o humor de retorno.
        switch (item.Category)
        {
            case "comida": IncrementCounter("feeds"); AfterCare("alimentado"); break;
            case "higiene": IncrementCounter("cleans"); AfterCare("banhado"); break;
            case "brinquedos": IncrementCounter("plays"); AfterCare("contente"); break;
        }
        return Commit($"{item.Name} utilizado! +{item.Coins} moedas.");
    }

    // Aumenta a alegria sem consumir itens e registra a brincadeira.
    public bool PlayMusic()
    {
        if (!CanCare())
            return false;
        if (Data.Stats["felicidade"] >= 100.0)
            return Reject("Sua calopsita já está muito feliz. Volte para brincar depois.");
        Data.Stats["felicidade"] = Math.Min(100.0, Data.Stats["felicidade"] + 8.0);
        AddCoins(3);
        IncrementCounter("plays");
        AfterCare("contente");
        return Commit("Uma música para alegrar o dia! +8 alegria e +3 moedas.");
    }

    // Inicia um sono contínuo sem recuperar energia instantaneamente.
    public bool StartSleeping()
    {
        if (!CanCare(true))
            return false;
        if (Data.IsSleeping)
            return Reject("Sua calopsita já está dormindo.");
        if (Data.Stats["energia"] >= 100.0)
            return Reject("Sua calopsita já está descansada.");
        Data.IsSleeping = true;
        Data.SleepStartEnergy = Data.Stats["energia"];
        _temporaryMood = "";
        _temporaryRemaining = 0.0;
        return Commit($"{Data.Name} está dormindo. A energia se recupera com o tempo.");
    }

    // Encerra o sono e conta um cuidado apenas quando houve recuperação suficiente.
    public bool WakeUp()
    {
        if (!CanCare(true))
            return false;
        if (!Data.IsSleeping)
            return Reject("Sua calopsita já está acordada.");
        double recovered = Data.Stats["energia"] - Data.SleepStartEnergy;
        Data.IsSleeping = false;
        Data.SleepStartEnergy = 0.0;
        if (recovered + 0.000001 >= Catalog.SleepCareMinimumRecovery)
        {
            IncrementCounter("rests");
            AfterCare("");
        }
        return Commit($"{Data.Name} acordou. Vamos cuidar dela!");
    }

    // Informa o tempo até a energia ficar cheia; acordar continua sendo uma ação.
    public double GetSleepSecondsRemaining() => Data.IsSleeping
        ? Math.Max(0.0, 100.0 - Data.Stats["energia"]) / Catalog.SleepEnergyPerMinute * 60.0
        : 0.0;

    // Valida saldo, quantidade e exclusividade antes de efetuar a compra.
    public bool Purchase(string key, int quantity = 1)
    {
        SynchronizePendingTime();
        if (!HasPet())
            return Reject("Crie sua calopsita antes de visitar a loja.");
        if (string.IsNullOrEmpty(key) || !Catalog.Items.TryGetValue(key, out ItemDefinition? item) || quantity <= 0 || quantity > 99)
            return Reject("Escolha um item e uma quantidade válidos.");
        if (item.Unique && (quantity != 1 || Data.Inventory[key] > 0))
            return Reject("Esse acessório é permanente e só pode ser comprado uma vez.");
        int total = item.Price * quantity;
        if (Data.Coins < total)
            return Reject("Moedas insuficientes para essa compra.");
        if (Data.Inventory[key] + quantity > 9999)
            return Reject("Seu inventário já está cheio para esse item.");
        // Debita as moedas e entrega os itens na mesma operação.
        Data.Coins -= total;
        Data.Inventory[key] += quantity;
        IncrementCounter("purchases", quantity);
        return Commit($"{item.Name} adicionado ao inventário.");
    }

    // Equipa um acessório possuído ou remove a seleção atual.
    public bool Equip(string key)
    {
        SynchronizePendingTime();
        if (!HasPet())
            return Reject("Primeiro escolha o nome da sua calopsita.");
        if (key == "")
        {
            Data.Accessory = "";
            return Commit("Acessório removido.");
        }
        if (key is null || !Catalog.Items.TryGetValue(key, out ItemDefinition? item) || !item.Unique || Data.Inventory.GetValueOrDefault(key) <= 0)
            return Reject("Você só pode usar acessórios que já possui.");
        Data.Accessory = key;
        return Commit($"{item.Name} equipado!");
    }

    // Paga uma conquista concluída e impede um segundo resgate.
    public bool ClaimReward(string rewardId)
    {
        SynchronizePendingTime();
        if (!HasPet() || string.IsNullOrEmpty(rewardId) || !Catalog.Rewards.TryGetValue(rewardId, out RewardDefinition? rule))
            return Reject("Escolha uma recompensa válida.");
        UpdateRewards();
        RewardState reward = Data.Rewards[rewardId];
        if (!reward.Completed)
            return Reject("Complete esse objetivo para resgatar a recompensa.");
        if (reward.Claimed)
            return Reject("Essa recompensa já foi resgatada.");
        reward.Claimed = true;
        AddCoins(rule.Coins);
        return Commit($"Recompensa resgatada! +{rule.Coins} moedas.");
    }

    // Reinicia dados, humores e bloqueios para começar com outro ovo.
    public bool ResetGame()
    {
        Data = InitialData();
        _temporaryMood = "";
        _temporaryRemaining = 0.0;
        // _evolvedOnLastAction = false;
        _saveBlockedAfterLoadFailure = false;
        LoadNotice = "";
        return Commit("Um novo começo. Escolha o nome da sua calopsita.");
    }

    // Reduz as necessidades e encerra humores temporários conforme o tempo.
    public void AdvanceTime(double seconds)
    {
        AdvanceElapsedTime(seconds, true);
        _processClockUsec = Time.GetTicksUsec();
    }

    // Comandos de teste usam apenas AdvanceTime; partidas consomem o tempo real pendente.
    private bool SynchronizePendingTime(bool force = false)
    {
        if (!force && !AutosaveEnabled)
            return false;
        double seconds = Math.Max(0.0, Now() - Data.LastTick);
        if (seconds <= 0.0)
            return false;
        AdvanceElapsedTime(seconds, false, true);
        return true;
    }

    // O ciclo normal usa o relógio real; simulações avançam tudo juntas.
    private void AdvanceElapsedTime(double seconds, bool advanceReaction, bool limitOffline = false)
    {
        if (!double.IsFinite(seconds) || seconds < 0.0)
            return;
        double decaySeconds = limitOffline ? Math.Min(seconds, Catalog.OfflineLimitSeconds) : seconds;
        // O sono usa todo o intervalo; o desgaste ausente respeita o limite.
        if (HasPet() && Data.Stage != "ovo")
        {
            foreach ((string key, double rate) in Catalog.DecayPerMinute)
                if (key == "energia" && Data.IsSleeping)
                    Data.Stats[key] = Math.Min(100.0, Data.Stats[key] + Catalog.SleepEnergyPerMinute * seconds / 60.0);
                else
                    Data.Stats[key] = Math.Max(0.0, Data.Stats[key] - rate * decaySeconds / 60.0);
            Data.PlayTime += decaySeconds;
        }
        if (advanceReaction)
        {
            AdvanceReaction(seconds);
            _temporaryClockUsec = Time.GetTicksUsec();
        }
        Data.LastTick = Now();
        UpdateRewards();
        EmitSignal(SignalName.StateChanged);
    }

    // Mede o tempo desde o cuidado sem depender da velocidade do jogo.
    private bool AdvanceRealReaction()
    {
        ulong currentUsec = Time.GetTicksUsec();
        double seconds = (currentUsec - _temporaryClockUsec) / 1_000_000.0;
        _temporaryClockUsec = currentUsec;
        return AdvanceReaction(seconds);
    }

    // Encerra a reação sem esperar o próximo tick das necessidades.
    private bool AdvanceReaction(double seconds)
    {
        if (_temporaryRemaining <= 0.0 || !double.IsFinite(seconds) || seconds < 0.0)
            return false;
        _temporaryRemaining = Math.Max(0.0, _temporaryRemaining - seconds);
        if (_temporaryRemaining > 0.000001)
            return false;
        _temporaryRemaining = 0.0;
        _temporaryMood = "";
        return true;
    }

    // Usa o humor temporário ou a necessidade mais baixa para definir o estado.
    public string GetMood()
    {
        if (Data.IsSleeping)
            return "cansado";
        if (_temporaryRemaining > 0.0 && _temporaryMood.Length > 0)
            return _temporaryMood;
        string mood = "padrao";
        double lowest = Catalog.LowStat;
        bool balanced = true;
        foreach ((string key, string sprite) in new[]
        {
            ("fome", "com_fome"), ("higiene", "sujin"), ("energia", "cansado"), ("felicidade", "entediado")
        })
        {
            double value = Data.Stats[key];
            if (value < lowest)
            {
                lowest = value;
                mood = sprite;
            }
            if (value < 70.0)
                balanced = false;
        }
        return mood == "padrao" && balanced ? "contente" : mood;
    }

    // O filhote usa o sprite do humor; o ovo mantém sua própria imagem.
    public string GetPetTexturePath() => PetAnimations.Resolve(Data.Stage, GetMood(), Data.IsSleeping).Frames[0];

    // Converte o aquecimento ou o crescimento da fase atual em porcentagem.
    public double GetGrowthPercent() => Data.Stage switch
    {
        // "adulto" => 100.0,
        "filhote" => Math.Clamp(Data.Growth / (double)Catalog.GrowthLimit * 100.0, 0.0, 100.0),
        _ => Data.Warmth
    };

    // Conta apenas conquistas ativas, liberadas e ainda não resgatadas.
    public int GetAvailableRewardsCount() => Catalog.Rewards.Keys.Count(rewardId =>
        Data.Rewards.TryGetValue(rewardId, out RewardState? reward) && reward.Completed && !reward.Claimed);

    // Grava o estado atual e informa o resultado à interface.
    public bool SaveGame(bool quiet = false)
    {
        if (_saveBlockedAfterLoadFailure)
        {
            // Preserva arquivos inválidos até uma ação explícita do jogador.
            if (!quiet)
            {
                EmitSignal(SignalName.Saved, false);
                EmitSignal(SignalName.Feedback, "O arquivo que não pôde ser carregado foi preservado. Importe um backup ou inicie uma nova calopsita para salvar outro progresso.");
            }
            return false;
        }
        SynchronizePendingTime();
        bool success = WriteSnapshot(SavePath, Data, true);
        if (!quiet || !success)
            EmitSignal(SignalName.Saved, success);
        if (!success)
            EmitSignal(SignalName.Feedback, "Não foi possível salvar o progresso. Confira o espaço e as permissões da pasta.");
        return success;
    }

    // Carrega o save principal e tenta a cópia automática se ele estiver inválido.
    public bool LoadGame()
    {
        LoadNotice = "";
        if (!SnapshotExists(SavePath) && !SnapshotExists(SavePath + ".bak"))
        {
            LastError = "";
            return false;
        }
        GameData? loaded = ReadSnapshot(SavePath);
        bool recovered = false;
        if (loaded is null)
        {
            // A cópia só é usada quando o arquivo principal não puder ser lido.
            loaded = ReadSnapshot(SavePath + ".bak");
            recovered = loaded is not null;
        }
        if (loaded is null)
        {
            LastError = "O arquivo de progresso e sua cópia de segurança não são válidos.";
            LoadNotice = "Não foi possível abrir o progresso salvo. Seu arquivo foi preservado; você pode importar um backup.";
            _saveBlockedAfterLoadFailure = true;
            EmitSignal(SignalName.Feedback, LoadNotice);
            return false;
        }
        Data = loaded;
        _temporaryMood = "";
        _temporaryRemaining = 0.0;
        _saveBlockedAfterLoadFailure = false;
        // Aplica o desgaste ausente com o limite definido para o retorno ao jogo.
        AdvanceElapsedTime(Math.Max(0.0, Now() - Data.LastTick), true, true);
        _processClockUsec = Time.GetTicksUsec();
        LastError = "";
        if (recovered)
        {
            LoadNotice = "Progresso recuperado da cópia de segurança automática.";
            EmitSignal(SignalName.Feedback, LoadNotice);
        }
        return true;
    }

    // Exporta uma cópia do progresso para o caminho escolhido.
    public bool ExportBackup(string path)
    {
        if (string.IsNullOrEmpty(path))
            return Reject("Escolha onde salvar a cópia de segurança.");
        SynchronizePendingTime();
        if (!WriteSnapshot(path, Data, false))
            return Reject("Não foi possível exportar o backup para essa pasta.");
        EmitSignal(SignalName.Feedback, "Cópia de segurança exportada com sucesso.");
        return true;
    }

    // Valida o backup antes de substituir o progresso atual.
    public bool ImportBackup(string path)
    {
        GameData? imported = ReadSnapshot(path);
        if (imported is null)
            return Reject("Esse arquivo não é um backup válido do PSITA. O progresso atual foi mantido.");
        // Guarda o estado anterior para recuperá-lo se a gravação falhar.
        GameData previous = Data.Clone();
        bool previouslyBlocked = _saveBlockedAfterLoadFailure;
        Data = imported;
        _saveBlockedAfterLoadFailure = false;
        _temporaryMood = "";
        _temporaryRemaining = 0.0;
        // _evolvedOnLastAction = false;
        AdvanceElapsedTime(Math.Max(0.0, Now() - Data.LastTick), true, true);
        _processClockUsec = Time.GetTicksUsec();
        if (AutosaveEnabled && !SaveGame())
        {
            Data = previous;
            _saveBlockedAfterLoadFailure = previouslyBlocked;
            EmitSignal(SignalName.StateChanged);
            return false;
        }
        EmitSignal(SignalName.StateChanged);
        LoadNotice = "";
        LastError = "";
        EmitSignal(SignalName.Feedback, "Backup importado. Seu progresso foi restaurado.");
        return true;
    }

    // Bloqueia cuidados antes do nascimento e enquanto a calopsita dorme.
    private bool CanCare(bool allowSleeping = false)
    {
        SynchronizePendingTime();
        if (!HasPet())
            return Reject("Primeiro escolha o nome da sua calopsita.");
        if (Data.Stage == "ovo")
            return Reject("Aqueça o ovo até nascer. Depois você poderá cuidar da calopsita.");
        return allowSleeping || !Data.IsSleeping || Reject("Acorde sua calopsita antes de cuidar dela.");
    }

    // Registra o cuidado, mantém o humor temporário e avança o crescimento.
    private void AfterCare(string mood)
    {
        IncrementCounter("care");
        Data.Growth = Math.Min(Catalog.GrowthLimit, Data.Growth + 10);
        _temporaryMood = mood;
        _temporaryRemaining = mood.Length > 0 ? Catalog.CareReactionSeconds : 0.0;
        _temporaryClockUsec = Time.GetTicksUsec();
        // Guarda a evolução adulta para uso futuro.
        // if (Data.Stage == "filhote" && Data.Growth >= Catalog.GrowthToAdult)
        // {
        //     Data.Stage = "adulto";
        //     Data.Counters["adulthood"] = 1;
        //     _evolvedOnLastAction = true;
        // }
    }

    // Libera conquistas quando os contadores atingem suas metas.
    private void UpdateRewards()
    {
        if (!HasPet())
            return;
        if (Data.Stage != "ovo" && Data.Stats.Values.All(value => value >= 70.0))
            Data.Counters["balanced"] = 1;
        foreach ((string rewardId, RewardDefinition rule) in Catalog.Rewards)
            if (Data.Counters.GetValueOrDefault(rule.Counter) >= rule.Target)
                Data.Rewards[rewardId].Completed = true;
    }

    // Finaliza uma ação válida: atualiza conquistas, salva e avisa a interface.
    private bool Commit(string message)
    {
        LastError = "";
        // Guarda o aviso da evolução adulta para uso futuro.
        // if (_evolvedOnLastAction)
        // {
        //     message += $" {Data.Name} cresceu e agora é adulta!";
        //     _evolvedOnLastAction = false;
        // }
        UpdateRewards();
        EmitSignal(SignalName.StateChanged);
        if (AutosaveEnabled)
            SaveGame();
        EmitSignal(SignalName.Feedback, message);
        return true;
    }

    // Devolve a falha com uma mensagem, sem aplicar a ação.
    private bool Reject(string message)
    {
        LastError = message;
        EmitSignal(SignalName.Feedback, message);
        return false;
    }

    // Soma moedas sem ultrapassar o limite aceito no save.
    private void AddCoins(int amount) => Data.Coins = (int)Math.Min(MaxSavedInteger, (long)Data.Coins + amount);

    // Atualiza contadores sem ultrapassar o limite aceito no save.
    private void IncrementCounter(string key, int amount = 1) =>
        Data.Counters[key] = (int)Math.Min(MaxSavedInteger, (long)Data.Counters.GetValueOrDefault(key) + amount);

    // Usa o horário UTC em segundos para comparar sessões.
    private static double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    // Conta os caracteres do nome usando a representação Unicode.
    private static int RuneCount(string value)
    {
        int count = 0;
        foreach (Rune rune in value.EnumerateRunes())
            count++;
        return count;
    }

    // Aceita letras, acentos, números, espaços, hífen e apóstrofo no nome.
    private static bool HasValidNameCharacters(string value)
    {
        if (value.Length == 0)
            return false;
        foreach (Rune rune in value.EnumerateRunes())
        {
            if (rune.Value is ' ' or '-' or '\'')
                continue;
            UnicodeCategory category = Rune.GetUnicodeCategory(rune);
            if (!Rune.IsLetter(rune) && category is not (UnicodeCategory.DecimalDigitNumber or UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
                return false;
        }
        return true;
    }

    // Converte os caminhos do Godot ou do sistema para um caminho absoluto.
    private static string AbsolutePath(string path) =>
        path.StartsWith("user://", StringComparison.Ordinal) || path.StartsWith("res://", StringComparison.Ordinal)
            ? ProjectSettings.GlobalizePath(path)
            : Path.GetFullPath(path);

    // Verifica a existência do arquivo sem interromper o jogo por erro de acesso.
    private static bool SnapshotExists(string path)
    {
        try { return !string.IsNullOrEmpty(path) && File.Exists(AbsolutePath(path)); }
        catch (Exception error) when (IsFileError(error)) { return false; }
    }

    // Lê um JSON dentro do limite de tamanho e valida seus campos.
    private static GameData? ReadSnapshot(string path)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        try
        {
            string absolute = AbsolutePath(path);
            if (!File.Exists(absolute))
                return null;
            using var file = new FileStream(absolute, FileMode.Open, System.IO.FileAccess.Read, FileShare.Read);
            if (file.Length > MaxSnapshotBytes)
                return null;
            using JsonDocument document = JsonDocument.Parse(file, ReadJsonOptions);
            return ValidateSnapshot(document.RootElement);
        }
        catch (Exception error) when (IsFileError(error) || error is JsonException)
        {
            return null;
        }
    }

    // Grava primeiro um arquivo temporário para proteger o save durante a escrita.
    private static bool WriteSnapshot(string path, GameData snapshot, bool keepBackup)
    {
        if (string.IsNullOrEmpty(path))
            return false;
        try
        {
            string absolute = AbsolutePath(path);
            string? directory = Path.GetDirectoryName(absolute);
            if (string.IsNullOrEmpty(directory))
                return false;
            Directory.CreateDirectory(directory);
            string temporary = absolute + ".tmp";
            byte[] contents = JsonSerializer.SerializeToUtf8Bytes(snapshot, SaveJsonOptions);
            using (var file = new FileStream(temporary, FileMode.Create, System.IO.FileAccess.Write, FileShare.None))
            {
                file.Write(contents);
                file.Flush(true);
            }
            // Só substitui a cópia automática quando o save anterior é válido.
            if (keepBackup && File.Exists(absolute) && ReadSnapshot(absolute) is not null)
                File.Replace(temporary, absolute, absolute + ".bak", true);
            else
                File.Move(temporary, absolute, true);
            return true;
        }
        catch (Exception error) when (IsFileError(error) || error is JsonException)
        {
            return false;
        }
    }

    // Trata falhas de arquivo como erro recuperável de carregamento ou gravação.
    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException
        or ArgumentException or NotSupportedException or SecurityException;

    // Reconstrói o progresso apenas quando tipos, valores e relações são válidos.
    private static GameData? ValidateSnapshot(JsonElement source)
    {
        if (source.ValueKind != JsonValueKind.Object || !HasUniqueProperties(source))
            return null;
        if (!TryInteger(source, "version", Catalog.SaveVersion, Catalog.SaveVersion, out int version)
            || !TryString(source, "name", out string name) || RuneCount(name) > Catalog.MaxNameLength
            || (name.Length > 0 && !HasValidNameCharacters(name))
            || !TryString(source, "stage", out string stage) || (!Catalog.StageOrder.Contains(stage) && stage != "adulto")
            || !TryInteger(source, "coins", 0, MaxSavedInteger, out int coins)
            || !TryObject(source, "stats", out JsonElement stats)
            || !TryObject(source, "inventory", out JsonElement inventory)
            || !TryObject(source, "rewards", out JsonElement rewards)
            || !TryNumber(source, "warmth", 0.0, 100.0, out double warmth)
            || !TryInteger(source, "growth", 0, Catalog.GrowthLimit, out int growth)
            || !TryNumber(source, "last_tick", 0.0, double.MaxValue, out double lastTick))
            return null;

        // Parte de valores conhecidos e só copia os campos já validados.
        GameData validated = InitialData();
        validated.Version = version;
        validated.Name = RepeatedSpaces.Replace(name.Trim(), " ");
        // Migra adultos antigos sem alterar o progresso acumulado.
        validated.Stage = stage == "adulto" ? "filhote" : stage;
        validated.Coins = coins;
        validated.Warmth = warmth;
        validated.Growth = growth;
        validated.LastTick = lastTick;
        // Confere os indicadores e os estoques cadastrados.
        foreach (string key in Catalog.DecayPerMinute.Keys)
        {
            if (!TryNumber(stats, key, 0.0, 100.0, out double value))
                return null;
            validated.Stats[key] = value;
        }
        // Saves antigos começam acordados; o marcador do sono impede cuidados duplicados.
        if (source.TryGetProperty("is_sleeping", out _))
        {
            if (!TryBoolean(source, "is_sleeping", out bool isSleeping))
                return null;
            validated.IsSleeping = isSleeping;
        }
        validated.SleepStartEnergy = validated.IsSleeping ? validated.Stats["energia"] : 0.0;
        if (source.TryGetProperty("sleep_start_energy", out _))
        {
            if (!TryNumber(source, "sleep_start_energy", 0.0, 100.0, out double sleepStartEnergy))
                return null;
            validated.SleepStartEnergy = sleepStartEnergy;
        }
        if (validated.IsSleeping && (validated.Name.Length == 0 || validated.Stage == "ovo"
            || validated.SleepStartEnergy > validated.Stats["energia"]))
            return null;
        foreach ((string key, ItemDefinition item) in Catalog.Items)
        {
            if (!TryInteger(inventory, key, 0, item.Unique ? 1 : 9999, out int count))
                return null;
            validated.Inventory[key] = count;
        }
        // Campos opcionais mantêm os padrões quando ausentes em saves antigos.
        if (source.TryGetProperty("play_time", out _))
        {
            if (!TryNumber(source, "play_time", 0.0, double.MaxValue, out double playTime))
                return null;
            validated.PlayTime = playTime;
        }
        if (source.TryGetProperty("accessory", out _))
        {
            if (!TryString(source, "accessory", out string accessory))
                return null;
            if (accessory.Length > 0 && (!Catalog.Items.TryGetValue(accessory, out ItemDefinition? item)
                || !item.Unique || validated.Inventory[accessory] <= 0))
                return null;
            validated.Accessory = accessory;
        }
        // Valida os resgates e preserva grownUp apenas como histórico.
        foreach (string rewardId in Catalog.Rewards.Keys.Append("grownUp"))
        {
            if (!rewards.TryGetProperty(rewardId, out JsonElement reward))
                continue;
            if (reward.ValueKind != JsonValueKind.Object
                || !TryBoolean(reward, "completed", out bool completed)
                || !TryBoolean(reward, "claimed", out bool claimed) || (claimed && !completed))
                return null;
            validated.Rewards[rewardId] = new RewardState { Completed = completed, Claimed = claimed };
        }
        // Aceita apenas contadores inteiros dentro dos limites do save.
        if (source.TryGetProperty("counters", out JsonElement counters))
        {
            if (counters.ValueKind != JsonValueKind.Object)
                return null;
            foreach (string key in validated.Counters.Keys.ToArray())
            {
                if (!counters.TryGetProperty(key, out _))
                    continue;
                if (!TryInteger(counters, key, 0, MaxSavedInteger, out int count))
                    return null;
                validated.Counters[key] = count;
            }
        }
        return validated.Name.Length == 0 && validated.Stage != "ovo" ? null : validated;
    }

    // Lê um campo que precisa ser um objeto JSON.
    private static bool TryObject(JsonElement parent, string key, out JsonElement value) =>
        parent.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.Object;

    // Lê um texto sem converter outros tipos para string.
    private static bool TryString(JsonElement parent, string key, out string value)
    {
        value = "";
        if (!parent.TryGetProperty(key, out JsonElement element) || element.ValueKind != JsonValueKind.String)
            return false;
        value = element.GetString()!;
        return true;
    }

    // Aceita apenas números finitos dentro do intervalo informado.
    private static bool TryNumber(JsonElement parent, string key, double minimum, double maximum, out double value)
    {
        value = 0.0;
        return parent.TryGetProperty(key, out JsonElement element) && element.ValueKind == JsonValueKind.Number
            && element.TryGetDouble(out value) && double.IsFinite(value) && value >= minimum && value <= maximum;
    }

    // Recusa números fracionados nos campos que exigem inteiros.
    private static bool TryInteger(JsonElement parent, string key, int minimum, int maximum, out int value)
    {
        value = 0;
        if (!TryNumber(parent, key, minimum, maximum, out double number) || Math.Truncate(number) != number)
            return false;
        value = (int)number;
        return true;
    }

    // Lê apenas os valores JSON true e false.
    private static bool TryBoolean(JsonElement parent, string key, out bool value)
    {
        value = false;
        if (!parent.TryGetProperty(key, out JsonElement element)
            || element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        value = element.GetBoolean();
        return true;
    }

    // Recusa nomes repetidos em qualquer objeto do JSON.
    private static bool HasUniqueProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Add(property.Name) || !HasUniqueProperties(property.Value))
                    return false;
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
                if (!HasUniqueProperties(child))
                    return false;
        }
        return true;
    }
}
