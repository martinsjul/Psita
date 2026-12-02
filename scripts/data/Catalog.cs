#nullable enable
using System.Collections.Generic;

namespace Calopset;

// Descreve os dados que as regras e as telas usam para cada item.
public sealed record ItemDefinition(
    string Key, string Name, string Category, int Price,
    Dictionary<string, double> Effects, int Coins, string Icon, bool Unique, string Description);

// Define os campos das categorias, descansos, conquistas e humores.
public sealed record CategoryDefinition(string Title, string Description, string Icon);
public sealed record RestDefinition(string Title, string DurationText, double Energy, string Description);
public sealed record RewardDefinition(string Title, string Description, int Coins, string Counter, int Target);
public sealed record MoodDefinition(string Title, string Message);

/// <summary>Centraliza os valores usados pelas regras, pela interface e pelos testes.</summary>
public static class Catalog
{
    // Define os limites de nome, evolução, necessidades e tempo ausente.
    public const int SaveVersion = 1;
    public const int MaxNameLength = 18;
    public const int GrowthToAdult = 60;
    public const int GrowToAdult = GrowthToAdult;
    public const double LowStat = 35.0;
    public const double CareReactionSeconds = 2.0;
    public const double OfflineLimitSeconds = 1800.0;

    // Mantém a ordem das fases e os nomes exibidos ao jogador.
    public static readonly string[] StageOrder =
    {
        "ovo", "filhote",
        // "adulto"
    };
    public static readonly Dictionary<string, string> StageNames = new()
    {
        ["ovo"] = "Ovo", ["filhote"] = "Filhote",
        // ["adulto"] = "Adulta"
    };
    // Informa quanto cada necessidade diminui por minuto.
    public static readonly Dictionary<string, double> DecayPerMinute = new()
    {
        ["fome"] = 3.0, ["higiene"] = 2.0, ["energia"] = 1.5, ["felicidade"] = 2.5
    };
    // Traduz as chaves salvas para os rótulos da interface.
    public static readonly Dictionary<string, string> StatNames = new()
    {
        ["fome"] = "Saciedade", ["higiene"] = "Higiene", ["energia"] = "Energia", ["felicidade"] = "Alegria"
    };

    // Organiza os itens nas categorias da loja.
    public static readonly Dictionary<string, CategoryDefinition> Categories = new()
    {
        ["comida"] = new("Alimentos", "Uma boa refeição faz toda a diferença.", "res://assets/icons/semente.png"),
        ["higiene"] = new("Higiene", "Cuidados para manter as penas limpinhas.", "res://assets/icons/esponja.png"),
        ["brinquedos"] = new("Brinquedos", "Mais diversão para a rotina.", "res://assets/icons/bolinha.png"),
        ["cosmeticos"] = new("Acessórios", "Itens permanentes para um estilo só dela.", "res://assets/icons/chapeu.png")
    };

    // Define preço, efeito, recompensa e imagem de cada item.
    public static readonly Dictionary<string, ItemDefinition> Items = new()
    {
        ["fruta"] = new("fruta", "Fruta", "comida", 10, new() { ["fome"] = 18.0 }, 3, "res://assets/icons/fruta.svg", false, "+18 saciedade"),
        ["sementes"] = new("sementes", "Sementes", "comida", 5, new() { ["fome"] = 18.0 }, 3, "res://assets/icons/semente.png", false, "+18 saciedade"),
        ["sabao"] = new("sabao", "Sabão", "higiene", 10, new() { ["higiene"] = 15.0 }, 5, "res://assets/icons/esponja.png", false, "+15 higiene"),
        ["lenco"] = new("lenco", "Lenço", "higiene", 8, new() { ["higiene"] = 10.0 }, 5, "res://assets/icons/lenco.svg", false, "+10 higiene"),
        ["brinquedo"] = new("brinquedo", "Bolinha", "brinquedos", 25, new() { ["felicidade"] = 15.0 }, 8, "res://assets/icons/bolinha.png", false, "+15 alegria"),
        ["hat"] = new("hat", "Chapéu", "cosmeticos", 50, new(), 0, "res://assets/icons/chapeu.png", true, "Acessório permanente"),
        ["bow"] = new("bow", "Laço", "cosmeticos", 35, new(), 0, "res://assets/icons/bow.svg", true, "Acessório permanente")
    };

    // Define os períodos simulados de descanso e a energia recuperada.
    public static readonly Dictionary<string, RestDefinition> RestOptions = new()
    {
        ["curto"] = new("Cochilo", "15 minutos", 25.0, "Um descanso curto. +25 energia."),
        ["longo"] = new("Sono tranquilo", "1 hora", 50.0, "Um descanso completo. +50 energia.")
    };

    // Liga cada conquista ao contador, à meta e ao bônus de moedas.
    public static readonly Dictionary<string, RewardDefinition> Rewards = new()
    {
        ["firstHatch"] = new("Olá, mundo!", "Aqueça o ovo até o primeiro nascimento.", 15, "hatched", 1),
        ["firstFeeding"] = new("Primeira alimentação", "Ofereça o primeiro alimento à sua calopsita.", 20, "feeds", 1),
        ["firstBath"] = new("Penas limpinhas", "Use um item de higiene pela primeira vez.", 15, "cleans", 1),
        ["firstPlay"] = new("Hora da diversão", "Brinque com sua calopsita pela primeira vez.", 15, "plays", 1),
        ["goodCare"] = new("Tudo em equilíbrio", "Mantenha os quatro indicadores em pelo menos 70.", 25, "balanced", 1),
        // ["grownUp"] = new("Crescendo com carinho", "Complete os cuidados e alcance a fase adulta.", 40, "adulthood", 1),
        ["tenCare"] = new("Uma rotina de carinho", "Realize dez ações de cuidado.", 30, "care", 10)
    };

    // Associa cada sprite de humor ao título e à mensagem exibidos.
    public static readonly Dictionary<string, MoodDefinition> Moods = new()
    {
        ["padrao"] = new("Tranquila", "Que bom ter você por perto."),
        ["com_fome"] = new("Com fome", "Está na hora de uma refeição!"),
        ["sujin"] = new("Precisa de banho", "Vamos deixar as penas limpinhas?"),
        ["cansado"] = new("Com sono", "Um descanso cairia bem."),
        ["entediado"] = new("Quer brincar", "Vamos nos divertir um pouco?"),
        ["contente"] = new("Contente", "Estou muito feliz com seus cuidados!"),
        ["alimentado"] = new("Alimentada", "Hmm, que delícia!"),
        ["banhado"] = new("Banhada", "Cheirosa e limpinha!")
    };
}
