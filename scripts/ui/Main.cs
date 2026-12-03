using Godot;
using System;
using System.Collections.Generic;

namespace Psita;

/// <summary>Monta as telas e liga a interface ao estado do jogo.</summary>
public partial class Main : Control
{
	// Define os destinos fixos da navegação inferior.
	private static readonly (string Route, string Label, string Icon)[] Navigation =
	{
		("home", "Início", "home"), ("rewards", "Conquistas", "recompensa"),
		("customize", "Personalizar", "guarda_roupa"), ("shop", "Loja", "cesta")
	};

	// Guarda a página atual e expõe os componentes usados pelos testes.
	public string Route { get; private set; } = "welcome";
	public string ShopCategory { get; set; } = "comida";
	public StatBlock? CurrentStats => _stats;
	public PetPortrait? CurrentPortrait => _portrait;
	private GameManager Game => GameManager.Instance;
	private readonly List<string> _history = new();
	private readonly Dictionary<string, Button> _navButtons = new();
	// Mantém as referências dos controles criados ao montar a interface.
	private VBoxContainer _shell = null!, _content = null!;
	private ScrollContainer _scroll = null!;
	private HBoxContainer _nav = null!, _headerRow = null!;
	private Label _coins = null!, _saveStatus = null!, _brand = null!, _toastLabel = null!;
	private Button _back = null!, _optionsButton = null!;
	private PetPortrait? _portrait;
	private StatBlock? _stats;
	private Label? _mood, _hint, _progressText;
	private ProgressBar? _progress;
	private Label? _sleepStatus, _sleepRemaining;
	private ProgressBar? _sleepProgress;
	private Button? _sleepButton;
	private LineEdit? _nameInput;
	private Control? _modal;
	private WeakReference<Control>? _focusBeforeModal;
	private PanelContainer _toast = null!;
	private Godot.Timer _toastTimer = null!, _saveTimer = null!;
	private Melody _melody = null!;
	// Controla a remontagem do início quando a fase ou o sono muda.
	private string _lastStage = "";
	private bool _lastSleeping;
	private bool _refreshQueued;

	// Liga os sinais do estado e abre a tela inicial.
	public override void _Ready()
	{
		Theme = UiKit.MakeTheme();
		BuildShell();
		Game.StateChanged += OnStateChanged;
		Game.Feedback += ShowToast;
		Game.Saved += OnSaved;
		GetViewport().SizeChanged += LayoutApp;
		GetTree().AutoAcceptQuit = false;
		_melody = new Melody();
		AddChild(_melody);
		Navigate(Game.HasPet() ? "home" : "welcome", false);
		LayoutApp();
		if (Game.HasPet()) OnSaved(true);
		if (!string.IsNullOrEmpty(Game.LoadNotice)) ShowToast(Game.LoadNotice);
	}

	// Remove as conexões para não atualizar uma interface que já foi fechada.
	public override void _ExitTree()
	{
		if (GodotObject.IsInstanceValid(GameManager.Instance))
		{
			Game.StateChanged -= OnStateChanged;
			Game.Feedback -= ShowToast;
			Game.Saved -= OnSaved;
		}
		GetViewport().SizeChanged -= LayoutApp;
	}

	// Salva ao sair ou pausar e trata o botão Voltar do Android.
	public override void _Notification(int what)
	{
		if (what == NotificationWMCloseRequest)
		{
			Game.SaveGame();
			GetTree().Quit();
		}
		else if (what == NotificationApplicationPaused) Game.SaveGame();
		else if (what == NotificationWMGoBackRequest && IsInsideTree()) GoBack();
	}

	// Usa Esc para voltar e impede que outra tela receba a mesma tecla.
	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (!@event.IsActionPressed("ui_cancel")) return;
		GoBack();
		GetViewport().SetInputAsHandled();
	}

	// Cria a estrutura que permanece visível ao trocar de página.
	private void BuildShell()
	{
		// Preenche o fundo e cria a coluna principal.
		var background = new ColorRect { Color = UiKit.Background, MouseFilter = MouseFilterEnum.Ignore };
		background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(background);
		_shell = new VBoxContainer { Name = "AppShell" };
		_shell.AddThemeConstantOverride("separation", 0);
		AddChild(_shell);
		// Monta o cabeçalho com retorno, saldo e acesso à ajuda.
		var header = new PanelContainer { Name = "Header" };
		header.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(Colors.White, 0, 16));
		_shell.AddChild(header);
		_headerRow = new HBoxContainer();
		_headerRow.AddThemeConstantOverride("separation", 10);
		header.AddChild(_headerRow);
		_back = UiKit.Button("‹", GoBack, true);
		_back.Name = "BackButton";
		_back.CustomMinimumSize = new Vector2(38, 42);
		_back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
		_back.AddThemeFontSizeOverride("font_size", 26);
		_headerRow.AddChild(_back);
		_brand = UiKit.Label("PSITA", 20, UiKit.PrimaryDark);
		_brand.VerticalAlignment = VerticalAlignment.Center;
		_brand.AutowrapMode = TextServer.AutowrapMode.Off;
		_headerRow.AddChild(_brand);
		var coinPanel = new PanelContainer();
		coinPanel.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(UiKit.Mint, 20, 10));
		_headerRow.AddChild(coinPanel);
		var coinRow = new HBoxContainer();
		coinPanel.AddChild(coinRow);
		coinRow.AddChild(UiKit.Icon("res://assets/icons/moeda.svg", 20));
		_coins = UiKit.Label("120", 15);
		_coins.Name = "CoinBalance";
		_coins.AutowrapMode = TextServer.AutowrapMode.Off;
		coinRow.AddChild(_coins);
		_optionsButton = UiKit.Button("Ajuda", () => Navigate("options"), true);
		_optionsButton.Name = "OptionsButton";
		_optionsButton.CustomMinimumSize = new Vector2(64, 42);
		_optionsButton.AutowrapMode = TextServer.AutowrapMode.Off;
		_optionsButton.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
		_optionsButton.AddThemeFontSizeOverride("font_size", 13);
		_headerRow.AddChild(_optionsButton);
		// Mantém o conteúdo rolável entre o cabeçalho e o menu fixo.
		_scroll = new ScrollContainer
		{
			Name = "PageScroll", SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true
		};
		_shell.AddChild(_scroll);
		var margins = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		foreach (var side in new[] { "left", "right", "top", "bottom" })
			margins.AddThemeConstantOverride("margin_" + side, 20);
		_scroll.AddChild(margins);
		_content = new VBoxContainer { Name = "PageContent", SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_content.AddThemeConstantOverride("separation", 16);
		margins.AddChild(_content);
		// Cria os botões do menu inferior com ícone e nome.
		var footer = new PanelContainer { Name = "Navigation" };
		footer.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(Colors.White, 0, 8));
		_shell.AddChild(footer);
		_nav = new HBoxContainer();
		_nav.AddThemeConstantOverride("separation", 4);
		footer.AddChild(_nav);
		foreach (var entry in Navigation)
		{
			var target = entry.Route;
			var button = UiKit.Button("", () => Navigate(target, false), true);
			button.Name = "Nav_" + target;
			button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			button.CustomMinimumSize = new Vector2(0, 66);
			_nav.AddChild(button);
			var stack = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
			stack.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			stack.OffsetTop = 7;
			stack.OffsetBottom = -5;
			stack.AddThemeConstantOverride("separation", 2);
			button.AddChild(stack);
			stack.AddChild(UiKit.Icon($"res://assets/icons/{entry.Icon}.png", 30));
			var caption = UiKit.Label(entry.Label, 11);
			caption.HorizontalAlignment = HorizontalAlignment.Center;
			stack.AddChild(caption);
			_navButtons[target] = button;
		}
		// Cria os avisos temporários de ação e salvamento.
		_saveStatus = UiKit.Label("", 11, UiKit.PrimaryDark);
		_saveStatus.Name = "SaveStatus";
		_saveStatus.HorizontalAlignment = HorizontalAlignment.Center;
		AddChild(_saveStatus);
		_toast = new PanelContainer
		{
			Name = "Feedback", MouseFilter = MouseFilterEnum.Ignore, Visible = false,
			PropagateMaximumSize = true, ClipContents = true
		};
		_toast.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(UiKit.PrimaryDark, 14, 16));
		AddChild(_toast);
		_toastLabel = UiKit.Label("", 14, Colors.White);
		_toastLabel.Name = "FeedbackText";
		_toastLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_toastLabel.VerticalAlignment = VerticalAlignment.Center;
		_toastLabel.MaxLinesVisible = 3;
		_toastLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimWordEllipsis;
		_toast.AddChild(_toastLabel);
		// Cada aviso usa seu próprio temporizador para desaparecer.
		_toastTimer = new Godot.Timer { Name = "ToastTimer", OneShot = true };
		_toastTimer.Timeout += () => _toast.Hide();
		AddChild(_toastTimer);
		_saveTimer = new Godot.Timer { Name = "SaveStatusTimer", OneShot = true };
		_saveTimer.Timeout += () => _saveStatus.Text = "";
		AddChild(_saveTimer);
	}

	// Centraliza o conteúdo e compacta o cabeçalho em telas estreitas.
	private void LayoutApp()
	{
		if (!Valid(_shell)) return;
		float width = Math.Min(Size.X, 620);
		_shell.Position = new Vector2((Size.X - width) * .5f, 0);
		_shell.Size = new Vector2(width, Size.Y);
		bool compact = width < 400;
		_brand.AddThemeFontSizeOverride("font_size", compact ? 17 : 20);
		_optionsButton.Text = compact ? "?" : "Ajuda";
		_optionsButton.TooltipText = "Ajuda e progresso";
		_optionsButton.CustomMinimumSize = new Vector2(compact ? 42 : 64, 42);
		_headerRow.AddThemeConstantOverride("separation", compact ? 6 : 10);
		_saveStatus.Position = new Vector2(_shell.Position.X, Size.Y - 99);
		_saveStatus.Size = new Vector2(width, 19);
		LayoutToast();
	}

	// Limita a largura antes da quebra de linhas e mantém o aviso acima do menu.
	private void LayoutToast()
	{
		if (!Valid(_toast)) return;
		float width = Math.Max(1, _shell.Size.X - 40);
		_toast.CustomMaximumSize = new Vector2(width, 96);
		_toastLabel.CustomMaximumSize = new Vector2(Math.Max(1, width - 32), 64);
		float height = Math.Clamp(_toast.GetBoundMinimumSize().Y, 56, 96);
		_toast.Size = new Vector2(width, height);
		_toast.Position = new Vector2(_shell.Position.X + 20, Math.Max(80, Size.Y - 104 - height));
	}

	// Valida o destino e troca apenas o conteúdo da página.
	public void Navigate(string destination, bool remember = true)
	{
		if (Valid(_modal)) CloseModal();
		// Bloqueia páginas que exigem um pet criado ou o nascimento.
		if (destination is "home" or "rewards" or "customize" or "shop" && !Game.HasPet()) destination = "create";
		if (destination is "feed" or "care" or "play" or "rest" && Game.Data.Stage == "ovo")
		{
			ShowToast("Primeiro aqueça o ovo para sua calopsita nascer.");
			return;
		}
		if (Game.Data.IsSleeping && destination is "feed" or "care" or "play")
		{
			ShowToast("Acorde sua calopsita antes de cuidar ou brincar.");
			destination = "rest";
		}
		// Guarda o caminho de volta das telas internas.
		if (!remember) _history.Clear();
		else if (destination != Route) _history.Add(Route);
		Route = destination;
		ClearContent();
		_scroll.ScrollVertical = 0;
		bool navigationVisible = destination is not ("welcome" or "create");
		((CanvasItem)_nav.GetParent()).Visible = navigationVisible;
		((CanvasItem)_coins.GetParent().GetParent()).Visible = navigationVisible;
		_back.Visible = destination is not ("welcome" or "home");
		foreach (var (key, button) in _navButtons)
		{
			bool active = key == destination || (key == "home" && destination is "feed" or "care" or "rest" or "play" or "evolution");
			button.AddThemeStyleboxOverride("normal", UiKit.PanelStyle(active ? UiKit.Mint : Colors.White, 14, 3));
		}
		// Monta a página escolhida com os dados atuais.
		switch (destination)
		{
			case "welcome": Welcome(); break;
			case "create": Create(); break;
			case "home": Home(); break;
			case "feed": CareItems("comida", "Alimentar", "Escolha um alimento do inventário."); break;
			case "care": CareItems("higiene", "Higiene", "Penas limpas e uma calopsita bem cuidada."); break;
			case "play": Play(); break;
			case "rest": Rest(); break;
			case "rewards": Rewards(); break;
			case "customize": Customize(); break;
			case "shop": Shop(); break;
			case "evolution": Evolution(); break;
			case "options": Options(); break;
			case "help": Help(); break;
		}
		RefreshLive();
		LayoutApp();
	}

	// Fecha o modal, volta à página anterior ou confirma a saída.
	public void GoBack()
	{
		if (Valid(_modal)) CloseModal();
		else if (_history.Count > 0)
		{
			string previous = _history[^1];
			_history.RemoveAt(_history.Count - 1);
			var remaining = _history.ToArray();
			Navigate(previous, false);
			_history.AddRange(remaining);
		}
		else if (Route is not ("home" or "welcome")) Navigate(Game.HasPet() ? "home" : "welcome", false);
		else OpenConfirm("Até logo?", "Seu progresso é salvo automaticamente. Você pode voltar quando quiser.", "Salvar e sair", () =>
		{
			Game.SaveGame();
			GetTree().Quit();
		});
	}

	// Solta as referências antes de excluir os controles da página anterior.
	private void ClearContent()
	{
		_portrait = null; _stats = null; _mood = null; _hint = null;
		_progress = null; _progressText = null; _nameInput = null;
		_sleepStatus = null; _sleepRemaining = null; _sleepProgress = null; _sleepButton = null;
		foreach (var child in _content.GetChildren())
		{
			_content.RemoveChild(child);
			child.QueueFree();
		}
	}

	// Cria um cartão com o espaçamento padrão das telas.
	private VBoxContainer Card(Node? parent = null, Color? color = null)
	{
		var panel = new PanelContainer();
		panel.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(color));
		(parent ?? _content).AddChild(panel);
		var box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 12);
		panel.AddChild(box);
		return box;
	}

	// Adiciona o título e a descrição da página.
	private void Heading(string title, string subtitle = "") => _content.AddChild(UiKit.Heading(title, subtitle));
	// Cria um botão identificado e liga sua ação.
	private static Button AddButton(Node parent, string text, Action action, string id, bool secondary = false)
	{
		var button = UiKit.Button(text, action, secondary);
		button.Name = id;
		parent.AddChild(button);
		return button;
	}

	// Mostra a apresentação e as opções de começar ou continuar.
	private void Welcome()
	{
		_content.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });
		var portrait = new PetPortrait { CustomMinimumSize = new Vector2(0, 260) };
		// Prévia adulta reservada para uma fase futura.
		// portrait.Configure("adulto", "padrao");
		portrait.Configure("filhote", "padrao");
		_content.AddChild(portrait);
		var title = UiKit.Label("Uma pequena companhia.\nUm cuidado de cada vez.", 30, UiKit.PrimaryDark);
		title.HorizontalAlignment = HorizontalAlignment.Center;
		_content.AddChild(title);
		var subtitle = UiKit.Label("Dê um nome, aqueça o ovo e veja sua calopsita crescer com você.", 16, UiKit.Muted);
		subtitle.HorizontalAlignment = HorizontalAlignment.Center;
		_content.AddChild(subtitle);
		AddButton(_content, "Conhecer minha calopsita", () => Navigate("create"), "StartButton");
		var resume = AddButton(_content, "Continuar meu cuidado", () => Navigate("home", false), "ContinueButton", true);
		resume.Disabled = !Game.HasPet();
		var note = UiKit.Label("Sem pressa. O progresso é salvo automaticamente.", 12, UiKit.Muted);
		note.HorizontalAlignment = HorizontalAlignment.Center;
		_content.AddChild(note);
	}

	// Monta a escolha do nome e a apresentação do ovo.
	private void Create()
	{
		Heading("Todo carinho tem um começo", "Sua calopsita começa em um ovo. Que nome você vai dar a ela?");
		var portrait = new PetPortrait { CustomMinimumSize = new Vector2(0, 250) };
		portrait.Configure("ovo", "padrao");
		_content.AddChild(portrait);
		var card = Card();
		card.AddChild(UiKit.Label("Nome da sua calopsita"));
		_nameInput = new LineEdit
		{
			Name = "PetNameInput", PlaceholderText = "Ex.: Pipoca",
			MaxLength = 18, CustomMinimumSize = new Vector2(0, 52)
		};
		_nameInput.TextSubmitted += _ => CreatePet();
		card.AddChild(_nameInput);
		card.AddChild(UiKit.Label("Até 18 caracteres. Use letras, números, espaços, hífen ou apóstrofo.", 12, UiKit.Muted));
		AddButton(card, "Receber meu ovo", CreatePet, "CreatePetButton");
		card.AddChild(UiKit.Label("Você começa com 120 moedas e alguns itens de cuidado.", 13, UiKit.Muted));
	}

	// Envia o nome para validação e avança quando a criação é aceita.
	private void CreatePet()
	{
		if (Valid(_nameInput) && Game.CreatePet(_nameInput!.Text)) Navigate("home", false);
	}

	// Mostra o pet, suas necessidades e as ações disponíveis na fase atual.
	private void Home()
	{
		var titleRow = new HBoxContainer();
		_content.AddChild(titleRow);
		var titleBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		titleBox.AddThemeConstantOverride("separation", 2);
		titleRow.AddChild(titleBox);
		titleBox.AddChild(UiKit.Label("SEU PEQUENO COMPANHEIRO", 11, UiKit.Muted));
		titleBox.AddChild(UiKit.Label(Game.Data.Name, 28, UiKit.PrimaryDark));
		var stage = UiKit.Label(Catalog.StageNames[Game.Data.Stage], 13, UiKit.Primary);
		stage.Name = "LifeStageLabel";
		stage.AutowrapMode = TextServer.AutowrapMode.Off;
		stage.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
		stage.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		titleRow.AddChild(stage);
		_portrait = new PetPortrait { Name = "PetPortrait", CustomMinimumSize = new Vector2(0, 220) };
		_content.AddChild(_portrait);
		var status = new VBoxContainer();
		status.AddThemeConstantOverride("separation", 3);
		_content.AddChild(status);
		_mood = UiKit.Label("", 17, UiKit.PrimaryDark);
		_mood.HorizontalAlignment = HorizontalAlignment.Center;
		status.AddChild(_mood);
		_hint = UiKit.Label("", 13, UiKit.Muted);
		_hint.HorizontalAlignment = HorizontalAlignment.Center;
		status.AddChild(_hint);
		// O ovo recebe calor; depois do nascimento aparecem os cuidados.
		if (Game.Data.Stage == "ovo")
		{
			var card = Card();
			card.AddChild(UiKit.Label("Um pouco de calor para nascer", 18));
			_progressText = UiKit.Label("", 13, UiKit.Muted);
			card.AddChild(_progressText);
			_progress = Bar(12);
			card.AddChild(_progress);
			AddButton(card, "Aquecer o ovo", () =>
			{
				if (Game.WarmEgg() && Valid(_portrait)) _portrait!.Bounce();
			}, "WarmEggButton");
		}
		else
		{
			if (Game.Data.IsSleeping) SleepCard();
			var card = Card();
			card.AddChild(UiKit.Label("Bem-estar", 16, UiKit.PrimaryDark));
			_stats = new StatBlock();
			card.AddChild(_stats);
			var actions = new GridContainer { Columns = 2 };
			actions.AddThemeConstantOverride("h_separation", 10);
			actions.AddThemeConstantOverride("v_separation", 10);
			_content.AddChild(actions);
			ActionTile(actions, "Alimentar", "semente", "feed");
			ActionTile(actions, "Higiene", "esponja", "care");
			ActionTile(actions, Game.Data.IsSleeping ? "Ver sono" : "Dormir", "travesseiro", "rest");
			ActionTile(actions, "Brincar", "bolinha", "play");
		}
		AddButton(_content, "Acompanhar evolução  ›", () => Navigate("evolution"), "EvolutionButton", true);
	}

	// Monta um botão de cuidado com ícone e área de toque.
	private void ActionTile(Node parent, string text, string iconName, string target)
	{
		var button = AddButton(parent, text, () => Navigate(target), "Action_" + target, true);
		button.CustomMinimumSize = new Vector2(0, 56);
		button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		button.Icon = GD.Load<Texture2D>($"res://assets/icons/{iconName}.png");
		button.ExpandIcon = true;
		button.AddThemeConstantOverride("icon_max_width", 26);
		button.AddThemeFontSizeOverride("font_size", 14);
		button.Disabled = Game.Data.IsSleeping && target is "feed" or "care" or "play";
		if (button.Disabled) button.TooltipText = "Acorde sua calopsita primeiro.";
	}
	// Lista os itens de cuidado da categoria e oferece reposição na loja.
	private void CareItems(string category, string title, string subtitle)
	{
		Heading(title, subtitle);
		var card = Card();
		_stats = new StatBlock();
		card.AddChild(_stats);
		foreach (var (key, item) in Catalog.Items)
			if (item.Category == category) InventoryItem(key);
		AddButton(_content, "Repor itens na loja", () => { ShopCategory = category; Navigate("shop"); }, "RestockButton", true);
	}

	// Mostra efeito e estoque do item; desabilita o uso quando acaba.
	private void InventoryItem(string key)
	{
		var item = Catalog.Items[key];
		var card = Card();
		var row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 14);
		card.AddChild(row);
		row.AddChild(UiKit.Icon(item.Icon, 54));
		var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		row.AddChild(info);
		info.AddChild(UiKit.Label(item.Name, 18));
		info.AddChild(UiKit.Label(EffectText(key), 13, UiKit.Muted));
		int quantity = Game.Data.Inventory.GetValueOrDefault(key);
		info.AddChild(UiKit.Label($"{quantity} no inventário", 12, UiKit.Primary));
		var button = AddButton(card, quantity > 0 ? "Usar " + item.Name.ToLowerInvariant() : "Item esgotado", () =>
		{
			if (Game.UseItem(key)) Navigate("home", false);
		}, "Use_" + key);
		button.Disabled = quantity <= 0 || Game.Data.IsSleeping;
	}

	// Oferece bolinha e música como atividades com efeitos diferentes.
	private void Play()
	{
		Heading("Vamos brincar?", "Duas maneiras de trazer mais alegria ao dia.");
		InventoryItem("brinquedo");
		var music = Card(_content, UiKit.Mint.Lightened(.55f));
		var row = new HBoxContainer();
		music.AddChild(row);
		row.AddChild(UiKit.Icon("res://assets/icons/musica.svg", 48));
		row.AddChild(UiKit.Label("Uma música para vocês", 18));
		music.AddChild(UiKit.Label("Atividade gratuita · +8 alegria · +3 moedas", 14, UiKit.Muted));
		AddButton(music, "Ouvir música", () =>
		{
			if (!Game.PlayMusic()) return;
			_melody.PlayTune();
			Navigate("home", false);
		}, "MusicButton");
		AddButton(_content, "Encontrar brinquedos na loja", () => { ShopCategory = "brinquedos"; Navigate("shop"); }, "ToyShopButton", true);
	}

	// Mostra o sono contínuo e permite apagar a luz ou acordar.
	private void Rest()
	{
		Heading(Game.Data.IsSleeping ? "Um sono tranquilo" : "Hora de dormir",
			"A energia se recupera aos poucos, enquanto ela descansa.");
		_portrait = new PetPortrait { Name = "RestPortrait", CustomMinimumSize = new Vector2(0, 200) };
		_content.AddChild(_portrait);
		SleepCard();
		_content.AddChild(UiKit.Label(
			$"Durante o sono, sua calopsita recupera {Catalog.SleepEnergyPerMinute:0} pontos de energia por minuto, inclusive com o aplicativo fechado. Você pode acordá-la a qualquer momento.",
			14, UiKit.Muted));
		_content.AddChild(UiKit.Label("Fome, higiene e alegria continuam precisando dos seus cuidados. Acorde para alimentar, dar banho ou brincar.", 13, UiKit.Muted));
	}

	// Reúne energia, previsão e a ação principal do sono.
	private void SleepCard()
	{
		var card = Card();
		_sleepStatus = UiKit.Label("", 17, UiKit.PrimaryDark);
		_sleepStatus.Name = "SleepStatusText";
		card.AddChild(_sleepStatus);
		_sleepProgress = Bar(12);
		_sleepProgress.Name = "SleepEnergyBar";
		card.AddChild(_sleepProgress);
		_sleepRemaining = UiKit.Label("", 13, UiKit.Muted);
		_sleepRemaining.Name = "SleepRemainingText";
		card.AddChild(_sleepRemaining);
		if (Game.Data.IsSleeping)
		{
			var wake = AddButton(card, "Acordar", () =>
			{
				if (Game.WakeUp()) Navigate("home", false);
			}, "WakeUpButton");
			card.MoveChild(wake, 0);
		}
		else
		{
			_sleepButton = AddButton(card, "Apagar a luz e dormir", () =>
			{
				if (!Game.StartSleeping()) return;
				_melody.Stop();
				Navigate("home", false);
			}, "SleepButton");
			card.MoveChild(_sleepButton, 0);
		}
	}

	// Mostra os objetivos e libera o resgate das conquistas ainda não recebidas.
	private void Rewards()
	{
		Heading("Pequenos cuidados, conquistas", "Cada objetivo tem uma recompensa. Resgate quando estiver disponível.");
		int claimed = 0;
		foreach (string id in Catalog.Rewards.Keys) if (Game.Data.Rewards[id].Claimed) claimed++;
		_content.AddChild(UiKit.Label($"{claimed} de {Catalog.Rewards.Count} conquistas resgatadas", 13, UiKit.Muted));
		foreach (var (id, reward) in Catalog.Rewards)
		{
			bool done = Game.Data.Rewards[id].Completed;
			bool collected = Game.Data.Rewards[id].Claimed;
			var card = Card(_content, done && !collected ? UiKit.Mint.Lightened(.70f) : Colors.White);
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 10);
			card.AddChild(row);
			row.AddChild(UiKit.Icon("res://assets/icons/recompensa.png", 36));
			row.AddChild(UiKit.Label(reward.Title, 18));
			card.AddChild(UiKit.Label(reward.Description, 14, UiKit.Muted));
			if (done && !collected)
				AddButton(card, $"Resgatar {reward.Coins} moedas", () =>
				{
					if (Game.ClaimReward(id)) Navigate("rewards", false);
				}, "Claim_" + id);
			else card.AddChild(UiKit.Label(collected ? "Resgatada" : $"Em andamento · {reward.Coins} moedas", 13, UiKit.Primary));
		}
	}

	// Mostra a prévia e permite trocar ou remover acessórios possuídos.
	private void Customize()
	{
		Heading("Do jeitinho dela", "Acessórios permanentes para sua companhia.");
		_portrait = new PetPortrait { CustomMinimumSize = new Vector2(0, 200) };
		_content.AddChild(_portrait);
		if (Game.Data.Stage == "ovo")
			_content.AddChild(UiKit.Label("Os acessórios podem ser escolhidos agora e aparecem depois que o ovo chocar.", 13, UiKit.Muted));
		foreach (string key in new[] { "hat", "bow" })
		{
			var item = Catalog.Items[key];
			bool owned = Game.Data.Inventory.GetValueOrDefault(key) > 0;
			bool equipped = Game.Data.Accessory == key;
			var card = Card();
			var row = new HBoxContainer();
			card.AddChild(row);
			row.AddChild(UiKit.Icon(item.Icon, 48));
			row.AddChild(UiKit.Label(item.Name, 18));
			if (owned)
			{
				var button = AddButton(card, equipped ? "Em uso" : "Usar " + item.Name.ToLowerInvariant(), () =>
				{
					if (Game.Equip(key)) Navigate("customize", false);
				}, "Equip_" + key, equipped);
				button.Disabled = equipped;
			}
			else AddButton(card, $"Encontrar na loja · {item.Price} moedas", () =>
			{
				ShopCategory = "cosmeticos";
				Navigate("shop");
			}, "Find_" + key, true);
		}
		var remove = AddButton(_content, "Remover acessório", () =>
		{
			if (Game.Equip("")) Navigate("customize", false);
		}, "RemoveAccessoryButton", true);
		remove.Disabled = string.IsNullOrEmpty(Game.Data.Accessory);
	}

	// Filtra o catálogo por categoria e bloqueia compras indisponíveis.
	private void Shop()
	{
		Heading("Loja", "Escolha o que sua calopsita precisa. Confira o preço antes de comprar.");
		var categories = new GridContainer { Columns = 2 };
		categories.AddThemeConstantOverride("h_separation", 8);
		categories.AddThemeConstantOverride("v_separation", 8);
		_content.AddChild(categories);
		foreach (string key in new[] { "comida", "higiene", "brinquedos", "cosmeticos" })
		{
			string title = key switch { "comida" => "Comida", "higiene" => "Higiene", "brinquedos" => "Brinquedos", _ => "Acessórios" };
			var button = AddButton(categories, title, () =>
			{
				ShopCategory = key;
				Navigate("shop", false);
			}, "Category_" + key, key != ShopCategory);
			button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		}
		foreach (var (key, item) in Catalog.Items)
		{
			if (item.Category != ShopCategory) continue;
			var card = Card();
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 12);
			card.AddChild(row);
			row.AddChild(UiKit.Icon(item.Icon, 54));
			var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			row.AddChild(info);
			info.AddChild(UiKit.Label(item.Name, 18));
			info.AddChild(UiKit.Label(item.Unique ? "Uso permanente" : EffectText(key), 13, UiKit.Muted));
			int quantity = Game.Data.Inventory.GetValueOrDefault(key);
			info.AddChild(UiKit.Label(item.Unique && quantity > 0 ? "Adquirido" : $"{quantity} no inventário", 12, UiKit.Primary));
			bool owned = item.Unique && quantity > 0;
			var buy = AddButton(card, owned ? "Já adquirido" : $"Comprar · {item.Price} moedas", () => RequestPurchase(key), "Buy_" + key, owned);
			buy.Disabled = owned || Game.Data.Coins < item.Price;
			if (!owned && Game.Data.Coins < item.Price)
				card.AddChild(UiKit.Label($"Você precisa de mais {item.Price - Game.Data.Coins} moedas.", 12, UiKit.Muted));
		}
	}

	// Pede confirmação; o GameManager valida a compra novamente ao confirmar.
	private void RequestPurchase(string key)
	{
		var item = Catalog.Items[key];
		string detail = item.Unique ? "Este acessório é permanente." : "Uma unidade será adicionada ao inventário.";
		OpenConfirm("Comprar " + item.Name.ToLowerInvariant() + "?",
			$"Preço: {item.Price} moedas\nSeu saldo: {Game.Data.Coins} moedas\n\n{detail}", $"Comprar · {item.Price} moedas", () =>
			{
				if (Game.Purchase(key)) Navigate("shop", false);
			});
	}

	// Mostra as fases, o progresso de crescimento e as necessidades atuais.
	private void Evolution()
	{
		Heading("Crescendo com você", "Do primeiro calor aos cuidados de todos os dias.");
		var phases = new HBoxContainer();
		phases.AddThemeConstantOverride("separation", 8);
		_content.AddChild(phases);
		// Lista com adulta reservada para uma fase futura.
		// foreach (string stage in new[] { "ovo", "filhote", "adulto" })
		foreach (string stage in Catalog.StageOrder)
		{
			var card = Card(phases, Game.Data.Stage == stage ? UiKit.Mint : Colors.White);
			((Control)card.GetParent()).SizeFlagsHorizontal = SizeFlags.ExpandFill;
			var portrait = new PetPortrait { CustomMinimumSize = new Vector2(0, 100) };
			portrait.Configure(stage, "padrao");
			card.AddChild(portrait);
			var label = UiKit.Label(Catalog.StageNames[stage], 13);
			label.HorizontalAlignment = HorizontalAlignment.Center;
			card.AddChild(label);
		}
		var progressCard = Card();
		progressCard.AddChild(UiKit.Label("Seu progresso", 18));
		_progressText = UiKit.Label("", 14, UiKit.Muted);
		progressCard.AddChild(_progressText);
		_progress = Bar(14);
		progressCard.AddChild(_progress);
		// progressCard.AddChild(UiKit.Label("Ovo: 3 aquecimentos. Filhote: 6 cuidados úteis. Adulta: continue cuidando para manter o bem-estar.", 13, UiKit.Muted));
		progressCard.AddChild(UiKit.Label("Aqueça o ovo 3 vezes para nascer. Depois, cuide da sua calopsita para acompanhar o crescimento e manter o bem-estar.", 13, UiKit.Muted));
		var statCard = Card();
		statCard.AddChild(UiKit.Label("Necessidades agora", 18));
		_stats = new StatBlock();
		statCard.AddChild(_stats);
	}

	// Reúne ajuda, exportação, restauração e reinício.
	private void Options()
	{
		Heading("Ajuda e progresso", "Tudo para cuidar com tranquilidade.");
		var help = Card();
		help.AddChild(UiKit.Label("Precisa de uma mão?", 20));
		help.AddChild(UiKit.Label("Entenda os cuidados, as fases e como ganhar moedas.", 14, UiKit.Muted));
		AddButton(help, "Como jogar", () => Navigate("help"), "HelpButton");
		var backup = Card();
		backup.AddChild(UiKit.Label("Seu progresso fica com você", 19));
		backup.AddChild(UiKit.Label("O jogo salva sozinho e mantém uma cópia de recuperação. Você também pode guardar um backup em JSON.", 14, UiKit.Muted));
		var export = AddButton(backup, "Exportar backup", () => BackupFileDialog(true), "ExportBackupButton", true);
		export.Disabled = !Game.HasPet();
		AddButton(backup, "Restaurar backup", () => BackupFileDialog(false), "ImportBackupButton", true);
		if (!Game.HasPet()) return;
		var restart = Card();
		restart.AddChild(UiKit.Label("Um novo começo", 19));
		restart.AddChild(UiKit.Label("Reiniciar substitui a calopsita atual. Exporte um backup se quiser guardá-la.", 14, UiKit.Muted));
		AddButton(restart, "Recomeçar com outro ovo", () =>
			OpenConfirm("Começar de novo?", "Nome, moedas, inventário e conquistas serão reiniciados. Seu backup exportado será preservado.", "Reiniciar o jogo", () =>
			{
				if (Game.ResetGame()) Navigate("create", false);
			}), "ResetGameButton", true);
	}

	// Mostra as regras de cuidado, evolução, moedas e salvamento.
	private void Help()
	{
		Heading("Um cuidado de cada vez", "Você escolhe o ritmo. Aqui está o que precisa saber.");
		(string Title, string Text)[] sections =
		{
			// ("1. Receba seu ovo", "Escolha um nome e aqueça o ovo três vezes. Depois do nascimento, seis cuidados que melhorem uma necessidade fazem o filhote crescer."),
			("1. Receba seu ovo", "Escolha um nome e aqueça o ovo três vezes. Depois do nascimento, sua calopsita permanece filhote. Cuidados que melhorem uma necessidade preenchem o progresso de crescimento."),
			("2. Entenda as barrinhas", "Saciedade é o quanto ela está alimentada. Higiene, energia e alegria completam o bem-estar. Todas vão de 0 a 100; abaixo de 35, aquela necessidade pede atenção."),
			("3. Cuide todos os dias", "Alimentos, sabão, lenço e brinquedo usam uma unidade do inventário. A música é gratuita e aumenta a alegria em 8; o brinquedo aumenta em 15. Apague a luz para dormir: a energia se recupera com o tempo, inclusive fora do aplicativo. Acorde antes de alimentar, dar banho ou brincar."),
			("4. Ganhe e use moedas", "Alimentar rende 3 moedas, higiene rende 5, brinquedo rende 8 e música rende 3. Conquistas liberam bônus resgatáveis uma única vez. Cuidados com a necessidade já cheia não consomem itens nem geram moedas."),
			("5. Deixe com a sua cara", "Chapéu e laço são permanentes e comprados uma vez. Você pode trocar ou remover o acessório em Personalizar. Os desenhos aparecem depois que o ovo choca."),
			("6. Volte sem perder o progresso", "As necessidades diminuem aos poucos. Ao voltar, o desgaste é limitado a 30 minutos. O ovo não perde atributos. O jogo salva a cada ação, periodicamente e ao sair; use Ajuda e progresso para exportar ou restaurar um backup.")
		};
		foreach (var section in sections)
		{
			var card = Card();
			card.AddChild(UiKit.Label(section.Title, 18));
			card.AddChild(UiKit.Label(section.Text, 14, UiKit.Muted));
		}
		AddButton(_content, "Entendi, vamos cuidar", () => Navigate("home", false), "HelpDoneButton");
	}

	// Seleciona o arquivo de backup e exige confirmação antes de restaurar.
	private void BackupFileDialog(bool exporting)
	{
		var dialog = new FileDialog
		{
			Name = "BackupFileDialog", Access = FileDialog.AccessEnum.Filesystem,
			FileMode = exporting ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile,
			Title = exporting ? "Exportar backup" : "Restaurar backup",
			Filters = new[] { "*.json ; Backup PSITA" },
			CurrentDir = OS.GetSystemDir(OS.SystemDir.Documents)
		};
		if (string.IsNullOrEmpty(dialog.CurrentDir)) dialog.CurrentDir = OS.GetUserDataDir();
		if (exporting) dialog.CurrentFile = "psita-backup.json";
		dialog.FileSelected += path =>
		{
			if (exporting) Game.ExportBackup(path);
			else OpenConfirm("Restaurar este progresso?", "O backup escolhido substituirá a calopsita atual. Arquivos inválidos serão recusados sem alterar seu jogo.", "Restaurar", () =>
			{
				if (Game.ImportBackup(path)) Navigate("home", false);
			});
			dialog.QueueFree();
		};
		dialog.Canceled += dialog.QueueFree;
		AddChild(dialog);
		dialog.PopupCentered(new Vector2I(Math.Min(580, (int)Size.X - 24), Math.Min(650, (int)Size.Y - 40)));
	}

	// Abre uma confirmação sobre a página e guarda o foco anterior.
	private void OpenConfirm(string title, string message, string confirmText, Action action)
	{
		CloseModal();
		var focus = GetViewport().GuiGetFocusOwner();
		_focusBeforeModal = focus != null ? new WeakReference<Control>(focus) : null;
		_modal = new Control { Name = "ConfirmationModal" };
		_modal.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_modal);
		var shade = new ColorRect { Color = new Color(.18f, .20f, .26f, .54f) };
		shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_modal.AddChild(shade);
		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_modal.AddChild(center);
		var panel = new PanelContainer { CustomMinimumSize = new Vector2(Math.Min(380, Size.X - 40), 0) };
		panel.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(UiKit.Background, 22, 24));
		center.AddChild(panel);
		var body = new VBoxContainer();
		body.AddThemeConstantOverride("separation", 18);
		panel.AddChild(body);
		body.AddChild(UiKit.Label(title, 23, UiKit.PrimaryDark));
		body.AddChild(UiKit.Label(message, 15, UiKit.Muted));
		var confirm = AddButton(body, confirmText, () => { CloseModal(); action(); }, "ConfirmButton");
		var cancel = AddButton(body, "Cancelar", CloseModal, "CancelButton", true);
		// Mantém Tab e setas nos dois botões do modal.
		foreach (var pair in new[] { (confirm, cancel), (cancel, confirm) })
		{
			var path = pair.Item1.GetPathTo(pair.Item2);
			pair.Item1.FocusNext = path;
			pair.Item1.FocusPrevious = path;
			pair.Item1.FocusNeighborTop = path;
			pair.Item1.FocusNeighborBottom = path;
			pair.Item1.FocusNeighborLeft = path;
			pair.Item1.FocusNeighborRight = path;
		}
		confirm.GrabFocus();
	}

	// Fecha a confirmação e devolve o foco ao controle anterior.
	private void CloseModal()
	{
		if (Valid(_modal))
		{
			RemoveChild(_modal);
			_modal!.QueueFree();
		}
		_modal = null;
		if (_focusBeforeModal != null && _focusBeforeModal.TryGetTarget(out var previous) && Valid(previous) && previous.IsInsideTree())
			previous.GrabFocus();
		_focusBeforeModal = null;
	}

	// Exibe a mensagem e reinicia o prazo para escondê-la.
	public void ShowToast(string message)
	{
		if (!Valid(_toast)) return;
		LayoutToast();
		_toastLabel.Text = message;
		LayoutToast();
		_toast.Show();
		_toastTimer.Start(3.2);
		// Mede novamente após o contêiner organizar o texto.
		Callable.From(LayoutToast).CallDeferred();
	}

	// Mostra o resultado do salvamento com tempo maior para erros.
	private void OnSaved(bool success)
	{
		_saveStatus.Text = success ? "Progresso salvo" : "Não foi possível salvar";
		_saveStatus.AddThemeColorOverride("font_color", success ? UiKit.PrimaryDark : UiKit.Coral.Darkened(.4f));
		_saveTimer.Start(success ? 2 : 6);
	}

	// Atualiza os valores sem recriar toda a página a cada alteração.
	private void OnStateChanged()
	{
		// Adia a troca de fase para não reconstruir controles durante um sinal.
		if ((Game.Data.Stage != _lastStage || Game.Data.IsSleeping != _lastSleeping) && Route == "home" && !_refreshQueued)
		{
			_refreshQueued = true;
			Callable.From(RefreshHomeStage).CallDeferred();
		}
		RefreshLive();
	}

	// Remonta o início depois que a mudança de fase foi concluída.
	private void RefreshHomeStage()
	{
		_refreshQueued = false;
		if (Route == "home") Navigate("home", false);
	}

	// Atualiza saldo, aparência, barras e progresso nos controles existentes.
	private void RefreshLive()
	{
		if (!Valid(_coins)) return;
		// Encurta saldos grandes para caber no cabeçalho.
		int balance = Game.Data.Coins;
		_coins.Text = balance < 10000 ? balance.ToString() :
			(balance >= 1000000 ? $"{balance / 1000000.0:0.0} mi" : $"{balance / 1000.0:0.0} mil");
		_coins.TooltipText = $"{balance} moedas";
		_lastStage = Game.Data.Stage;
		_lastSleeping = Game.Data.IsSleeping;
		string mood = Game.GetMood();
		if (Valid(_portrait)) _portrait!.Configure(Game.Data.Stage, mood, Game.Data.Accessory, Game.Data.IsSleeping);
		if (Valid(_stats)) _stats!.UpdateStats(Game.Data.Stats);
		if (Valid(_mood)) _mood!.Text = Game.Data.Stage == "ovo" ? "Chocando" : Game.Data.IsSleeping ? "Dormindo" : Catalog.Moods[mood].Title;
		if (Valid(_hint)) _hint!.Text = Game.Data.Stage == "ovo" ? "Seu carinho está preparando uma nova vida."
			: Game.Data.IsSleeping ? "Descansando e recuperando as energias." : Catalog.Moods[mood].Message;
		RefreshSleep();
		// Calcula o texto e a porcentagem conforme a fase.
		if (!Valid(_progress)) return;
		double percentage = 100;
		// string text = "Fase adulta alcançada. Que venham muitos cuidados juntos!";
		string text = "Continue cuidando da sua calopsita.";
		if (Game.Data.Stage == "ovo")
		{
			percentage = Game.Data.Warmth;
			text = $"{RoundI(percentage)}% aquecido · {Math.Min(3, (int)Math.Ceiling(percentage / 34))} de 3 aquecimentos";
		}
		else if (Game.Data.Stage == "filhote")
		{
			percentage = Game.Data.Growth / (double)Catalog.GrowthLimit * 100;
			// text = $"{Game.Data.Growth / 10} de 6 cuidados para crescer · {RoundI(percentage)}%";
			text = Game.Data.Growth >= Catalog.GrowthLimit ? "Crescimento completo. Continue cuidando do seu filhote!"
				: $"Crescimento · {RoundI(percentage)}% · {Game.Data.Growth / 10} de 6 cuidados";
		}
		_progress!.Value = percentage;
		if (Valid(_progressText)) _progressText!.Text = text;
	}

	// Atualiza a recuperação sem reconstruir a tela a cada segundo.
	private void RefreshSleep()
	{
		double energy = Game.Data.Stats["energia"];
		if (Valid(_sleepStatus)) _sleepStatus!.Text = $"{(Game.Data.IsSleeping ? "Dormindo · energia" : "Energia")} · {RoundI(energy)}%";
		if (Valid(_sleepProgress)) _sleepProgress!.Value = energy;
		if (Valid(_sleepButton)) _sleepButton!.Disabled = energy >= 100 || Game.Data.IsSleeping;
		if (!Valid(_sleepRemaining)) return;
		double seconds = Game.Data.IsSleeping ? Game.GetSleepSecondsRemaining()
			: Math.Max(0, 100 - energy) / Catalog.SleepEnergyPerMinute * 60;
		if (seconds <= 0)
		{
			_sleepRemaining!.Text = Game.Data.IsSleeping ? "Energia completa. Acorde quando quiser." : "Ela já está descansada.";
			return;
		}
		int totalSeconds = (int)Math.Ceiling(seconds);
		int minutes = totalSeconds / 60;
		string duration = minutes > 0 ? $"{minutes} min {totalSeconds % 60:00} s" : $"{totalSeconds} s";
		_sleepRemaining!.Text = $"Energia completa em cerca de {duration}.";
	}

	// Cria uma barra de progresso com as cores do projeto.
	private static ProgressBar Bar(float height)
	{
		var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, height) };
		bar.AddThemeStyleboxOverride("background", UiKit.PanelStyle(UiKit.Border, 8, 0));
		bar.AddThemeStyleboxOverride("fill", UiKit.PanelStyle(UiKit.Teal, 8, 0));
		return bar;
	}

	// Converte os efeitos do catálogo em texto para os cartões.
	private static string EffectText(string key)
	{
		var item = Catalog.Items[key];
		var names = new Dictionary<string, string>
		{ ["fome"] = "saciedade", ["higiene"] = "higiene", ["energia"] = "energia", ["felicidade"] = "alegria" };
		var parts = new List<string>();
		foreach (var (stat, amount) in item.Effects) parts.Add($"+{amount:0} {names.GetValueOrDefault(stat, stat)}");
		if (item.Coins > 0) parts.Add($"+{item.Coins} moedas");
		return string.Join(" · ", parts);
	}

	// Confere se o objeto nativo do Godot ainda existe.
	private static bool Valid(GodotObject? value) => value != null && GodotObject.IsInstanceValid(value);
	// Arredonda 0,5 para cima nos valores positivos do jogo.
	private static int RoundI(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
