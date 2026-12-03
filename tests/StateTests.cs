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
            AnimationTests.Run(_context);
            PackagingTests.Run(_context);
            foreach (var test in new Action[] { ProjectIdentityAndSavePaths, CreationAndHatching, NameCharacters, CareAndEvolution, SleepLifecycle, SleepWakeThreshold, SleepingPersistenceAndOffline, SleepSaveValidation, PurchaseAndAccessory, Rewards, TimeAndMoods, TemporaryReactions, TemporaryReactionRealClock, ChickMoodSprites, PersistenceAndBackup, LegacyVersionOneFixture, InvalidBackups, CorruptSavePreservation })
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
            Expect(!game.UseItem("fruta") && !game.PlayMusic() && !game.StartSleeping() && !game.WakeUp(), "ovo não recebe cuidados de filhote");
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
            Expect(game.StartSleeping() && game.Data.Stats["energia"] == 20, "dormir não recupera energia instantaneamente");
            game.AdvanceTime(300);
            Expect(game.Data.Stats["energia"] == 45 && game.WakeUp(), "cinco minutos de sono recuperam 25 de energia");
            // Expect(game.Data.Stage == "adulto" && game.Data.Growth == 60, "seis cuidados fazem evoluir para adulta");
            // Expect(game.GetGrowthPercent() == 100, "fase adulta apresenta evolução concluída");
            Expect(game.Data.Stage == "filhote" && game.Data.Growth == 60, "seis cuidados mantêm o filhote com crescimento completo");
            Expect(game.GetGrowthPercent() == 100 && game.Data.Counters["adulthood"] == 0, "crescimento completo não registra evolução adulta");
            Expect(game.StartSleeping(), "permite iniciar outro período de sono");
            game.AdvanceTime(600);
            Expect(game.Data.Stats["energia"] == 95 && game.WakeUp(), "dez minutos de sono recuperam 50 de energia");
            Expect(game.Data.Stage == "filhote" && game.Data.Growth == 60 && !game.Data.Rewards.ContainsKey("grownUp"), "cuidados adicionais mantêm fase e limite sem criar conquista adulta");
            Expect(!game.WakeUp() && !game.UseItem("qualquer"), "bloqueia acordar sem sono e itens desconhecidos");
            game.Data.Stats["energia"] = 100;
            game.Data.Stats["felicidade"] = 100;
            Expect(!game.StartSleeping() && !game.PlayMusic(), "não permite farmar música e sono com indicadores cheios");
            game.Free();
        }

        // Dormir recupera energia com o tempo e mantém os outros cuidados bloqueados.
        private void SleepLifecycle()
        {
            var empty = NewGame();
            Expect(!empty.StartSleeping() && !empty.WakeUp() && !empty.Data.IsSleeping
                && empty.GetSleepSecondsRemaining() == 0, "sem pet não inicia sono nem oferece contagem");
            empty.Free();
            var game = HatchedGame();
            try
            {
                foreach (var key in game.Data.Stats.Keys.ToArray()) game.Data.Stats[key] = 80;
                game.Data.Stats["energia"] = 20;
                var before = Snapshot(game.Data);
                Expect(!game.WakeUp() && Snapshot(game.Data) == before, "acordar enquanto desperta não altera o progresso");
                Expect(game.StartSleeping() && game.Data.IsSleeping && game.Data.SleepStartEnergy == 20,
                    "sono registra a energia inicial");
                Expect(game.Data.Stats["energia"] == 20 && game.Data.Counters["care"] == 0
                    && game.Data.Counters["rests"] == 0 && game.Data.Growth == 0, "iniciar sono não concede energia nem cuidado");
                Expect(game.GetMood() == "cansado" && game.GetPetTexturePath().EndsWith("/dormindo_1.png", StringComparison.Ordinal),
                    "sono mantém o estado e o sprite de cansaço");
                Expect(TestContext.Nearly(game.GetSleepSecondsRemaining(), 960), "energia em vinte exige dezesseis minutos de sono");
                before = Snapshot(game.Data);
                Expect(!game.StartSleeping() && !game.UseItem("fruta") && !game.UseItem("sabao")
                    && !game.UseItem("brinquedo") && !game.PlayMusic(), "sono bloqueia novo sono, alimentação, higiene e brincadeiras");
                Expect(Snapshot(game.Data) == before, "cuidados recusados durante o sono preservam energia, estoque e moedas");
                Expect(game.Purchase("hat") && game.Equip("hat") && game.ClaimReward("firstHatch"),
                    "loja, acessórios e conquistas continuam disponíveis durante o sono");
                var coins = game.Data.Coins;
                game.AdvanceTime(60);
                Expect(game.Data.Stats["energia"] == 25, "um minuto de sono recupera cinco pontos sem desgaste de energia");
                Expect(game.Data.Stats["fome"] == 77 && game.Data.Stats["higiene"] == 78
                    && game.Data.Stats["felicidade"] == 77.5, "outras necessidades mantêm o desgaste durante o sono");
                Expect(TestContext.Nearly(game.GetSleepSecondsRemaining(), 900), "contagem diminui junto com a recuperação");
                Expect(game.WakeUp() && !game.Data.IsSleeping && game.GetSleepSecondsRemaining() == 0,
                    "acordar encerra o sono e a contagem");
                Expect(game.Data.Counters["care"] == 1 && game.Data.Counters["rests"] == 1
                    && game.Data.Growth == 10 && game.Data.Coins == coins, "acordar após recuperar energia conta um cuidado sem moedas");
                before = Snapshot(game.Data);
                Expect(!game.WakeUp() && Snapshot(game.Data) == before, "acordar duas vezes não duplica o cuidado");
                game.AdvanceTime(60);
                Expect(game.Data.Stats["energia"] == 23.5, "energia volta a sofrer desgaste depois de acordar");
                game.Data.Stats["energia"] = 100;
                Expect(!game.StartSleeping() && !game.Data.IsSleeping, "energia cheia impede iniciar outro sono");
            }
            finally { game.Free(); }

            var full = HatchedGame();
            try
            {
                full.Data.Stats["energia"] = 99;
                Expect(full.StartSleeping(), "energia incompleta permite dormir");
                full.AdvanceTime(120);
                Expect(full.Data.Stats["energia"] == 100 && full.Data.IsSleeping && full.GetSleepSecondsRemaining() == 0,
                    "energia cheia encerra a contagem e mantém a calopsita dormindo");
                full.AdvanceTime(3600);
                Expect(full.Data.Stats["energia"] == 100 && full.Data.IsSleeping && full.GetMood() == "cansado"
                    && full.Data.Counters["care"] == 0 && full.Data.Counters["rests"] == 0,
                    "sono cheio não perde energia nem concede cuidados automaticamente");
                Expect(full.WakeUp() && full.Data.Counters["care"] == 1 && full.Data.Counters["rests"] == 1
                    && full.Data.Growth == 10 && full.Data.Coins == 120, "acordar com um ponto recuperado concede um único cuidado");
            }
            finally { full.Free(); }
        }

        // Só uma recuperação de pelo menos um ponto transforma o sono em cuidado.
        private void SleepWakeThreshold()
        {
            var game = HatchedGame();
            try
            {
                game.Data.Stats["energia"] = 50;
                Expect(game.StartSleeping() && game.WakeUp(), "permite acordar imediatamente por decisão do jogador");
                Expect(game.Data.Stats["energia"] == 50 && game.Data.Counters["care"] == 0
                    && game.Data.Counters["rests"] == 0 && game.Data.Growth == 0, "dormir e acordar sem esperar não gera progresso");
                Expect(game.StartSleeping(), "inicia sono menor que o limiar de recompensa");
                game.AdvanceTime(11.9);
                Expect(game.WakeUp() && game.Data.Counters["care"] == 0 && game.Data.Counters["rests"] == 0
                    && game.Data.Growth == 0, "recuperar menos de um ponto não concede cuidado");
                double energy = game.Data.Stats["energia"];
                Expect(game.StartSleeping() && game.Data.SleepStartEnergy == energy, "novo sono reinicia a referência de recuperação");
                game.AdvanceTime(12);
                Expect(game.WakeUp() && TestContext.Nearly(game.Data.Stats["energia"], energy + 1)
                    && game.Data.Counters["care"] == 1 && game.Data.Counters["rests"] == 1
                    && game.Data.Growth == 10 && game.Data.Coins == 120, "doze segundos recuperam um ponto e concedem um cuidado sem moedas");
            }
            finally { game.Free(); }
        }

        // O sono continua nos arquivos, nas cópias e no tempo fora do jogo.
        private void SleepingPersistenceAndOffline()
        {
            var games = new List<GameManager>();
            GameManager Track(GameManager game) { games.Add(game); return game; }
            try
            {
                var game = Track(HatchedGame());
                game.SavePath = PathFor("sleep-persist.json");
                game.Data.Stats["energia"] = 40;
                Expect(game.StartSleeping(), "inicia sono para salvar");
                game.AdvanceTime(120);
                var clone = game.Data.Clone();
                Expect(clone.IsSleeping && clone.SleepStartEnergy == 40 && clone.Stats["energia"] == 50,
                    "Clone preserva sono, referência inicial e energia recuperada");
                clone.IsSleeping = false;
                clone.SleepStartEnergy = 1;
                clone.Stats["energia"] = 1;
                Expect(game.Data.IsSleeping && game.Data.SleepStartEnergy == 40 && game.Data.Stats["energia"] == 50,
                    "alterar o clone não modifica o sono original");
                Expect(game.SaveGame(), "salva enquanto a calopsita dorme");
                var saved = JsonNode.Parse(File.ReadAllText(game.SavePath))!.AsObject();
                Expect(saved["is_sleeping"]?.GetValue<bool>() == true && saved["sleep_start_energy"]?.GetValue<double>() == 40,
                    "JSON grava o sono e a referência para conceder o cuidado depois");
                var restored = Track(NewGame("sleep-persist.json"));
                Expect(restored.LoadGame() && restored.Data.IsSleeping && restored.Data.SleepStartEnergy == 40
                    && TestContext.Nearly(restored.Data.Stats["energia"], 50, 0.2), "reabrir mantém o sono e a energia já recuperada");
                string export = PathFor("sleep-export.json");
                Expect(game.ExportBackup(export), "exporta o sono em andamento");
                var imported = Track(NewGame("sleep-import.json"));
                Expect(imported.ImportBackup(export) && imported.Data.IsSleeping && imported.Data.SleepStartEnergy == 40,
                    "importar backup mantém o sono em andamento");
                Expect(imported.WakeUp() && imported.Data.Counters["care"] == 1 && imported.Data.Counters["rests"] == 1
                    && imported.Data.Growth == 10, "acordar depois de importar conta a recuperação anterior ao fechamento");

                // Salvar com ciclo automático ligado liquida o tempo ainda pendente.
                var pending = Track(HatchedGame());
                pending.SavePath = PathFor("sleep-pending.json");
                pending.Data.Stats["energia"] = 20;
                Expect(pending.StartSleeping(), "inicia sono antes de testar tempo pendente");
                pending.Data.LastTick = Time.GetUnixTimeFromSystem() - 60;
                pending.AutosaveEnabled = true;
                Expect(pending.SaveGame(), "salva após um minuto ainda não processado");
                pending.AutosaveEnabled = false;
                Expect(TestContext.Nearly(pending.Data.Stats["energia"], 25, 0.2) && pending.Data.IsSleeping
                    && pending.Data.SleepStartEnergy == 20, "salvar aplica a recuperação pendente sem reiniciar o sono");
                var pendingReload = Track(NewGame("sleep-pending.json"));
                Expect(pendingReload.LoadGame() && TestContext.Nearly(pendingReload.Data.Stats["energia"], 25, 0.2)
                    && pendingReload.Data.IsSleeping, "reabrir não perde nem duplica o minuto liquidado ao salvar");

                // O sono longo completa energia e limita só o desgaste das outras necessidades.
                var offlineData = GameManager.InitialData();
                offlineData.Name = "Soninho";
                offlineData.Stage = "filhote";
                offlineData.Warmth = 100;
                offlineData.IsSleeping = true;
                offlineData.SleepStartEnergy = 20;
                foreach (var key in offlineData.Stats.Keys.ToArray()) offlineData.Stats[key] = 100;
                offlineData.Stats["energia"] = 20;
                offlineData.LastTick = Time.GetUnixTimeFromSystem() - 86400;
                string offlinePath = PathFor("sleep-offline.json");
                WriteJson(offlinePath, offlineData);
                var offline = Track(NewGame("sleep-offline.json"));
                Expect(offline.LoadGame() && offline.Data.IsSleeping && offline.Data.Stats["energia"] == 100
                    && offline.GetSleepSecondsRemaining() == 0, "sono offline recupera energia até cem e aguarda o jogador acordar");
                Expect(TestContext.Nearly(offline.Data.Stats["fome"], 10, 0.2)
                    && TestContext.Nearly(offline.Data.Stats["higiene"], 40, 0.2)
                    && TestContext.Nearly(offline.Data.Stats["felicidade"], 25, 0.2), "sono offline aplica no máximo trinta minutos de desgaste às outras necessidades");
                Expect(offline.Data.Counters["care"] == 0 && offline.Data.Counters["rests"] == 0
                    && offline.Data.Growth == 0 && offline.Data.Coins == 120, "sono offline não concede cuidado nem moedas automaticamente");
                Expect(offline.WakeUp() && offline.Data.Counters["care"] == 1 && offline.Data.Counters["rests"] == 1
                    && offline.Data.Growth == 10, "acordar após sono offline concede um único cuidado");
                offlineData.LastTick = Time.GetUnixTimeFromSystem() - 180;
                WriteJson(offlinePath, offlineData);
                Expect(offline.ImportBackup(offlinePath) && offline.Data.IsSleeping
                    && TestContext.Nearly(offline.Data.Stats["energia"], 35, 0.2), "três minutos offline recuperam quinze pontos de energia");
                Expect(TestContext.Nearly(offline.Data.Stats["fome"], 91, 0.2)
                    && TestContext.Nearly(offline.Data.Stats["higiene"], 94, 0.2)
                    && TestContext.Nearly(offline.Data.Stats["felicidade"], 92.5, 0.2), "sono offline curto aplica somente o desgaste correspondente");
            }
            finally
            {
                foreach (var game in games)
                {
                    game.AutosaveEnabled = false;
                    game.Free();
                }
            }
        }

        // Campos ausentes mantêm os saves antigos; campos incoerentes são recusados.
        private void SleepSaveValidation()
        {
            var game = HatchedGame();
            string path = PathFor("sleep-validation.json");
            try
            {
                game.Data.Stats["energia"] = 45;
                var legacy = DataJson(game.Data);
                legacy.Remove("is_sleeping");
                legacy.Remove("sleep_start_energy");
                WriteJson(path, legacy);
                Expect(game.ImportBackup(path) && !game.Data.IsSleeping
                    && TestContext.Nearly(game.Data.Stats["energia"], 45, 0.2), "save sem campos de sono continua desperto com sua energia");
                legacy["is_sleeping"] = true;
                legacy["last_tick"] = Time.GetUnixTimeFromSystem();
                WriteJson(path, legacy);
                Expect(game.ImportBackup(path) && game.Data.IsSleeping && TestContext.Nearly(game.Data.SleepStartEnergy, 45),
                    "sono sem referência antiga usa a energia salva como início");
                Expect(game.WakeUp() && game.Data.Counters["care"] == 0, "referência ausente não cria recuperação anterior inexistente");

                foreach (var value in new JsonNode?[] { JsonValue.Create("true"), JsonValue.Create(1), null, new JsonArray(), new JsonObject() })
                {
                    var bad = DataJson(game.Data);
                    bad["is_sleeping"] = value;
                    CheckInvalid(game, path, bad, "is_sleeping exige um booleano quando presente");
                }
                foreach (var value in new JsonNode?[] { JsonValue.Create(-1), JsonValue.Create(100.01), JsonValue.Create("45"),
                    JsonNode.Parse("1e309"), null, new JsonArray(), new JsonObject() })
                {
                    var bad = DataJson(game.Data);
                    bad["sleep_start_energy"] = value;
                    CheckInvalid(game, path, bad, "sleep_start_energy exige número finito entre zero e cem");
                }
                var impossible = DataJson(game.Data);
                impossible["is_sleeping"] = true;
                impossible["stats"]!["energia"] = 40;
                impossible["sleep_start_energy"] = 41;
                CheckInvalid(game, path, impossible, "sono não pode ter energia inicial maior que a atual");
                var egg = DataJson(GameManager.InitialData());
                egg["name"] = "Ovinho";
                egg["is_sleeping"] = true;
                CheckInvalid(game, path, egg, "ovo não pode ser carregado dormindo");
                var noPet = DataJson(GameManager.InitialData());
                noPet["stage"] = "filhote";
                noPet["is_sleeping"] = true;
                CheckInvalid(game, path, noPet, "estado sem pet não pode ser carregado dormindo");
            }
            finally { game.Free(); }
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
            Expect(game.StartSleeping(), "inicia sono para recuperar a energia necessária ao equilíbrio");
            game.AdvanceTime(60);
            Expect(game.WakeUp(), "acorda após um minuto de sono");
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
                    Expect(game.GetPetTexturePath().EndsWith("/cansado_1.png", StringComparison.Ordinal), "sprite volta à necessidade atual depois do prazo real");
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
                string prefix = pair.Value == "com_fome" ? "fome" : pair.Value;
                Expect(game.GetPetTexturePath().EndsWith("/" + prefix + "_1.png", StringComparison.Ordinal), "filhote usa animação de humor: " + pair.Value);
                game.Free();
            }
            var chick = HatchedGame();
            Expect(chick.GetPetTexturePath().EndsWith("/padrao_1.png", StringComparison.Ordinal), "filhote tranquilo usa animação padrão");
            Expect(chick.UseItem("fruta") && chick.GetPetTexturePath().EndsWith("/alimentado_1.png", StringComparison.Ordinal), "filhote alimentado muda sprite imediatamente");
            Expect(chick.UseItem("sabao") && chick.GetPetTexturePath().EndsWith("/banhado_1.png", StringComparison.Ordinal), "filhote banhado muda sprite imediatamente");
            Expect(chick.PlayMusic() && chick.GetPetTexturePath().EndsWith("/contente_1.png", StringComparison.Ordinal), "filhote brincando usa animação contente");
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
            Expect(!game.Data.IsSleeping && game.GetSleepSecondsRemaining() == 0, "fixture legada sem campos de sono continua desperta");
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
            string unchanged = Snapshot(game.Data);
            WriteJson(path, value);
            Expect(!game.ImportBackup(path), description);
            Expect(Snapshot(game.Data) == unchanged, description + ": preserva o progresso atual");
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
