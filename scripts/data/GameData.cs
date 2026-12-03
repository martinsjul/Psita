#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Psita;

/// <summary>Guarda o progresso com os mesmos nomes de campo do save original.</summary>
public sealed class GameData
{
    // Mantém os nomes JSON para carregar os salvamentos das versões anteriores.
    [JsonPropertyName("version")] public int Version { get; set; } = Catalog.SaveVersion;
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("species")] public string Species { get; set; } = "Calopsita";
    [JsonPropertyName("coins")] public int Coins { get; set; }
    // Armazena as necessidades, o estoque e o acessório escolhido.
    [JsonPropertyName("stats")] public Dictionary<string, double> Stats { get; set; } = new(StringComparer.Ordinal);
    [JsonPropertyName("inventory")] public Dictionary<string, int> Inventory { get; set; } = new(StringComparer.Ordinal);
    [JsonPropertyName("accessory")] public string Accessory { get; set; } = "";
    // Registra a fase, o crescimento e o tempo entre sessões.
    [JsonPropertyName("stage")] public string Stage { get; set; } = "ovo";
    [JsonPropertyName("warmth")] public double Warmth { get; set; }
    [JsonPropertyName("growth")] public int Growth { get; set; }
    [JsonPropertyName("last_tick")] public double LastTick { get; set; }
    [JsonPropertyName("play_time")] public double PlayTime { get; set; }
    // Mantém o sono e a energia inicial entre sessões.
    [JsonPropertyName("is_sleeping")] public bool IsSleeping { get; set; }
    [JsonPropertyName("sleep_start_energy")] public double SleepStartEnergy { get; set; }
    // Guarda as conquistas e os contadores usados para liberar recompensas.
    [JsonPropertyName("rewards")] public Dictionary<string, RewardState> Rewards { get; set; } = new(StringComparer.Ordinal);
    [JsonPropertyName("counters")] public Dictionary<string, int> Counters { get; set; } = new(StringComparer.Ordinal);

    // Copia também os dicionários para não compartilhar mudanças com o original.
    public GameData Clone() => new()
    {
        Version = Version,
        Name = Name,
        Species = Species,
        Coins = Coins,
        Stats = new Dictionary<string, double>(Stats, StringComparer.Ordinal),
        Inventory = new Dictionary<string, int>(Inventory, StringComparer.Ordinal),
        Accessory = Accessory,
        Stage = Stage,
        Warmth = Warmth,
        Growth = Growth,
        LastTick = LastTick,
        PlayTime = PlayTime,
        IsSleeping = IsSleeping,
        SleepStartEnergy = SleepStartEnergy,
        Rewards = Rewards.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal),
        Counters = new Dictionary<string, int>(Counters, StringComparer.Ordinal)
    };
}

// Separa a conclusão de uma conquista do resgate das moedas.
public sealed class RewardState
{
    [JsonPropertyName("completed")] public bool Completed { get; set; }
    [JsonPropertyName("claimed")] public bool Claimed { get; set; }

    // Cria uma cópia independente do estado desta conquista.
    public RewardState Clone() => new() { Completed = Completed, Claimed = Claimed };
}
