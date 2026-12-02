using System;
using Godot;

namespace Calopset;

/// <summary>Exibe o pet, seus humores e acessórios.</summary>
public partial class PetPortrait : Control
{
    // Localiza os sprites e define o ritmo da flutuação.
    private const string PetDirectory = "res://assets/pets/";
    private const double FloatPeriodSeconds = 3.6;
    private const float FloatAmplitude = 3.0f;
    // Limita os humores aceitos pelo retrato.
    private static readonly string[] Moods =
    {
        "padrao", "com_fome", "sujin", "cansado", "entediado", "contente", "alimentado", "banhado",
    };

    // Guarda o estado exibido e as camadas do retrato.
    private string _stage = "ovo";
    private string _mood = "padrao";
    private string _accessory = "";
    private Node2D? _floatMotion;
    private Control? _visual;
    private TextureRect? _pet;
    private TextureRect? _hat;
    private TextureRect? _bow;
    private Tween? _bounceTween;
    private StyleBoxFlat? _background;
    private StyleBoxFlat? _lowerBackground;

    public string SpritePath { get; private set; } = PetDirectory + "ovo.png";

    // Define o tamanho mínimo e corta o que sair do retrato.
    public PetPortrait()
    {
        CustomMinimumSize = new Vector2(0, 230);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
    }

    // Cria as camadas e ajusta o retrato ao tamanho disponível.
    public override void _Ready()
    {
        EnsureControls();
        Resized += LayoutPortrait;
        ApplyArt();
        LayoutPortrait();
    }

    // Valida a aparência recebida e atualiza o retrato.
    public void Configure(string stage, string mood, string accessory = "")
    {
        // Seleção adulta reservada para uma fase futura.
        // string nextStage = stage is "ovo" or "filhote" or "adulto" ? stage : "ovo";
        string nextStage = stage is "ovo" or "filhote" ? stage : "ovo";
        string nextMood = Array.IndexOf(Moods, mood) >= 0 ? mood : "padrao";
        string nextAccessory = accessory is "hat" or "bow" ? accessory : "";
        // Evita recarregar sprites quando a aparência não mudou.
        if (GodotObject.IsInstanceValid(_visual) && _stage == nextStage && _mood == nextMood && _accessory == nextAccessory)
            return;
        _stage = nextStage;
        _mood = nextMood;
        _accessory = nextAccessory;
        EnsureControls();
        ApplyArt();
        LayoutPortrait();
        QueueRedraw();
    }

    // Cria o fundo, o pet e as camadas dos acessórios.
    private void EnsureControls()
    {
        if (GodotObject.IsInstanceValid(_visual))
            return;
        _background = UiKit.PanelStyle(UiKit.Mint, 22, 0);
        _lowerBackground = UiKit.PanelStyle(UiKit.Peach.Lightened(0.15f), 22, 0);
        // Move a arte entre pixels sem arredondar a posição dos controles.
        _floatMotion = new Node2D { Name = "FloatMotion", TextureFilter = TextureFilterEnum.Linear };
        AddChild(_floatMotion);
        _visual = new Control { Name = "Artwork", MouseFilter = MouseFilterEnum.Ignore };
        _floatMotion.AddChild(_visual);
        _pet = UiKit.Icon("", 0);
        _pet.Name = "PetSprite";
        _visual.AddChild(_pet);
        _hat = UiKit.Icon(PetDirectory + "chapeu.png", 0);
        _hat.Name = "Hat";
        _visual.AddChild(_hat);
        _bow = UiKit.Icon("res://assets/icons/bow.svg", 0);
        _bow.Name = "Bow";
        _visual.AddChild(_bow);
    }

    // Escolhe o sprite e mostra o acessório equipado.
    private void ApplyArt()
    {
        if (_pet is null || _hat is null || _bow is null)
            return;
        // O filhote usa os sprites de humor da versão crescida.
        SpritePath = PetDirectory + (_stage == "ovo" ? "ovo" : _mood) + ".png";
        var sprite = GD.Load<Texture2D>(SpritePath);
        // Recorta só a margem transparente do ovo.
        _pet.Texture = _stage == "ovo"
            ? new AtlasTexture { Atlas = sprite, Region = new Rect2(105, 99, 97, 116), FilterClip = true }
            : sprite;
        _hat.Texture = GD.Load<Texture2D>(PetDirectory + "chapeu.png");
        // Mantém os acessórios ocultos durante a fase de ovo.
        _hat.Visible = _accessory == "hat" && _stage != "ovo";
        _bow.Visible = _accessory == "bow" && _stage != "ovo";
    }

    // Alinha o pet e os acessórios ao chão do retrato.
    private void LayoutPortrait()
    {
        if (!GodotObject.IsInstanceValid(_visual) || _visual is null || _pet is null || _hat is null || _bow is null)
            return;
        _visual.Size = Size;
        _visual.PivotOffset = new Vector2(Size.X * 0.5f, Size.Y * 0.65f);
        float floorY = Size.Y - 24;
        // Mantém o enquadramento original dos sprites da versão crescida.
        if (_stage != "ovo")
        {
            float side = Mathf.Min(Size.X * 0.82f, Size.Y * 1.07f);
            // Usa a base visível do sprite para apoiar os pés no chão.
            var artPosition = new Vector2((Size.X - side) * 0.5f + side * 0.035f, floorY - side * (253f / 300f));
            _pet.Position = artPosition;
            _pet.Size = Vector2.One * side;
            // Sobrepõe o chapéu no mesmo retângulo do sprite.
            _hat.Position = artPosition;
            _hat.Size = _pet.Size;
            // Ajusta o laço ao tamanho do pet.
            _bow.Size = new Vector2(44, 34) * (side / 246f);
            _bow.Position = artPosition + new Vector2(side * 0.47f, side * 0.40f);
        }
        else
        {
            // Enquadra o ovo usando seu recorte.
            float eggHeight = Mathf.Min(Size.Y * 0.68f, 156);
            _pet.Size = new Vector2(eggHeight * (97f / 116f), eggHeight);
            _pet.Position = new Vector2((Size.X - _pet.Size.X) * 0.5f, floorY - eggHeight * (108f / 116f));
        }
        QueueRedraw();
    }

    // Desenha o fundo e a sombra sob o pet.
    public override void _Draw()
    {
        if (_background is null || _lowerBackground is null)
            return;
        DrawStyleBox(_background, new Rect2(Vector2.Zero, Size));
        DrawStyleBox(_lowerBackground, new Rect2(new Vector2(0, Size.Y * 0.68f), new Vector2(Size.X, Size.Y * 0.32f)));
        // Achata o círculo para formar a sombra no chão.
        DrawSetTransform(new Vector2(Size.X * 0.5f, Size.Y - 20), 0, new Vector2(1, 0.19f));
        DrawCircle(Vector2.Zero, Mathf.Min(Size.X * 0.19f, 70), new Color(0.18f, 0.20f, 0.24f, 0.09f));
        DrawSetTransform(Vector2.Zero);
    }

    // Atualiza a flutuação a cada frame, com ritmo contínuo entre as telas.
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || !GodotObject.IsInstanceValid(_floatMotion) || _floatMotion is null)
            return;
        double phase = (Time.GetTicksUsec() / 1_000_000.0 % FloatPeriodSeconds) * Math.Tau / FloatPeriodSeconds;
        _floatMotion.Position = new Vector2(0, (float)Math.Sin(phase) * FloatAmplitude);
    }

    // Aplica a animação curta de resposta ao cuidado.
    public void Bounce()
    {
        EnsureControls();
        // Interrompe a animação anterior para não acumular efeitos.
        if (_bounceTween is not null && GodotObject.IsInstanceValid(_bounceTween) && _bounceTween.IsValid())
            _bounceTween.Kill();
        _visual!.Scale = Vector2.One;
        if (!IsInsideTree())
            return;
        _bounceTween = CreateTween();
        _bounceTween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _bounceTween.TweenProperty(_visual, "scale", new Vector2(1.035f, 0.97f), 0.13);
        _bounceTween.TweenProperty(_visual, "scale", new Vector2(0.99f, 1.025f), 0.15);
        _bounceTween.TweenProperty(_visual, "scale", Vector2.One, 0.18);
    }
}
