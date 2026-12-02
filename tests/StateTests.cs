using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using GFile = Godot.FileAccess;

namespace Psita.Tests;

/// <summary>Verifica as regras do jogo sem depender das telas.</summary>
public static class StateTests
{
    public static void Run(TestContext context)
    {
        // Cada execução recebe sua própria instância dos casos de teste.
        var suite = new Cases(context);
        suite.Run();
    }

    private sealed class Cases
    {
        private readonly TestContext _context;
        private readonly string _directory;

        public Cases(TestContext context)
        {
            // Separa os arquivos desta execução pelo identificador do processo.
            _context = context;
            _directory = context.WorkPath($"csharp-state-{OS.GetProcessId()}");
            Directory.CreateDirectory(_directory);
        }

        public void Run()
        {
            // Continua nos outros casos mesmo quando um deles lança uma exceção.
            var start = _context.Checks;
            foreach (var test in new Action[] { ProjectIdentityAndSavePaths, CreationAndHatching, NameCharacters, CareAndEvolution, PurchaseAndAccessory, Rewards, TimeAndMoods, TemporaryReactions, TemporaryReactionRealClock, ChickMoodSprites, PersistenceAndBackup, LegacyVersionOneFixture, InvalidBackups, CorruptSavePreservation })
            {
                try { test(); }
                catch (Exception error) { Expect(false, test.Method.Name + ": " + error); }
            }
            GD.Print($"PSITA estado C#: {_context.Checks - start} verificações.");
        }

        // Reaproveita a contagem de falhas e a pasta isolada do teste.
        private void Expect(bool condition, string message) => _context.Expect(condition, message);
        private string PathFor(string file) => Path.Combine(_directory, file);

        // Cria um estado limpo sem carregar nem salvar automaticamente.
        private GameManager NewGame(string file = "progress.json") => new()
        {
            AutoLoadEnabled = false,
            AutosaveEnabled = false,
            SavePath = PathFor(file),
            Data = GameManager.InitialData()
        };

        // Prepara um filhote para os testes que exigem cuidados disponíveis.
        private GameManager HatchedGame()
        {
            var game = NewGame();
            game.CreatePet("Pipoca");
            for (var index = 0; index < 3; index++)
                game.WarmEgg();
            return game;
        }

        // A cópia em JSON permite conferir se uma ação recusada alterou o estado.
        private static string Snapshot(GameData data) => JsonSerializer.Serialize(data);

        // Grava tanto estados válidos quanto dados inválidos para testar a leitura.
        private static void WriteJson(string path, object? value)
        {
            using var file = GFile.Open(path, GFile.ModeFlags.Write);
            if (file == null)
                throw new IOException("Não foi possível gravar fixture: " + path);
            file.StoreString(JsonSerializer.Serialize(value));
        }

        // Permite adulterar um campo do save sem reconstruir todo o arquivo.
        private static JsonObject DataJson(GameData data) => JsonSerializer.SerializeToNode(data)!.AsObject();

        // Confere a nova identidade sem perder os caminhos e os arquivos antigos.
        private void ProjectIdentityAndSavePaths()
        {
            Expect(ProjectSettings.GetSetting("application/config/name").AsString() == "PSITA", "Godot usa o nome PSITA");
            Expect(ProjectSettings.GetSetting("dotnet/project/assembly_name").AsString() == "Psita"
                && typeof(GameManager).Assembly.GetName().Name == "Psita", "Godot carrega o assembly Psita");
            Expect(typeof(GameManager).Namespace == "Psita" && typeof(StateTests).Namespace == "Psita.Tests", "jogo e testes usam o namespace Psita");
            // Resolve o endereço antigo sem ler nem gravar o progresso do jogador.
            string platform = OS.GetName();
            if (platform is "Windows" or "macOS" or "Linux" or "FreeBSD" or "NetBSD" or "OpenBSD" or "BSD")
            {
                string godotDirectory = platform is "Windows" or "macOS" ? "Godot" : "godot";
                string expectedDirectory = Path.GetFullPath(Path.Combine(OS.GetDataDir(), godotDirectory, "app_userdata", "CALOPSET"));
                var comparison = platform == "Windows" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                Expect(string.Equals(Path.GetFullPath(OS.GetUserDataDir()), expectedDirectory, comparison),
                    "renomear o jogo mantém o diretório de dados desktop anterior");
                Expect(string.Equals(Path.GetFullPath(ProjectSettings.GlobalizePath("user://calopset/progress.json")),
                    Path.Combine(expectedDirectory, "calopset", "progress.json"), comparison),
                    "user:// continua resolvendo o mesmo arquivo de progresso legado");
            }
            string primaryPath = PathFor("preferred-save.json");
            string legacyPath = PathFor("legacy-environment-save.json");
            var fixture = JsonNode.Parse(File.ReadAllText(ProjectSettings.GlobalizePath("res://tests/fixtures/progress-v1.json")))!.AsObject();
            fixture["name"] = "Preferida";
            fixture["coins"] = 278;
            WriteJson(primaryPath, fixture);
            fixture["name"] = "Legada";
            fixture["coins"] = 389;
            WriteJson(legacyPath, fixture);
            bool hadPrimary = OS.HasEnvironment("PSITA_SAVE_PATH");
            bool hadLegacy = OS.HasEnvironment("CALOPSET_SAVE_PATH");
            string previousPrimary = OS.GetEnvironment("PSITA_SAVE_PATH");
            string previousLegacy = OS.GetEnvironment("CALOPSET_SAVE_PATH");
            var games = new List<GameManager>();
            try
            {
                // A variável nova prevalece; a antiga continua abrindo saves legados.
                OS.SetEnvironment("PSITA_SAVE_PATH", primaryPath);
                OS.SetEnvironment("CALOPSET_SAVE_PATH", legacyPath);
                var preferred = new GameManager { AutosaveEnabled = false };
                games.Add(preferred);
                Expect(preferred.SavePath == "user://calopset/progress.json", "caminho padrão mantém a subpasta dos saves antigos");
                preferred._Ready();
                Expect(preferred.SavePath == primaryPath && preferred.Data.Name == "Preferida" && preferred.Data.Coins == 278,
                    "PSITA_SAVE_PATH tem prioridade e carrega o arquivo escolhido");
                Expect(preferred.Data.Stage == "filhote" && preferred.Data.Growth == 60
                    && preferred.Data.Rewards["grownUp"].Claimed && preferred.Data.Counters["adulthood"] == 1,
                    "novo nome preserva crescimento e histórico do save adulto legado");
                OS.UnsetEnvironment("PSITA_SAVE_PATH");
                var legacy = new GameManager { AutosaveEnabled = false };
                games.Add(legacy);
                legacy._Ready();
                Expect(legacy.SavePath == legacyPath && legacy.Data.Name == "Legada" && legacy.Data.Coins == 389
                    && legacy.Data.Stage == "filhote", "CALOPSET_SAVE_PATH continua disponível como alternativa");
            }
            finally
            {
                foreach (var game in games) game.Free();
                if (hadPrimary) OS.SetEnvironment("PSITA_SAVE_PATH", previousPrimary);
                else OS.UnsetEnvironment("PSITA_SAVE_PATH");
                if (hadLegacy) OS.SetEnvironment("CALOPSET_SAVE_PATH", previousLegacy);
                else OS.UnsetEnvironment("CALOPSET_SAVE_PATH");
            }
        }

        // Confere criação, três aquecimentos e reinício do progresso.
        private void CreationAndHatching()
        {
            var game = NewGame();
            Expect(Catalog.StageOrder.SequenceEqual(new[] { "ovo", "filhote" }) && !Catalog.StageNames.ContainsKey("adulto"), "somente ovo e filhote são fases ativas");
            Expect(!game.CreatePet("   "), "não aceita nome vazio");
            Expect(!game.CreatePet("1234567890123456789"), "limita o nome a 18 caracteres");
            Expect(game.CreatePet("  Pipo   ca  "), "cria a calopsita");
            Expect(game.Data.Name == "Pipo ca", "normaliza espaços do nome");
            Expect(game.Data.Species == "Calopsita" && game.Data.Coins == 120, "espécie e saldo iniciais");
            Expect(!game.CreatePet("Outra"), "não sobrescreve pet existente sem reiniciar");
            Expect(!game.UseItem("fruta") && !game.PlayMusic() && !game.Rest(), "ovo não recebe cuidados de filhote");
            Expect(game.GetPetTexturePath().EndsWith("/ovo.png", StringComparison.Ordinal), "ovo mantém sprite exclusivo");
            Expect(game.WarmEgg() && TestContext.Nearly(game.Data.Warmth, 34), "primeiro aquecimento");
            game.WarmEgg();
            Expect(game.Data.Stage == "ovo", "dois aquecimentos ainda são insuficientes");
            game.WarmEgg();
            Expect(game.Data.Stage == "filhote" && game.Data.Warmth == 100, "terceiro aquecimento faz nascer");
            Expect(!game.WarmEgg(), "não aquece após nascer");
            Expect(game.ResetGame() && !game.HasPet(), "reinício retorna ao estado sem pet");
            Expect(game.Data.Inventory["fruta"] == 5 && game.Data.Coins == 120, "reinício restaura estoque e saldo");
            game.Free();
        }

        // Aceita os caracteres previstos e recusa símbolos e controles no nome.
        private void NameCharacters()
        {
            foreach (var name in new[] { "Ágata", "D'Ávila", "Pipoca-2", "João da Paz", "Céu", "A\u0301gata" })
            {
                var game = NewGame();
                Expect(game.CreatePet(name), "aceita nome válido: " + name);
                game.Free();
            }
            foreach (var name in new[] { "Pet!", "Pipo@ca", "Pet🐦", "Pipo\tca", "Pipo\nca", "Pipoca\n", "<pet>", "A\u0001B" })
            {
                var game = NewGame();
                Expect(!game.CreatePet(name), "rejeita símbolos e controles no nome");
                game.Free();
            }
            // Um acessório pode ser escolhido antes de o ovo chocar.
            var egg = NewGame();
            egg.CreatePet("Estilo");
            Expect(egg.Purchase("hat") && egg.Equip("hat"), "permite pré-selecionar acessório no ovo");
            Expect(egg.Data.Stage == "ovo" && egg.Data.Accessory == "hat", "acessório não muda a fase do ovo");
            Expect(egg.Equip(""), "permite remover acessório pré-selecionado");
            egg.Free();
        }

        // Confere consumo, ganhos e crescimento sem trocar a fase filhote.
        private void CareAndEvolution()
        {
            var game = HatchedGame();
            var oldCoins = game.Data.Coins;
            Expect(game.UseItem("fruta"), "alimenta com fruta");
            Expect(game.Data.Stats["fome"] == 88 && game.Data.Inventory["fruta"] == 4, "alimento altera indicador e estoque");
            Expect(game.Data.Coins == oldCoins + 3 && game.GetMood() == "alimentado", "alimentação recompensa e muda humor");
            Expect(game.UseItem("sabao") && game.Data.Stats["higiene"] == 100, "sabão é limitado a 100");
            // Um indicador cheio não deve consumir item nem gerar recompensa.
            var soapStock = game.Data.Inventory["sabao"];
            var fullCoins = game.Data.Coins;
            var fullGrowth = game.Data.Growth;
            Expect(!game.UseItem("sabao"), "não consome item quando indicador já está cheio");
            Expect(game.Data.Inventory["sabao"] == soapStock && game.Data.Coins == fullCoins && game.Data.Growth == fullGrowth, "cuidado sem efeito não dá moedas nem evolução");
            // Cada tipo de cuidado aplica seu próprio efeito.
            game.Data.Stats["higiene"] = 40;
            Expect(game.UseItem("lenco") && game.Data.Stats["higiene"] == 50, "lenço tem ganho próprio");
            game.Data.Stats["felicidade"] = 30;
            Expect(game.UseItem("brinquedo") && game.Data.Stats["felicidade"] == 45, "brinquedo dá 15 alegria");
            Expect(game.Data.Inventory["brinquedo"] == 0 && !game.UseItem("brinquedo"), "estoque vazio bloqueia uso");
            Expect(game.PlayMusic() && game.Data.Stats["felicidade"] == 53, "música dá ganho diferente de 8 alegria");
            Expect(game.Data.Stage == "filhote" && game.Data.Growth == 50, "cinco cuidados ainda mantêm fase filhote");
            // O crescimento para em sessenta pontos e mantém o filhote.
            game.Data.Stats["energia"] = 20;
            Expect(game.Rest("curto") && game.Data.Stats["energia"] == 45, "cochilo dá 25 energia");
            // Expect(game.Data.Stage == "adulto" && game.Data.Growth == 60, "seis cuidados fazem evoluir para adulta");
            // Expect(game.GetGrowthPercent() == 100, "fase adulta apresenta evolução concluída");
            Expect(game.Data.Stage == "filhote" && game.Data.Growth == 60, "seis cuidados mantêm o filhote com crescimento completo");
            Expect(game.GetGrowthPercent() == 100 && game.Data.Counters["adulthood"] == 0, "crescimento completo não registra evolução adulta");
            Expect(game.Rest("longo") && game.Data.Stats["energia"] == 95, "descanso longo dá 50 energia");
            Expect(game.Data.Stage == "filhote" && game.Data.Growth == 60 && !game.Data.Rewards.ContainsKey("grownUp"), "cuidados adicionais mantêm fase e limite sem criar conquista adulta");
            Expect(!game.Rest("invalido") && !game.UseItem("qualquer"), "bloqueia atividades desconhecidas");
            game.Data.Stats["energia"] = 100;
            game.Data.Stats["felicidade"] = 100;
            Expect(!game.Rest() && !game.PlayMusic(), "não permite farmar música e descanso com indicadores cheios");
            game.Free();
        }

        // Confere preço, estoque, saldo e posse dos acessórios.
        private void PurchaseAndAccessory()
        {
            var game = HatchedGame();
            Expect(!game.Equip("hat"), "não equipa acessório não adquirido");
            Expect(game.Purchase("hat"), "compra chapéu com saldo suficiente");
            Expect(game.Data.Coins == 70 && game.Data.Inventory["hat"] == 1, "compra debita preço correto");
            Expect(!game.Purchase("hat") && !game.Purchase("bow", 2), "cosméticos são únicos");
            Expect(game.Equip("hat") && game.Data.Accessory == "hat", "equipa acessório possuído");
            Expect(game.Equip("") && game.Data.Accessory.Length == 0, "remove acessório");
            Expect(game.Purchase("sementes", 3) && game.Data.Inventory["sementes"] == 6 && game.Data.Coins == 55, "compra múltipla valida valor total");
            Expect(!game.Purchase("fruta", 6), "bloqueia compra sem saldo suficiente");
            Expect(!game.Purchase("fruta", -1) && !game.Purchase("fruta", 0) && !game.Purchase("invalido"), "valida item e quantidade");
            game.Data.Coins = 5;
            Expect(game.Purchase("sementes") && game.Data.Coins == 0, "aceita saldo exatamente igual ao preço");
            Expect(!game.Purchase("lenco") && game.Data.Coins == 0, "saldo não fica negativo");
            game.Free();
        }

        // Libera objetivos por ações e impede o segundo resgate do mesmo prêmio.
        private void Rewards()
        {
            var game = HatchedGame();
            Expect(Catalog.Rewards.Count == 6 && !Catalog.Rewards.ContainsKey("grownUp"), "somente seis conquistas estão ativas");
            Expect(game.Data.Rewards["firstHatch"].Completed && !game.Data.Rewards["firstHatch"].Claimed, "nascimento libera recompensa");
            Expect(!game.ClaimReward("firstFeeding"), "não resgata objetivo incompleto");
            game.UseItem("fruta");
            var balance = game.Data.Coins;
            Expect(game.ClaimReward("firstFeeding") && game.Data.Coins == balance + 20, "primeira alimentação paga 20 moedas");
            Expect(!game.ClaimReward("firstFeeding") && game.Data.Coins == balance + 20, "recompensa só pode ser resgatada uma vez");
            game.UseItem("sabao");
            game.PlayMusic();
            game.Rest();
            Expect(game.Data.Rewards["firstBath"].Completed && game.Data.Rewards["firstPlay"].Completed, "objetivos independentes de banho e brincadeira");
            Expect(game.Data.Rewards["goodCare"].Completed, "indicadores equilibrados liberam objetivo");
            Expect(game.GetAvailableRewardsCount() >= 3, "conta recompensas disponíveis");
            Expect(!game.ClaimReward("inventada"), "não resgata recompensa inexistente");
            game.Free();
        }

        // Confere desgaste por tempo e prioridade dos estados de necessidade.
        private void TimeAndMoods()
        {
            var game = NewGame();
            game.CreatePet("Pipoca");
            game.AdvanceTime(600);
            Expect(game.Data.Stats["fome"] == 70, "ovo não perde necessidades com o tempo");
            for (var index = 0; index < 3; index++) game.WarmEgg();
            game.AdvanceTime(60);
            Expect(TestContext.Nearly(game.Data.Stats["fome"], 67) && TestContext.Nearly(game.Data.Stats["higiene"], 83), "decaimento de fome e higiene por minuto");
            Expect(TestContext.Nearly(game.Data.Stats["energia"], 63.5) && TestContext.Nearly(game.Data.Stats["felicidade"], 72.5), "decaimento de energia e alegria por minuto");
            var before = new Dictionary<string, double>(game.Data.Stats);
            game.AdvanceTime(-60);
            Expect(game.Data.Stats.All(pair => before[pair.Key] == pair.Value), "tempo negativo não altera necessidades");
            foreach (var key in game.Data.Stats.Keys.ToArray()) game.Data.Stats[key] = 90;
            Expect(game.GetMood() == "contente", "todos indicadores altos geram contente");
            game.Data.Stats["fome"] = 20;
            Expect(game.GetMood() == "com_fome", "fome baixa muda o estado");
            game.Data.Stats["higiene"] = 10;
            Expect(game.GetMood() == "sujin", "necessidade mais baixa tem prioridade");
            game.Data.Stats["energia"] = 5;
            Expect(game.GetMood() == "cansado", "reconhece cansaço");
            game.Data.Stats["felicidade"] = 1;
            Expect(game.GetMood() == "entediado", "reconhece tédio");
            // O estado do cuidado aparece por dois segundos antes de voltar ao humor calculado.
            game.UseItem("fruta");
            Expect(game.GetMood() == "alimentado", "anima estado temporário do cuidado");
            game.AdvanceTime(2);
            Expect(game.GetMood() == "entediado", "estado temporário termina após dois segundos");
            game.AdvanceTime(1000000);
            foreach (var value in game.Data.Stats.Values)
                Expect(value is >= 0 and <= 100, "indicadores permanecem entre 0 e 100");
            game.Free();
        }

        // Confere o prazo de cada reação e o retorno às necessidades atuais.
        private void TemporaryReactions()
        {
            var actions = new (string Name, string Mood, Func<GameManager, bool> Use)[]
            {
                ("alimento", "alimentado", game => game.UseItem("fruta")),
                ("banho", "banhado", game => game.UseItem("sabao")),
                ("brinquedo", "contente", game => game.UseItem("brinquedo")),
                ("música", "contente", game => game.PlayMusic())
            };
            foreach (var action in actions)
            {
                var game = HatchedGame();
                foreach (var key in game.Data.Stats.Keys.ToArray()) game.Data.Stats[key] = 40;
                game.Data.Stats["energia"] = 5;
                Expect(action.Use(game) && game.GetMood() == action.Mood, "inicia reação de " + action.Name);
                game.AdvanceTime(1.99);
                Expect(game.GetMood() == action.Mood, "mantém reação até completar dois segundos: " + action.Name);
                game.AdvanceTime(0.01);
                Expect(game.GetMood() == "cansado", "volta à necessidade atual aos dois segundos: " + action.Name);
                game.Free();
            }

            // Um cuidado novo recebe dois segundos completos.
            var renewed = HatchedGame();
            foreach (var key in renewed.Data.Stats.Keys.ToArray()) renewed.Data.Stats[key] = 40;
            renewed.Data.Stats["energia"] = 5;
            renewed.UseItem("fruta");
            renewed.AdvanceTime(1.5);
            Expect(renewed.UseItem("sabao") && renewed.GetMood() == "banhado", "novo cuidado substitui a reação anterior");
            renewed.AdvanceTime(1.99);
            Expect(renewed.GetMood() == "banhado", "novo cuidado reinicia o prazo de dois segundos");
            renewed.Data.Stats["higiene"] = 0;
            renewed.AdvanceTime(0.01);
            Expect(renewed.GetMood() == "sujin", "fim da reação recalcula o estado com as necessidades atuais");
            renewed.Free();

            // O tick pendente não reduz a duração da reação recém-iniciada.
            var framed = HatchedGame();
            foreach (var key in framed.Data.Stats.Keys.ToArray()) framed.Data.Stats[key] = 40;
            framed.Data.Stats["energia"] = 5;
            framed._Process(0.9);
            framed.UseItem("fruta");
            framed.Data.LastTick = Time.GetUnixTimeFromSystem() - 1.0;
            framed._Process(0.1);
            Expect(framed.GetMood() == "alimentado", "tick pendente não consome tempo anterior ao clique");
            framed._Process(1.89);
            Expect(framed.GetMood() == "alimentado", "delta sintético não substitui o relógio real da reação");
            framed._Process(0.01);
            Expect(framed.GetMood() == "alimentado", "somar deltas não encerra a reação antes do prazo real");
            framed.AdvanceTime(2.0);
            Expect(framed.GetMood() == "cansado", "AdvanceTime continua encerrando reações em simulações");
            framed.Free();
        }

        // Deltas limitados e velocidade reduzida não alongam os dois segundos reais.
        private void TemporaryReactionRealClock()
        {
            var games = new List<GameManager>();
            double previousTimeScale = Engine.TimeScale;
            try
            {
                Engine.TimeScale = 0.1;
                foreach (var action in new (string Mood, Func<GameManager, bool> Use)[]
                {
                    ("alimentado", game => game.UseItem("fruta")),
                    ("banhado", game => game.UseItem("sabao")),
                    ("contente", game => game.UseItem("brinquedo")),
                    ("contente", game => game.PlayMusic())
                })
                {
                    var game = HatchedGame();
                    games.Add(game);
                    foreach (var key in game.Data.Stats.Keys.ToArray()) game.Data.Stats[key] = 40;
                    game.Data.Stats["energia"] = 5;
                    Expect(action.Use(game) && game.GetMood() == action.Mood, "inicia reação com velocidade do jogo reduzida: " + action.Mood);
                }

                // Cada frame informa pouco tempo, mas o relógio monotônico avança normalmente.
                ulong startedUsec = Time.GetTicksUsec();
                while ((Time.GetTicksUsec() - startedUsec) / 1_000_000.0 < 2.05)
                {
                    System.Threading.Thread.Sleep(25);
                    foreach (var game in games) game._Process(0.001);
                }
                foreach (var game in games)
                {
                    game._Process(0.001);
                    Expect(game.GetMood() == "cansado", "reação encerra após dois segundos reais mesmo com delta limitado e TimeScale baixo");
                    Expect(game.GetPetTexturePath().EndsWith("/cansado.png", StringComparison.Ordinal), "sprite volta à necessidade atual depois do prazo real");
                }
            }
            finally
            {
                Engine.TimeScale = previousTimeScale;
                foreach (var game in games) game.Free();
            }
        }

        // O filhote usa os sprites originais de humor da adulta.
        private void ChickMoodSprites()
        {
            var moods = new Dictionary<string, string> { ["fome"] = "com_fome", ["higiene"] = "sujin", ["energia"] = "cansado", ["felicidade"] = "entediado" };
            foreach (var pair in moods)
            {
                var game = HatchedGame();
                foreach (var key in game.Data.Stats.Keys.ToArray()) game.Data.Stats[key] = 65;
                game.Data.Stats[pair.Key] = 10;
                Expect(game.Data.Stage == "filhote" && game.GetMood() == pair.Value, "filhote apresenta humor: " + pair.Value);
                Expect(game.GetPetTexturePath().EndsWith("/" + pair.Value + ".png", StringComparison.Ordinal), "filhote usa sprite de humor: " + pair.Value);
                game.Free();
            }
            var chick = HatchedGame();
            Expect(chick.GetPetTexturePath().EndsWith("/padrao.png", StringComparison.Ordinal), "filhote tranquilo usa sprite adulto padrão");
            Expect(chick.UseItem("fruta") && chick.GetPetTexturePath().EndsWith("/alimentado.png", StringComparison.Ordinal), "filhote alimentado muda sprite imediatamente");
            Expect(chick.UseItem("sabao") && chick.GetPetTexturePath().EndsWith("/banhado.png", StringComparison.Ordinal), "filhote banhado muda sprite imediatamente");
            Expect(chick.PlayMusic() && chick.GetPetTexturePath().EndsWith("/contente.png", StringComparison.Ordinal), "filhote brincando usa sprite contente");
            Expect(chick.Data.Stage == "filhote" && chick.Data.Growth == 30, "mudança de sprites preserva o crescimento do filhote");
            chick.Free();
        }

        // Confere gravação, restauração e recuperação pela cópia automática.
        private void PersistenceAndBackup()
        {
            var game = HatchedGame();
            game.SavePath = PathFor("persist.json");
            game.UseItem("fruta");
            game.ClaimReward("firstFeeding");
            game.Purchase("hat");
            game.Equip("hat");
            Expect(game.SaveGame(), "salva JSON em pasta isolada");
            var restored = NewGame("persist.json");
            Expect(restored.LoadGame(), "carrega progresso salvo");
            Expect(restored.Data.Name == "Pipoca" && restored.Data.Inventory["hat"] == 1 && restored.Data.Accessory == "hat", "preserva nome, inventário e acessório");
            Expect(restored.Data.Rewards["firstFeeding"].Claimed, "preserva resgate de recompensa");
            var savedCoins = restored.Data.Coins;
            game.Data.Coins += 10;
            Expect(game.SaveGame() && GFile.FileExists(game.SavePath + ".bak"), "segunda gravação mantém cópia de segurança");
            File.WriteAllText(game.SavePath, "{quebrado");
            Expect(restored.LoadGame() && restored.Data.Coins == savedCoins, "save corrompido recupera última cópia válida");
            Expect(restored.LoadNotice.Length > 0, "aviso de recuperação permanece disponível à UI");
            // Exportar e importar devem preservar os dados de uma partida.
            var backupPath = PathFor("export.json");
            Expect(game.ExportBackup(backupPath), "exporta backup");
            var imported = NewGame();
            Expect(imported.ImportBackup(backupPath) && imported.Data.Coins == game.Data.Coins, "importa backup válido");
            // Um save legado adulto migra e aplica no máximo trinta minutos de desgaste.
            var offline = GameManager.InitialData();
            offline.Name = "Offline";
            offline.Stage = "adulto";
            offline.Growth = 60;
            offline.LastTick = Time.GetUnixTimeFromSystem() - 86400;
            offline.Stats = new Dictionary<string, double> { ["fome"] = 100, ["higiene"] = 100, ["energia"] = 100, ["felicidade"] = 100 };
            WriteJson(backupPath, offline);
            Expect(imported.ImportBackup(backupPath), "importa progresso antigo");
            Expect(imported.Data.Stage == "filhote" && imported.Data.Growth == 60, "save adulto antigo passa a filhote sem perder crescimento");
            Expect(TestContext.Nearly(imported.Data.Stats["fome"], 10) && TestContext.Nearly(imported.Data.Stats["energia"], 55), "decaimento offline é limitado a trinta minutos");
            game.Free(); restored.Free(); imported.Free();
        }

        // Mantém compatibilidade com um arquivo real da versão anterior.
        private void LegacyVersionOneFixture()
        {
            // Este arquivo veio da versão GDScript e não foi regravado pelo C#.
            var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/progress-v1.json");
            var originalBytes = File.ReadAllBytes(fixture);
            var game = NewGame("legacy-import.json");
            Expect(game.ImportBackup(fixture), "importa fixture real da versão GDScript 1");
            // Expect(game.Data.Name == "Pipoca" && game.Data.Stage == "adulto" && game.Data.Coins == 157, "migração mantém nome, fase e moedas originais");
            Expect(game.Data.Name == "Pipoca" && game.Data.Stage == "filhote" && game.Data.Coins == 157, "migração converte adulto para filhote e mantém nome e moedas");
            Expect(game.Data.Growth == 60 && game.Data.Warmth == 100, "migração mantém aquecimento e evolução completos");
            Expect(game.Data.Inventory["hat"] == 1 && game.Data.Inventory["bow"] == 1, "migração mantém os acessórios adquiridos");
            Expect(game.Data.Rewards["firstFeeding"].Completed && game.Data.Rewards["firstFeeding"].Claimed, "migração mantém a recompensa já resgatada");
            Expect(game.Data.Rewards["grownUp"].Completed && game.Data.Rewards["grownUp"].Claimed && game.Data.Counters["adulthood"] == 1, "migração preserva o histórico da evolução adulta");
            // Os valores já consideram o limite de desgaste do tempo ausente.
            var expectedStats = new Dictionary<string, double>
            {
                ["fome"] = 0, ["higiene"] = 28, ["energia"] = 53.5, ["felicidade"] = 0
            };
            foreach (var pair in expectedStats)
                Expect(TestContext.Nearly(game.Data.Stats[pair.Key], pair.Value, 0.2), "fixture antiga aplica somente 30 minutos de desgaste: " + pair.Key);
            Expect(Math.Abs(Time.GetUnixTimeFromSystem() - game.Data.LastTick) < 5, "migração atualiza último instante de cuidado");
            Expect(!GFile.FileExists(game.SavePath), "importação de teste com autosave desativado não grava progresso");
            Expect(originalBytes.SequenceEqual(File.ReadAllBytes(fixture)), "importação mantém fixture GDScript byte a byte intacta");

            // Um prêmio adulto antigo pendente não aparece nem pode ser resgatado.
            var unclaimed = DataJson(game.Data);
            unclaimed["stage"] = "adulto";
            unclaimed["rewards"]!["grownUp"]!["claimed"] = false;
            WriteJson(game.SavePath, unclaimed);
            Expect(game.LoadGame() && game.Data.Stage == "filhote", "carregamento direto também migra o adulto antigo");
            Expect(game.GetAvailableRewardsCount() == 1 && !game.Data.Rewards["grownUp"].Claimed, "contagem ignora a conquista adulta pendente e preserva seu histórico");
            var coins = game.Data.Coins;
            Expect(!game.ClaimReward("grownUp") && game.Data.Coins == coins && !game.Data.Rewards["grownUp"].Claimed, "conquista adulta inativa não concede moedas");
            Expect(game.PlayMusic() && game.Data.Stage == "filhote" && game.Data.Growth == 60 && game.Data.Counters["adulthood"] == 1, "cuidados após a migração preservam fase, crescimento e histórico adulto");

            // A nova gravação mantém a fase ativa e o histórico legado.
            Expect(game.SaveGame(), "salva o progresso legado já migrado");
            var restored = NewGame("legacy-import.json");
            Expect(restored.LoadGame() && restored.Data.Stage == "filhote" && restored.Data.Growth == 60 && restored.Data.Coins == game.Data.Coins, "save migrado reabre como filhote com o mesmo progresso");
            Expect(restored.Data.Rewards["grownUp"].Completed && !restored.Data.Rewards["grownUp"].Claimed && restored.Data.Counters["adulthood"] == 1, "salvar novamente preserva a conquista e o contador adultos como histórico");
            restored.Free();
            game.Free();
        }

        // Recusa saves inválidos sem alterar a partida em andamento.
        private void InvalidBackups()
        {
            var game = HatchedGame();
            var path = PathFor("invalid.json");
            var unchanged = Snapshot(game.Data);
            object?[] invalidStructures = { Array.Empty<object>(), null, "texto", new { version = 1 }, new { version = 2 }, new { version = "1" }, new { version = Array.Empty<object>() } };
            foreach (var value in invalidStructures)
            {
                WriteJson(path, value);
                Expect(!game.ImportBackup(path), "rejeita estrutura inválida");
                Expect(Snapshot(game.Data) == unchanged, "backup inválido preserva progresso atual");
            }

            // Adultera campos específicos para testar as regras de validação.
            var bad = DataJson(GameManager.InitialData());
            bad["name"] = "Pet";
            bad["stats"]!["fome"] = -1;
            CheckInvalid(game, path, bad, "rejeita indicador fora dos limites");
            bad = DataJson(GameManager.InitialData());
            bad["inventory"]!["hat"] = 2;
            CheckInvalid(game, path, bad, "rejeita cosmético duplicado no arquivo");
            bad = DataJson(GameManager.InitialData());
            bad["accessory"] = "hat";
            CheckInvalid(game, path, bad, "rejeita acessório equipado sem posse");
            bad = DataJson(GameManager.InitialData());
            bad["rewards"]!["firstFeeding"]!["claimed"] = true;
            CheckInvalid(game, path, bad, "rejeita recompensa resgatada sem concluir");
            bad = DataJson(GameManager.InitialData());
            bad["rewards"]!["grownUp"] = new JsonObject { ["completed"] = false, ["claimed"] = true };
            CheckInvalid(game, path, bad, "valida também a consistência da conquista adulta legada");
            bad = DataJson(GameManager.InitialData());
            bad["stage"] = "desconhecida";
            CheckInvalid(game, path, bad, "rejeita fases desconhecidas mesmo com migração legada");
            bad = DataJson(GameManager.InitialData());
            bad["coins"] = 1.5;
            CheckInvalid(game, path, bad, "rejeita saldo fracionário");
            bad = DataJson(GameManager.InitialData());
            bad["growth"] = 9999;
            CheckInvalid(game, path, bad, "rejeita evolução fora dos limites");
            foreach (var name in new[] { "Pet!", "Pipo\tca", "Pipoca\n" })
            {
                bad = DataJson(GameManager.InitialData());
                bad["name"] = name;
                CheckInvalid(game, path, bad, "valida caracteres do nome também na importação");
            }
            bad = DataJson(GameManager.InitialData());
            bad["name"] = "D'Ávila-2";
            WriteJson(path, bad);
            Expect(game.ImportBackup(path) && game.Data.Name == "D'Ávila-2", "importa nomes acentuados permitidos");
            game.Free();
        }

        // Grava o caso inválido e confirma que a importação foi recusada.
        private void CheckInvalid(GameManager game, string path, JsonObject value, string description)
        {
            WriteJson(path, value);
            Expect(!game.ImportBackup(path), description);
        }

        // Sem backup válido, o arquivo corrompido só é substituído por ação explícita.
        private void CorruptSavePreservation()
        {
            var game = NewGame("corrupt-preserved.json");
            const string broken = "{arquivo-corrompido-original";
            File.WriteAllText(game.SavePath, broken);
            Expect(!game.LoadGame() && game.LoadNotice.Length > 0, "falha de carga fornece aviso persistente");
            game.AutosaveEnabled = true;
            Expect(!game.SaveGame(true), "gravação automática é bloqueada após falha de carga");
            Expect(File.ReadAllText(game.SavePath) == broken, "arquivo corrompido original permanece intacto");
            Expect(game.CreatePet("Renovo"), "criar pet explicitamente permite substituir arquivo inválido");
            Expect(game.LoadNotice.Length == 0 && game.LoadGame(), "novo progresso pode ser carregado normalmente");
            Expect(game.Data.Name == "Renovo", "nova gravação contém o pet criado por intenção explícita");
            game.AutosaveEnabled = false;
            game.Free();
        }
    }
}
