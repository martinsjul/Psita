using System;
using System.Collections.Generic;
using Godot;

namespace Calopset;

/// <summary>Exibe os valores e as barras de bem-estar.</summary>
public partial class StatBlock : VBoxContainer
{
	// Liga as chaves dos atributos aos textos da interface.
	private static readonly (string Key, string Title)[] Fields =
	{
		("fome", "Saciedade"), ("higiene", "Higiene"), ("energia", "Energia"), ("felicidade", "Alegria"),
	};
	// Define quando uma necessidade deve receber o alerta.
	private const double LowThreshold = 35;
	// Guarda os controles para atualizar os valores sem recriar a tela.
	private readonly Dictionary<string, ProgressBar> _bars = new();
	private readonly Dictionary<string, Label> _values = new();
	private readonly Dictionary<string, Label> _alerts = new();
	private readonly Dictionary<string, double> _latestStats = new();

	// Permite consultar os percentuais exibidos nos testes.
	public IReadOnlyDictionary<string, Label> ValueLabels => _values;

	// Define o espaço usado pelo conjunto de indicadores.
	public StatBlock()
	{
		CustomMinimumSize = new Vector2(0, 140);
		SizeFlagsHorizontal = SizeFlags.ExpandFill;
		AddThemeConstantOverride("separation", 9);
	}

	// Cria as linhas e aplica os valores já recebidos.
	public override void _Ready()
	{
		EnsureRows();
		RefreshValues(_latestStats);
	}

	// Monta nome, alerta, percentual e barra para cada atributo.
	private void EnsureRows()
	{
		if (_bars.Count > 0)
			return;
		foreach (var field in Fields)
		{
			var row = new VBoxContainer();
			row.AddThemeConstantOverride("separation", 3);
			AddChild(row);
			var header = new HBoxContainer();
			header.AddThemeConstantOverride("separation", 8);
			row.AddChild(header);
			header.AddChild(UiKit.Label(field.Title, 13));
			// Mantém o alerta e o percentual em uma linha.
			var alert = UiKit.Label("Baixa", 11, UiKit.Coral.Darkened(0.30f));
			alert.AutowrapMode = TextServer.AutowrapMode.Off;
			alert.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
			alert.Visible = false;
			header.AddChild(alert);
			_alerts[field.Key] = alert;
			var amount = UiKit.Label("0%", 13, UiKit.PrimaryDark);
			amount.AutowrapMode = TextServer.AutowrapMode.Off;
			amount.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
			amount.CustomMinimumSize = new Vector2(39, 0);
			amount.HorizontalAlignment = HorizontalAlignment.Right;
			header.AddChild(amount);
			_values[field.Key] = amount;
			// O percentual fica no cabeçalho, fora do preenchimento da barra.
			var bar = new ProgressBar
			{
				Name = char.ToUpperInvariant(field.Key[0]) + field.Key[1..] + "Bar",
				MinValue = 0,
				MaxValue = 100,
				ShowPercentage = false,
				CustomMinimumSize = new Vector2(0, 8),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore,
			};
			bar.AddThemeStyleboxOverride("background", UiKit.PanelStyle(new Color("e4eeec"), 5, 0));
			bar.AddThemeStyleboxOverride("fill", UiKit.PanelStyle(UiKit.Teal, 5, 0));
			row.AddChild(bar);
			_bars[field.Key] = bar;
		}
	}

	// Copia os dados recebidos e atualiza as linhas.
	public void UpdateStats(IReadOnlyDictionary<string, double> stats)
	{
		_latestStats.Clear();
		foreach (var entry in stats)
			_latestStats[entry.Key] = entry.Value;
		EnsureRows();
		RefreshValues(_latestStats);
	}

	// Atualiza percentuais, preenchimento e alertas de cada atributo.
	private void RefreshValues(IReadOnlyDictionary<string, double> stats)
	{
		foreach (var field in Fields)
		{
			// Descarta valores inválidos e limita cada indicador entre 0 e 100.
			double raw = stats.TryGetValue(field.Key, out double value) ? value : 0;
			double amount = double.IsFinite(raw) ? Math.Clamp(raw, 0, 100) : 0;
			bool low = amount < LowThreshold;
			int rounded = (int)Math.Round(amount, MidpointRounding.AwayFromZero);
			ProgressBar bar = _bars[field.Key];
			bar.Value = amount;
			// Destaca necessidades baixas com a cor de alerta.
			bar.AddThemeStyleboxOverride("fill", UiKit.PanelStyle(low ? UiKit.Coral : UiKit.Teal, 5, 0));
			_values[field.Key].Text = $"{rounded}%";
			_values[field.Key].AddThemeColorOverride("font_color", low ? UiKit.Coral.Darkened(0.30f) : UiKit.PrimaryDark);
			_alerts[field.Key].Visible = low;
			bar.TooltipText = $"{field.Title}: {rounded} de 100{(low ? " — precisa de cuidado" : "")}";
		}
	}
}
